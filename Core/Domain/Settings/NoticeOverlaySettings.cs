namespace GaugeOverlay.Core.Domain;

/// <summary>알림 오버레이 (notice-overlay.plan.md, user 2026-12-07): the app's notices as short lines over the game instead of Windows
/// 알림, for the notices picked in <see cref="Topics"/>. One for all (정보 캔버스 is global). The app has no Windows 알림 (user,
/// 2026-12-07), so it is on by default: a notice not picked, or every notice with this off, shows nowhere.</summary>
public sealed class NoticeOverlaySettings
{
    public bool On { get; set; } = true;

    /// <summary>보이는 시간: how long a notice stays, counting only the time it is on screen.</summary>
    public const int MinSeconds = 1, MaxSeconds = 10;
    int _seconds = 3;
    public int Seconds { get => _seconds; set => _seconds = Math.Clamp(value, MinSeconds, MaxSeconds); }

    /// <summary>전투 중에도 표시: off keeps fight-related and 문제 notices for the fight's end and drops the rest (<see cref="NoticeFeed"/>).</summary>
    public bool InFight { get; set; }

    /// <summary>게임 창이 앞에 없어도 표시: shows whatever is in front (else it follows 오버레이 표시 and the game in front).</summary>
    public bool Unfocused { get; set; }

    /// <summary>표시할 알림; null until the user picks: <see cref="NoticeTopics.Defaults"/> (a set filled here would be added to by the
    /// loader, which fills collections in place). A notice not picked shows nowhere.</summary>
    public HashSet<NoticeTopic>? Topics { get; set; }

    /// <summary>최고 DPS 기록 바뀜 (user, 2026-12-15): apart from <see cref="Topics"/>, since a version before it can't read a name it
    /// doesn't know in the saved set, and since a set picked before it must not leave it off.</summary>
    public bool BestRecord { get; set; } = true;

    public bool Picked(NoticeTopic topic) => topic == NoticeTopic.BestRecord ? BestRecord : Topics?.Contains(topic) ?? NoticeTopics.Of(topic).Default;

    public void Pick(NoticeTopic topic, bool on)
    {
        if (topic == NoticeTopic.BestRecord) { BestRecord = on; return; }
        Topics ??= [.. NoticeTopics.Defaults];
        if (on) Topics.Add(topic);
        else Topics.Remove(topic);
    }

    /// <summary>Top left as a share of the game view (0–1), set on 정보 캔버스; NaN: bottom right (<see cref="NoticeFeed.Place"/>).</summary>
    public double Left { get; set; } = 0.81686;
    public double Top { get; set; } = 0.90625;

    /// <summary>크기 on top of the game's own scale.</summary>
    public double PanelScale { get; set; } = 1;
    public const double MinScale = 0.6, MaxScale = 2;

    /// <summary>불투명도 (user, 2026-12-17): one for all; 1 in an older file.</summary>
    public double Opacity { get; set; } = 1.0;

    /// <summary>The overlay shows this notice (else it is only logged).</summary>
    public bool Wants(NoticeTopic topic) => On && Picked(topic);

    /// <summary>Hand edits back into range (SettingsStore.Normalize).</summary>
    public void Clamp()
    {
        Seconds = Seconds;   // the setter clamps
        PanelScale = double.IsFinite(PanelScale) ? Math.Clamp(PanelScale, MinScale, MaxScale) : 1;
        Opacity = Settings.ClampOpacity(Opacity);
        Left = Share(Left);
        Top = Share(Top);
    }

    static double Share(double v) => double.IsFinite(v) ? Math.Clamp(v, 0, 1) : double.NaN;
}
