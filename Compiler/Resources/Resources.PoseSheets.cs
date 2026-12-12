// SPDX-License-Identifier: MPL-2.0
using System.Buffers.Binary;

// [PoseSheet]: a PNG of poses converted in memory to OBJ tiles in VRAM order, with the
// tile runs that change between poses. Nothing is written to disk.
//
// Each pose is cut into square sprites of SpriteSize pixels, read left to right then top
// to bottom. The sprites of a pose sit side by side in rows of 16 OBJ tiles: this is the
// pose block, BlockWidth × BlockHeight tiles. Blocks are then packed the same way, so the
// tile data is exactly what VRAM holds when every pose is loaded.
sealed partial class Resources
{
    public sealed record PoseSheetOptions(int PoseWidth, int PoseHeight, int SpriteSize, bool Columns, int PoseCount, string Transitions, bool KeepColorIndexes = false,
        string SharedPalette = "", string ReservedColorIndexes = "");

    // One line per [PoseSheet], printed by Program once the ROM is built. A multi-bank retry builds again.
    public static List<string> SheetReports { get; } = [];

    (string File, string Relative) PoseSheetFile(string name) => SheetFile(name, "PoseSheet");

    (string File, string Relative) SheetFile(string name, string api)
    {
        string path = name.Replace('\\', '/');
        if (Path.IsPathRooted(path) || path.Split('/').Contains("..") || !path.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"{api}: give a PNG path relative to the project: {name}");
        string file = Path.GetFullPath(Path.Combine(projectDirectory, path));
        if (!File.Exists(file)) throw new InvalidDataException($"{api}: PNG not found: {name}");
        return (file, Path.GetRelativePath(projectDirectory, file).Replace('\\', '/'));
    }

    public int PoseSheet(string name, PoseSheetOptions options)
    {
        var (file, relative) = PoseSheetFile(name);
        string key = $"$poses/{relative}|{options.PoseWidth}|{options.PoseHeight}|{options.SpriteSize}|{options.Columns}|{options.PoseCount}|{options.Transitions}|{options.KeepColorIndexes}|{options.SharedPalette}|{options.ReservedColorIndexes}";
        if (addresses.TryGetValue(key, out int known)) return known;
        try { return BuildPoseSheet(file, key, options); }
        catch (InvalidDataException e) { throw new InvalidDataException($"{relative}: PoseSheet: {e.Message}", e); }
    }

    int BuildPoseSheet(string file, string key, PoseSheetOptions o)
    {
        var pixels = Images.ReadPixels(file, 1 << 20);
        var (tiles, palette, width, height) = o.KeepColorIndexes ? Images.EncodeIndexes(pixels) : string.IsNullOrEmpty(o.SharedPalette) ? Images.Encode(pixels)
            : (Images.EncodeMapped(pixels, color => Array.IndexOf(SharedPalette(o.SharedPalette).Colors, color, 1)), null, pixels.Width, pixels.Height);
        int paletteAddress = string.IsNullOrEmpty(o.SharedPalette) ? 0 : SharedPalette(o.SharedPalette).Address;
        if (!string.IsNullOrEmpty(o.ReservedColorIndexes) && string.IsNullOrEmpty(o.SharedPalette))
            throw new InvalidDataException("ReservedColorIndexes needs SharedPalette.");
        int size = o.SpriteSize != 0 ? o.SpriteSize : o.PoseWidth == o.PoseHeight ? o.PoseWidth : 0;
        if (size is not (8 or 16 or 32 or 64))
            throw new InvalidDataException("set SpriteSize to 8, 16, 32 or 64 pixels.");
        if (o.PoseWidth <= 0 || o.PoseHeight <= 0 || o.PoseWidth % size != 0 || o.PoseHeight % size != 0)
            throw new InvalidDataException($"the pose size {o.PoseWidth} × {o.PoseHeight} must be a multiple of the sprite size {size}.");
        if (width % o.PoseWidth != 0 || height % o.PoseHeight != 0)
            throw new InvalidDataException($"the image size {width} × {height} must be a multiple of the pose size {o.PoseWidth} × {o.PoseHeight}.");

        int side = size / 8;
        int poseColumns = o.PoseWidth / size, sprites = poseColumns * (o.PoseHeight / size);
        int spritesPerRow = 16 / side;
        int blockWidth = Math.Min(sprites, spritesPerRow) * side;
        int blockHeight = (sprites + spritesPerRow - 1) / spritesPerRow * side;
        if (blockHeight > 16)
            throw new InvalidDataException($"a pose takes {blockHeight} rows of 16 OBJ tiles; the maximum is 16.");
        int sheetColumns = width / o.PoseWidth, sheetRows = height / o.PoseHeight;
        int cells = sheetColumns * sheetRows;
        int poses = o.PoseCount == 0 ? cells : o.PoseCount;
        if (poses < 1 || poses > cells)
            throw new InvalidDataException($"PoseCount must be from 1 to {cells}, the poses of the image.");
        int posesPerBand = 16 / blockWidth;
        int bands = (poses + posesPerBand - 1) / posesPerBand;
        var packed = new byte[bands * blockHeight * 512];
        if (packed.Length > 32768)
            throw new InvalidDataException($"the poses take {packed.Length} bytes in VRAM order; the maximum is 32768.");

        int Origin(int pose) => pose / posesPerBand * blockHeight * 16 + pose % posesPerBand * blockWidth;
        int imageTiles = width / 8;
        for (int pose = 0; pose < poses; pose++)
        {
            int cellX = o.Columns ? pose / sheetRows : pose % sheetColumns;
            int cellY = o.Columns ? pose % sheetRows : pose / sheetColumns;
            for (int sprite = 0; sprite < sprites; sprite++)
            {
                int left = cellX * o.PoseWidth / 8 + sprite % poseColumns * side;
                int top = cellY * o.PoseHeight / 8 + sprite / poseColumns * side;
                int target = Origin(pose) + sprite / spritesPerRow * side * 16 + sprite % spritesPerRow * side;
                for (int row = 0; row < side; row++)
                    Array.Copy(tiles, ((top + row) * imageTiles + left) * 32, packed, (target + row * 16) * 32, side * 32);
            }
        }

        var transitions = ParseTransitions(o.Transitions, poses);
        var (runs, transitionBytes) = PoseRuns(packed, poses, blockWidth, blockHeight, Origin, transitions);
        string summary = $"{Path.GetRelativePath(projectDirectory, file).Replace('\\', '/')}: {poses} poses of {blockWidth * blockHeight * 32} bytes";
        if (transitions.Count > 0)
            summary += $", {transitions.Count} transitions of {transitionBytes / transitions.Count} bytes on average";
        if (!SheetReports.Contains(summary + ".")) SheetReports.Add(summary + ".");
        int tileAddress = Add(key + ".tiles", packed);
        if (paletteAddress == 0) paletteAddress = Add(key + ".pal", palette);
        int runAddress = Add(key + ".runs", runs);
        // Tables copied by the PoseSheet constructor, Int32 values. Per sprite: x and y in the pose, x and y in
        // the mirrored pose, first tile from the start of the pose block. Then per pose: first tile from pose 0.
        var layout = new List<int>();
        for (int sprite = 0; sprite < sprites; sprite++)
        {
            int x = sprite % poseColumns * size, y = sprite / poseColumns * size;
            layout.AddRange([x, y, o.PoseWidth - size - x, o.PoseHeight - size - y,
                sprite / spritesPerRow * side * 16 + sprite % spritesPerRow * side]);
        }
        for (int pose = 0; pose < poses; pose++) layout.Add(Origin(pose));
        var layoutBytes = new byte[layout.Count * 4];
        for (int i = 0; i < layout.Count; i++) BinaryPrimitives.WriteInt32LittleEndian(layoutBytes.AsSpan(i * 4), layout[i]);
        int spriteTable = Add(key + ".layout", layoutBytes);

        // The last field is 1 for a shared palette: sheets of one group then take a single sprite palette.
        var descriptor = new byte[60];
        int[] fields = [tileAddress, packed.Length, paletteAddress, poses, sprites, size, o.PoseWidth, o.PoseHeight,
            blockWidth, blockHeight, posesPerBand, runAddress, spriteTable, spriteTable + sprites * 20,
            string.IsNullOrEmpty(o.SharedPalette) ? 0 : 1];
        for (int i = 0; i < fields.Length; i++) BinaryPrimitives.WriteInt32LittleEndian(descriptor.AsSpan(i * 4), fields[i]);
        return Add(key, descriptor);
    }

    // "8-12, 0-7, 0" lists poses in the order they are shown: each pose and the next one make
    // a transition, here 8→9 … 12→0, 0→1 … 7→0. A semicolon starts an independent sequence.
    static List<(int From, int To)> ParseTransitions(string text, int poses)
    {
        var pairs = new List<(int, int)>();
        if (string.IsNullOrWhiteSpace(text)) return pairs;
        foreach (string sequence in text.Split(';'))
        {
            int previous = -1;
            foreach (string item in sequence.Split(','))
            {
                string part = item.Trim();
                if (part.Length == 0) continue;
                string[] ends = part.Split('-');
                if (ends.Length > 2 || !int.TryParse(ends[0], out int first) || !int.TryParse(ends[^1], out int last))
                    throw new InvalidDataException($"Transitions: \"{part}\" is not a pose or a range such as 0-7.");
                foreach (int pose in new[] { first, last })
                    if (pose < 0 || pose >= poses) throw new InvalidDataException($"Transitions: pose {pose} does not exist (0 to {poses - 1}).");
                int step = last >= first ? 1 : -1;
                for (int pose = first; ; pose += step)
                {
                    if (previous >= 0 && previous != pose && !pairs.Contains((previous, pose))) pairs.Add((previous, pose));
                    previous = pose;
                    if (pose == last) break;
                }
            }
        }
        return pairs;
    }

    // Layout, 16-bit words, offsets from the start of the table:
    //   pose count;
    //   for each pose, the list that loads the whole pose;
    //   for each pose, its transitions (pairs: next pose, list), ended by $FFFF, or 0 for none.
    // A list is a run count, then per run: VRAM word offset in the block, byte offset in
    // the tiles, byte count. A run covers changed tiles of one block row, short gaps included;
    // consecutive runs that continue each other in both memories become one, up to 2,048 bytes.
    static (byte[] Table, int TransitionBytes) PoseRuns(byte[] tiles, int poses, int blockWidth, int blockHeight, Func<int, int> origin, List<(int From, int To)> transitions)
    {
        var words = new List<int> { poses };
        int transitionBytes = 0;
        words.AddRange(new int[poses * 2]);
        void Set(int index, int value) => words[index] = value;

        List<(int Destination, int Source, int Bytes)> Runs(int from, int to, int smallestGap)
        {
            var runs = new List<(int Destination, int Source, int Bytes)>();
            for (int row = 0; row < blockHeight; row++)
            {
                int first = -1, last = -1;
                for (int column = 0; column <= blockWidth; column++)
                {
                    bool changed = column < blockWidth && (from < 0 || !tiles.AsSpan((origin(to) + row * 16 + column) * 32, 32)
                        .SequenceEqual(tiles.AsSpan((origin(from) + row * 16 + column) * 32, 32)));
                    if (changed && first >= 0 && column - last - 1 >= smallestGap) Add();
                    if (changed)
                    {
                        if (first < 0) first = column;
                        last = column;
                    }
                }
                if (first >= 0) Add();

                void Add()
                {
                    var run = ((row * 16 + first) * 16, (origin(to) + row * 16 + first) * 32, (last - first + 1) * 32);
                    first = -1;
                    // Merged runs stay within the default NTSC queue budget, so each one can be queued.
                    if (runs.Count > 0 && runs[^1].Bytes + run.Item3 <= 2048 && runs[^1].Destination + runs[^1].Bytes / 2 == run.Item1 && runs[^1].Source + runs[^1].Bytes == run.Item2)
                        runs[^1] = (runs[^1].Destination, runs[^1].Source, runs[^1].Bytes + run.Item3);
                    else runs.Add(run);
                }
            }
            return runs;
        }

        int List(int from, int to)
        {
            // Each copy costs about as much time in vertical blank as two tiles: skip gaps of three
            // unchanged tiles or more, as long as the transition takes at most 8 of the 16 queue entries.
            var runs = Runs(from, to, 3);
            if (runs.Count > 8) runs = Runs(from, to, 16);
            if (from >= 0) transitionBytes += runs.Sum(r => r.Bytes);
            int at = words.Count * 2;
            words.Add(runs.Count);
            foreach (var run in runs) words.AddRange([run.Destination, run.Source, run.Bytes]);
            return at;
        }

        for (int pose = 0; pose < poses; pose++) Set(1 + pose, List(-1, pose));
        foreach (var group in transitions.GroupBy(t => t.From))
        {
            var lists = group.Select(t => (t.To, Offset: List(t.From, t.To))).ToList();
            Set(1 + poses + group.Key, words.Count * 2);
            foreach (var (to, offset) in lists) words.AddRange([to, offset]);
            words.Add(0xffff);
        }
        if (words.Count * 2 > 32768) throw new InvalidDataException("the transition table is larger than 32768 bytes.");
        var bytes = new byte[words.Count * 2];
        for (int i = 0; i < words.Count; i++) BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(i * 2), (ushort)words[i]);
        return (bytes, transitionBytes);
    }
}
