using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Injector.Core.Formats;

namespace Injector.Core.Nds;

/// <summary>
/// The key with which one console encrypts what it installs on its SD card, read from that console's own dumps. It is AES-CTR, so
/// XORing a file with the console's keystream before it goes into a CIA makes the installed copy come out in the clear: that is how
/// a DS game, which runs in the console's DS mode and cannot decrypt anything, reads its ROM straight from the installed title.
/// The recipe (keyslot 0x34, scrambler, counter from the path) is the one of pyctr and custom-install.
/// </summary>
public sealed class SdKeys
{
    // SHA-256 of the two dumps GodMode9 and boot9strap make: the whole ARM9 boot ROM and its protected half (as pyctr lists them)
    private const string Boot9Full = "2F88744FEED717856386400A44BBA4B9CA62E76A32C715D4F309C399BF28166F";
    private const string Boot9Protected = "7331F7EDECE3DD33F2AB4BD0B3A5D607229FD19212C10B734CEDCAF78C1A7B98";
    private const int KeyXOffset = 0x59F0, MovableKeyY = 0x110;

    private readonly byte[] _key;

    private SdKeys(byte[] keyX, byte[] keyY)
    {
        _key = NormalKey(keyX, keyY);
        var hash = SHA256.HashData(keyY);
        Id0 = string.Concat(Enumerable.Range(0, 4).Select(i => BinaryPrimitives.ReadUInt32LittleEndian(hash.AsSpan(i * 4)).ToString("x8")));
    }

    /// <summary>Name of the console's folder under <c>Nintendo 3DS</c> on the SD card.</summary>
    public string Id0 { get; }

    /// <summary>Keys given as they are, for tests and for callers that already have them.</summary>
    public static SdKeys FromKeys(byte[] keyX, byte[] keyY) => new(keyX, keyY);

    /// <summary>Reads <c>boot9.bin</c> and <c>movable.sed</c> (or GodMode9's <c>essential.exefs</c>) from a folder.</summary>
    /// <exception cref="InjectorException">A file is missing or is not what its name says.</exception>
    public static SdKeys Load(string folder)
    {
        byte[] boot9 = Read(folder, "boot9.bin", "boot9_prot.bin") ?? throw new InjectorException(
            $"No boot9.bin in {folder}. In GodMode9 copy M:/boot9.bin to 0:/gm9/out and copy that file here.");
        var hash = Convert.ToHexString(SHA256.HashData(boot9));
        var keyX = hash switch
        {
            Boot9Full => boot9[(KeyXOffset + 0x8000)..(KeyXOffset + 0x8010)],
            Boot9Protected => boot9[KeyXOffset..(KeyXOffset + 0x10)],
            _ => throw new InjectorException("boot9.bin is not a dump of the 3DS ARM9 boot ROM."),
        };

        var movable = Read(folder, "movable.sed");
        if (movable is null)
        {
            var essential = Read(folder, "essential.exefs") ?? throw new InjectorException(
                $"No movable.sed or essential.exefs in {folder}. GodMode9 keeps essential.exefs in 0:/gm9/out.");
            movable = ExeFs.Parse(essential).Get("movable");
        }
        if (movable.Length < MovableKeyY + 0x10) throw new InjectorException("movable.sed is too short.");
        return new SdKeys(keyX, movable[MovableKeyY..(MovableKeyY + 0x10)]);
    }

    private static byte[]? Read(string folder, params string[] names)
    {
        try
        {
            var path = names.Select(n => Path.Combine(folder, n)).FirstOrDefault(File.Exists);
            return path is null ? null : File.ReadAllBytes(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw new InjectorException($"Could not read the console keys in {folder}: {e.Message}");
        }
    }

    /// <summary>The 3DS key scrambler: <c>rol((rol(X, 2) ^ Y) + C, 87)</c> on 128-bit big-endian numbers.</summary>
    public static byte[] NormalKey(byte[] keyX, byte[] keyY)
    {
        static UInt128 Rol(UInt128 v, int n) => v << n | v >> (128 - n);
        var c = new UInt128(0x1FF9E9AAC5FE0408, 0x024591DC5D52768A);
        var x = BinaryPrimitives.ReadUInt128BigEndian(keyX);
        var y = BinaryPrimitives.ReadUInt128BigEndian(keyY);
        var normal = new byte[16];
        BinaryPrimitives.WriteUInt128BigEndian(normal, Rol(unchecked((Rol(x, 2) ^ y) + c), 87));
        return normal;
    }

    /// <summary>The first counter of a file, from its path below the ID1 folder (<c>/title/00040000/…/content/….app</c>).</summary>
    public static UInt128 Counter(string path)
    {
        var hash = SHA256.HashData(Encoding.Unicode.GetBytes(path.ToLowerInvariant() + "\0"));
        return BinaryPrimitives.ReadUInt128BigEndian(hash) ^ BinaryPrimitives.ReadUInt128BigEndian(hash.AsSpan(16));
    }

    /// <summary>XORs <paramref name="data"/>, which sits at <paramref name="offset"/> of the file <paramref name="path"/>, with its keystream.</summary>
    /// <param name="path">Path below the ID1 folder.</param>
    /// <param name="offset">Position in the file, a multiple of 16.</param>
    /// <param name="data">Encrypted or decrypted in place (the operation is its own inverse).</param>
    public void Apply(string path, long offset, Span<byte> data)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(offset % 16, 0);
        var stream = new byte[Bin.Align(data.Length, 16)];
        var counter = unchecked(Counter(path) + (UInt128)(offset / 16));
        for (var i = 0; i < stream.Length; i += 16) BinaryPrimitives.WriteUInt128BigEndian(stream.AsSpan(i), unchecked(counter++));
        // ECB over the counter blocks is how CTR mode is built; the console's cipher is fixed, this is not a choice of ours
        using var aes = Aes.Create();
        aes.Key = _key;
        aes.EncryptEcb(stream, stream, PaddingMode.None);
        for (var i = 0; i < data.Length; i++) data[i] ^= stream[i];
    }
}
