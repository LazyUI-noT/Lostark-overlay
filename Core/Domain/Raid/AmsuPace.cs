using GaugeOverlay.Core.Cooldown;

namespace GaugeOverlay.Core.Domain;

/// <summary>The old two-step 읽기 빈도 (user, 2026-11-03), read from older files only: 낮음 becomes 1회 (AmsuSettings.Clamp).</summary>
public enum AmsuRate { 높음, 낮음 }

/// <summary>How often the 암수 row is read (frame passes, and how often its icons are matched again): 설정 → 암수 인식, 1–10 reads
/// a second (user, 2026-12-06; was 높음 / 낮음, user 2026-11-03: frame drops at 1440p / 144 Hz). <see cref="DefaultReads"/> is the
/// old 높음 (the debuff rows' cadence, RowCadence); above it the frame passes come faster. Below it the calm pace is 1/N s
/// (1 = the old 낮음): with no bomb, a look at that pace; a bomb just found is read closely (5/s) for <see cref="Lock"/> (its
/// time locks); then one check at that pace (its slot and timer; a new bomb changes the filled count and is matched at once)
/// until <see cref="CloseUnder"/> s are left, where it is read closely again (it runs out, is re-thrown, or the other kind
/// comes). Icons are never matched more often than at 5/s. Untimed layouts (no "N초" read) read at least 5/s: their bombs live
/// only while their icon is seen. Pure.</summary>
public static class AmsuPace
{
    public static readonly TimeSpan Slow = TimeSpan.FromSeconds(1), Lock = TimeSpan.FromSeconds(1);
    public const double CloseUnder = 3;
    public const int MinReads = 1, MaxReads = 10, DefaultReads = 5;
    /// <summary>폭탄 찾기 (user, 2026-12-07): looks a second for a bomb while none is found, 1–5 (5: icons never matched more often).
    /// 2 is the old 높음's look; was 1/N s under 5 reads and 2/s above.</summary>
    public const int MinSearches = 1, MaxSearches = 5, DefaultSearches = 2;

    public static int ClampReads(int perSecond) => Math.Clamp(perSecond, MinReads, MaxReads);
    public static int ClampSearches(int perSecond) => Math.Clamp(perSecond, MinSearches, MaxSearches);

    /// <param name="bombs">Bombs found at the last pass.</param>
    /// <param name="left">The countdown's least time left (null: none or unknown).</param>
    /// <param name="sinceFound">How long bombs have been found without a break.</param>
    /// <param name="missed">A bomb that is up went unseen at the last frame pass: read closely, so its end (missing 1.5 s from a
    /// visible row, Amsu.Step) rests on as many reads as at 높음, not two (the user's rule: no false disappearing).</param>
    /// <param name="pending">A timer jump (a re-throw) waits for its second agreeing read (Amsu.Seen): read closely, so it
    /// shows within about a second (the user's rule).</param>
    /// <param name="searches">폭탄 찾기: looks a second while no bomb is found.</param>
    public static (TimeSpan Frames, TimeSpan Classify) Of(int perSecond, bool timed, int bombs, double? left, TimeSpan sinceFound,
        bool missed = false, bool pending = false, int searches = DefaultSearches)
    {
        // With no bomb only identifications run (AmsuWatch.Due), at 폭탄 찾기's pace; a bomb unseen near its end still reads closely.
        if (bombs == 0 && !missed && !pending && left is not <= CloseUnder)
            return (RowCadence.FrameEvery, TimeSpan.FromSeconds(1.0 / ClampSearches(searches)));
        int n = ClampReads(perSecond);
        var high = (RowCadence.FrameEvery, RowCadence.ClassifyEvery);
        var every = TimeSpan.FromSeconds(1.0 / n);
        if (n > DefaultReads) return (every, RowCadence.ClassifyEvery);
        if (n == DefaultReads || !timed || missed || pending || left is <= CloseUnder) return high;   // the last 3 s even unseen
        var calm = every > RowCadence.ClassifyEvery ? every : RowCadence.ClassifyEvery;
        // Icons and the boss's HP text are matched on every calm pass too: a moved slot or another boss within 1/N s.
        return sinceFound < Lock || left is null ? high : (every, calm);
    }
}
