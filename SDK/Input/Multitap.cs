// SPDX-License-Identifier: MPL-2.0
#nullable enable
namespace SuperNes;

/// <summary>A multitap in port 2: up to five players. Controller ports 1 to 4 then read players 2 to 5.</summary>
public static class Multitap
{
    static bool connected;
    static int fourth, fifth;

    /// <summary>True when the last Detect found a multitap in port 2.</summary>
    public static bool IsConnected => connected;

    /// <summary>Looks for a multitap in port 2: with the latch held, its second data line stays high, a controller's stays low.
    /// Call after SnesConsole.WaitForFrame, at load time and after the player may have plugged a device.</summary>
    public static bool Detect()
    {
        Bus.Write8(Registers.JOYSER0, 1);
        int high = 0;
        for (int i = 0; i < 8; i++) high += (Bus.Read8(Registers.JOYSER1) >> 1) & 1;
        Bus.Write8(Registers.JOYSER0, 0);
        connected = high == 8;
        if (!connected)
        {
            fourth = 0;
            fifth = 0;
        }
        return connected;
    }

    /// <summary>Reads players 4 and 5 (Controller ports 3 and 4) through the serial port. Players 2 and 3 come from the
    /// automatic reading. Call once per frame after SnesConsole.WaitForFrame, before the Controller.Read calls.</summary>
    public static void Read()
    {
        if (!connected) return;
        int sockets = ReadSockets();
        fourth = sockets & 0xfff0;
        fifth = (sockets >> 16) & 0xfff0;
    }

    // Native/multitap.asm: socket C in the low half, socket D in the high half.
    static int ReadSockets() => throw new System.PlatformNotSupportedException();

    // Port 2 is the second data line of the automatic reading (JOY4).
    internal static int Buttons(int port)
    {
        if (port == 2) return connected ? Bus.Read8(0x421e) | (Bus.Read8(0x421f) << 8) : 0;
        if (port == 3) return fourth;
        if (port == 4) return fifth;
        return 0;
    }
}
