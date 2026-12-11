// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

/// <summary>Updates a group of consecutive sprite slots in one native pass. Command 0 targets the first slot,
/// command 1 the next one, and so on. A command keeps its sprite until the game changes it, so each frame
/// only needs the commands that changed, then one Apply. Apply writes the buffered sprite table, and
/// WaitForFrame uploads it as usual. Create the batch once, outside the game loop, and keep its slots for it.</summary>
public sealed class SpriteBatch
{
    // Eight words per command (see Native/sprite-batch.asm):
    // 0 operation: OAM offset (slot x 4) to write the sprite, with bit 15 set to hide the slot, or 0xffff for none
    // 1 x, 2 y, 3 OAM bytes 2 and 3 (tile and attributes)
    // 4 offset of the slot in the high OAM table, 5 keep mask (low byte) and size bit (high byte),
    // 6 x bit (low byte) and large flag (high byte), 7 OAM offset of the slot
    readonly ushort[] commands;
    readonly int first;
    readonly int count;

    /// <summary>Takes count consecutive slots from firstSlot, as SpriteRange does: an overlap with another range
    /// or batch is reported to Ownership. The commands start empty, so the slots keep their state until the first
    /// Write or Hide. An invalid group accepts no commands.</summary>
    /// <param name="firstSlot">First hardware slot, from 0 to 127.</param>
    /// <param name="count">Number of slots and commands, up to 128 minus firstSlot.</param>
    public SpriteBatch(int firstSlot, int count)
    {
        if (firstSlot < 0 || firstSlot > 127 || count <= 0 || count > 128 - firstSlot)
        {
            commands = new ushort[0];
            return;
        }
        first = firstSlot;
        this.count = count;
        commands = new ushort[count * 8];
        for (int i = 0; i < count; i++)
        {
            int slot = firstSlot + i;
            int c = i * 8;
            int shift = (slot & 3) * 2;
            commands[c] = 0xffff;
            commands[c + 4] = (ushort)(slot >> 2);
            commands[c + 5] = (ushort)(~(3 << shift) & 255);
            commands[c + 6] = (ushort)(1 << shift);
            commands[c + 7] = (ushort)(slot * 4);
        }
        SpriteRange.Claim(firstSlot, count);
    }

    /// <summary>First slot of the batch.</summary>
    public int FirstSlot => first;

    /// <summary>Number of commands, and of slots. Zero for an invalid batch.</summary>
    public int Count => count;

    /// <summary>Makes command index show a sprite, with the same parameters as Ppu.SetSprite. The next Apply writes it
    /// to slot FirstSlot + index. Out-of-range indexes are ignored.</summary>
    /// <param name="index">Command number, from 0 to Count - 1.</param>
    /// <param name="x">Horizontal position in pixels, from -32768 to 32767. Apply(offsetX, offsetY) subtracts offsetX.</param>
    /// <param name="y">Vertical position in pixels, from -32768 to 32767. Apply(offsetX, offsetY) subtracts offsetY.</param>
    /// <param name="tile">Index of the first sprite tile, from 0 to 511.</param>
    /// <param name="palette">Sprite palette number, from 0 to 7.</param>
    /// <param name="priority">Sprite priority level, from 0 (lowest) to 3 (highest).</param>
    /// <param name="flipX">Set to true to mirror the sprite horizontally.</param>
    /// <param name="flipY">Set to true to mirror the sprite vertically.</param>
    /// <param name="large">Set to true for the larger of the two sizes chosen with Ppu.SetSpriteSizes.</param>
    public void Write(int index, int x, int y, int tile, int palette, int priority, bool flipX, bool flipY, bool large)
        => throw new System.PlatformNotSupportedException();

    /// <summary>Changes the palette of the sprites set by Write in commands index to index + count - 1, and keeps
    /// everything else. Commands past the end of the batch are ignored.</summary>
    /// <param name="index">First command number, from 0 to Count - 1.</param>
    /// <param name="palette">Sprite palette number, from 0 to 7.</param>
    /// <param name="count">Number of consecutive commands to change.</param>
    public void SetPalette(int index, int palette, int count = 1) => throw new System.PlatformNotSupportedException();

    /// <summary>Makes commands index to index + count - 1 hide their slots at the next Apply, as Graphics.HideSprite
    /// does. Each command is then empty: its slot stays hidden until the next Write. Commands past the end of the
    /// batch are ignored.</summary>
    /// <param name="index">First command number, from 0 to Count - 1.</param>
    /// <param name="count">Number of consecutive commands to hide.</param>
    public void Hide(int index, int count = 1) => throw new System.PlatformNotSupportedException();

    /// <summary>Empties commands index to index + count - 1: Apply no longer touches their slots, which keep their
    /// current state. Commands past the end of the batch are ignored.</summary>
    /// <param name="index">First command number, from 0 to Count - 1.</param>
    /// <param name="count">Number of consecutive commands to empty.</param>
    public void Clear(int index, int count = 1) => throw new System.PlatformNotSupportedException();

    /// <summary>Writes every command to the buffered sprite table in screen coordinates, exactly as Ppu.SetSprite and
    /// Graphics.HideSprite would. Empty commands leave their slot alone.</summary>
    public void Apply() => throw new System.PlatformNotSupportedException();

    /// <summary>Writes every command to the buffered sprite table after subtracting an offset, usually the camera
    /// position. A sprite that ends up entirely outside the 256 by 224 screen is hidden, as Graphics.CullSprite does,
    /// using its size from Ppu.SetSpriteSizes. Empty commands leave their slot alone.</summary>
    /// <param name="offsetX">Subtracted from each x. Values outside -32767 to 32767 are clamped to that range.</param>
    /// <param name="offsetY">Subtracted from each y. Values outside -32767 to 32767 are clamped to that range.</param>
    public void Apply(int offsetX, int offsetY) => throw new System.PlatformNotSupportedException();
}
