using System.Buffers.Text;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Security.Cryptography;

namespace GaugeOverlay.Core.Net;

/// <summary>A parsed 참가 코드: Direct (today's port-forward layout, <see cref="SessionCrypto.EncodeToken"/>) carries the
/// host's endpoint; Rendezvous carries the Worker's session id instead, base64url([0x52][16B id][32B secret][16B pin])
/// (hole-punch.plan.md). 0.29 can't parse a rendezvous code (other kind byte and length). Dispose zeroes the secret.</summary>
public sealed class JoinCode : IDisposable
{
    public const int SessionIdSize = 16;
    const byte RendezvousKind = 0x52;
    const int RendezvousLength = 1 + SessionIdSize + SessionCrypto.SecretSize + SessionCrypto.PinSize;

    JoinCode(IPEndPoint? host, byte[]? sessionId, byte[] secret, byte[] pin) => (Host, SessionId, Secret, Pin) = (host, sessionId, secret, pin);

    /// <summary>Direct only: the host's public endpoint.</summary>
    public IPEndPoint? Host { get; }
    /// <summary>Rendezvous only: the Worker's session id.</summary>
    public byte[]? SessionId { get; }
    public byte[] Secret { get; }
    public byte[] Pin { get; }
    [MemberNotNullWhen(true, nameof(SessionId))]
    [MemberNotNullWhen(false, nameof(Host))]
    public bool IsRendezvous => SessionId is not null;

    /// <summary>The port-forward code, byte for byte today's token.</summary>
    public static string Direct(IPEndPoint host, ReadOnlySpan<byte> secret, ReadOnlySpan<byte> pin) => SessionCrypto.EncodeToken(host, secret, pin);

    public static string Rendezvous(ReadOnlySpan<byte> sessionId, ReadOnlySpan<byte> secret, ReadOnlySpan<byte> pin)
    {
        if (sessionId.Length != SessionIdSize || secret.Length != SessionCrypto.SecretSize || pin.Length != SessionCrypto.PinSize)
            throw new ArgumentException("wrong session id, secret or pin size");
        var raw = new byte[RendezvousLength];
        raw[0] = RendezvousKind;
        sessionId.CopyTo(raw.AsSpan(1));
        secret.CopyTo(raw.AsSpan(1 + SessionIdSize));
        pin.CopyTo(raw.AsSpan(1 + SessionIdSize + SessionCrypto.SecretSize));
        try { return Base64Url.EncodeToString(raw); }
        finally { CryptographicOperations.ZeroMemory(raw); }
    }

    /// <summary>The longest text tried: a code is at most 87 characters, plus a little whitespace from a paste.</summary>
    public const int MaxText = 100;

    /// <summary>Either kind; false for anything else (null, over <see cref="MaxText"/> characters). The caller disposes the result.</summary>
    public static bool TryParse(string? code, [NotNullWhen(true)] out JoinCode? parsed)
    {
        parsed = null;
        if (code is null || code.Length > MaxText) return false;
        if (SessionCrypto.TryParseToken(code, out var host, out var secret, out var pin))
        {
            parsed = new JoinCode(host, null, secret, pin);
            return true;
        }
        byte[] raw;
        try { raw = Base64Url.DecodeFromChars(code.Trim()); }
        catch (FormatException) { return false; }
        try
        {
            if (raw.Length != RendezvousLength || raw[0] != RendezvousKind) return false;
            parsed = new JoinCode(null, raw.AsSpan(1, SessionIdSize).ToArray(),
                raw.AsSpan(1 + SessionIdSize, SessionCrypto.SecretSize).ToArray(), raw.AsSpan(1 + SessionIdSize + SessionCrypto.SecretSize).ToArray());
            return true;
        }
        finally { CryptographicOperations.ZeroMemory(raw); }
    }

    public void Dispose() => CryptographicOperations.ZeroMemory(Secret);
}
