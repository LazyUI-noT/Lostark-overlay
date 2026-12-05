namespace GaugeOverlay.Core.Domain;

/// <summary>A size setting the screen disagrees with, and the value it shows.</summary>
public sealed record SizeOffer(GameSize Size, int Value)
{
    /// <summary>As refused values are saved ("Buff:110").</summary>
    public string Key => $"{Size}:{Value}";
}

/// <summary>What may happen to a size read often enough at another value, now.</summary>
/// <param name="AutoSizes">자동 맞춤 is on: 버프 크기 and 타겟 UI 버프 크기 change by themselves.</param>
/// <param name="AutoHud">자동 맞춤 is on and nothing set by hand (직접 입력, 수동 조정): HUD 크기 changes by a quiet refit.</param>
/// <param name="Fine">값 직접 조정 is on: only the user changes values.</param>
/// <param name="MaySize">No fight runs (<see cref="FightGate.MayApplySize"/>).</param>
/// <param name="MayHud">The channel box's gold arrow (<see cref="FightGate.MayApplyHud"/>).</param>
/// <param name="SettingsOpen">설정 shows: the 적용 popup may ask.</param>
public sealed record OfferTerms(bool AutoSizes, bool AutoHud, bool Fine, bool MaySize, bool MayHud, bool SettingsOpen);

/// <summary>What becomes of a size read often enough at another value (<see cref="SizeState.Switch"/>): switched (자동 맞춤), offered (the
/// 적용 popup), or left alone (auto-fit.plan.md, phase 6). A refused value is never offered or switched to again (user, 2026-11-24); a
/// setting the app changed this session is only offered after; a popup asks each value once a session, outside fights too. A fight holds the candidate: its
/// readings stay and it switches once the fight is over. HUD first, one change at a time. Pure.</summary>
/// <summary>What the HUD switch does this snapshot (<see cref="ApplyOffer.HudNext"/>).</summary>
public enum HudStep { Try, Wait, GiveUp }

public static class ApplyOffer
{
    static readonly GameSize[] Order = [GameSize.Hud, GameSize.Buff, GameSize.Boss];

    /// <param name="switched">Settings the app already changed this session.</param>
    /// <param name="asked">Values the popup already asked about this session ("Buff:110").</param>
    public static (SizeOffer? Switch, SizeOffer? Popup) Next(SizeMarks marks, OfferTerms t, IReadOnlySet<GameSize> switched,
        IReadOnlySet<string> refused, IReadOnlySet<string> asked)
    {
        SizeOffer? popup = null;
        foreach (var size in Order)
        {
            if (size != GameSize.Hud && marks.Hud.Mark == SizeMark.Wrong) break;   // the rows are placed by the HUD: they wait for it
            if (marks[size].Switch is not { } value || new SizeOffer(size, value) is var offer && refused.Contains(offer.Key)) continue;
            bool auto = (size == GameSize.Hud ? t.AutoHud : t.AutoSizes) && !t.Fine && !switched.Contains(size);
            bool may = size == GameSize.Hud ? t.MayHud : t.MaySize;   // asked or not, a size changes outside fights only
            if (auto && may) return (offer, null);
            if (!auto && may && t.SettingsOpen && !asked.Contains(offer.Key)) popup ??= offer;
        }
        return (null, popup);
    }

    /// <summary>Quiet HUD refits a session before the HUD is only offered, and the wait between them (as <see cref="AutoFitPlan"/>).</summary>
    public const int HudTries = 3;
    public static readonly TimeSpan HudRetry = TimeSpan.FromSeconds(30);

    /// <summary>The HUD switch's next step: a try still in flight waits its 30 s, and only the last try's wait running out gives up
    /// (HUD then counts as switched, so 설정 offers it).</summary>
    public static HudStep HudNext(int tries, TimeSpan? last, TimeSpan now) =>
        last is { } l && now - l < HudRetry ? HudStep.Wait : tries < HudTries ? HudStep.Try : HudStep.GiveUp;

    /// <summary>The 적용 popup's question.</summary>
    public static string Question(SizeOffer o) =>
        $"게임 화면은 {GameSizes.Name(o.Size)}가 {o.Value}%로 보입니다. 설정도 {o.Value}%로 바꿀까요?\n\n아니요를 누르면 이 값은 다시 묻지 않습니다.";
}
