using System.Buffers.Binary;
using System.Net;
using System.Security.Cryptography;

namespace GaugeOverlay.Core.Net;

/// <summary>The STUN Binding exchange (RFC 5389) the party socket uses to learn its public IPv4 address from Cloudflare
/// STUN (hole-punch.plan.md). Only what that needs: a bare Binding request and the XOR-MAPPED-ADDRESS of a success
/// response. The caller matches the server endpoint and the transaction id before trusting a reply.</summary>
public static class Stun
{
    public const int HeaderSize = 20, TxIdSize = 12;
    public const uint MagicCookie = 0x2112A442;
    const ushort BindingRequestType = 0x0001, BindingSuccessType = 0x0101, XorMappedAddress = 0x0020;
    const byte FamilyIPv4 = 0x01;

    /// <summary>A fresh random 96-bit transaction id.</summary>
    public static byte[] NewTransactionId() => RandomNumberGenerator.GetBytes(TxIdSize);

    /// <summary>A Binding request with no attributes.</summary>
    public static byte[] BindingRequest(ReadOnlySpan<byte> txId)
    {
        if (txId.Length != TxIdSize) throw new ArgumentException("a STUN transaction id is 12 bytes", nameof(txId));
        var packet = new byte[HeaderSize];
        BinaryPrimitives.WriteUInt16BigEndian(packet, BindingRequestType);
        BinaryPrimitives.WriteUInt32BigEndian(packet.AsSpan(4), MagicCookie);
        txId.CopyTo(packet.AsSpan(8));
        return packet;
    }

    /// <summary>The header shape of a STUN message: top two bits clear, the magic cookie, and a length (a multiple of 4)
    /// that matches the packet. The demux's first check; party packets fail it (their bytes 4–8 are a random sender id,
    /// and the length must match too), and the txId match decides.</summary>
    public static bool LooksLikeStun(ReadOnlySpan<byte> packet)
    {
        if (packet.Length < HeaderSize || (packet[0] & 0xC0) != 0) return false;
        int length = BinaryPrimitives.ReadUInt16BigEndian(packet[2..]);
        return length % 4 == 0 && HeaderSize + length == packet.Length
            && BinaryPrimitives.ReadUInt32BigEndian(packet[4..]) == MagicCookie;
    }

    /// <summary>The mapped IPv4 endpoint of a Binding success response to <paramref name="txId"/>. False for any other
    /// message, a wrong cookie or id, a malformed attribute, or no IPv4 XOR-MAPPED-ADDRESS.</summary>
    public static bool TryParseBindingResponse(ReadOnlySpan<byte> packet, ReadOnlySpan<byte> txId, out IPEndPoint mapped)
    {
        mapped = new IPEndPoint(IPAddress.None, 0);
        if (!LooksLikeStun(packet) || txId.Length != TxIdSize || BinaryPrimitives.ReadUInt16BigEndian(packet) != BindingSuccessType
            || !packet.Slice(8, TxIdSize).SequenceEqual(txId)) return false;
        IPEndPoint? found = null;
        for (var rest = packet[HeaderSize..]; rest.Length > 0;)
        {
            if (rest.Length < 4) return false;
            ushort type = BinaryPrimitives.ReadUInt16BigEndian(rest);
            int length = BinaryPrimitives.ReadUInt16BigEndian(rest[2..]);
            int padded = (length + 3) & ~3;
            if (4 + padded > rest.Length) return false;
            if (type == XorMappedAddress && found is null)
            {
                if (!TryReadXorAddress(rest.Slice(4, length), out var ep)) return false;
                found = ep;
            }
            rest = rest[(4 + padded)..];
        }
        if (found is null) return false;
        mapped = found;
        return true;
    }

    /// <summary>XOR-MAPPED-ADDRESS, IPv4 only: [0][family][port ^ cookie high][address ^ cookie].</summary>
    static bool TryReadXorAddress(ReadOnlySpan<byte> value, out IPEndPoint ep)
    {
        ep = new IPEndPoint(IPAddress.None, 0);
        if (value.Length != 8 || value[1] != FamilyIPv4) return false;
        int port = BinaryPrimitives.ReadUInt16BigEndian(value[2..]) ^ (int)(MagicCookie >> 16);
        uint address = BinaryPrimitives.ReadUInt32BigEndian(value[4..]) ^ MagicCookie;
        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, address);
        if (port == 0) return false;
        ep = new IPEndPoint(new IPAddress(bytes), port);
        return true;
    }
}
