// SPDX-License-Identifier: MPL-2.0
sealed partial class Ressources
{
    readonly Dictionary<string,int> addresses = new(StringComparer.OrdinalIgnoreCase);
    public List<byte[]> Banks { get; } = [];
    readonly Cartouche cart;
    int used=32768;
    readonly string projectDirectory;

    public int Adresse(string name)
    {
        string key = name.Replace('\\', '/');
        if (addresses.TryGetValue(key, out int address)) return address;

        if (key.Contains('/') && key.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
        {
            if (Path.IsPathRooted(key) || key.Split('/').Contains(".."))
                throw new InvalidDataException($"Le chemin du PNG doit être relatif au projet : {name}");

            string file = Path.GetFullPath(Path.Combine(projectDirectory, key));
            key = Path.GetRelativePath(projectDirectory, file).Replace('\\', '/');
            if (File.Exists(file))
            {
                if (Path.GetDirectoryName(key) == "Ressources") key = Path.GetFileName(key);
                if (!addresses.TryGetValue(key, out address)) address = LoadPng(file, key);
                return address;
            }
        }
        throw new InvalidDataException($"Ressource inconnue : {name}. Vérifier le nom et le chemin depuis le dossier du projet.");
    }
    int Add(string name,byte[] data)
    {
        if(data.Length is 0 or >32768) throw new InvalidDataException($"{name} : une ressource doit occuper 1 à 32768 octets.");
        if(used+data.Length>32768) { Banks.Add(new byte[32768]); used=0; }
        addresses.Add(name,cart.AdresseRessource(Banks.Count,used));
        data.CopyTo(Banks[^1],used); used+=data.Length;
        return addresses[name];
    }
    readonly Dictionary<string,int> textes=new(StringComparer.Ordinal);
    public int Literal(string value)
    {
        if (value.Contains(".ldtk#", StringComparison.OrdinalIgnoreCase)) return ImportLdtk(value);
        if(value.EndsWith(".png",StringComparison.OrdinalIgnoreCase) || value.EndsWith(".mid",StringComparison.OrdinalIgnoreCase)) return Adresse(value);
        if(textes.TryGetValue(value,out int descriptor)) return descriptor;
        if(value.Any(c=>c<' ' || c>'~')) throw new NotSupportedException("Texte hors de la police ASCII 32 à 126.");
        int address=Add("$texte/"+textes.Count,System.Text.Encoding.ASCII.GetBytes(value+"\0"));
        byte[] data=new byte[28]; data[24]=3;
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(20),address);
        // A text descriptor keeps its ASCII pointer at offset 20. Cache picker colors
        // in the first word pair so the console never has to parse hexadecimal text.
        if (value.Length == 7 && value[0] == '#' &&
            int.TryParse(value.AsSpan(1), System.Globalization.NumberStyles.AllowHexSpecifier,
                System.Globalization.CultureInfo.InvariantCulture, out int rgb))
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(data, rgb + 1);
        descriptor=Add("$chaine/"+textes.Count,data);
        textes.Add(value,descriptor);
        return descriptor;
    }
    public int ArrayLiteral(int token, int offset, ReadOnlySpan<byte> data)
    {
        string key = $"$array/{token}/{offset}";
        return addresses.TryGetValue(key, out int address) ? address : Add(key, data.ToArray());
    }
    public byte[] TableAudio(byte[] image)
    {
        using var buffer=new MemoryStream();
        using var writer=new BinaryWriter(buffer);
        for(int p=0;p<image.Length;p+=4096)
            writer.Write(Add("$audio/"+p,image.AsSpan(p,Math.Min(4096,image.Length-p)).ToArray()));
        return buffer.ToArray();
    }
    readonly Dictionary<string, int> sheetSizes = new(OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

    static byte[] PackFrames(byte[] tiles, int width, int height, int size, out int count)
    {
        if (width % size != 0 || height % size != 0)
            throw new InvalidDataException($"Les dimensions {width} × {height} doivent être multiples de {size}.");
        int sourceColumns = width / size;
        count = sourceColumns * (height / size);
        int columns = 128 / size;
        if (count > columns * columns)
            throw new InvalidDataException($"La page de sprites accepte au plus {columns * columns} poses de {size} × {size}.");
        int tileRows = size / 8;
        int rowBytes = tileRows * 32;
        int packedRows = (count + columns - 1) / columns;
        var packed = new byte[packedRows * tileRows * 512];
        for (int frame = 0; frame < count; frame++)
        {
            int source = (frame / sourceColumns * tileRows * (width / 8) + frame % sourceColumns * tileRows) * 32;
            int dest = frame / columns * tileRows * 512 + frame % columns * rowBytes;
            for (int row = 0; row < tileRows; row++)
                Array.Copy(tiles, source + row * (width / 8) * 32, packed, dest + row * 512, rowBytes);
        }
        return packed;
    }

    int LoadPng(string file, string key)
    {
        string name = key[..^4];
        var (tiles,pal,width,height)=Images.Convertir(file);
        int tileAddress=Add(name+".tiles",tiles), paletteAddress=Add(name+".pal",pal);
        byte[] obj=[];
        int objAddress=0;
        int frameCount = 0;
        if (sheetSizes.TryGetValue(Path.GetFullPath(file), out int frameSize))
        {
            obj = PackFrames(tiles, width, height, frameSize, out frameCount);
            objAddress = Add(name+".obj", obj);
        }
        else if(width<=128 && height<=128)
        {
            int rowBytes=width/8*32;
            if(width==128) { obj=tiles; objAddress=tileAddress; }
            else
            {
                obj=new byte[512*(height/8)];
                for(int row=0;row<height/8;row++) Array.Copy(tiles,row*rowBytes,obj,row*512,rowBytes);
                objAddress=Add(name+".obj",obj);
            }
        }
        using(var metadata=new MemoryStream())
        {
            using var writer=new BinaryWriter(metadata);
            int textAddress=Add("$nom/"+name,System.Text.Encoding.UTF8.GetBytes(Path.GetFileName(file)+"\0"));
            foreach(int value in new[]{tileAddress,tiles.Length,paletteAddress,objAddress,obj.Length,textAddress,1,frameCount,frameSize}) writer.Write(value);
            // The two explicit frame sizes use the same palette. Reuse an existing
            // tile layout whenever the source is already arranged for sprite VRAM.
            var layouts = new List<(byte[] bytes, int address)> { (tiles, tileAddress), (obj, objAddress) };
            foreach (int size in new[] { 32, 64 })
            {
                int address = 0, length = 0, count = 0;
                if (width % size == 0 && height % size == 0 && width * height <= 128 * 128)
                {
                    byte[] packed = PackFrames(tiles, width, height, size, out count);
                    length = packed.Length;
                    address = layouts.Find(layout => layout.bytes.AsSpan().SequenceEqual(packed)).address;
                    if (address == 0)
                    {
                        address = Add(name + ".obj" + size, packed);
                        layouts.Add((packed, address));
                    }
                }
                writer.Write(address);
                writer.Write(length);
                writer.Write(count);
            }
            writer.Write(width);
            writer.Write(height);
            return Add(key,metadata.ToArray());
        }
    }

    public Ressources(string project, Cartouche cart,bool palRegion, string sheetManifest = null)
    {
        this.cart=cart;
        projectDirectory = Path.GetFullPath(project);
        if (sheetManifest != null && File.Exists(sheetManifest))
        {
            foreach (string entry in File.ReadLines(sheetManifest))
            {
                string[] fields = entry.Split('|');
                if (fields.Length != 2 || !int.TryParse(fields[1], out int size) || size is not (32 or 64))
                    throw new InvalidDataException($"SnesSpriteSheet : préciser FrameSize=32 ou 64 ({entry}).");
                string path = Path.GetFullPath(fields[0]);
                if (!File.Exists(path) || !path.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"Planche PNG introuvable : {path}");
                sheetSizes.Add(path, size);
            }
        }
        string dir=Path.Combine(project,"Ressources");
        string audioDir=Path.Combine(project,"Audio");
        var files=Directory.GetFiles(project,"*.png").Concat(Directory.Exists(audioDir)?Directory.GetFiles(audioDir,"*.mid"):[]).Concat(Directory.Exists(dir)?Directory.GetFiles(dir):[]);
        foreach(var file in files.Order(StringComparer.Ordinal))
        {
            string name=Path.GetFileNameWithoutExtension(file);
            try
            {
                switch(Path.GetExtension(file).ToLowerInvariant())
                {
                    case ".png":
                        LoadPng(file, Path.GetFileName(file));
                        break;
                    case ".mid":
                        byte[] sequence=Midi.Convertir(File.ReadAllBytes(file),palRegion);
                        int location=Add("$sequence/"+name,sequence);
                        using(var metadata=new MemoryStream())
                        {
                            using var writer=new BinaryWriter(metadata);
                            int textAddress=Add("$nom_midi/"+name,System.Text.Encoding.UTF8.GetBytes(Path.GetFileName(file)+"\0"));
                            foreach(int value in new[]{location,sequence.Length,0,0,0,textAddress,2}) writer.Write(value);
                            Add(Path.GetFileName(file),metadata.ToArray());
                        }
                        break;
                    case ".txt":
                        var lines=File.ReadAllLines(file);
                        if(lines.Length>32 || lines.Any(l=>l.Length>32 || l.Any(c=>c<' ' || c>'~')))
                            throw new InvalidDataException("Carte texte : maximum 32 lignes de 32 caractères ASCII.");
                        var map=new byte[2048];
                        for(int y=0;y<lines.Length;y++)
                            for(int x=0;x<lines[y].Length;x++) map[(y*32+x)*2]=(byte)(lines[y][x]-32);
                        Add(name+".map",map); break;
                    case ".bin": Add(Path.GetFileName(file),File.ReadAllBytes(file)); break;
                    default: throw new InvalidDataException("Extensions acceptées : .png, .bin, .txt, .mid.");
                }
            }
            catch(Exception e) { throw new InvalidDataException($"{file} : {e.Message}",e); }
        }
    }
}
