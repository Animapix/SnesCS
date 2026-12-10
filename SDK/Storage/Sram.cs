// SPDX-License-Identifier: MPL-2.0
namespace SuperNes;

/// <summary>Bounded access to the battery-backed memory of LoROM-SRAM and HiROM-SRAM cartridges.</summary>
public static class Sram
{
    // Both supported profiles expose one contiguous 8 KiB window.
    static int BaseAddress()
    {
        if (Bus.Read8(0xffd6) != 2 || Bus.Read8(0xffd8) != 3) return 0;
        int mode = Bus.Read8(0xffd5);
        if (mode == 0x20) return 0x700000;
        return mode == 0x21 ? 0x306000 : 0;
    }

    /// <summary>Number of accessible bytes, or zero on an unsupported cartridge.</summary>
    public static int Capacity => BaseAddress() == 0 ? 0 : 8192;

    static int Address(int offset, int length)
    {
        if (offset < 0 || offset > 8192 || length > 8192 - offset) return 0;
        int address = BaseAddress();
        return address == 0 ? 0 : address + offset;
    }

    /// <summary>Copies consecutive SRAM bytes to the supplied buffer. Returns false for an unsupported cartridge or invalid range.</summary>
    /// <param name="offset">First SRAM byte offset.</param>
    /// <param name="data">Destination buffer; its length is the number of bytes to read.</param>
    public static bool Read(int offset, byte[] data)
    {
        int address = Address(offset, data.Length);
        if (address == 0) return false;
        for (int i = 0; i < data.Length; i++) data[i] = (byte)Bus.Read8(address + i);
        return true;
    }

    /// <summary>Copies the supplied buffer to SRAM after checking the entire range.</summary>
    /// <param name="offset">First SRAM byte offset.</param>
    /// <param name="data">Bytes to store.</param>
    public static bool Write(int offset, byte[] data)
    {
        int address = Address(offset, data.Length);
        if (address == 0) return false;
        for (int i = 0; i < data.Length; i++) Bus.Write8(address + i, data[i]);
        return true;
    }

    // CRC-16/CCITT-FALSE (poly 0x1021, initial value 0xffff).
    static int Checksum(int address, int length)
    {
        int crc = 65535;
        for (int i = 0; i < length; i++)
        {
            int x = (crc >> 8) ^ Bus.Read8(address + i);
            x ^= x >> 4;
            crc = ((crc << 8) ^ (x << 12) ^ (x << 5) ^ x) & 65535;
        }
        return crc;
    }

    static int Word(int address) => Bus.Read8(address) | (Bus.Read8(address + 1) << 8);

    /// <summary>Writes an eight-byte header and a versioned payload. Returns false if the record cannot fit.</summary>
    /// <param name="offset">First byte of the record in SRAM.</param>
    /// <param name="version">Game-defined format version, from 0 to 65535.</param>
    /// <param name="data">Payload defined by the game.</param>
    public static bool Save(int offset, int version, byte[] data)
    {
        int address = Address(offset, 8 + data.Length);
        if (address == 0 || version < 0 || version > 65535) return false;
        Bus.Write8(address, 0);
        Bus.Write8(address + 1, 0x56);
        Bus.Write8(address + 2, version);
        Bus.Write8(address + 3, version >> 8);
        Bus.Write8(address + 4, data.Length);
        Bus.Write8(address + 5, data.Length >> 8);
        for (int i = 0; i < data.Length; i++) Bus.Write8(address + 8 + i, data[i]);
        int sum = Checksum(address + 8, data.Length);
        Bus.Write8(address + 6, sum);
        Bus.Write8(address + 7, sum >> 8);
        Bus.Write8(address, 0x53);
        return true;
    }

    /// <summary>Validates the signature, version, length and checksum before copying any payload bytes.</summary>
    /// <param name="offset">First byte of the record in SRAM.</param>
    /// <param name="version">Expected format version.</param>
    /// <param name="data">Destination of the exact expected length. Invalid records leave it untouched.</param>
    public static bool Load(int offset, int version, byte[] data)
    {
        int address = Address(offset, 8 + data.Length);
        if (address == 0 || Word(address) != 0x5653 || Word(address + 2) != version ||
            Word(address + 4) != data.Length || Word(address + 6) != Checksum(address + 8, data.Length)) return false;
        for (int i = 0; i < data.Length; i++) data[i] = (byte)Bus.Read8(address + 8 + i);
        return true;
    }
    // Each copy has a commit marker, CRC, generation, version, length and payload.
    // The CRC covers the generation through the last payload byte.
    static int Generation(int address, int version, int length)
    {
        if (Bus.Read8(address) != 0xa5 || Word(address + 4) != version ||
            Word(address + 6) != length || Word(address + 1) != Checksum(address + 3, length + 5)) return -1;
        return Bus.Read8(address + 3);
    }

    static int LatestCopy(int first, int version, int length)
    {
        int second = first + 8 + length;
        int a = Generation(first, version, length);
        int b = Generation(second, version, length);
        if (a < 0) return b < 0 ? 0 : second;
        // Two valid generations are consecutive, including the wrap from 255 to 0.
        return b == ((a + 1) & 255) ? second : first;
    }

    /// <summary>Alternates two SRAM copies and commits the new generation after writing its checksum.</summary>
    /// <param name="offset">Start of a reserved region of 2 * (8 + data.Length) bytes.</param>
    /// <param name="version">Expected format version from 0 to 65535.</param>
    /// <param name="data">Fixed-size payload for this save slot.</param>
    public static bool SaveWithBackup(int offset, int version, byte[] data)
    {
        int length = data.Length;
        if (length > 4088 || version < 0 || version > 65535) return false;
        int first = Address(offset, 2 * (8 + length));
        if (first == 0) return false;
        int latest = LatestCopy(first, version, length);
        int target = latest == first ? first + 8 + length : first;
        int generation = latest == 0 ? 0 : (Bus.Read8(latest + 3) + 1) & 255;
        Bus.Write8(target, 0);
        Bus.Write8(target + 3, generation);
        Bus.Write8(target + 4, version);
        Bus.Write8(target + 5, version >> 8);
        Bus.Write8(target + 6, length);
        Bus.Write8(target + 7, length >> 8);
        for (int i = 0; i < length; i++) Bus.Write8(target + 8 + i, data[i]);
        int crc = Checksum(target + 3, length + 5);
        Bus.Write8(target + 1, crc);
        Bus.Write8(target + 2, crc >> 8);
        Bus.Write8(target, 0xa5);
        return true;
    }

    /// <summary>Loads the newest valid matching copy. Failure leaves the destination unchanged.</summary>
    /// <param name="offset">Start of the two-copy region used by SaveWithBackup.</param>
    /// <param name="version">Expected format version from 0 to 65535.</param>
    /// <param name="data">Destination of the exact saved length.</param>
    public static bool LoadWithBackup(int offset, int version, byte[] data)
    {
        int length = data.Length;
        if (length > 4088 || version < 0 || version > 65535) return false;
        int first = Address(offset, 2 * (8 + length));
        if (first == 0) return false;
        int latest = LatestCopy(first, version, length);
        if (latest == 0) return false;
        for (int i = 0; i < length; i++) data[i] = (byte)Bus.Read8(latest + 8 + i);
        return true;
    }
}
