// SPDX-License-Identifier: MPL-2.0
using System.Buffers.Binary;
using System.Text;

// Image ARAM chargée à $0200. Pilote SPC700, répertoire DSP à $0300, données à $0700.
static class Son
{
    public static byte[] Construire(string project, string sdk)
    {
        byte[] image=new byte[0x500];
        string source=Path.Combine(project,"ProgrammeAudio.spc");
        if(!File.Exists(source)) source=Path.Combine(sdk,"Natif","pilote.spc");
        byte[] driver=Asar.Assembler(sdk,source);
        if(driver.Length is 0 or >256) throw new InvalidDataException($"{source} : le pilote doit tenir dans $0200-$02FF.");
        driver.CopyTo(image,0);
        using var output=new MemoryStream();
        output.Write(image);
        string dir=Path.Combine(project,"Audio");
        var files=Directory.Exists(dir)?Directory.GetFiles(dir,"*.wav").Order(StringComparer.Ordinal).ToArray():[];
        if(files.Length>255) throw new InvalidDataException("255 échantillons WAV maximum.");
        // Instrument synthétique bouclé, index 0. Un cycle de 16 échantillons.
        Append(0,[0xb3,0x23,0x56,0x76,0x53,0xfe,0xba,0x9a,0xbd]);
        for(int i=0;i<files.Length;i++)
            try { Append(i+1,Encoder(files[i])); }
            catch(Exception e) { throw new InvalidDataException($"{files[i]} : {e.Message}",e); }
        return output.ToArray();
        void Append(int index,byte[] brr)
        {
            int addr=checked((int)output.Length+0x200);
            if(addr+brr.Length>0xffc0) throw new InvalidDataException("Échantillons trop grands pour la RAM audio.");
            output.Position=0x100+4*index;
            output.WriteByte((byte)addr);output.WriteByte((byte)(addr>>8));
            output.WriteByte((byte)addr);output.WriteByte((byte)(addr>>8));
            output.Position=output.Length;output.Write(brr);
        }
    }
    static byte[] Encoder(string path)
    {
        using var r=new BinaryReader(File.OpenRead(path));
        string Tag()=>Encoding.ASCII.GetString(r.ReadBytes(4));
        if(Tag()!="RIFF") throw new InvalidDataException("En-tête RIFF attendu.");
        r.ReadUInt32();
        if(Tag()!="WAVE") throw new InvalidDataException("Format WAV attendu.");
        bool valid=false;
        byte[] data=[];
        while(r.BaseStream.Position+8<=r.BaseStream.Length)
        {
            string tag=Tag(); int len=r.ReadInt32();
            if(len<0 || len>r.BaseStream.Length-r.BaseStream.Position) throw new InvalidDataException("Bloc WAV tronqué.");
            long next=r.BaseStream.Position+len+(len&1);
            if(tag=="fmt " && len>=16)
            {
                int format=r.ReadUInt16(),channels=r.ReadUInt16(),rate=r.ReadInt32();
                r.ReadInt32();r.ReadUInt16();int bits=r.ReadUInt16();
                valid=format==1 && channels==1 && rate==32000 && bits==16;
            }
            if(tag=="data") data=r.ReadBytes(len);
            r.BaseStream.Position=next;
        }
        if(!valid || data.Length<2 || data.Length%2!=0) throw new InvalidDataException("Exporter en PCM mono 16 bits, 32000 Hz.");
        var blocks=new List<byte>();
        for(int p=0;p<data.Length;p+=32)
        {
            int[] samples=new int[16];
            for(int i=0;i<16 && p+2*i<data.Length;i++) samples[i]=BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(p+2*i));
            int range=0;
            while(range<12 && samples.Any(s=>s<(-8<<range) || s>(7<<range))) range++;
            blocks.Add((byte)((range<<4)|(p+32>=data.Length?1:0)));
            for(int i=0;i<16;i+=2)
            {
                int Nibble(int sample)=>Math.Clamp((int)Math.Round((double)sample/(1<<range)),-8,7)&15;
                blocks.Add((byte)((Nibble(samples[i])<<4)|Nibble(samples[i+1])));
            }
        }
        return blocks.ToArray();
    }
}
