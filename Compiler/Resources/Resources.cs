// SPDX-License-Identifier: MPL-2.0
sealed partial class Resources
{
    readonly Dictionary<string,int> addresses = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,string> namedPngs = new(StringComparer.OrdinalIgnoreCase);
    // Resources/name.txt becomes name.map only when the code asks for it, so other text files can live there.
    readonly Dictionary<string,string> textMaps = new(StringComparer.OrdinalIgnoreCase);
    public List<byte[]> Banks { get; } = [];
    /// <summary>ROM bytes of the resources by kind, for the budget report.</summary>
    public Dictionary<string, int> BytesByKind { get; } = [];

    static string Kind(string name)
    {
        string n = name.ToLowerInvariant();
        bool Starts(params string[] prefixes) => prefixes.Any(p => n.StartsWith(p));
        if (Starts("$audio/", "$audiofile/", "$audioname/", "$sceneaudio/", "$scene/", "$sequence/")
            || n.EndsWith(".wav") || n.EndsWith(".mid") || n.EndsWith(".midi")) return "audio";
        if (Starts("$ldtk") || n.Contains(".ldtk") || n.Contains(".tmj")) return "levels";
        if (Starts("$text/", "$string/", "$glyphs/", "$messages", "$name/") || n.Contains(".messages.json")) return "text";
        if (Starts("$backdrop", "$packed/", "$poses/") || n.EndsWith(".tiles") || n.EndsWith(".pal") || n.Contains(".obj") || n.EndsWith(".png")) return "graphics";
        return "other";
    }
    readonly Cartridge cart;
    int used=32768;
    readonly string projectDirectory;

    public bool UsesStandardAudioDriver => ProjectFiles.CustomAudioDriver(projectDirectory) == null;
    readonly bool pal;
    readonly int musicVoices;
    readonly List<string> waveFiles = [];
    public IReadOnlyList<string> WaveFiles => waveFiles;
    public Dictionary<string, HashSet<int>> SceneBanks { get; } = new(StringComparer.OrdinalIgnoreCase);

    int ImportAudioBank(string path)
    {
        string file = ProjectFile(projectDirectory, path);
        string key = "$sceneAudio/" + file;
        if (addresses.TryGetValue(key, out int address)) return address;
        var entries = System.Text.Json.JsonSerializer.Deserialize<string[]>(File.ReadAllText(file))
            ?? throw new InvalidDataException($"{path}: expected an array of WAV paths.");
        var ids = new HashSet<int>();
        foreach (string entry in entries)
        {
            if (string.IsNullOrWhiteSpace(entry) || Path.IsPathRooted(entry) || !entry.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"{path}: expected a relative WAV path.");
            string relative = Path.GetRelativePath(projectDirectory, Path.GetFullPath(entry, Path.GetDirectoryName(file)!));
            string wave = ProjectFile(projectDirectory, relative);
            if (!File.Exists(wave)) throw new FileNotFoundException($"{path}: missing sample {entry}", wave);
            ids.Add(RegisterWave(wave));
        }
        byte[] descriptor = new byte[28];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(descriptor, SceneBanks.Count + 1);
        descriptor[24] = 17;
        SceneBanks.Add(file, ids);
        return Add(key, descriptor);
    }
    readonly Dictionary<string,string> audioAliases = new(StringComparer.OrdinalIgnoreCase);

    static bool IsAudioFile(string path) => Path.GetExtension(path).ToLowerInvariant() is ".wav" or ".mid" or ".midi";

    record MidiInstrument(string Wave, int? Root);

    int RegisterWave(string file)
    {
        int index = waveFiles.FindIndex(f => string.Equals(f, file, OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal));
        if (index >= 0) return index + 1;
        waveFiles.Add(file);
        return waveFiles.Count;
    }

    (int Sample, int Root)[] ReadBank(string midi)
    {
        string path = Path.ChangeExtension(midi, ".bank.json");
        if (!File.Exists(path)) return null;
        var instruments = System.Text.Json.JsonSerializer.Deserialize<MidiInstrument[]>(File.ReadAllText(path));
        if (instruments is not { Length: > 0 and <= 16 }) throw new InvalidDataException($"{path}: expected 1 to 16 instruments.");
        return instruments.Select(i =>
        {
            if (i?.Root is not (>= 0 and <= 127) || string.IsNullOrWhiteSpace(i.Wave) || Path.IsPathRooted(i.Wave)
                || !i.Wave.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException($"{path}: invalid MIDI instrument.");
            string relative = Path.GetRelativePath(projectDirectory, Path.GetFullPath(i.Wave, Path.GetDirectoryName(midi)!));
            string wave = ProjectFile(projectDirectory, relative);
            if (!File.Exists(wave)) throw new FileNotFoundException("WAV instrument not found.", wave);
            return (RegisterWave(wave), i.Root.Value);
        }).ToArray();
    }

    int AudioAddress(string path)
    {
        if (audioAliases.TryGetValue(path, out string alias)) path = alias;
        string file = ProjectFile(projectDirectory, path);
        string relative = Path.GetRelativePath(projectDirectory, file).Replace('\\', '/');
        string key = "$audiofile/" + relative;
        if (addresses.TryGetValue(key, out int address)) return address;

        if (!File.Exists(file)) throw new InvalidDataException($"Audio resource not found: {path}");

        int value, length = 0, kind;
        if (relative.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
        {
            value = RegisterWave(file);
            kind = 6;
        }
        else
        {
            byte[] sequence = Midi.Convert(File.ReadAllBytes(file), pal, ReadBank(file), musicVoices, relative);
            value = Add("$sequence/" + relative, sequence);
            length = sequence.Length;
            kind = 2;
        }
        using var metadata = new MemoryStream();
        using var writer = new BinaryWriter(metadata);
        int text = Add("$audioName/" + relative, System.Text.Encoding.UTF8.GetBytes(Path.GetFileName(file) + "\0"));
        int clockRate = kind==2 && UsesStandardAudioDriver ? (pal?50:60) : 0;
        foreach (int word in new[] {value, length, clockRate, 0, 0, text, kind}) writer.Write(word);
        return Add(key, metadata.ToArray());
    }

    public int Address(string name)
    {
        string key = name.Replace('\\', '/');
        if (IsAudioFile(key)) return AudioAddress(key);
        if (addresses.TryGetValue(key, out int address)) return address;
        if (textMaps.TryGetValue(key, out string textFile))
        {
            try { return Add(key, TextMap(textFile)); }
            catch (InvalidDataException e) { throw new InvalidDataException($"{textFile}: {e.Message}", e); }
        }

        // Legacy bare filenames (including generated .tiles/.pal/.obj resources) stay available.
        // An atlas referenced only by LDtk must not also embed the whole PNG.
        string extension = Path.GetExtension(key).ToLowerInvariant();
        if (extension is ".png" or ".tiles" or ".pal" or ".obj" or ".obj32" or ".obj64")
        {
            string pngKey = Path.ChangeExtension(key, ".png");
            if (namedPngs.TryGetValue(pngKey, out string namedFile))
            {
                if (!addresses.ContainsKey(pngKey)) LoadPng(namedFile, pngKey);
                if (addresses.TryGetValue(key, out address)) return address;
            }
        }

        if (key.Contains('/') && key.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
        {
            if (Path.IsPathRooted(key) || key.Split('/').Contains(".."))
                throw new InvalidDataException($"The PNG path must be relative to the project: {name}");

            string file = Path.GetFullPath(Path.Combine(projectDirectory, key));
            key = Path.GetRelativePath(projectDirectory, file).Replace('\\', '/');
            if (File.Exists(file))
            {
                if (Path.GetDirectoryName(key) == "Resources") key = Path.GetFileName(key);
                if (!addresses.TryGetValue(key, out address)) address = LoadPng(file, key);
                return address;
            }
        }
        throw new InvalidDataException($"Unknown resource: {name}. Check the name and the path from the project folder.");
    }
    static byte[] TextMap(string file)
    {
        var lines=File.ReadAllLines(file);
        if(lines.Length>32 || lines.Any(l=>l.Length>32 || l.Any(c=>c<' ' || c>'~')))
            throw new InvalidDataException("Text map: at most 32 lines of 32 ASCII characters.");
        var map=new byte[2048];
        for(int y=0;y<lines.Length;y++)
            for(int x=0;x<lines[y].Length;x++) map[(y*32+x)*2]=(byte)(lines[y][x]-32);
        return map;
    }

    int Add(string name,byte[] data)
    {
        const int bankSize = 32768;
        if (data.Length == 0) throw new InvalidDataException($"{name}: empty ROM resource; at least 1 byte is required.");
        if (data.Length > bankSize)
        {
            int excess = data.Length - bankSize;
            throw new InvalidDataException($"{name}: {data.Length} bytes; maximum {bankSize} bytes per ROM resource (over by {excess} {(excess == 1 ? "byte" : "bytes")}).");
        }
        if (used + data.Length > bankSize) { Banks.Add(new byte[bankSize]); used = 0; }
        addresses.Add(name,cart.ResourceAddress(Banks.Count,used));
        data.CopyTo(Banks[^1],used); used+=data.Length;
        string kind = Kind(name);
        BytesByKind[kind] = BytesByKind.GetValueOrDefault(kind) + data.Length;
        return addresses[name];
    }
    readonly Dictionary<string,int> texts=new(StringComparer.Ordinal);
    public int Literal(string value)
    {
        if (value.EndsWith(".audio.json", StringComparison.OrdinalIgnoreCase)) return ImportAudioBank(value);
        if (value.EndsWith(".messages.json", StringComparison.OrdinalIgnoreCase)) return ImportMessages(value);
        if (value.Contains(".ldtk#", StringComparison.OrdinalIgnoreCase)) return ImportLdtk(value);
        if (value.Contains(".tmj#", StringComparison.OrdinalIgnoreCase) || value.Contains(".tmx#", StringComparison.OrdinalIgnoreCase)) return ImportTiled(value);
        if(value.EndsWith(".png",StringComparison.OrdinalIgnoreCase) || IsAudioFile(value)) return Address(value);
        return TextLiteral(value);
    }
    int TextLiteral(string value)
    {
        if(texts.TryGetValue(value,out int descriptor)) return descriptor;
        byte[] bytes = System.Text.Encoding.UTF8.GetBytes(value+"\0");
        int address=Add("$text/"+texts.Count,bytes);
        byte[] data=new byte[28]; data[24]=3;
        var display = EncodeDisplayText(value);
        int displayAddress = display.AsSpan().SequenceEqual(bytes) ? address : Add("$glyphs/"+texts.Count, display);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(8), displayAddress);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(16), display.Length - 1);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(20),address);
        // A text descriptor keeps its ASCII pointer at offset 20. Cache picker colors
        // in the first word pair so the console never has to parse hexadecimal text.
        if (value.Length == 7 && value[0] == '#' &&
            int.TryParse(value.AsSpan(1), System.Globalization.NumberStyles.AllowHexSpecifier,
                System.Globalization.CultureInfo.InvariantCulture, out int rgb))
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(data, rgb + 1);
        descriptor=Add("$string/"+texts.Count,data);
        texts.Add(value,descriptor);
        return descriptor;
    }
    public int ArrayLiteral(int token, int offset, ReadOnlySpan<byte> data)
    {
        string key = $"$array/{token}/{offset}";
        return addresses.TryGetValue(key, out int address) ? address : Add(key, data.ToArray());
    }
    public byte[] TableAudio(byte[] image, int bank)
    {
        using var buffer=new MemoryStream();
        using var writer=new BinaryWriter(buffer);
        for(int p=0;p<image.Length;p+=4096)
            writer.Write(Add($"$audio/{bank}/"+p,image.AsSpan(p,Math.Min(4096,image.Length-p)).ToArray()));
        return buffer.ToArray();
    }
    // Each ROM record describes complete three-byte packets. For a one- or
    // two-byte tail, resend the last triple so neither end of ARAM is overrun.
    public byte[] SceneTransfer(byte[] image, int bank)
    {
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        int sampleStart = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(image.AsSpan(0x100));
        Region(0x0300, 4 * (WaveFiles.Count + 1));
        Region(sampleStart, image.Length + 0x0200 - sampleStart);
        writer.Write(0L);
        return buffer.ToArray();

        void Region(int destination, int size)
        {
            int triples = size - size % 3;
            for (int offset = 0; offset < triples; offset += 4095)
                Block(destination + offset, Math.Min(4095, triples - offset));
            if (size != triples) Block(destination + size - 3, 3);
        }

        void Block(int destination, int count)
        {
            writer.Write((ushort)count);
            writer.Write(checked((ushort)destination));
            writer.Write(Add($"$scene/{bank}/{destination}", image.AsSpan(destination - 0x0200, count).ToArray()));
        }
    }

    readonly Dictionary<string, int> sheetSizes = new(OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

    static byte[] PackFrames(byte[] tiles, int width, int height, int size, out int count)
    {
        if (width % size != 0 || height % size != 0)
            throw new InvalidDataException($"The dimensions {width} × {height} must be multiples of {size}.");
        int sourceColumns = width / size;
        count = sourceColumns * (height / size);
        int columns = 128 / size;
        if (count > columns * columns)
            throw new InvalidDataException($"The sprite page holds at most {columns * columns} frames of {size} × {size}.");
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

    // With shared, the tiles use the indexes of a shared palette, already in the ROM: see SharedSheet.
    int LoadPng(string file, string key, SharedPaletteData shared = null)
    {
        string name = key[..^4];
        var (tiles,pal,width,height)=shared == null ? Images.Convert(file) : MappedPng(file, shared);
        int tileAddress=Add(name+".tiles",tiles), paletteAddress=shared?.Address ?? Add(name+".pal",pal);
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
            int textAddress=Add("$name/"+name,System.Text.Encoding.UTF8.GetBytes(Path.GetFileName(file)+"\0"));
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
            bool eligible = shared == null && width <= 256 && 256 % width == 0 && height <= 256;
            if (eligible) writer.Write(new byte[16]);
            int descriptor = Add(key,metadata.ToArray());
            if (eligible) backdropCandidates.Add((key, tiles, width, Banks[^1].AsMemory(used - 16, 16)));
            return descriptor;
        }
    }

    public Resources(string project, Cartridge cart,bool palRegion, string sheetManifest = null, int musicVoices = 7)
    {
        this.cart=cart;
        pal = palRegion;
        this.musicVoices = musicVoices;
        projectDirectory = Path.GetFullPath(project);
        glyphs = ReadGlyphs(Path.Combine(projectDirectory, "font.charset"));
        if (sheetManifest != null && File.Exists(sheetManifest))
        {
            foreach (string entry in File.ReadLines(sheetManifest))
            {
                string[] fields = entry.Split('|');
                if (fields.Length != 2 || !int.TryParse(fields[1], out int size) || size is not (32 or 64))
                    throw new InvalidDataException($"SnesSpriteSheet: set FrameSize=32 or 64 ({entry}).");
                string path = Path.GetFullPath(fields[0]);
                if (!File.Exists(path) || !path.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"PNG sheet not found: {path}");
                sheetSizes.Add(path, size);
            }
        }
        string audioDir=Path.Combine(project,"Audio");
        // Preserve the instrument numbers of projects that address Audio/*.wav by index.
        if (Directory.Exists(audioDir))
            foreach (string file in Directory.GetFiles(audioDir, "*.wav").Order(StringComparer.Ordinal))
            {
                waveFiles.Add(Path.GetFullPath(file));
                audioAliases[Path.GetFileName(file)] = "Audio/" + Path.GetFileName(file);
            }
        var files = Directory.GetFiles(project, "*.png")
            .Concat(Directory.Exists(audioDir) ? Directory.GetFiles(audioDir, "*.mid") : [])
            .Concat(ProjectFiles.FilesIn(project, "*", "Resources"));
        foreach(var file in files.Order(StringComparer.Ordinal))
        {
            string name=Path.GetFileNameWithoutExtension(file);
            try
            {
                switch(Path.GetExtension(file).ToLowerInvariant())
                {
                    case ".png":
                        namedPngs.Add(Path.GetFileName(file), file);
                        break;
                    case ".mid":
                    case ".midi":
                        string relative = Path.GetRelativePath(projectDirectory, file).Replace('\\', '/');
                        audioAliases.TryAdd(Path.GetFileName(file), relative);
                        AudioAddress(relative);
                        break;
                    case ".wav":
                        // WAVs in Resources are loaded by project-relative path.
                        break;
                    case ".txt":
                        textMaps[name+".map"]=file; break;
                    case ".bin": Add(Path.GetFileName(file),File.ReadAllBytes(file)); break;
                    // Other files (LDtk, Tiled, JSON, studio projects…) are read by path when the code uses them.
                    default: break;
                }
            }
            catch(Exception e) { throw new InvalidDataException($"{file}: {e.Message}",e); }
        }
    }
}
