using System.Text;
using Injector.Core.Formats;

namespace Injector.Core.Gbc;

/// <summary>What the header of a Game Boy or Game Boy Color ROM says.</summary>
/// <param name="Title">The game's internal name.</param>
/// <param name="GameCode">The four character code newer Color games carry, or <c>null</c>.</param>
/// <param name="Revision">The mask ROM version.</param>
/// <param name="Japanese">The destination byte says Japan.</param>
public sealed record GbcRomInfo(string Title, string? GameCode, byte Revision, bool Japanese)
{
    private const int Smallest = 32 << 10, Largest = 8 << 20;

    /// <summary>Reads the header.</summary>
    /// <exception cref="InjectorException">The file is not a Game Boy ROM.</exception>
    public static GbcRomInfo Read(byte[] rom)
    {
        if (rom.Length is < Smallest or > Largest || !System.Numerics.BitOperations.IsPow2(rom.Length))
            throw new InjectorException("A Game Boy ROM is 32 KiB to 8 MiB and a power of two; this file is not.");
        byte check = 0;
        for (var i = 0x134; i < 0x14D; i++) check = (byte)(check - rom[i] - 1);
        // Some official Virtual Console games carry a wrong checksum, so the first bytes of the boot logo are enough too.
        if (check != rom[0x14D] && !rom.AsSpan(0x104, 4).SequenceEqual<byte>([0xCE, 0xED, 0x66, 0x66]))
            throw new InjectorException("This is not a Game Boy ROM: its header has neither the logo nor a matching checksum.");

        // A Color game may end the name early and keep its code in the last four bytes before the Color flag.
        var code = Encoding.ASCII.GetString(rom, 0x13F, 4);
        var color = (rom[0x143] & 0x80) != 0;
        var hasCode = color && code.All(c => c is >= 'A' and <= 'Z' or >= '0' and <= '9') && "EPJDFISUXYK".Contains(code[3]);
        var length = hasCode ? 11 : color ? 15 : 16;
        var title = new string(Encoding.ASCII.GetString(rom, 0x134, length).TakeWhile(c => c != '\0').Where(c => c is >= ' ' and < (char)127).ToArray()).Trim();
        return new GbcRomInfo(title, hasCode ? code : null, rom[0x14C], rom[0x14A] == 0);
    }
}
