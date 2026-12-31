using System.Security.Cryptography;

namespace Injector.Core.Formats;

/// <summary>
/// A CIA with decrypted contents: certificate chain, ticket, TMD, the NCCH, an optional data content and the optional meta block.
/// Signatures are kept as the template had them (they no longer verify once the content changes; consoles that run
/// custom firmware with signature patches, which is what installs homebrew CIAs, accept that).
/// </summary>
public sealed class Cia
{
    private const int HeaderSize = 0x2020;
    private const int Align = 0x40;

    /// <summary>Certificate chain.</summary>
    public byte[] Certs { get; set; } = [];

    /// <summary>Ticket.</summary>
    public byte[] Ticket { get; set; } = [];

    /// <summary>Title metadata.</summary>
    public byte[] Tmd { get; set; } = [];

    /// <summary>The NCCH (content index 0).</summary>
    public byte[] Content { get; set; } = [];

    /// <summary>Meta block: dependency list, core version and the SMDH icon. Empty when the CIA has none.</summary>
    public byte[] Meta { get; set; } = [];

    /// <summary>Size of the SMDH inside the meta block.</summary>
    public const int SmdhSize = 0x36C0;

    private const int MetaIcon = 0x400;

    /// <summary>Offset of the signed body of a ticket or TMD: after the signature type, signature and padding.</summary>
    public static int BodyStart(ReadOnlySpan<byte> blob)
    {
        var sig = Bin.U32Be(blob, 0) switch
        {
            0x10000 or 0x10003 => 0x200 + 0x3C,
            0x10001 or 0x10004 => 0x100 + 0x3C,
            0x10002 or 0x10005 => 0x3C + 0x40,
            var t => throw new InjectorException($"Unknown signature type 0x{t:X} in the template."),
        };
        return 4 + sig;
    }

    /// <summary>Parses a CIA with one content.</summary>
    /// <exception cref="InjectorException">The file is not a CIA, is truncated or has several contents.</exception>
    public static Cia Parse(byte[] d) => Bin.Guard(() => ParseCore(d), "The template CIA");

    private static Cia ParseCore(byte[] d)
    {
        if (d.Length < HeaderSize || Bin.U32(d, 0) != HeaderSize) throw new InjectorException("The template is not a CIA.");
        long certSize = Bin.U32(d, 8), tikSize = Bin.U32(d, 12), tmdSize = Bin.U32(d, 16), metaSize = Bin.U32(d, 20);
        var contentSize = (long)Bin.U64(d, 24);
        long at = Bin.Align(HeaderSize, Align);
        if (at + Bin.Align(certSize, Align) + Bin.Align(tikSize, Align) + Bin.Align(tmdSize, Align) + contentSize > d.Length)
            throw new InjectorException("The template CIA is truncated.");
        byte[] Take(long size)
        {
            var r = d[(int)at..(int)(at + size)];
            at += Bin.Align(size, Align);
            return r;
        }
        var cia = new Cia { Certs = Take(certSize), Ticket = Take(tikSize), Tmd = Take(tmdSize) };
        var tmd = BodyStart(cia.Tmd);
        if (Bin.U16Be(cia.Tmd, tmd + 0x9E) != 1)
            throw new InjectorException("The template has more than one content; use a plain application CIA.");
        var chunk = Bin.U64Be(cia.Tmd, tmd + 0x9C4 + 8);
        cia.Content = Take((long)chunk);
        cia.Meta = metaSize == 0 ? [] : d[(int)at..(int)(at + metaSize)];
        return cia;
    }

    /// <summary>Title ID in the TMD.</summary>
    public ulong TitleId => Bin.U64Be(Tmd, BodyStart(Tmd) + 0x4C);

    /// <summary>Puts a new SMDH into the meta block, if the CIA has one.</summary>
    public void SetSmdh(byte[] smdh)
    {
        if (Meta.Length < MetaIcon + SmdhSize || smdh.Length != SmdhSize) return;
        smdh.CopyTo(Meta, MetaIcon);
    }

    /// <summary>
    /// Points ticket and TMD at <paramref name="titleId"/>, the current <see cref="Content"/> and the given save size and version,
    /// recomputing the hashes in the TMD.
    /// </summary>
    public void Seal(ulong titleId, uint saveDataSize, ushort? version = null)
    {
        var t = BodyStart(Ticket);
        Bin.Put64Be(Ticket, t + 0x9C, titleId);
        var m = BodyStart(Tmd);
        Bin.Put64Be(Tmd, m + 0x4C, titleId);
        Bin.Put32(Tmd, m + 0x5A, saveDataSize);  // the TMD keeps this one little-endian
        if (version is { } v) { Bin.Put16Be(Tmd, m + 0x9C, v); Bin.Put16Be(Ticket, t + 0xA6, v); }
        var chunk = m + 0x9C4;
        Bin.Put64Be(Tmd, chunk + 8, (ulong)Content.Length);
        Bin.Sha256(Content).CopyTo(Tmd, chunk + 0x10);
        var info = m + 0xC4;
        Bin.Put16Be(Tmd, info, 0);
        Bin.Put16Be(Tmd, info + 2, 1);
        Bin.Sha256(Tmd.AsSpan(chunk, 0x30)).CopyTo(Tmd, info + 4);
        Bin.Sha256(Tmd.AsSpan(info, 0x900)).CopyTo(Tmd, m + 0xA4);
    }

    /// <summary>
    /// Writes the sealed CIA with a second content after the NCCH, without holding that content in memory. The ticket is told
    /// about it and the TMD gets its entry, hashed as the data goes out.
    /// </summary>
    /// <param name="output">A seekable stream; written from its current position.</param>
    /// <param name="id">Content ID: the console names the installed file after it.</param>
    /// <param name="index">Content index, 1 to 7.</param>
    /// <param name="length">Size of the data, a multiple of 0x200.</param>
    /// <param name="chunks">The data, in order.</param>
    /// <exception cref="InjectorException">The data does not have the announced size.</exception>
    public void WriteWithContent(Stream output, uint id, ushort index, long length, IEnumerable<ReadOnlyMemory<byte>> chunks)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(length % 0x200, 0);
        ArgumentOutOfRangeException.ThrowIfZero(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, 7);

        // the ticket lists the content indexes it allows as a bit field, lowest bit first
        Ticket[BodyStart(Ticket) + 0x190] |= (byte)(1 << index);

        var m = BodyStart(Tmd);
        var single = Tmd;
        var tmd = new byte[single.Length + 0x30];
        single.CopyTo(tmd, 0);
        var chunk = single.Length;
        Bin.Put32Be(tmd, chunk, id);
        Bin.Put16Be(tmd, chunk + 4, index);
        Bin.Put64Be(tmd, chunk + 8, (ulong)length);
        Bin.Put16Be(tmd, m + 0x9E, 2);

        var start = output.Position;
        var content = Bin.Pad(Content, (int)Bin.Align(Content.Length, Align));
        var head = Head(tmd.Length, (ulong)(content.Length + length));
        head[0x20] |= (byte)(0x80 >> index);
        foreach (var part in new[] { head, Padded(Certs), Padded(Ticket) }) output.Write(part);
        var tmdAt = output.Position;
        output.Write(Padded(tmd)); // written again below, once the hash is known
        output.Write(content);

        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long written = 0;
        foreach (var data in chunks)
        {
            sha.AppendData(data.Span);
            output.Write(data.Span);
            written += data.Length;
        }
        if (written != length) throw new InjectorException("The second content changed size while it was being written.");
        output.Write(new byte[Bin.Align(written, Align) - written]);
        output.Write(Padded(Meta));

        sha.GetHashAndReset().CopyTo(tmd, chunk + 0x10);
        var info = m + 0xC4;
        Bin.Put16Be(tmd, info + 2, 2);
        Bin.Sha256(tmd.AsSpan(m + 0x9C4, 0x60)).CopyTo(tmd, info + 4);
        Bin.Sha256(tmd.AsSpan(info, 0x900)).CopyTo(tmd, m + 0xA4);
        var end = output.Position;
        output.Position = tmdAt;
        output.Write(tmd);
        output.Position = end;
    }

    private static byte[] Padded(byte[] b) => Bin.Pad(b, (int)Bin.Align(b.Length, Align));

    private byte[] Head(int tmdLength, ulong contentSize)
    {
        var head = new byte[HeaderSize];
        Bin.Put32(head, 0, HeaderSize);
        Bin.Put32(head, 8, (uint)Certs.Length);
        Bin.Put32(head, 12, (uint)Ticket.Length);
        Bin.Put32(head, 16, (uint)tmdLength);
        Bin.Put32(head, 20, (uint)Meta.Length);
        Bin.Put64(head, 24, contentSize);
        head[0x20] = 0x80;
        return Padded(head);
    }

    /// <summary>Serialises the CIA.</summary>
    public byte[] Build()
    {
        var content = Bin.Pad(Content, (int)Bin.Align(Content.Length, Align));
        var o = new List<byte>();
        foreach (var part in new[] { Head(Tmd.Length, (ulong)Content.Length), Padded(Certs), Padded(Ticket), Padded(Tmd), content, Padded(Meta) })
            o.AddRange(part);
        return [.. o];
    }
}
