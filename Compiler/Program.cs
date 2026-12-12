// SPDX-License-Identifier: MPL-2.0
using System.Reflection;
#nullable enable annotations

try
{
    if(args.Length==2 && args[0] == "--verify-65816")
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
        byte[] binary=test.Finish(Cartridge.Profile("Standard"),"TEST",false,[],"");
        if(seen.Count!=256 || !binary.AsSpan(0,expected.Count).SequenceEqual(expected.ToArray()))
            throw new InvalidDataException("Wrong 65816 encoding.");
        Console.WriteLine("256 65816 opcodes verified, operands included.");
        return 0;
    }
    string[] settings=File.ReadAllLines(args[3]);
    if(settings.Length is <3 or >4) throw new InvalidDataException("Invalid cartridge settings.");
    if(settings.Length==4 && settings[3] != "MultiBank") throw new InvalidDataException("SnesCode accepts MultiBank or an empty value.");
    var assembly = Assembly.LoadFile(Path.GetFullPath(args[0]));
    string native = Path.Combine(args[1], "Native");
    string audioBudget = null;
    LoRom built = null; Resources builtAssets = null; Translator builtCode = null; Cartridge builtCart = null;
    // The first translation only finds the call graph: the second places the frames of methods
    // that are never active at the same time at the same addresses.
    // Its label positions also let the second one use short branches.
    byte[] Build(bool multiBank, Translator.FrameLayout? layout = null, bool final = false,
        List<IReadOnlyDictionary<string, int>>? earlierLabels = null)
    {
        var rom = new LoRom(multiBank);
        if (earlierLabels != null) rom.UseEarlierLabels(earlierLabels);
        rom.Emit(File.ReadAllText(Path.Combine(native, "console.asm")));
        var cart = Cartridge.Profile(settings[0]);
        int effectVoices = (int?)assembly.GetType("SuperNes.SoundEffects")?.GetField("VoiceCount")?.GetRawConstantValue() ?? 1;
        var assets = new Resources(args[2],cart,settings[1]=="PAL", args.Length > 4 ? args[4] : null, 8 - effectVoices);
        var translator = new Translator(assembly, rom, assets, layout, firstPass: !final);
        translator.Generate();
        if (!final)
        {
            var labels = rom.SectionLabels();
            try { return Build(multiBank, translator.PlanSharedFrames(), true, labels); }
            // Safety net: the assembler still checks every distance.
            catch (BranchRangeException) { return Build(multiBank, translator.PlanSharedFrames(), true); }
        }
        (built, builtAssets, builtCode, builtCart) = (rom, assets, translator, cart);
        // After a background reload that ended past vertical blank, WaitForFrame puts back the display the game set
        // (Translator.Tilemap.cs). frame_transfers runs in vertical blank with an 8-bit accumulator.
        string display = "frame_transfers:\n";
        if (translator.DisplayReload is var (shadow, pending, blanked))
        {
            display += $" lda ${pending:x4}\n beq frame_display_kept\n lda ${shadow:x4}\n eor #$80\n sta $2100\n stz ${pending:x4}\nframe_display_kept:\n";
            rom.Emit(File.ReadAllText(Path.Combine(native, "display-reload.asm")).Replace("{display}", $"${shadow:x4}")
                .Replace("{pending}", $"${pending:x4}").Replace("{blanked}", $"${blanked:x4}"));
        }
        if (translator.TransferQueue is int queue)
        {
            void EmitQueue(string file)
            {
                string source = System.Text.RegularExpressions.Regex.Replace(
                    File.ReadAllText(Path.Combine(native, file)), @"\{q\+(\d+)\}",
                    match => "$" + (queue + int.Parse(match.Groups[1].Value)).ToString("x4"));
                source = System.Text.RegularExpressions.Regex.Replace(source, @"^frame_transfers:\r?\n", _ => display, System.Text.RegularExpressions.RegexOptions.Multiline);
                rom.Emit(source.Replace("{budget}", settings[1] == "PAL" ? "$1000" : "$0800"));
            }
            EmitQueue("transfer-queue.asm");
            if (rom.References("pose_queue")) EmitQueue("pose-queue.asm");
        }
        else rom.Emit(display + " rts");
        if (rom.References("memory_copy") || rom.References("memory_address_of"))
            rom.Emit(File.ReadAllText(Path.Combine(native, "memory-view.asm")));
        if (rom.References("sprite_batch_apply") || rom.References("sprite_batch_screen"))
            rom.Emit(File.ReadAllText(Path.Combine(native, "sprite-batch.asm")));
        if (rom.References("multitap_sockets"))
            rom.Emit(File.ReadAllText(Path.Combine(native, "multitap.asm")));
        if (rom.References("unpack_expand"))
            rom.Emit(File.ReadAllText(Path.Combine(native, "unpack.asm")));
        if (rom.References("write_packed_blocks"))
            rom.Emit(File.ReadAllText(Path.Combine(native, "packed-vram.asm")));
        if (rom.References("mode7_perspective"))
            rom.Emit(File.ReadAllText(Path.Combine(native, "mode7-perspective.asm")));
        bool camera = rom.References("mode7_camera"), wave = rom.References("raster_wave") || rom.References("raster_shifts");
        if (camera) rom.Emit(File.ReadAllText(Path.Combine(native, "mode7-camera.asm")));
        if (wave) rom.Emit(File.ReadAllText(Path.Combine(native, "raster-wave.asm")));
        if (rom.References("raster_scroll") || rom.References("raster_rectangle") || rom.References("raster_circle"))
            rom.Emit(File.ReadAllText(Path.Combine(native, "raster-effect.asm")));
        bool arcTangent = rom.References("game_angle"), distance = rom.References("game_distance"), velocity = rom.References("game_velocity");
        if (arcTangent || distance || velocity || rom.References("game_sqrt"))
            rom.Emit(File.ReadAllText(Path.Combine(native, "game-math.asm")));
        if (arcTangent)
        {
            // Arc tangent of q / 128 in steps of 1/256 turn, q from 0 to 128.
            rom.Label("game_atan");
            rom.Data(Enumerable.Range(0, 129).Select(q => (byte)Math.Round(Math.Atan(q / 128.0) * 128 / Math.PI)).ToArray());
        }
        if (distance)
        {
            // (sqrt(1 + (q / 128)²) - 1) × 256, q from 0 to 128.
            rom.Label("game_hypot");
            rom.Data(Enumerable.Range(0, 129).Select(q => (byte)Math.Round((Math.Sqrt(1 + q * q / 16384.0) - 1) * 256)).ToArray());
        }
        if (camera || wave || velocity)
        {
            // One sine table for the Mode 7 camera, the RasterEffect waves and the GameMath speeds.
            rom.Label("mode7_camera_sine");
            rom.Label("raster_sine");
            rom.Label("game_sine");
            var sine = new byte[256 * sizeof(short)];
            for (int angle = 0; angle < 256; angle++)
            {
                short value = (short)Math.Round(256 * Math.Sin(angle * Math.Tau / 256));
                System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(sine.AsSpan(2 * angle), value);
            }
            rom.Data(sine);
        }
        string project = args[2];
        if (rom.References("install_audio_driver") || rom.References("switch_audio_bank"))
        {
            bool switchable = rom.References("switch_audio_bank");
            bool mixer = rom.References("audio_group_volume");
            var named = assets.SceneBanks;
            var common = Enumerable.Range(1, assets.WaveFiles.Count).ToHashSet();
            foreach (var ids in named.Values) common.ExceptWith(ids);
            var tables = new List<byte>();
            var budgets = new List<string>();
            var sizes = new List<int>();
            var offsets = new List<int>();
            void BuildAudioBank(string name, HashSet<int> ids)
            {
                byte[] audio;
                try
                {
                    audio = AudioCompiler.Build(project, args[1], assets.WaveFiles, mixer, switchable, ids, translator.EchoSteps, out string budget);
                    budgets.Add(name == null ? budget : $"{name}: {budget}");
                }
                catch (InvalidDataException ex) when (name != null)
                {
                    throw new InvalidDataException($"{name}: {ex.Message}", ex);
                }
                offsets.Add(tables.Count);
                sizes.Add(audio.Length);
                tables.AddRange(name == null ? assets.TableAudio(audio, sizes.Count) : assets.SceneTransfer(audio, sizes.Count));
            }
            BuildAudioBank(null, switchable ? common : null);
            if (switchable)
                foreach (var (name, ids) in named) BuildAudioBank(Path.GetRelativePath(project,name), common.Union(ids).ToHashSet());
            audioBudget = string.Join(Environment.NewLine,budgets);
            rom.Define("audio_image_size",sizes[0]);
            rom.Emit(File.ReadAllText(Path.Combine(native,"audio.asm")));
            if (switchable)
            {
                rom.Emit(File.ReadAllText(Path.Combine(native, "audio-switch.asm")));
                rom.Label("audio_bank_offsets");
                rom.Data(offsets.SelectMany(n => BitConverter.GetBytes(checked((ushort)n))).ToArray());
            }
            rom.Label("audio_block_table");
            rom.Data(tables.ToArray());
        }
        if (translator.EchoSteps > 0) rom.Define("audio_echo_page", AudioCompiler.EchoStart(translator.EchoSteps) >> 8);
        foreach (var file in ProjectFiles.FilesIn(project, "*.asm", "Assembly"))
        {
            try { rom.Emit(File.ReadAllText(file)); }
            catch(Exception e) { throw new InvalidDataException($"{file}: {e.Message}",e); }
        }
        foreach (var file in ProjectFiles.FilesIn(project, "*.asm", "Programs"))
        {
            rom.Label(Path.GetFileNameWithoutExtension(file));
            rom.Data(Asar.Assembler(args[1],file));
        }
        if (settings[1] is not ("PAL" or "NTSC")) throw new InvalidDataException($"Unknown region: {settings[1]}");
        string chipFile = ProjectFiles.FirstFile(project, "ChipData.bin");
        if (cart.Spc7110Data && chipFile == null)
            chipFile = ProjectFiles.FirstFile(project, "Cartridges/SPC7110.bin");
        if (settings[0] == "LoROM-FastROM")
            rom.EnableFastLoRom();
        return rom.Finish(cart,settings[2],settings[1]=="PAL",assets.Banks,chipFile);
    }
    byte[] image;
    bool force=settings.Length==4;
    try { image=Build(force); }
    catch(BankFullException) when(!force) { image=Build(true); }
    string output = Path.ChangeExtension(args[0], ".sfc");
    string temporary = output + "." + Guid.NewGuid() + ".tmp";
    try { File.WriteAllBytes(temporary, image); File.Move(temporary, output, true); }
    finally { File.Delete(temporary); }
    if (audioBudget != null) Console.WriteLine(audioBudget);
    foreach (string line in Resources.SheetReports) Console.WriteLine(line);
    Budget.Write(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[3]))!, "snes-budget.json"),
        image.Length, builtCart!.Limit, built!.CodeBytes, builtAssets!.BytesByKind, builtCode!.Variables, builtCode.Stack, audioBudget, settings[1], settings[0]);
    Budget.WriteMethods(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[3]))!, "snes-code.json"), builtCode.MethodSizes, built.Symbols);
    MesenLabels.Write(Path.ChangeExtension(output, ".mlb"), built.RomOffsets, builtCode.MethodSizes, builtCode.WramSymbols());
    Console.WriteLine($"Super NES ROM: {output} ({image.Length} bytes)");
    return 0;
}
catch (Exception error)
{
    // With debug symbols, refused C# is reported at its line in the MSBuild format,
    // so editors underline it. Other errors are reported by CompileRom.targets.
    var source = SourceLocations.Of(error);
    string location = source == null || args.Length == 0 ? null : SourceLocations.Find(Path.GetFullPath(args[0]), source.Method, source.ILOffset);
    if (location != null) Console.WriteLine($"{location}: error {source.Code}: {source.Message}");
    else Console.Error.WriteLine(error.Message);
    // SNESCS_TRACE=1 prints where the compiler raised the error, for SDK development.
    if (Environment.GetEnvironmentVariable("SNESCS_TRACE") == "1") Console.Error.WriteLine(error.ToString());
    return 1;
}
