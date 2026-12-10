// SPDX-License-Identifier: MPL-2.0
#nullable enable
namespace SuperNes;

/// <summary>The MSU-1 of modern cartridges (FXPak) and emulators: recorded audio tracks (game-N.pcm) and a data file
/// (game.msu) read as a stream. Call Detect first; without an MSU-1 every call does nothing and the game keeps its
/// standard audio driver.</summary>
public static class Msu1
{
    const int Status = 0x2000, Data = 0x2001, Track = 0x2004, Volume = 0x2006, Control = 0x2007;
    const int DataBusy = 0x80, AudioBusy = 0x40, Playing = 0x10, TrackMissing = 0x08;
    static bool present, started;

    /// <summary>Looks for an MSU-1 by its identifier "S-MSU1" at $2002-$2007 and remembers the answer. Reads nothing
    /// else, so the data stream stays untouched.</summary>
    public static bool Detect()
    {
        present = Bus.Read8(0x2002) == 'S' && Bus.Read8(0x2003) == '-' && Bus.Read8(0x2004) == 'M' &&
            Bus.Read8(0x2005) == 'S' && Bus.Read8(0x2006) == 'U' && Bus.Read8(0x2007) == '1';
        started = false;
        return present;
    }

    /// <summary>Answer of the last Detect.</summary>
    public static bool IsPresent => present;

    /// <summary>Loads audio track number track (file game-track.pcm) and starts it. Returns false, without playing, when
    /// there is no MSU-1 or the track file is missing: the game can then play its music with the standard driver.</summary>
    /// <param name="track">Track number, from 0 to 65,535.</param>
    /// <param name="loop">Repeats the track from the loop point stored in its file.</param>
    /// <param name="volume">Volume from 0 (silent) to 255 (full).</param>
    public static bool PlayTrack(int track, bool loop = true, int volume = 255)
    {
        if (!present) return false;
        Bus.Write8(Track, track);
        Bus.Write8(Track + 1, track >> 8);
        while ((Bus.Read8(Status) & AudioBusy) != 0) { }
        if ((Bus.Read8(Status) & TrackMissing) != 0) { started = false; return false; }
        Bus.Write8(Volume, volume);
        Bus.Write8(Control, loop ? 3 : 1);
        started = true;
        return true;
    }

    /// <summary>Stops the track. PlayTrack starts a track again from its beginning.</summary>
    public static void Stop()
    {
        if (!present) return;
        Bus.Write8(Control, 0);
        started = false;
    }

    /// <summary>Changes the volume of the track, from 0 (silent) to 255 (full), for example for a fade.</summary>
    /// <param name="volume">Volume from 0 to 255.</param>
    public static void SetVolume(int volume)
    {
        if (present) Bus.Write8(Volume, volume);
    }

    /// <summary>True while a track started by PlayTrack plays. A track without loop stops at its end.</summary>
    public static bool IsPlaying => present && started && (Bus.Read8(Status) & Playing) != 0;

    /// <summary>Moves the data stream to a byte offset in game.msu and waits until the MSU-1 is ready to read there.</summary>
    /// <param name="offset">Byte offset from the start of the data file.</param>
    public static void Seek(int offset)
    {
        if (!present) return;
        Bus.Write8(Status, offset);
        Bus.Write8(Status + 1, offset >> 8);
        Bus.Write8(Status + 2, offset >> 16);
        Bus.Write8(Status + 3, offset >> 24);
        while ((Bus.Read8(Status) & DataBusy) != 0) { }
    }

    /// <summary>Reads the next byte of the data stream, from 0 to 255; -1 without an MSU-1.</summary>
    public static int ReadByte() => present ? Bus.Read8(Data) : -1;

    /// <summary>Reads count bytes of the stream into an array with DMA channel 1. Returns false, without reading, when
    /// there is no MSU-1 or the range leaves the array.</summary>
    /// <param name="destination">Array on the WRAM heap.</param>
    /// <param name="offset">First element to fill.</param>
    /// <param name="count">Bytes to read, from 1 to 65,535.</param>
    public static bool Read(byte[] destination, int offset, int count)
    {
        if (!present || offset < 0 || count <= 0 || count > 0xffff || count > destination.Length - offset) return false;
        int address = MemoryView.Of(destination).Address + offset;
        Bus.Write8(Registers.WMADDL, address);
        Bus.Write8(Registers.WMADDM, address >> 8);
        Bus.Write8(Registers.WMADDH, (address >> 16) & 1);
        Dma.Configure(1, 8, 0x80, Data, count);   // fixed source $002001 to WMDATA
        Dma.Transfer(2);
        return true;
    }

    /// <summary>Copies count bytes of the stream to VRAM from a word address, with DMA channel 1: tiles or maps streamed
    /// from the data file. Call during forced blank or VBlank. Returns false without an MSU-1 or for an odd count.</summary>
    /// <param name="vramWordAddress">Word address in VRAM, from 0 to 32,767.</param>
    /// <param name="count">Bytes to copy, even, from 2 to 65,534.</param>
    public static bool ReadToVram(int vramWordAddress, int count)
    {
        if (!present || count <= 0 || count > 0xfffe || (count & 1) != 0) return false;
        Bus.Write8(Registers.VMAIN, 0x80);
        Bus.SetVramAddress(vramWordAddress);
        Dma.Configure(1, 9, 0x18, Data, count);   // fixed source $002001 to VMDATAL/VMDATAH
        Dma.Transfer(2);
        return true;
    }
}
