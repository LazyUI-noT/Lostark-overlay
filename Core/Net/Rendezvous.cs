using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GaugeOverlay.Core.Net;

/// <summary>One side's addresses for a punch: its public endpoint (from STUN) and at most one private LAN endpoint.</summary>
public sealed record Candidates(IPEndPoint Public, IPEndPoint? Local)
{
    public IReadOnlyList<IPEndPoint> All => Local is null ? [Public] : [Public, Local];
}

/// <summary>A registered rendezvous session: its id (goes into the 참가 코드) and the HostKey that alone may update or
/// delete it (kept in memory only, never in the code).</summary>
public sealed record Registered(byte[] SessionId, string HostKey)
{
    /// <summary>Never the HostKey (or the id): a record's generated ToString would print both into a log.</summary>
    public override string ToString() => "Registered { SessionId = (hidden), HostKey = (hidden) }";
}

/// <summary>What a Worker answer means for the app.</summary>
public enum RendezvousOutcome
{
    Ok,
    /// <summary>404: no such session (ended, expired, or a mistyped code).</summary>
    Gone,
    /// <summary>409: the session exists but its host isn't connected to the Worker.</summary>
    HostAway,
    /// <summary>429, or Cloudflare error 1027: a rate limit or the Free plan's daily limit.</summary>
    Limited,
    /// <summary>5xx, or no answer.</summary>
    Down,
    /// <summary>Any other 4xx: the request was refused (IP mismatch, wrong key, oversized).</summary>
    Rejected,
}

/// <summary>The rendezvous Worker's messages (hole-punch.plan.md, `tools/rendezvous/`): JSON of at most
/// <see cref="MaxBody"/> bytes, endpoints as "a.b.c.d:port". Every candidate read is checked (<see cref="IsValidPublic"/>,
/// <see cref="IsValidLocal"/>), so a rogue Worker can't make the app send to loopback, multicast or broadcast.</summary>
public static partial class Rendezvous
{
    public const int MaxBody = 512;
    public const int CloudflareDailyLimit = 1027;

    [GeneratedRegex(@"^[0-9]{1,3}(\.[0-9]{1,3}){3}:[0-9]{1,5}\z")]
    private static partial Regex EndpointText();

    /// <summary>`{"pub":…,"loc":…}`: a register or join request, and a join response.</summary>
    public static string CandidatesJson(Candidates c) => Json(null, c);

    /// <summary>The host's WebSocket message after its address changed.</summary>
    public static string UpdateMessage(Candidates c) => Json("update", c);

    public static bool TryReadCandidates(string json, out Candidates? candidates)
    {
        candidates = null;
        return TryParse(json, out var root) && TryReadCandidates(root, out candidates);
    }

    /// <summary>The Worker's push to the host: a joiner and its candidates, `{"t":"join",…}`.</summary>
    public static bool TryReadJoinEvent(string json, out Candidates? joiner)
    {
        joiner = null;
        return TryParse(json, out var root) && root.TryGetProperty("t", out var t) && t.ValueKind == JsonValueKind.String
            && t.GetString() == "join" && TryReadCandidates(root, out joiner);
    }

    /// <summary>`{"id":32 hex,"hostKey":…}`, the answer to a register (tools/rendezvous/src/index.ts).</summary>
    public static bool TryReadRegistered(string json, out Registered? registered)
    {
        registered = null;
        if (!TryParse(json, out var root) || Text(root, "id") is not { } id || !IsLowerHex32(id)
            || Text(root, "hostKey") is not { } key || !IsLowerHex32(key)) return false;
        registered = new Registered(Convert.FromHexString(id), key);
        return true;
    }

    /// <summary>The Worker's id and HostKey shape (randomHex(16)): exactly 32 lower-case hex digits.</summary>
    static bool IsLowerHex32(string s) => s.Length == JoinCode.SessionIdSize * 2 && s.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    /// <summary>The session id as the Worker's URLs carry it: 32 lower-case hex digits.</summary>
    public static string IdText(ReadOnlySpan<byte> sessionId) => Convert.ToHexStringLower(sessionId);

    /// <summary>A public candidate: an IPv4 global unicast address with a port. Not unspecified, loopback, multicast,
    /// broadcast or reserved, and not private (RFC 1918), link-local, CGNAT (100.64/10), IETF (192.0.0/24),
    /// benchmarking (198.18/15) or documentation (TEST-NET 1–3) space: a rogue Worker can't point probes into a LAN that
    /// way. Also the check for a STUN-mapped address before registering it.</summary>
    public static bool IsValidPublic(IPEndPoint ep)
    {
        if (!IsUnicastV4(ep, out var b)) return false;
        return !(IsPrivate(b) || b[0] == 100 && b[1] is >= 64 and <= 127 || b[0] == 192 && b[1] == 0 && b[2] is 0 or 2
            || b[0] == 198 && b[1] is 18 or 19 || b[0] == 198 && b[1] == 51 && b[2] == 100 || b[0] == 203 && b[1] == 0 && b[2] == 113);
    }

    /// <summary>A local candidate: IPv4 in RFC 1918 or 169.254 (link-local), with a port, not a .255 broadcast.</summary>
    public static bool IsValidLocal(IPEndPoint ep) => IsUnicastV4(ep, out var b) && IsPrivate(b) && b[3] != 255;

    /// <summary>IPv4 with a port, not 0/8, loopback, multicast, reserved or broadcast (224 and up).</summary>
    static bool IsUnicastV4(IPEndPoint ep, out byte[] b)
    {
        b = [];
        if (ep.AddressFamily != AddressFamily.InterNetwork || ep.Port == 0) return false;
        b = ep.Address.GetAddressBytes();
        return b[0] is not (0 or 127) && b[0] < 224;
    }

    static bool IsPrivate(byte[] b) =>
        b[0] == 10 || b[0] == 172 && b[1] is >= 16 and <= 31 || b[0] == 192 && b[1] == 168 || b[0] == 169 && b[1] == 254;

    /// <summary>A Worker status (and Cloudflare error code, 0 if none) as an outcome; 0 means no answer.</summary>
    public static RendezvousOutcome Outcome(int status, int cloudflareError = 0) =>
        cloudflareError == CloudflareDailyLimit || status == 429 ? RendezvousOutcome.Limited
        : status is >= 200 and < 300 ? RendezvousOutcome.Ok
        : status == 404 ? RendezvousOutcome.Gone
        : status == 409 ? RendezvousOutcome.HostAway
        : status is >= 400 and < 500 ? RendezvousOutcome.Rejected
        : RendezvousOutcome.Down;

    static string Json(string? type, Candidates c)
    {
        var o = new Dictionary<string, string>();
        if (type is not null) o["t"] = type;
        o["pub"] = c.Public.ToString();
        if (c.Local is not null) o["loc"] = c.Local.ToString();
        return JsonSerializer.Serialize(o);
    }

    static bool TryParse(string json, out JsonElement root)
    {
        root = default;
        if (Encoding.UTF8.GetByteCount(json) > MaxBody) return false;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return false;
            root = doc.RootElement.Clone();
            return true;
        }
        catch (JsonException) { return false; }
    }

    static bool TryReadCandidates(JsonElement root, out Candidates? candidates)
    {
        candidates = null;
        if (!TryEndpoint(Text(root, "pub"), out var pub) || !IsValidPublic(pub)) return false;
        IPEndPoint? loc = null;
        if (root.TryGetProperty("loc", out var l) && l.ValueKind != JsonValueKind.Null)
            if (l.ValueKind != JsonValueKind.String || !TryEndpoint(l.GetString(), out loc) || !IsValidLocal(loc)) return false;
        candidates = new Candidates(pub, loc);
        return true;
    }

    static string? Text(JsonElement o, string name) =>
        o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    /// <summary>Strict "a.b.c.d:port": IPEndPoint.TryParse alone takes "1" as 0.0.0.1 and IPv6.</summary>
    static bool TryEndpoint(string? text, out IPEndPoint ep)
    {
        ep = new IPEndPoint(IPAddress.None, 0);
        if (text is null || !EndpointText().IsMatch(text) || !IPEndPoint.TryParse(text, out var parsed) || parsed.Port is 0 or > 65535) return false;
        ep = parsed;
        return true;
    }
}
