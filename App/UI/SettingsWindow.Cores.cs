using System.Windows;
using System.Windows.Controls;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;

using static GaugeOverlay.App.UI.UiBuild;

namespace GaugeOverlay.App.UI;

/// <summary>코어 빌드 in 설정 → 캐릭터, under the character picker: 편집 중's 직업각인's choice (Settings.Cores), which the engine reads
/// as a snapshot (CharacterService.CoreWatches, through Configure). Nothing here knows what an effect does; the data does.</summary>
public partial class SettingsWindow
{
    const string NoCoreEffects = "이 직업각인의 코어 효과는 아직 없습니다. 선택은 저장됩니다.";
    const string NoSlotChosen = "선택 안 함";

    /// <summary>What 코어 빌드 is, said under the 지원하는 직업각인 table whose 코어 column lists what each 직업각인's cores do.</summary>
    const string CoresExplained = "코어 빌드(아크 그리드 코어): 켜면 쿨타임을 초기화하는 스킬을 쓴 직후, 초기화되는 스킬의 쿨타임을 더 빨리 읽습니다. 달라지는 건 그것뿐입니다. " +
        "딜러는 해와 달, 서포터는 별의 레벨(1~3)을 고릅니다. 직업각인마다 따로 저장되고, 기본은 꺼짐입니다. " +
        "코어 빌드는 화면에서 읽지도, 파티원에게 보내지도 않습니다.";

    /// <summary>The 코어 빌드 rows of 편집 중's 직업각인 (none for 기본): 적용, the levels its role chooses, and for each skill an effect tracks the slot
    /// it sits in. Edits go to <see cref="Settings.SetCore"/> and the engine at once (<see cref="Changed"/>); the rows after the checkbox
    /// are disabled, not rebuilt, while it is off, so the table above keeps its NEW marks.</summary>
    void CoreRows(Panel p)
    {
        // 편집 중's 직업각인, not the one read (user, 2026-11-14); the engine applies the played one's (CoreWatches).
        if (ShownSubclass is not { } shown) return;
        var c = (Class: shown.Class.Name, Subclass: shown.Sub);
        var role = shown.Class.RoleOf(shown.Sub);
        string key = Settings.CharacterKey(c.Class, c.Subclass);
        var choice = _s.CoreOf(key);
        var effects = _chars.CoreEffectsOf(c.Class, c.Subclass);
        var gated = new List<UIElement>();
        var levelsWhy = UiBuild.Why("코어 빌드 적용을 켜면 고를 수 있습니다.", !choice.Apply);
        void Edit(Func<CoreChoice, CoreChoice> change) { _s.SetCore(key, change(_s.CoreOf(key))); Changed(); }
        T Gate<T>(T row) where T : UIElement { row.IsEnabled = choice.Apply; gated.Add(row); return row; }

        p.Children.Add(SubHeading($"코어 빌드 ({c.Class} · {c.Subclass})", "고른 코어 레벨에 효과가 있으면, 그 스킬을 쓴 뒤 효과를 받는 칸의 쿨타임을 더 빨리 읽습니다. " +
            "어떤 효과가 있는지는 아래 표의 코어 열에 있습니다. 효과가 없는 직업각인은 골라도 아무것도 달라지지 않습니다. " +
            "전투 캔버스에서 숨기고 파티에도 보내지 않는 칸은 읽지 않습니다. 스킬을 쓰는 칸이나 효과를 받는 칸을 읽지 않으면 효과도 없습니다."));
        p.Children.Add(Check("코어 빌드 적용", choice.Apply, v =>
        {
            Edit(x => x with { Apply = v });
            foreach (var row in gated) row.IsEnabled = v;
            levelsWhy.Visibility = v ? Visibility.Collapsed : Visibility.Visible;
        }, () => { }, "끄면 아래 선택은 그대로 두고 아무것도 적용하지 않습니다."));

        // The skills' slots are asked only for the effects the picked levels switch on (user, 2026-10-13): refilled on a level change.
        var slots = new StackPanel();
        void FillSlots()
        {
            slots.Children.Clear();
            var now = _s.CoreOf(key);
            foreach (var trigger in CoreEffects.Triggers(now, role, effects))
                slots.Children.Add(HelpRow($"{Josa.Subject(trigger)} 있는 칸", "앱은 스킬 이름을 읽지 않습니다. 이 스킬을 어느 칸에 두었는지 고르세요. 그 칸의 쿨타임이 시작되면 효과를 적용합니다.",
                    SlotCombo(now.Slots.TryGetValue(trigger, out var slot) ? slot : null, v => Edit(x => x.WithSlot(trigger, v)))));
        }

        var levels = new List<UIElement>();
        foreach (var core in CoreEffects.Allowed(role))
        {
            levels.Add(Label(core.ToString()));
            levels.Add(LevelCombo($"{core} 레벨", choice.Of(core), n => { Edit(x => x.With(core, n)); FillSlots(); }));
        }
        p.Children.Add(Gate(HelpRow("코어 레벨", "딜러는 해와 달, 서포터는 별을 고릅니다.", [.. levels])));
        p.Children.Add(levelsWhy);
        FillSlots();
        p.Children.Add(Gate(slots));

        // One sentence per effect under its own label: "효과: 해 3: …" read as two colons and no full stop (ui-audit P3).
        p.Children.Add(effects.Count == 0 ? Note(NoCoreEffects)
            : Row("효과", Note(string.Join("\n", effects.Select(e => CoreEffects.Describe([e], SlotKeyName).TrimEnd('.') + ".")))));
    }

    static ComboBox LevelCombo(string name, int level, Action<int> set)
    {
        var c = new ComboBox { MinWidth = 64, ItemsSource = Enumerable.Range(CoreChoice.MinLevel, CoreChoice.MaxLevel - CoreChoice.MinLevel + 1).ToList(), SelectedItem = level };
        System.Windows.Automation.AutomationProperties.SetName(c, name);
        c.SelectionChanged += (_, _) => { if (c.SelectedItem is int v) set(v); };
        return c;
    }

    /// <summary>선택 안 함 and 일반1–8, each with the user's key ("일반3 (E)").</summary>
    ComboBox SlotCombo(SlotId? slot, Action<SlotId?> set)
    {
        var items = Enumerable.Range(0, 8).Select(i => SlotId.일반1 + i)
            .Select(id => new ComboBoxItem { Content = SlotWithKey(_s, id), Tag = id }).Prepend(new ComboBoxItem { Content = NoSlotChosen }).ToList();
        var c = new ComboBox { MinWidth = 140, ItemsSource = items };
        c.SelectedItem = items.FirstOrDefault(i => i.Tag is SlotId id && id == slot) ?? items[0];
        c.SelectionChanged += (_, _) => { if (c.SelectedItem is ComboBoxItem i) set(i.Tag as SlotId?); };
        return c;
    }
}
