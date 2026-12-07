namespace GaugeOverlay.Core.Domain;

/// <summary>Why 테스트 모드 reads no buff timer (small-buff-timer.plan.md, phase 1b).</summary>
public enum BuffTimerTrouble
{
    /// <summary>The picture is shown smaller than any game draws its buff row: enlarging the player fixes it.</summary>
    Size,
    /// <summary>The size would read, so the picture itself is too poor (a stream, a low bitrate).</summary>
    Picture,
}

/// <summary>테스트 모드's watch on buff timers (user, 2026-12-07): after <see cref="After"/> of buffs on screen with no timer read,
/// it tells why, once per pick. A timer read starts the count again. Below <see cref="SmallScale"/> the cause is the size (no game
/// draws its row that small, and enlarging the player brings the game's own fonts back), size first when the picture is poor
/// too; at it and above, the picture. Pure; the engine keeps one per pick.</summary>
public sealed record BuffTimerWatch(TimeSpan Unread, TimeSpan? Last, bool Told)
{
    public static readonly BuffTimerWatch Start = new(TimeSpan.Zero, null, false);

    /// <summary>Buffs on screen this long with no timer read: the notice.</summary>
    public static readonly TimeSpan After = TimeSpan.FromSeconds(20);

    /// <summary>The smallest buff scale a game draws (버프 크기 80 at 1080): below it a picture is a video shown smaller than
    /// recorded (BuffReader.SmallPictureScale is this).</summary>
    public const double SmallScale = 0.8;

    /// <summary>A gap between steps longer than this (a pause, the game area hidden) counts as this much.</summary>
    static readonly TimeSpan MaxStep = TimeSpan.FromSeconds(1);

    /// <summary>One buff-row read at <paramref name="now"/>: <paramref name="buffsOn"/> an icon was found, <paramref name="timerRead"/>
    /// one of them gave a timer. Returns the watch and, once, the trouble to tell.</summary>
    public (BuffTimerWatch Next, BuffTimerTrouble? Tell) Step(TimeSpan now, bool buffsOn, bool timerRead, double buffScale)
    {
        var step = Last is { } last && now > last ? TimeSpan.FromTicks(Math.Min((now - last).Ticks, MaxStep.Ticks)) : TimeSpan.Zero;
        if (Told) return (this with { Last = now }, null);
        if (timerRead) return (this with { Unread = TimeSpan.Zero, Last = now }, null);
        var unread = buffsOn ? Unread + step : Unread;
        if (unread < After) return (this with { Unread = unread, Last = now }, null);
        return (new(unread, now, true), buffScale < SmallScale ? BuffTimerTrouble.Size : BuffTimerTrouble.Picture);
    }

    /// <summary>What one row read gives the watch: a buff on that should show a timer, and any timer read. 아덴피증 doesn't count as
    /// on: some show none (stacks; the 1440p clip's never reads at full size, 0 of 2871), and that alone would tell a wrong cause.</summary>
    public static (bool BuffsOn, bool TimerRead) Of(IReadOnlyCollection<BuffReading> readings) =>
        (readings.Any(r => r.Kind != BuffKind.아덴피증), readings.Any(r => r.Seconds is not null));

    /// <summary>The picture height (px) at which a game's 버프 크기 <paramref name="buffSize"/> reads with its own fonts: scale 0.83
    /// (a 1080p clip at 1600x900 reads; 0.8 is the edge), rounded up to 10 px.</summary>
    public static int HeightToRead(int buffSize) =>
        (int)Math.Ceiling(0.83 * 1080 * 100.0 / buffSize / 10) * 10;
}

/// <summary>The 알림 오버레이 line for <see cref="BuffTimerTrouble"/> (user, 2026-12-07: size first; a bar whose timer can't be read
/// stays full).</summary>
public static class BuffTimerNotice
{
    public static string Text(BuffTimerTrouble trouble, int height, int toRead) => trouble == BuffTimerTrouble.Size
        ? $"테스트 모드: 영상이 작아 버프 시간을 읽지 못합니다. 영상 높이가 {toRead}px 이상이 되게 플레이어를 키우세요(지금 {height}px)."
        : "테스트 모드: 영상 화질이 낮아 버프 시간을 읽지 못합니다. 버프는 켜짐·꺼짐만 표시합니다.";
}
