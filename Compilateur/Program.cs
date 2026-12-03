// SPDX-License-Identifier: MPL-2.0
using System.Reflection;

try
{
    if(args.Length==2 && args[0]=="--verifier-65816")
    {
        var test=new LoRom();
        test.Label("reset"); test.Label("interrupt");
        var expected=new List<byte>();
        var seen=new HashSet<byte>();
        foreach(string row in File.ReadLines(args[1]))
        {
            var fields=row.Split(' ',2);
            byte[] pattern=Convert.FromHexString(fields[0]);
            expected.AddRange(pattern); seen.Add(pattern[0]); test.Emit(fields[1]);
        }
        byte[] binary=test.Finish(Cartouche.Profil("Standard"),"TEST",false,[],"");
        if(seen.Count!=256 || !binary.AsSpan(0,expected.Count).SequenceEqual(expected.ToArray()))
            throw new InvalidDataException("Encodage 65816 incorrect.");
        Console.WriteLine("256 opcodes 65816 vérifiés, opérandes compris.");
        return 0;
    }
    string[] settings=File.ReadAllLines(args[3]);
    if(settings.Length is <3 or >4) throw new InvalidDataException("Paramètres de cartouche invalides.");
    if(settings.Length==4 && settings[3]!="MultiBanque") throw new InvalidDataException("SnesCode accepte MultiBanque ou une valeur vide.");
    var assembly = Assembly.LoadFile(Path.GetFullPath(args[0]));
    string native = Path.Combine(args[1], "Natif");
    byte[] Construire(bool multiBanque)
    {
        var rom = new LoRom(multiBanque);
        rom.Emit(File.ReadAllText(Path.Combine(native, "console.asm")));
        var cart = Cartouche.Profil(settings[0]);
        var assets = new Ressources(args[2],cart,settings[1]=="PAL");
        new Translator(assembly, rom, assets).Generate();
        foreach (var (symbol, extension, size) in new[]{("tiles","pic",6144), ("palette","pal",32)})
        {
            string path = Path.Combine(native, "champignon." + extension);
            byte[] data = File.ReadAllBytes(path);
            if (data.Length != size) throw new InvalidDataException($"{path} : attendu {size} octets.");
            rom.Label(symbol);
            rom.Data(data);
        }
        string project = args[2];
        if (rom.References("installer_audio"))
        {
            byte[] audio=Son.Construire(project,args[1]);
            rom.Define("taille_audio",audio.Length);
            rom.Emit(File.ReadAllText(Path.Combine(native,"audio.asm")));
            rom.Label("table_audio");
            rom.Data(assets.TableAudio(audio));
        }
        string modules = Path.Combine(project, "Assembleur");
        if (Directory.Exists(modules))
            foreach (var file in Directory.GetFiles(modules,"*.asm").Order(StringComparer.Ordinal))
                try { rom.Emit(File.ReadAllText(file)); }
                catch(Exception e) { throw new InvalidDataException($"{file} : {e.Message}",e); }
        string programs=Path.Combine(project,"Programmes");
        if(Directory.Exists(programs))
            foreach(string file in Directory.GetFiles(programs,"*.asm").Order(StringComparer.Ordinal))
            {
                rom.Label(Path.GetFileNameWithoutExtension(file));
                rom.Data(Asar.Assembler(args[1],file));
            }
        if (settings[1] is not ("PAL" or "NTSC")) throw new InvalidDataException($"Région inconnue : {settings[1]}");
        string chipFile=Path.Combine(project,"DonneesPuce.bin");
        if(cart.DonneesSPC7110 && !File.Exists(chipFile)) chipFile=Path.Combine(project,"Cartouches","SPC7110.bin");
        return rom.Finish(cart,settings[2],settings[1]=="PAL",assets.Banks,chipFile);
    }
    byte[] image;
    bool force=settings.Length==4;
    try { image=Construire(force); }
    catch(BanquePleineException) when(!force) { image=Construire(true); }
    string output = Path.ChangeExtension(args[0], ".sfc");
    string temporary = output + "." + Guid.NewGuid() + ".tmp";
    try { File.WriteAllBytes(temporary, image); File.Move(temporary, output, true); }
    finally { File.Delete(temporary); }
    Console.WriteLine($"ROM Super NES : {output} ({image.Length} octets)");
    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine("Compilation SNES impossible : " + error.Message);
    return 1;
}
