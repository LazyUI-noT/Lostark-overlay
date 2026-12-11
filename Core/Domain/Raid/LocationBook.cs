namespace GaugeOverlay.Core.Domain;

/// <summary>What a place is (Profiles/locations.json "kind"): the walk before a boss, a boss's area, a field, a town, a 영지, 카던
/// (<see cref="NonRaid"/>: treated like a town), a guardian raid, or another instance (몽환의 화원).</summary>
public enum PlaceKind { Prep, Fight, Field, Town, Estate, NonRaid, Guardian, Instance }

/// <summary>A place name the game shows left of the channel box (location-read.plan.md). <paramref name="Raid"/> is the raid's
/// name in raids.json (null: not in raids.json yet, or not a raid); <paramref name="Gate"/> a gate id, set only where the name is
/// one gate (a name two gates share gives the raid only). <paramref name="Aliases"/> are known OCR misreads.</summary>
public sealed record Place(string Name, string? Raid, string? Gate, PlaceKind Kind, string? Note = null, IReadOnlyList<string>? Aliases = null);

/// <summary>A label read: the place it names, or null with the text read when no known name fits (an unknown place).</summary>
public sealed record PlaceRead(Place? Place, string Text)
{
    /// <summary>The name to show and to keep in a record: the place's own, else the text as read.</summary>
    public string Name => Place?.Name ?? Text;
}

/// <summary>The known places and the fuzzy match of an OCR read to them. Pure.
/// Windows OCR misreads small Hangul by a letter or two (사멸지 as 사일지, measured on the frames of 2026-12-11; at 720 p
/// worse: 이콤없는청람), so a read matches when its edit distance to a name (spaces and marks aside, Hangul letters only) is within
/// <see cref="Allowed"/> and the next place is strictly further (the margin). A short name (3 letters) must match exactly.</summary>
public sealed class LocationBook(IReadOnlyList<Place> places)
{
    public static readonly LocationBook Empty = new([]);
    public IReadOnlyList<Place> Places => places;

    /// <summary>The fewest Hangul letters a read needs to count (shorter is noise: "성소" alone).</summary>
    public const int MinLetters = 3;

    /// <summary>The edits a name of <paramref name="letters"/> letters may be misread by: none up to 3, then 30 % (4–6: one, 7–9: two).</summary>
    public static int Allowed(int letters) => letters <= 3 ? 0 : Math.Max(1, letters * 3 / 10);

    /// <summary>Hangul syllables only: OCR adds spaces, bars and marks around and inside a name.</summary>
    public static string Letters(string s) => string.Concat(s.Where(c => c is >= '가' and <= '힣'));

    /// <summary>What the label's OCR lines say: a known place, else an unknown name, else null (nothing readable). Each line is
    /// tried alone and then all joined (OCR splits a name at a gap: "죽음꾸 | 서의 대지").</summary>
    public PlaceRead? Match(IReadOnlyList<string> lines)
    {
        var candidates = new List<(string Letters, string Text)>();
        foreach (var l in lines) if (Letters(l) is { Length: >= MinLetters } x) candidates.Add((x, l.Trim()));
        if (lines.Count > 1 && Letters(string.Concat(lines)) is { Length: >= MinLetters } all) candidates.Add((all, string.Join(' ', lines.Select(l => l.Trim()))));
        foreach (var (letters, text) in candidates)
            if (Find(letters) is { } p) return new(p, text);
        return candidates.Count == 0 ? null : new(null, candidates.MaxBy(c => c.Letters.Length).Text);
    }

    /// <summary>The place whose name (or alias) the letters fit, when exactly one fits best.</summary>
    public Place? Find(string letters)
    {
        Place? best = null;
        int bestD = int.MaxValue, second = int.MaxValue;
        foreach (var p in places)
        {
            int d = Distance(p, letters);
            if (d < bestD) (best, second, bestD) = (p, bestD, d);
            else if (d < second) second = d;
        }
        return best is not null && bestD <= Allowed(Letters(best.Name).Length) && second > bestD ? best : null;
    }

    static int Distance(Place p, string letters)
    {
        int d = Edits(Letters(p.Name), letters);
        if (p.Aliases is { } a) foreach (var alias in a) d = Math.Min(d, Edits(Letters(alias), letters));
        return d;
    }

    /// <summary>Levenshtein distance.</summary>
    public static int Edits(string a, string b)
    {
        if (a.Length == 0 || b.Length == 0) return Math.Max(a.Length, b.Length);
        var prev = new int[b.Length + 1];
        var cur = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++) prev[j] = j;
        for (int i = 1; i <= a.Length; i++)
        {
            cur[0] = i;
            for (int j = 1; j <= b.Length; j++)
                cur[j] = Math.Min(Math.Min(prev[j] + 1, cur[j - 1] + 1), prev[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            (prev, cur) = (cur, prev);
        }
        return prev[b.Length];
    }
}
