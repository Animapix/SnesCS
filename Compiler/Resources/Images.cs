// SPDX-License-Identifier: MPL-2.0
using System.Buffers.Binary;
using System.IO.Compression;

// PNG decoding without desktop dependencies. SNES palette index 0 is reserved for transparency.
static class Images
{
    static int Int(byte[] b,int at) => BinaryPrimitives.ReadInt32BigEndian(b.AsSpan(at));
    // Indexes and Palette are set for an indexed PNG only: the PNG palette index of each pixel,
    // and the PNG palette in SNES colors.
    public sealed record Pixels(int Width, int Height, int[] Colors, int[] Indexes = null, int[] Palette = null);

    public static (byte[] Tiles,byte[] Palette,int Width,int Height) Convert(string path)
    {
        try { return Encode(ReadPixels(path, 65536)); }
        catch (InvalidDataException e) { throw new InvalidDataException($"{path}: {e.Message}", e); }
    }

    public static Pixels ReadPixels(string path, int maxPixels)
    {
        byte[] file=File.ReadAllBytes(path);
        if (!file.AsSpan().StartsWith(new byte[]{137,80,78,71,13,10,26,10})) throw new InvalidDataException("Invalid PNG signature.");
        int w=0,h=0,type=0,depth=0;
        byte[] colors=[], alpha=[];
        using var compressed=new MemoryStream();
        for(int p=8;p<file.Length;)
        {
            int length=Int(file,p);
            string chunk=System.Text.Encoding.ASCII.GetString(file,p+4,4);
            var data=file.AsSpan(p+8,length);
            uint crc=0xffffffff;
            foreach(byte item in file.AsSpan(p+4,length+4))
            {
                crc^=item;
                for(int bit=0;bit<8;bit++) crc=(crc>>1)^((crc&1)!=0?0xedb88320u:0);
            }
            if(~crc!=BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(p+8+length)))
                throw new InvalidDataException($"Wrong CRC in the {chunk} chunk. Export the PNG file again.");
            if(chunk=="IHDR")
            {
                w=Int(file,p+8); h=Int(file,p+12); depth=data[8]; type=data[9];
                if(w<=0 || h<=0 || w%8!=0 || h%8!=0 || (long)w*h>maxPixels)
                    throw new InvalidDataException($"Use dimensions divisible by 8 and at most {maxPixels} pixels.");
                if(data[12]!=0 || !(type==3 && depth is 1 or 2 or 4 or 8 || type is 2 or 6 && depth==8))
                    throw new InvalidDataException("Export a non-interlaced PNG in 8-bit RGB/RGBA or indexed colors.");
            }
            if(chunk=="PLTE") colors=data.ToArray();
            if(chunk=="tRNS") alpha=data.ToArray();
            if(chunk=="IDAT") compressed.Write(data);
            p=checked(p+length+12);
            if(chunk=="IEND") break;
        }
        if(w==0 || h==0) throw new InvalidDataException("Missing IHDR chunk.");
        int channels=type==6?4:type==2?3:1;
        int stride=(w*channels*depth+7)/8, step=Math.Max(1,channels*depth/8);
        var previous=new byte[stride];
        var row=new byte[stride];
        var pixels = new int[w*h];
        var indexes = type==3 ? new int[w*h] : null;
        compressed.Position=0;
        using var z=new ZLibStream(compressed,CompressionMode.Decompress);
        for(int y=0;y<h;y++)
        {
            int filter=z.ReadByte(); z.ReadExactly(row);
            for(int i=0;i<stride;i++)
            {
                int a=i>=step?row[i-step]:0, b=previous[i], c=i>=step?previous[i-step]:0;
                int predictor=filter switch {0=>0,1=>a,2=>b,3=>(a+b)/2,4=>Paeth(a,b,c),_=>throw new InvalidDataException("Unknown PNG filter.")};
                row[i]=unchecked((byte)(row[i]+predictor));
            }
            for(int x=0;x<w;x++)
            {
                int r,g,b,opacity;
                if(type==3)
                {
                    int i=(row[x*depth/8]>>(8-depth-(x*depth%8)))&((1<<depth)-1);
                    if(i*3+2>=colors.Length) throw new InvalidDataException($"Pixel ({x},{y}): palette index {i} is past the end of the PNG palette.");
                    indexes[y*w+x]=i;
                    r=colors[i*3];g=colors[i*3+1];b=colors[i*3+2];opacity=i<alpha.Length?alpha[i]:255;
                }
                else
                {
                    int i=x*channels;
                    r=row[i];g=row[i+1];b=row[i+2];opacity=type==6?row[i+3]:255;
                    if(type==2 && alpha.Length==6 && r==BinaryPrimitives.ReadUInt16BigEndian(alpha)
                       && g==BinaryPrimitives.ReadUInt16BigEndian(alpha.AsSpan(2)) && b==BinaryPrimitives.ReadUInt16BigEndian(alpha.AsSpan(4))) opacity=0;
                }
                pixels[y*w+x] = opacity switch {
                    0 => -1, 255 => (r>>3)|((g>>3)<<5)|((b>>3)<<10), _ => -2
                };
            }
            (previous,row)=(row,previous);
        }
        if(z.ReadByte()!=-1) throw new InvalidDataException("Too much pixel data.");
        int[] snesPalette = type==3 ? Enumerable.Range(0, colors.Length/3)
            .Select(i => (colors[i*3]>>3)|((colors[i*3+1]>>3)<<5)|((colors[i*3+2]>>3)<<10)).ToArray() : null;
        return new Pixels(w,h,pixels,indexes,snesPalette);
    }

    public static (byte[] Tiles,byte[] Palette,int Width,int Height) Encode(Pixels image)
    {
        int w=image.Width,h=image.Height;
        var palette=new List<int>{0};
        var tiles=new byte[w*h/2];
        for(int y=0;y<h;y++)
            for(int x=0;x<w;x++)
            {
                int color=image.Colors[y*w+x];
                if(color==-1) continue;
                if(color==-2) throw new InvalidDataException($"Pixel ({x},{y}), 8x8 tile ({x / 8},{y / 8}): partial transparency; use binary PNG transparency.");
                int index=palette.IndexOf(color,1);
                if(index<0)
                {
                    if(palette.Count==16) throw new InvalidDataException($"Pixel ({x},{y}), 8x8 tile ({x / 8},{y / 8}): this pixel introduces the 16th opaque SNES color; maximum 15 across the image.");
                    index=palette.Count;palette.Add(color);
                }
                int tile=((y/8)*(w/8)+x/8)*32 + y%8*2;
                for(int plane=0;plane<4;plane++)
                    if((index&(1<<plane))!=0) tiles[tile+(plane/2)*16+plane%2]|=(byte)(128>>(x%8));
            }
        var pal=new byte[32];
        for(int i=0;i<palette.Count;i++) BinaryPrimitives.WriteUInt16LittleEndian(pal.AsSpan(i*2),(ushort)palette[i]);
        return (tiles,pal,w,h);
    }
    // Keeps the indexes of an indexed PNG, so that several images can share one SNES palette.
    // Index 0 is transparent; opaque pixels use indexes 1 to 15.
    public static (byte[] Tiles,byte[] Palette,int Width,int Height) EncodeIndexes(Pixels image)
    {
        if (image.Indexes == null)
            throw new InvalidDataException("KeepColorIndexes needs a PNG in indexed colors. Export it with an indexed palette of at most 16 colors.");
        int w=image.Width,h=image.Height;
        var tiles=new byte[w*h/2];
        var used=new bool[16];
        for(int y=0;y<h;y++)
            for(int x=0;x<w;x++)
            {
                int color=image.Colors[y*w+x], index=image.Indexes[y*w+x];
                if(color==-1) continue;
                string where=$"Pixel ({x},{y}), 8x8 tile ({x / 8},{y / 8})";
                if(color==-2) throw new InvalidDataException($"{where}: partial transparency; use binary PNG transparency.");
                if(index==0) throw new InvalidDataException($"{where}: opaque pixel at palette index 0, which the SNES draws transparent. Use indexes 1 to 15.");
                if(index>15) throw new InvalidDataException($"{where}: palette index {index}; a sprite palette has indexes 1 to 15.");
                used[index]=true;
                int tile=((y/8)*(w/8)+x/8)*32 + y%8*2;
                for(int plane=0;plane<4;plane++)
                    if((index&(1<<plane))!=0) tiles[tile+(plane/2)*16+plane%2]|=(byte)(128>>(x%8));
            }
        var pal=new byte[32];
        for(int i=1;i<16 && i<image.Palette.Length;i++) BinaryPrimitives.WriteUInt16LittleEndian(pal.AsSpan(i*2),(ushort)image.Palette[i]);
        return (tiles,pal,w,h);
    }
    // Tiles of an image whose colors already have an index in a shared palette: each opaque SNES color uses the index
    // that indexOf gives it, from 1 to 15.
    public static byte[] EncodeMapped(Pixels image, Func<int,int> indexOf)
    {
        int w=image.Width,h=image.Height;
        var tiles=new byte[w*h/2];
        for(int y=0;y<h;y++)
            for(int x=0;x<w;x++)
            {
                int color=image.Colors[y*w+x];
                if(color==-1) continue;
                if(color==-2) throw new InvalidDataException($"Pixel ({x},{y}), 8x8 tile ({x / 8},{y / 8}): partial transparency; use binary PNG transparency.");
                int index=indexOf(color);
                int tile=((y/8)*(w/8)+x/8)*32 + y%8*2;
                for(int plane=0;plane<4;plane++)
                    if((index&(1<<plane))!=0) tiles[tile+(plane/2)*16+plane%2]|=(byte)(128>>(x%8));
            }
        return tiles;
    }
    static int Paeth(int a,int b,int c)
    {
        int p=a+b-c,pa=Math.Abs(p-a),pb=Math.Abs(p-b),pc=Math.Abs(p-c);
        return pa<=pb && pa<=pc?a:pb<=pc?b:c;
    }
}
