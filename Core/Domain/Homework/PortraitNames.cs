namespace GaugeOverlay.Core.Domain;

/// <summary>Names the user gave to portrait lines the OCR couldn't read (name-ask.plan.md, user 2026-12-08): each the white ink of
/// <see cref="Vision.MenuSlots.RefPortraitName"/> as a 0/1 mask, for one screen size. The game draws the name sharp on a still
/// ground, so the same name is the same mask; another name differs by whole strokes. On the UI thread only. Pure.</summary>
public sealed class PortraitNames(IEnumerable<PortraitName> known)
{
    /// <summary>Fewer lit pixels is no name (a closed or covered menu): one Hangul syllable has about 60 at 1080p.</summary>
    public const int MinInk = 40;
    /// <summary>At most one ink pixel in this many may differ (2%, at least <see cref="MinPixels"/>): names a final consonant apart
    /// (닭 / 닮) differ by 10 or more at 1080p, the same name between frames by none.</summary>
    const int Share = 50, MinPixels = 2;

    readonly List<PortraitName> _known = [.. known];

    public IReadOnlyList<PortraitName> All => _known;

    /// <summary>A name is drawn there.</summary>
    public static bool HasName(byte[] ink) => Lit(ink) >= MinInk;

    public static bool Same(byte[] a, byte[] b)
    {
        if (a.Length != b.Length || !HasName(a) || !HasName(b)) return false;
        int differ = 0;
        for (int i = 0; i < a.Length; i++)
            if (a[i] != b[i]) differ++;
        return differ <= Math.Max(MinPixels, Math.Max(Lit(a), Lit(b)) / Share);
    }

    /// <summary>The name given to this ink, or null.</summary>
    public string? Recall(byte[] ink) => _known.FirstOrDefault(k => Same(k.Ink, ink))?.Name;

    /// <summary>Gives <paramref name="ink"/> the name <paramref name="name"/>, replacing what it had. False when nothing changed.</summary>
    public bool Learn(byte[] ink, string name)
    {
        if (!HasName(ink) || Recall(ink) == name) return false;
        _known.RemoveAll(k => Same(k.Ink, ink));
        _known.Add(new PortraitName(name, ink));
        return true;
    }

    /// <summary>Drops what <paramref name="ink"/> was called (다시 고르기). False when it had no name.</summary>
    public bool Forget(byte[] ink) => _known.RemoveAll(k => Same(k.Ink, ink)) > 0;

    static int Lit(byte[] ink)
    {
        int n = 0;
        foreach (var b in ink) n += b;
        return n;
    }
}

/// <summary>A portrait line's ink and the name the user gave it.</summary>
public sealed record PortraitName(string Name, byte[] Ink);
