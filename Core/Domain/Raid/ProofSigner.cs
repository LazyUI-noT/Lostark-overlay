using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace GaugeOverlay.Core.Domain;

/// <summary>The saved 서포터 확인's signature (support-proof.plan.md, decision 4): HMAC-SHA256 with the install's key over the
/// fight's start, me, my class and 직업각인, my samples and the proof's fields, so a hand-edited file, a proof copied to another
/// fight or another install's proof doesn't unlock (guards 7, 8). Stops casual tries only: the key is the user's own (DPAPI) and
/// the source is public. Pure; the key is App's.</summary>
public static class ProofSigner
{
    /// <summary><paramref name="r"/> with its proof signed; unchanged without one.</summary>
    public static FightRecord Sign(FightRecord r, byte[] key) =>
        r.Proof is { } p ? r with { Proof = p with { Sig = Mac(r, p, key) } } : r;

    /// <summary>A proof on <paramref name="r"/> signed with <paramref name="key"/> for this very fight (A); else false (B or C).</summary>
    public static bool Valid(FightRecord r, byte[]? key) =>
        key is { Length: > 0 } && r.Proof is { Sig: { } sig } p
        && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(sig), Encoding.ASCII.GetBytes(Mac(r, p, key)));

    /// <summary>A joined record (<see cref="JoinedRecord"/>): proven only when every part is (guard 10): the part saved before and the
    /// part just ended both valid, then signed as one; else no proof.</summary>
    public static FightRecord Joined(FightRecord whole, FightRecord before, FightRecord part, byte[]? key) =>
        key is not null && Valid(before, key) && Valid(part, key) ? Sign(whole with { Proof = part.Proof! with { Sig = null } }, key) : whole with { Proof = null };

    static string Mac(FightRecord r, RecordProof p, byte[] key)
    {
        var text = new StringBuilder();
        var c = CultureInfo.InvariantCulture;
        text.Append(c, $"{r.StartedAt.Ticks}|{r.Me}|{r.MyClass}|{r.MySubclass}|{p.Column}|{p.Value:R}|{p.At:R}");
        foreach (var s in r.Samples) if (s.Name == r.Me) text.Append(c, $"|{s.T:R}:{s.Damage}");
        return Convert.ToBase64String(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(text.ToString())));
    }
}
