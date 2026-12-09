using GaugeOverlay.Core.Data;

namespace GaugeOverlay.Core.Domain;

/// <summary>How sure a prep-phase field is: not detected yet, estimated from history/class, or directly detected.</summary>
public enum PrepState { Unread, Estimated, Detected }

/// <summary>What the meter shows before the first hit (전분 at --:--, user 2026-11-28): the raid and difficulty the dungeon panel
/// read, and the class · 직업각인 played, so a wrong one can be seen before the pull. Display only: a wrong read is fixed in
/// 전투 기록 편집. Pure.</summary>
/// <param name="Raid">The title row: the gate 자동 인식 knows, else the dungeon panel's raid (the gate needs the boss's name, so at
/// the entrance it is the raid alone; user, 2026-12-02), else <see cref="Reading"/>.</param>
/// <param name="Guess">The character line is a guess or unknown (PrepWho.Guess): drawn dimmed.</param>
/// <param name="Difficulty">The panel's difficulty, drawn on its own row under the title in its capsule colour, as the game's
/// dungeon panel does ("[나이트메어]" in purple; user, 2026-12-02); null: unread.</param>
/// <param name="GateGuess">The title's gate is guessed from this week's saved fights (<see cref="NextGate"/>): drawn dimmed, with "?".</param>
public sealed record MeterPrep(string Raid, string Character, bool Guess = false, string? Difficulty = null, bool GateGuess = false)
{
    public const string Reading = "인식 중…", Guardian = "가디언 토벌";

    public PrepState DungeonState => Raid == Reading ? PrepState.Unread : GateGuess ? PrepState.Estimated : PrepState.Detected;
    public PrepState DifficultyState => DifficultyText is not null || Raid == Guardian ? PrepState.Detected : PrepState.Unread;
    public PrepState CharacterState => Character == PrepCharacter.CheckNeeded ? PrepState.Unread : Guess ? PrepState.Estimated : PrepState.Detected;

    public static string StateLabel(PrepState state) => state switch
    {
        PrepState.Detected => "인식",
        PrepState.Estimated => "추정",
        _ => "미인식",
    };

    /// <summary>From the panel as settled (<see cref="DungeonPanel.Next"/>; null: not read yet) and the character played.</summary>
    public static MeterPrep Of(DungeonInfo? dungeon, string? className, string? subclass) =>
        Of(dungeon, new PrepWho(RecordCharacter.Label(className, subclass), false));

    /// <summary>From the panel and who plays (<see cref="PrepCharacter.Of"/>).</summary>
    public static MeterPrep Of(DungeonInfo? dungeon, PrepWho who) => At(dungeon, who, null);

    /// <summary>As <see cref="Of(DungeonInfo?, PrepWho)"/>, titled by the gate 자동 인식 recognised (its label; null: none).</summary>
    /// <paramref name="guess"/>: the gate <see cref="NextGate"/> expects, used while none is recognised.
    public static MeterPrep At(DungeonInfo? dungeon, PrepWho who, string? gate, RaidGate? guess = null)
    {
        if (dungeon is { Kind: DungeonKind.Guardian }) return new(Guardian, who.Text, who.Guess);
        if (dungeon is { Kind: DungeonKind.NonRaid }) dungeon = null;
        if (gate is null && guess is not null) return new($"{RaidData.Label(guess)}?", who.Text, who.Guess, dungeon?.Difficulty, GateGuess: true);
        string raid = gate ?? dungeon?.Title ?? Reading;
        return new(raid, who.Text, who.Guess, dungeon?.Difficulty);
    }

    /// <summary>The gate after the last one <paramref name="who"/> cleared this week on this raid and difficulty (user, 2026-12-03: gate
    /// 1 saved, so gate 2 is next), from the saved fights; null with no difficulty read yet (the candidates would mix normal and EX gates), none cleared, the last cleared, or <paramref name="gates"/> (the
    /// dungeon panel's candidates, <see cref="BossNameText.Candidates"/>, in raids.json order) spanning several raids.</summary>
    public static RaidGate? NextGate(IEnumerable<FightRecord> fights, IReadOnlyList<RaidGate> gates, string? who, string? difficulty, DateTime weekStart)
    {
        if (string.IsNullOrWhiteSpace(who) || string.IsNullOrWhiteSpace(difficulty) || gates.Count == 0 || gates.Any(g => g.Raid != gates[0].Raid)) return null;
        var labels = gates.Select(RaidData.Label).ToList();
        int last = fights.Where(f => f.Cleared == true && f.Character == who && f.StartedAt >= weekStart && f.Difficulty == difficulty)
            .Select(f => labels.IndexOf(f.Gate ?? "")).DefaultIfEmpty(-1).Max();
        return last >= 0 && last + 1 < gates.Count ? gates[last + 1] : null;
    }

    /// <summary>The difficulty row's text: "[나메]" (<see cref="RaidBadge.Label"/>), null without one.</summary>
    public string? DifficultyText => string.IsNullOrWhiteSpace(Difficulty) ? null : $"[{RaidBadge.Label(Difficulty)}]";
}
