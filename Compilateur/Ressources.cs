// SPDX-License-Identifier: MPL-2.0
sealed class Ressources
{
    readonly Dictionary<string,int> addresses = new(StringComparer.OrdinalIgnoreCase);
    public List<byte[]> Banks { get; } = [];
    readonly Cartouche cart;
    int used=32768;
    public int Adresse(string name) => addresses.TryGetValue(name,out var address) ? address :
        throw new InvalidDataException($"Ressource inconnue : {name}. Vérifier le dossier Ressources et l'extension.");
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
    public byte[] TableAudio(byte[] image)
    {
        using var buffer=new MemoryStream();
        using var writer=new BinaryWriter(buffer);
        for(int p=0;p<image.Length;p+=4096)
            writer.Write(Add("$audio/"+p,image.AsSpan(p,Math.Min(4096,image.Length-p)).ToArray()));
        return buffer.ToArray();
    }
    public Ressources(string project, Cartouche cart,bool palRegion)
    {
        this.cart=cart;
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
                        var (tiles,pal,width,height)=Images.Convertir(file);
                        int tileAddress=Add(name+".tiles",tiles), paletteAddress=Add(name+".pal",pal);
                        byte[] obj=[];
                        int objAddress=0;
                        if(width<=128 && height<=128)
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
                            foreach(int value in new[]{tileAddress,tiles.Length,paletteAddress,objAddress,obj.Length,textAddress,1}) writer.Write(value);
                            Add(Path.GetFileName(file),metadata.ToArray());
                        }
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
