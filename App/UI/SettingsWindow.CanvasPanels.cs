using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GaugeOverlay.Core.Domain;

using static GaugeOverlay.App.UI.UiBuild;

namespace GaugeOverlay.App.UI;

/// <summary>전투 캔버스's page around the canvas (user, 2026-12-06): the inspector's width by the splitter left of it, the tools
/// folded away, and the card over the canvas above 되돌리기: 칸 개별 이동 (배치), 크기 조절 and 프로필 모두 적용
/// (<see cref="ProfileSync"/>: a 복사 of the edited 직업각인 into every 직업각인 of the profile after each change).</summary>
public partial class SettingsWindow
{
    const double InspectorDefault = 400, InspectorMin = 300, InspectorMax = 900;
    readonly List<UIElement> _foldable = [];   // the checks, 1:1 and the help line; the 인게임 설정 row (_screenRow)
    Border? _screenRow;
    Button? _foldButton;
    StackPanel? _freeGroup;
    CheckBox? _freeCheck, _linkCheck, _resizeCheck, _snapCheck, _syncCheck;
    DispatcherTimer? _syncTimer;
    (int Profile, string Class)? _syncFor;   // what the pending sync was asked for

    // ── the inspector's width ──────────────────────────────────────────────

    void BuildInspectorSplitter()
    {
        double saved = double.IsFinite(_s.InspectorWidth) ? _s.InspectorWidth : InspectorDefault;
        InspectorColumn.Width = new GridLength(Math.Clamp(saved, InspectorMin, InspectorMax));
        // Never wider than the page leaves beside the canvas's minimum, so a width saved on a wider window can't push it off.
        CanvasPage.SizeChanged += (_, _) => InspectorColumn.MaxWidth = Math.Clamp(CanvasPage.ActualWidth - CanvasPage.ColumnDefinitions[0].MinWidth - InspectorSplitter.ActualWidth, InspectorMin, InspectorMax);
        InspectorSplitter.ToolTip = "끌어서 오른쪽 패널의 너비를 바꿉니다. 두 번 누르면 처음 너비로 돌아갑니다.";
        InspectorSplitter.Cursor = Cursors.SizeWE;
        InspectorSplitter.MouseEnter += (_, _) => InspectorSplitter.SetResourceReference(BackgroundProperty, StrokeBrushKey);
        InspectorSplitter.MouseLeave += (_, _) => InspectorSplitter.Background = Brushes.Transparent;
        InspectorSplitter.DragCompleted += (_, _) => KeepInspectorWidth(InspectorColumn.ActualWidth);
        InspectorSplitter.MouseDoubleClick += (_, _) =>
        {
            InspectorColumn.Width = new GridLength(InspectorDefault);
            KeepInspectorWidth(InspectorDefault);
        };
    }

    /// <summary>A look of the page, not a setting: saved, but no undo step.</summary>
    void KeepInspectorWidth(double width)
    {
        _s.InspectorWidth = Math.Round(width);
        SettingsChanged?.Invoke();
    }

    // ── folding the tools ─────────────────────────────────────────────────

    Button FoldButton()
    {
        var b = _foldButton = new Button { Margin = new(Tokens.Space.Gap, 0, 0, 0), Padding = new(Tokens.Space.Gap, Tokens.Space.Hair, Tokens.Space.Gap, Tokens.Space.Hair), VerticalAlignment = VerticalAlignment.Center };
        b.Click += (_, _) =>
        {
            _s.CanvasToolsFolded = !_s.CanvasToolsFolded;
            ShowFold();
            SettingsChanged?.Invoke();
        };
        return b;
    }

    void ShowFold()
    {
        bool folded = _s.CanvasToolsFolded;
        foreach (var e in _foldable) e.Visibility = Shown(!folded);
        if (_screenRow is not null) _screenRow.Visibility = Shown(!folded && !InfoCanvas);   // the game sizes and 레이드 안에서만: fight settings
        if (_foldButton is null) return;
        _foldButton.Content = folded ? "도구 펼치기 ▾" : "도구 접기 ▴";
        _foldButton.ToolTip = folded ? "체크 상자, 도움말, 인게임 설정 줄을 다시 보여 줍니다." : "체크 상자, 도움말, 인게임 설정 줄을 접어 게임 화면을 넓게 봅니다.";
        System.Windows.Automation.AutomationProperties.SetName(_foldButton, folded ? "도구 펼치기" : "도구 접기");
    }

    // ── 전투 캔버스 or 정보 캔버스 ─────────────────────────────────────────

    static readonly CanvasBox NonCombatBox = new("NonCombat", null, null), AppCardBox = new("AppCard", null, null), NoticesBox = new("Notices", null, null);

    /// <summary>App: 앱 설정 오버레이's content now, drawn on 정보 캔버스; null: a card with only the character's line.</summary>
    public Func<CardView>? CardNow { get; set; }

    /// <summary>The canvas page as the area says (user, 2026-12-06). 정보 캔버스 draws 캐릭 정보 오버레이 and 앱 설정 오버레이, both one for
    /// all: no tools row, no 인게임 설정 row, no profile chip, no 칸 개별 이동 or 프로필 모두 적용; 전투 캔버스 everything else.</summary>
    /// <summary>정보 캔버스's card drawn again (its content, its 크기); none on 전투 캔버스.</summary>
    void DrawCardOnCanvas()
    {
        _canvas?.SetCard(InfoCanvas ? StatusCardWindow.Drawn(CardNow?.Invoke() ?? new CardView(SettingsCard.Who(_s, null), "앱 설정 오버레이", [], [])) : null);
        _canvas?.SetNotices(InfoCanvas ? NoticeWindow.Drawn(NoticeSamples) : null);   // 알림 오버레이 (notice-overlay.plan.md): sample lines
    }

    static readonly (string, bool)[] NoticeSamples = [("레이드 입장: 업화의 쐐기돌 · 하드", false), ("버프 크기 다름: 게임 화면은 110%인데 앱 설정은 120%입니다.", true)];

    void ShowCanvasMode()
    {
        if (_canvas is null) return;
        bool info = InfoCanvas;
        if (info) StopPlay();
        _canvas.InfoOnly = info;
        DrawCardOnCanvas();
        CanvasTools.Visibility = CanvasBadgeHost.Visibility = Shown(!info);
        if (_freeGroup is not null) _freeGroup.Visibility = Shown(!info);
        if (_syncCheck is not null) _syncCheck.Visibility = Shown(!info);
        if (_snapCheck is not null) _snapCheck.Visibility = Shown(!info);   // 자석 was in the tools row, hidden on 정보 캔버스
        ShowFold();
        var box = !info ? (_inspected?.Kind is "NonCombat" or "AppCard" or "Notices" or "Durability" ? null : _inspected)
            : _inspected?.Kind switch { "AppCard" => AppCardBox, "Notices" => NoticesBox, "Durability" => DurabilityBox, _ => NonCombatBox };
        _canvas.Select(box);
        ShowInspector(box);
    }

    static readonly CanvasBox DurabilityBox = new("Durability", null, null);

    /// <summary>정보 캔버스's chips over the inspector: its windows.</summary>
    WrapPanel InfoChips(CanvasBox? box)
    {
        var row = new WrapPanel { Margin = new(0, 0, 0, Tokens.Space.Block) };
        foreach (var (text, target) in new[] { ("캐릭 정보 오버레이", NonCombatBox), ("앱 설정 오버레이", AppCardBox), ("알림 오버레이", NoticesBox), ("내구도", DurabilityBox) })
        {
            var chip = new System.Windows.Controls.Primitives.ToggleButton { Content = text, IsChecked = target.Kind == box?.Kind, Padding = new(Tokens.Space.Gap, Tokens.Space.Hair, Tokens.Space.Gap, Tokens.Space.Hair), Margin = new(0, 0, Tokens.Space.Tight, Tokens.Space.Tight), FontSize = Tokens.Font.Hint };
            chip.Click += (_, _) => { _canvas?.Select(target); ShowInspector(target); };
            row.Children.Add(chip);
        }
        return row;
    }

    // ── the card above 되돌리기 ───────────────────────────────────────────

    FrameworkElement CanvasCard(OverlayCanvas canvas)
    {
        _freeCheck = ToolCheck("칸 개별 이동", canvas.Free, SetFree,
            "켜면 칸을 끌어 하나씩 옮깁니다 (배치: 자유 배치). 끄면 칸을 끌어 자리를 바꿉니다 (칸 맞춤). 창 전체는 창 이름을 끌어 옮깁니다.");
        // 크기 연동, 크기 조절, 자석: tools, no 되돌리기 step (OverlaySettings.CanvasTools)
        _linkCheck = ToolCheck("크기 연동", canvas.LinkSizes, v => { canvas.LinkSizes = v; SettingsChanged?.Invoke(); },
            "모서리로 칸 크기를 바꾸면 같은 줄의 칸도 같이 바뀝니다. 칸 개별 이동을 켰을 때만 씁니다.");
        _linkCheck.Margin = new(Tokens.Space.Section, Tokens.Space.Hair, Tokens.Space.Block, Tokens.Space.Hair);
        ToolTipService.SetShowOnDisabled(_linkCheck, true);
        _freeGroup = new StackPanel { VerticalAlignment = VerticalAlignment.Top, Children = { _freeCheck, _linkCheck } };
        _resizeCheck = ToolCheck("크기 조절", canvas.Resizable, v => { canvas.Resizable = v; SettingsChanged?.Invoke(); },
            "켜면 고른 칸이나 창에 흰 네모가 생깁니다. 그 네모를 끌어 크기를 바꾸세요. 끄면 흰 네모가 없어 끌면 옮기기만 합니다. 끈 뒤에도 Ctrl+화살표로는 크기를 바꿀 수 있습니다.");
        _resizeCheck.VerticalAlignment = VerticalAlignment.Top;
        _snapCheck = ToolCheck("자석", canvas.Snap, v => { canvas.Snap = v; SettingsChanged?.Invoke(); },
            "창이나 칸을 끌 때 다른 창·칸의 가장자리나 가운데에 맞춰 붙습니다. Shift를 누르고 끌면 붙지 않습니다.");
        _snapCheck.VerticalAlignment = VerticalAlignment.Top;
        _syncCheck = new CheckBox { Content = new TextBlock { Text = "프로필 모두 적용" }, MinWidth = 0, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, Tokens.Space.Hair, 0, Tokens.Space.Hair) };
        _syncCheck.Click += (_, _) => ToggleSync(_syncCheck.IsChecked == true);
        RefreshCanvasCard();
        var row = new StackPanel { Orientation = Orientation.Horizontal, Children = { _freeGroup, _resizeCheck, _snapCheck, _syncCheck } };
        var card = new Border { Padding = new(Tokens.Space.Gap, Tokens.Space.Tight, Tokens.Space.Gap, Tokens.Space.Tight), CornerRadius = new(Tokens.Radius.Card), BorderThickness = new(1), Child = row, Margin = new(0, 0, 0, Tokens.Space.Tight) };
        card.SetResourceReference(Border.BackgroundProperty, NavBrushKey);
        card.SetResourceReference(Border.BorderBrushProperty, StrokeBrushKey);
        return card;
    }

    /// <summary>칸 개별 이동 is 배치 (자유 배치 / 칸 맞춤), as the inspector's 배치 row sets it.</summary>
    void SetFree(bool free)
    {
        CanvasEdit(() => { _s.SetFreePlacement(_copy, free); Changed(); });   // 편집 중's, which the canvas draws
        ShowCanvasShot();   // the note, unless a picture's note shows
        Dispatcher.BeginInvoke(() => { FillClassSections(); RefreshInspector(); });   // 배치 in the inspector follows
    }

    /// <summary>The card's ticks as the settings now say: on every change, a profile switch and an undo.</summary>
    void RefreshCanvasCard()
    {
        bool free = _canvas?.Free == true;
        if (_freeCheck is not null) _freeCheck.IsChecked = free;
        if (_linkCheck is not null) { _linkCheck.IsChecked = _canvas?.LinkSizes == true; _linkCheck.IsEnabled = free; }
        if (_resizeCheck is not null) _resizeCheck.IsChecked = _canvas?.Resizable != false;
        if (_snapCheck is not null) _snapCheck.IsChecked = _canvas?.Snap != false;
        _canvas?.RefreshPick();   // the grips as 크기 조절 now says (an undo, a profile switch)
        if (_syncCheck is null) return;
        var sync = ActiveSync;
        _syncCheck.IsChecked = sync?.On == true;
        string picked = sync is { On: true } ? $" 지금 적용 중인 창: {string.Join(", ", sync.Windows.Where(ProfileSync.Offered.Contains).Order().Select(WindowCopy.Name))}{(sync.Places ? ", 창 위치와 크기" : "")}." : "";
        _syncCheck.ToolTip = $"켜면 고른 창의 설정을 프로필 {_s.ActiveProfile + 1}의 모든 직업각인에 같이 적용합니다. 프로필마다 저장합니다.{picked}";
    }

    ProfileSync? ActiveSync => _s.ActiveProfile >= 0 && _s.ActiveProfile < _s.Profiles.Count ? _s.Profiles[_s.ActiveProfile].Sync : null;

    // ── 프로필 모두 적용 ───────────────────────────────────────────────────

    void ToggleSync(bool on)
    {
        var profile = _s.Profiles[_s.ActiveProfile];
        if (!on)
        {
            CanvasEdit(() => { if (profile.Sync is { } sync) sync.On = false; Changed(); });
            return;
        }
        if (AskSync(profile.Sync) is not { } picked) { RefreshCanvasCard(); return; }
        KeepCopy();
        CanvasEdit(() =>   // a card switch: one canvas step with the copy it made
        {
            profile.Sync = picked;
            _s.SyncProfile(ShownClass, _chars.Classes);
        });
        BuildAll();   // every 직업각인's sections and the canvas as copied
        SettingsChanged?.Invoke();
        LayoutChanged?.Invoke();
    }

    /// <summary>Asks which windows go to every 직업각인 (as 복사 does) and warns that they are overwritten; null: cancelled.</summary>
    ProfileSync? AskSync(ProfileSync? before)
    {
        var windows = (before?.Windows ?? [CopyWindow.스킬칸]).Where(ProfileSync.Offered.Contains).ToHashSet();
        bool places = before?.Places ?? false;
        var warning = new TextBlock { TextWrapping = TextWrapping.Wrap, MaxWidth = 420, Margin = new(0, Tokens.Space.Card, 0, 0) };
        var ok = new Button { Content = "켜고 덮어쓰기", IsDefault = true, MinWidth = 100, Margin = new(0, 0, Tokens.Space.Gap, 0) };
        var cancel = new Button { Content = "취소", IsCancel = true, MinWidth = 80 };
        Themes.Primary(ok);
        void Show()
        {
            warning.Text = ProfileSync.Warning(_s.ActiveProfile, ShownClass, windows, places);
            ok.IsEnabled = windows.Count > 0;
        }
        var boxes = new WrapPanel { MaxWidth = 420 };
        foreach (var w in ProfileSync.Offered)
            boxes.Children.Add(Check(WindowCopy.Name(w), windows.Contains(w), v => _ = v ? windows.Add(w) : windows.Remove(w), Show, WindowCopy.Covers(w)));
        var placesCheck = Check("위치와 크기", places, v => places = v, Show, "켜면 고른 창의 위치, 크기, 방향도 같이 적용합니다.");
        var dialog = new Window
        {
            Owner = this, Title = "프로필 모두 적용", SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false,
            Content = new StackPanel
            {
                Margin = new(Tokens.Space.Section),
                Children =
                {
                    Label("모든 직업각인에 적용할 창"),
                    boxes,
                    placesCheck,
                    warning,
                    new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, Tokens.Space.Card, 0, 0), Children = { ok, cancel } },
                },
            },
        };
        Themes.Apply(dialog, _s.Theme);
        dialog.SetResourceReference(BackgroundProperty, Themes.BackgroundBrushKey);
        ok.Click += (_, _) => dialog.DialogResult = true;
        Show();
        return dialog.ShowDialog() == true ? new ProfileSync { On = true, Windows = windows, Places = places } : null;
    }

    /// <summary>After a change while 프로필 모두 적용 is on: the copy runs once the change settles (a drag or a slider released),
    /// for the profile and 직업각인 it was made in.</summary>
    void QueueSync()
    {
        if (ActiveSync is not { On: true }) return;
        _syncFor = (_s.ActiveProfile, ShownClass);
        if (_syncTimer is null)
        {
            _syncTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            _syncTimer.Tick += (_, _) =>
            {
                if (Mouse.LeftButton == MouseButtonState.Pressed) return;   // still dragging: wait for the release
                _syncTimer.Stop();
                RunSync();
            };
        }
        _syncTimer.Stop();
        _syncTimer.Start();
    }

    /// <summary>A change still waiting is copied now (before a pick or profile switch), from where it was made.</summary>
    void FlushSync()
    {
        if (_syncTimer?.IsEnabled != true) return;
        _syncTimer.Stop();
        RunSync();
    }

    void CancelSync()
    {
        _syncTimer?.Stop();
        _syncFor = null;
    }

    void RunSync()
    {
        if (_syncFor is not var (profile, cls) || profile != _s.ActiveProfile || cls != ShownClass) return;   // switched since: not this one's
        _syncFor = null;
        KeepCopy();
        FlushCanvas();   // a drag released just now: its step first, then the copy joins it
        bool joins = _history.CanAmend;
        if (_s.SyncProfile(cls, _chars.Classes) is null) return;
        _copy = _s.EditTarget(ShownClass);   // the live values were put back: draw and edit the fresh ones
        _canvas?.SetEdit(Target);
        _canvas?.Relayout();
        RefreshInspector();
        if (joins) _history.Amend(_s);   // part of a canvas change's step: one 되돌리기 takes both back
        RefreshUndoBars();
        SettingsChanged?.Invoke();
        LayoutChanged?.Invoke();
    }
}
