using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using GaugeOverlay.App.Services;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;

using static GaugeOverlay.App.UI.UiBuild;

namespace GaugeOverlay.App.UI;

/// <summary>The window's frame: the top bar (<see cref="BuildTopBar"/>), the rail of areas on the left, and the page of
/// the area picked: 전투 캔버스's canvas with the inspector (<see cref="BuildCanvasPage"/>), or another area's section
/// buttons over one section's form. The Fill methods fill the sections' panels.</summary>
public partial class SettingsWindow
{
    internal const string AreaApi = "로아 API", AreaOverlay = "전투 캔버스", AreaCharacter = "직업 인식", AreaParty = "파티 공유", AreaFit = "인게임 설정", AreaDetect = "화면 인식 설정", AreaKeys = "키·단축키";   // 화면·인식's two sections are tabs (rail-split.plan.md)
    const string AreaApp = "테마·업데이트", AreaSkills = "스킬창", AreaGauge = "아덴 게이지", AreaJudgment = "단심", AreaBuffs = "버프 줄", AreaAmsu = "암수", AreaSupportHp = "서포터 보조", AreaDurability = "내구도", AreaInfoCanvas = "정보 캔버스", AreaNonCombat = "캐릭 정보 오버레이", AreaAppCard = "앱 설정 오버레이", AreaNotices = "알림 오버레이", AreaWarnings = "경고", AreaPerformance = "시스템 성능";
    /// <summary>A form's width at most: rows don't stretch across a wide window (user, 2026-11-05: long blocks sideways).</summary>
    const double FormMaxWidth = Tokens.Row.ContentWidth;
    internal const string SecFit = AreaFit;   // was 스킬창 맞추기; 표시할 화면's rows are here too (reading-place.plan.md A)
    const string FluentDarkNav = "#202020", FluentLightNav = "#F3F3F3";   // the themes that leave the rail to Fluent
    const string FluentDarkCard = "#2B2B2B", FluentLightCard = "#FBFBFB";   // and their cards
    readonly List<(TextBlock Heading, string Color)> _railHeadings = [];
    readonly List<(TextBlock Text, string Ko)> _railGroupTexts = [];
    readonly List<(TextBlock Title, TextBlock? Subtitle, string AreaName)> _railAreaTexts = [];
    readonly Dictionary<string, string> _areaHelp = [];
    const string SecMembers = "파티원 모양", SecGaugeBar = "막대";
    const string CardBrushKey = Themes.CardBrushKey, StrokeBrushKey = Themes.StrokeBrushKey;

    sealed class Area(string name, string lead, params (string Name, StackPanel Panel)[] sections)
    {
        public string Name { get; } = name;
        public string Lead { get; } = lead;
        public (string Name, StackPanel Panel)[] Sections { get; } = sections;
        public string Shown { get; set; } = sections.Length > 0 ? sections[0].Name : "";
        /// <summary>The folding page with every section folded (its open header clicked); a section opened or picked clears it.</summary>
        public bool AllFolded { get; set; }
        /// <summary>Folded only because the section was off on entry (<see cref="SectionDefault"/>).</summary>
        public bool FoldedForOff { get; set; }
    }

    // One panel per section, refilled by the Fill methods.
    // Each a CardStack: its rows in Windows 11 setting cards, headings between them.
    readonly CardStack _secCharacter = new(), _secFit = new();
    readonly CardStack _secSkillLook = new(), _secDisplay = new(), _secBuffs = new(), _secOther = new(), _secAmsu = new(), _secSupportHp = new(), _secDurability = new(), _secNonCombat = new(), _secPlace = new(), _secCopy = new();
    readonly CardStack _secConnect = new(), _secMembers = new(), _secOrder = new(), _secSend = new();
    readonly CardStack _secKeys = new(), _secHotkeys = new(), _secApp = new(), _secApi = new(), _secWarnings = new(), _secPerformance = new();
    readonly StackPanel _context = new() { Orientation = Orientation.Horizontal };   // 편집 중 (top bar): the class the class sections edit
    Area[] _areas = [];
    Area _area = null!;

    // 업데이트 (bottom left, under 모두 기본값으로 되돌리기): 업데이트 확인 asks GitHub; once a newer release is known it
    // becomes "vX 받기", and pressing that is the user's go-ahead to download and install.
    static string BaseTitle => Strings.T($"GaugeOverlay {Updater.CurrentTag} 설정", $"GaugeOverlay {Updater.CurrentTag} Settings");
    static readonly TimeSpan CheckMessageFor = TimeSpan.FromSeconds(3);
    readonly Button _update = new() { HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, Tokens.Space.Gap, 0, 0), Content = Strings.T("업데이트 확인") };
    Release? _release;

    /// <summary>The update button was pressed with a newer release known: download and install it.</summary>
    public event Action<Release>? UpdateRequested;
    /// <summary>업데이트 확인 was pressed; answer with <see cref="SetCheckResult"/>.</summary>
    public event Action? CheckRequested;

    /// <summary>A newer release ("vX 받기", "(업데이트 있음)" in the title), or null for none.</summary>
    public void SetUpdate(Release? release)
    {
        _release = release;
        _checkMessage.Stop();
        Title = release is null ? BaseTitle : $"{BaseTitle} {Strings.T("(업데이트 있음)", "(Update available)")}";
        SetUpdateBusy(false);
    }

    /// <summary>While downloading and installing: the button is off and says so.</summary>
    public void SetUpdateBusy(bool busy)
    {
        _update.IsEnabled = !busy;
        _update.Content = busy ? Strings.T("업데이트 받는 중…") : _release is { } r ? UpdateLabel(r) : Strings.T("업데이트 확인");
        _update.ToolTip = !busy && _release is { } b && UpdateCheck.BreaksParty(b.Version, Updater.Current)
            ? "큰 업데이트입니다. 이전 버전을 쓰는 파티원과는 파티 공유를 함께 쓸 수 없으니, 파티원도 모두 업데이트하세요." : null;
    }

    /// <summary>"vX 받기", with a yellow warning triangle in front when the update changes A or B of A.B.x (user, 2026-10-13).</summary>
    static object UpdateLabel(Release r)
    {
        var text = UpdateCheck.IsDowngrade(r, Updater.CurrentTag) ? $"{r.Tag}(안정)으로 되돌리기" : $"{r.Tag} 받기";
        if (!UpdateCheck.BreaksParty(r.Version, Updater.Current)) return text;
        const double Size = 14;
        var sign = new Grid { Width = Size, Height = Size, Margin = new(0, 0, Tokens.Space.Gap, 0), VerticalAlignment = VerticalAlignment.Center };
        sign.Children.Add(new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M 7,0.5 L 13.5,13 L 0.5,13 Z"), Fill = new SolidColorBrush(Color.FromRgb(0xFF, 0xC8, 0x00)),
            Stroke = new SolidColorBrush(Color.FromRgb(0x80, 0x60, 0x00)), StrokeThickness = 0.8, StrokeLineJoin = PenLineJoin.Round,
        });
        sign.Children.Add(new TextBlock
        {
            Text = "!", FontWeight = FontWeights.Bold, FontSize = 10, Foreground = Brushes.Black,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(0, 0, 0, 0.5),
        });
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(sign);
        row.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
        return row;
    }

    /// <summary>The answer to 업데이트 확인: a newer release turns the button into "vX 받기"; otherwise it says 최신 버전입니다
    /// (or 확인하지 못했습니다 when GitHub couldn't be read) for <see cref="CheckMessageFor"/>.</summary>
    public void SetCheckResult(bool checkedOk, Release? newer)
    {
        if (newer is not null) { SetUpdate(newer); return; }
        if (_release is not null) { SetUpdateBusy(false); return; }   // the start-up check found one meanwhile
        _update.Content = checkedOk ? "최신 버전입니다" : "확인하지 못했습니다";
        _checkMessage.Start();
    }

    // One timer for the check message, stopped by a new check or a found release so an old one can't reset the button.
    readonly System.Windows.Threading.DispatcherTimer _checkMessage = new() { Interval = CheckMessageFor };

    void BuildShell()
    {
        Title = BaseTitle;
        _checkMessage.Tick += (_, _) => { _checkMessage.Stop(); SetUpdateBusy(false); };
        _areas =
        [
            new(AreaFavorites, "★를 단 설정을 한곳에서 바꿉니다. 설정 행을 오른쪽 클릭하거나, 검색 결과의 ☆로 답니다.", (AreaFavorites, _secFavorites)),
            new(AreaShow, "오버레이 창을 한눈에 보고 켜고 끕니다. 언제 보일지도 여기서 정합니다.", (AreaShow, _secShow)),
            new(AreaOverlay, ""),
            new(AreaCharacter, "지금 플레이하는 캐릭터와 코어 빌드입니다.", (AreaCharacter, _secCharacter)),
            new(AreaSkills, "스킬 칸을 켜고 끄고, 스킬마다 보이기와 색을 정합니다. 칸 모양은 모든 칸의 쿨 표시입니다.", ("창 구성", _secApart), ("내 스킬", _secSkillList), ("칸 모양", _secSkillLook)),   // 창 구성 first (user, 2026-11-13)
            new(AreaGauge, "아덴 게이지를 읽는 직업각인의 막대입니다. 따로로 하면 자기 창에 그려집니다.", (AreaGauge, GaugeBox), (SecGaugeBar, GaugeBarBox)),
            new(AreaJudgment, "단죄·심판 룬의 심판 시간입니다.", (AreaJudgment, _secOther)),
            new(AreaBuffs, "내 버프 줄에서 찾아 남은 시간을 막대로 보여 줍니다.", ("버프 막대", _secBuffs), ("디버프 창", _secDebuffs)),
            new(AreaAmsu, "보스에 걸린 암흑수류탄의 남은 시간입니다.", (AreaAmsu, _secAmsu)),
            new(AreaSupportHp, "내 파티의 다른 세 명 체력을 막대나 상자로 보여 줍니다.", ("체력 창", _secSupportHp), ("막대·상자 모양", _secSupportLook)),
            new(AreaInfoCanvas, ""),
            new(AreaNonCombat, "전투력과 변경점, 스킬 정보 값을 한 창에 보여 줍니다.", (AreaNonCombat, _secNonCombat)),
            new(AreaAppCard, "게임 위에 지금 캐릭터, 게임 설정 값, 기능마다 읽고 있는지를 보여 줍니다.", (AreaAppCard, _secAppCard)),
            new(AreaNotices, "앱 알림을 게임 화면 위에 짧게 띄웁니다. 보일 시간과 보여 줄 알림을 고릅니다.", (AreaNotices, _secNotices)),
            new(AreaDurability, "무기 내구도가 노랑(손상)이나 빨강(파손)일 때 캐릭터 위에 경고합니다.", (AreaDurability, _secDurability)),
            new(AreaMeter, "보스가 받은 피해 중 각자의 몫(딜지분, 찬조)을 보여 줍니다.", ("미터기 읽기", _secMeter), ("미터기 창", _secMeterLook)),
            new(AreaParty, "연결, 파티원 칸의 모양과 순서, 보내고 받을 것을 정합니다.",
                ("연결", _secConnect), (SecMembers, _secMembers), ("순서", _secOrder), ("보내기·받기", _secSend)),
            new(AreaRaid, "보스를 인식하고, 줄 수 창과 디버프 창을 관문마다 켭니다.", ("보스 인식", _secRaidRead), ("관문별 창", _secRaid)),
            new(AreaRecords, "저장된 전투를 봅니다. 전투를 열어 시간 순으로 보고, 둘을 골라 비교합니다.", (AreaRecords, _secRecords)),
            new(AreaHomework, "원정대 캐릭터의 이번 주 숙제를 봅니다. 카드를 누르면 타임라인에서 그 캐릭터의 전투를 봅니다.", (AreaHomework, _secRoster)),
            new(AreaFit, "게임 화면에 스킬창을 맞추고, 게임 설정 값과 오버레이를 띄울 모니터를 정합니다.", (SecFit, _secFit)),
            new(AreaDetect, "기능마다 게임 화면의 어디를 읽는지 보고, 어긋난 칸을 맞춥니다.", (SecDetect, _secDetect)),
            new(AreaKeys, "게임에서 쓰는 스킬 키와 이 앱의 단축키입니다.", ("게임 키", _secKeys), ("앱 단축키", _secHotkeys)),
            new(AreaApi, "로스트아크 오픈 API 키를 넣으면 캐릭터 정보를 서버에서 직접 받아 옵니다.", (AreaApi, _secApi)),
            new(AreaPerformance, "화면을 읽고 오버레이를 그리는 횟수입니다. 프레임이 떨어지면 낮춰 보세요.", (AreaPerformance, _secPerformance)),
            new(AreaWarnings, "되돌리기 어려운 작업 전에 묻는 경고를 켜고 끕니다.", (AreaWarnings, _secWarnings)),
            new(AreaApp, "화면 테마, 애니메이션, 업데이트, 저장 위치와 백업, 전체 초기화입니다.", (AreaApp, _secApp)),
        ];
        _area = _areas.First(a => a.Name == AreaShow);

        foreach (var group in FeatureMap.Rail)
        {
            var color = group.Color.Length > 0 ? new SolidColorBrush((Color)ColorConverter.ConvertFromString(group.Color)) : null;
            // A group of one area by its own name says it once, in the area: its bar keeps the colour.
            bool lone = group.Areas.Count == 1 && group.Areas[0] == group.Name;
            if (group.Name.Length > 0 && !lone)
            {
                var heading = new TextBlock { Text = Strings.T(group.Name), FontSize = Tokens.Font.Hint, FontWeight = FontWeights.SemiBold, Margin = new(Tokens.Space.Tight, Tokens.Space.Gap, 0, 0) };
                _railGroupTexts.Add((heading, group.Name));
                if (group.Color.Length > 0) _railHeadings.Add((heading, group.Color));
                Nav.Children.Add(heading);
            }
            foreach (var name in group.Areas)
            {
                var area = _areas.First(a => a.Name == name);
                var b = Toggle(name, "area", area == _area);
                // The item's gap is its own padding (4 + 4, as tall as the old 3 + 3 + 2), so the rail keeps every area in view.
                b.Margin = new(0, lone ? Tokens.Space.Gap : 0, 0, 0);
                b.Padding = new(Tokens.Space.Gap, Tokens.Space.Tight, Tokens.Space.Gap, Tokens.Space.Tight);
                b.Style = RailRow(b.Style);   // the rail is a list: only the picked row is filled
                // Full width with the group's bar: the areas read as one list, not as buttons of different widths.
                var label = AreaLabel(b, name, color, RailOrbsFor(name), FeatureMap.RailIndented.Contains(name), out var titleBlock, out var subBlock);   // the dots light when something under it is new (RefreshRailOrbs)
                _railAreaTexts.Add((titleBlock, subBlock, name));
                (b.Tag, b.Content, b.HorizontalContentAlignment, b.HorizontalAlignment) = (name, label, HorizontalAlignment.Left, HorizontalAlignment.Stretch);
                System.Windows.Automation.AutomationProperties.SetName(b, Strings.T(name));   // read as the area, not the icon glyph
                b.Checked += (_, _) => { if (_area != area) Go(name, asked: false); };
                Nav.Children.Add(b);
            }
        }
        var theme = EnumCombo([(UiTheme.LostArk, "로스트아크"), (UiTheme.DeepTeal, "딥 틸"), (UiTheme.Graphite, "그래파이트"), (UiTheme.ArkesiaNight, "아크라시아 밤"),
            (UiTheme.Light, "밝게"), (UiTheme.Dark, "어둡게"), (UiTheme.System, "Windows 설정 따름")],
            _s.Theme, v => { _s.Theme = v; ApplyTheme(); });
        theme.MinWidth = 150;
        _secApp.Children.Add(Wrap(Label("테마"), theme));
        _secApp.Children.Add(Check("애니메이션", _s.Animations, v => _s.Animations = v, Changed,
            "끄면 설정 창이 움직임 없이 바로 바뀝니다. 게임 오버레이와 상관없습니다. Windows 애니메이션 효과가 꺼져 있거나 원격 데스크톱이면 늘 꺼집니다."));
        _secApp.Children.Add(_navNote);
        if (Platform.PackageIdentity.ShowsStore) _secApp.Children.Add(Row("업데이트", Value(StoreUpdateNote)));   // no update button, channel or check
        else BuildUpdates();
        BuildData();
        BuildBuffLock();
        // Last on the page and the last tab stop: a destructive button never comes before the ones used often (ui-audit P2).
        _secApp.Children.Add(UiBuild.Danger(ResetButton("전체 초기화",
            "키, 단축키, 오버레이 표시, 버프 막대와 디버프 칸 크기, 아덴 게이지, 클래스별 칸, 파티 설정, 스킬창 맞춤을 되돌립니다. "
            + "캐릭터, 프로필, 창 위치, 배운 게이지 값과 테마는 남습니다.",
            () => SettingsResets.All(_s))));
        NavHost.SetResourceReference(Border.BorderBrushProperty, StrokeBrushKey);
        NavHost.SetResourceReference(Border.BackgroundProperty, NavBrushKey);
        Root.SetResourceReference(Panel.BackgroundProperty, BackgroundBrushKey);
        RegisterSummaries();
        BuildTopBar();
        BuildSearch();
        // Opened on the 캐릭터 section: it is seen now (ShowBody only marks it while the window is up).
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible) { ForgetNews(); return; }   // the marks last while the tab shows, not into the next opening
            FindClassNews();   // once per opening; 직업 인식 shown below records what it lists
            if (_area.Name == AreaCharacter) MarkSupportSeen();
            RefreshRailOrbs();
        };
        ApplyTheme();
        Themes.FollowWindows(this, ApplyTheme);
    }

    readonly TextBlock _navNote = Note("바꾼 설정은 바로 저장되고 오버레이에도 바로 보입니다. 파티원에게 보내려면 파티 공유 → 보내기·받기에서 따로 보내세요.");

    const string BackgroundBrushKey = Themes.BackgroundBrushKey, NavBrushKey = Themes.NavBrushKey;
    const string NewBrushKey = "GaugeNewBrush", GoesNextBrushKey = "GaugeGoesNextBrush";

    void ApplyTheme()
    {
        Themes.Apply(this, _s.Theme);
        PaintRail();
        ShowNews();   // its dots take their colour when drawn
    }

    /// <summary>The group names in their map colours, moved only as far as this theme's rail needs to read them.</summary>
    void PaintRail()
    {
        PaintRailOrbs();   // LegibleBrush leaves them as they are in high contrast
        // NEW and the records' ! read these keys, so a theme change repaints them on the page already built (2.1:1 and
        // 3.4:1 on 밝게 before; ui-audit-2026-11-18).
        Resources[NewBrushKey] = LegibleBrush(NewColor);
        Resources[GoesNextBrushKey] = LegibleBrush(GoesNextColor);
        Resources[ScopeMarkView.ProfileBrushKey] = new SolidColorBrush(Color.FromRgb(0x7C, 0x4D, 0xDB));   // purple, white P on it (user, 2026-12-02)
        Resources[ScopeMarkView.GlobeBrushKey] = LegibleBrush(Color.FromRgb(0x9A, 0xA0, 0xAA));
        Resources[ScopeMarkView.ClassBrushKey] = new SolidColorBrush(Color.FromRgb(0xC8, 0x64, 0x1A));   // orange, white sword on it (about 4:1, past the 3:1 icons need)
        if (SystemParameters.HighContrast)   // Fluent draws the system colours: the headings take them too
        {
            foreach (var (heading, _) in _railHeadings) heading.ClearValue(TextBlock.ForegroundProperty);
            return;
        }
        string nav = Surface(UiPalette.Nav);
        foreach (var (heading, color) in _railHeadings)
            heading.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(UiContrast.Legible(color, nav)));
    }

    /// <summary>The theme's accent (the Windows one for 따름), which the 직업각인 mark is outlined in.</summary>
    Color AccentColor() => UiPalette.Of(_s.Theme).Colors.GetValueOrDefault(UiPalette.Accent) is { } hex ? (Color)ColorConverter.ConvertFromString(hex) : SystemParameters.WindowGlassColor;

    /// <summary>This theme's <paramref name="surface"/> colour (<see cref="UiPalette.Nav"/>, <see cref="UiPalette.Background"/>
    /// or <see cref="UiPalette.Card"/>); Fluent's own for the themes that leave it to Fluent (its page is about its rail's).</summary>
    string Surface(string surface)
    {
        var palette = UiPalette.Of(_s.Theme);
        bool dark = _s.Theme == UiTheme.System ? Themes.AppsDark() : palette.Dark;
        return palette.Colors.GetValueOrDefault(surface) ?? (surface == UiPalette.Card
            ? (dark ? FluentDarkCard : FluentLightCard)
            : (dark ? FluentDarkNav : FluentLightNav));
    }

    /// <summary>A fixed colour that means something (NEW, the records' !, the news dots), moved only as far as this theme's
    /// <paramref name="surface"/> needs to read it, as the rail's group names are (ui-audit-2026-11-18, P2). High contrast
    /// leaves it as it is: Fluent draws the system colours there. <paramref name="colour"/> is opaque: its alpha is dropped.</summary>
    SolidColorBrush LegibleBrush(Color colour, string surface = UiPalette.Card) => SystemParameters.HighContrast
        ? new(colour)
        : new((Color)ColorConverter.ConvertFromString(UiContrast.Legible($"#{colour.R:X2}{colour.G:X2}{colour.B:X2}", Surface(surface))));

    /// <summary>Segoe icons (Fluent on Windows 11, MDL2 on 10) for the areas: 사람, 보기, 여러 사람, 키보드.</summary>
    static readonly Dictionary<string, string> AreaIcons = new()
    {
        [AreaApp] = "\uE713", [AreaSkills] = "\uE8FD", [AreaGauge] = "\uE790", [AreaJudgment] = "\uE916", [AreaBuffs] = "\uE945", [AreaAmsu] = "\uE7C1", [AreaSupportHp] = "\uE95E", [AreaDurability] = "\uE90F", [AreaInfoCanvas] = "\uE81E", [AreaNonCombat] = "\uE946", [AreaAppCard] = "\uE9D9", [AreaNotices] = "\uEA8F", [AreaFavorites] = "\uE734", [AreaShow] = "\uE890", [AreaOverlay] = "\uE81E", [AreaCharacter] = "\uE77B", [AreaParty] = "\uE716", [AreaRaid] = "\uE7FC", [AreaMeter] = "\uE9D2", [AreaRecords] = "\uE81C", [AreaHomework] = "\uE902", [AreaFit] = "\uE7C5", [AreaDetect] = "\uE7B3", [AreaKeys] = "\uE765", [AreaApi] = "\uE8D7", [AreaWarnings] = "\uE7BA", [AreaPerformance] = "\uEC4A",
    };

    // Under Tokens.Font.Hint on purpose until the word list shortens 레이드's line: at 12 px it clips at the rail's edge,
    // and wrapped it breaks inside 체력 (screenshots, ui-motion-tokens.plan.md phase 2).
    const double RailSubtitleSize = 10.5;   // the one exception listed in system.md "Type"
    const double RailBarWidth = 4;          // twice Radius.Mark, so the bar's ends are round

    /// <summary>An area's rail label: the bar in its group's colour (none when neutral), the icon, the name with
    /// <paramref name="marks"/> right after it (on the name's line, so a two-line tab doesn't push them off the rail).</summary>
    static StackPanel AreaLabel(RadioButton row, string name, Brush? color, IEnumerable<UIElement> marks, bool indented, out TextBlock text, out TextBlock? subtitle)
    {
        // An indented area (the windows under 전투 캔버스) keeps the bar and moves the icon and name right.
        var bar = new Border { Width = RailBarWidth, Height = 16, CornerRadius = new(Tokens.Radius.Mark), Margin = new(0, 0, indented ? Tokens.Space.Gap + Tokens.Space.Card : Tokens.Space.Gap, 0), Background = color ?? Brushes.Transparent, VerticalAlignment = VerticalAlignment.Center };
        var icon = new TextBlock
        {
            Text = AreaIcons[name], FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = Tokens.Font.Body,
            Margin = new(0, 0, Tokens.Space.Gap, 0), VerticalAlignment = VerticalAlignment.Center,
        };
        text = new TextBlock { Text = Strings.T(name), VerticalAlignment = VerticalAlignment.Center };
        // A tab with a second line (settings-reorg order 6): its name over it, smaller.
        subtitle = FeatureMap.RailSubtitles.TryGetValue(name, out var line) ? new TextBlock { Text = Strings.T(line), FontSize = RailSubtitleSize } : null;
        var title = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { text } };
        foreach (var mark in marks) title.Children.Add(mark);
        UIElement caption = subtitle is null ? title : new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { title, subtitle } };
        // Own TextBlocks skip the toggle's text colour, which left white on the sand fill (2.3:1). The theme's keys, not a binding
        // to the toggle's presenter: on a real start that drew every row black, and --demo hid it.
        var titleBlock = text;
        var subBlock = subtitle;
        void Paint()
        {
            var on = row.IsChecked == true;
            foreach (var part in new[] { icon, titleBlock }) part.SetResourceReference(TextBlock.ForegroundProperty, on ? "TextOnAccentFillColorPrimaryBrush" : "TextFillColorPrimaryBrush");
            subBlock?.SetResourceReference(TextBlock.ForegroundProperty, on ? "TextOnAccentFillColorSecondaryBrush" : "TextFillColorSecondaryBrush");
        }
        Paint();
        row.Checked += (_, _) => Paint();
        row.Unchecked += (_, _) => Paint();
        return new StackPanel { Orientation = Orientation.Horizontal, Children = { bar, icon, caption } };
    }

    /// <summary>Updates all shell, top bar, rail, search, and active page labels live when KO | EN is toggled.</summary>
    void ApplyLanguage()
    {
        _graphControls = null;
        Title = _release is null ? BaseTitle : $"{BaseTitle} {Strings.T("(업데이트 있음)", "(Update available)")}";
        SetUpdateBusy(!_update.IsEnabled);
        _navNote.Text = Strings.T("바꾼 설정은 바로 저장되고 오버레이에도 바로 보입니다. 파티원에게 보내려면 파티 공유 → 보내기·받기에서 따로 보내세요.");
        RefreshTopBarLanguage();
        RefreshSearchLanguage();
        foreach (var (text, ko) in _railGroupTexts) text.Text = Strings.T(ko);
        foreach (var (title, sub, areaName) in _railAreaTexts)
        {
            title.Text = Strings.T(areaName);
            if (sub is not null && FeatureMap.RailSubtitles.TryGetValue(areaName, out var line)) sub.Text = Strings.T(line);
        }
        BuildAll();
        ShowHeader();
        ShowArea();
    }

    /// <summary>A toggle with no fill or edge at rest. A style, not local values: those would beat the picked state too.</summary>
    static Style RailRow(Style? toggle) => new(typeof(RadioButton), toggle)
    {
        Setters = { new Setter(BackgroundProperty, Brushes.Transparent), new Setter(BorderBrushProperty, Brushes.Transparent) },
    };

    /// <summary>A section button (or area button): one of a group, drawn as a toggle.</summary>
    RadioButton Toggle(string text, string group, bool on) => new()
    {
        Content = text, GroupName = group, IsChecked = on, Margin = new(0, 0, Tokens.Space.Gap, Tokens.Space.Gap), Padding = new(Tokens.Space.Block, Tokens.Space.Gap, Tokens.Space.Block, Tokens.Space.Gap),
        Style = TryFindResource(typeof(ToggleButton)) as Style,
    };

    /// <summary>Shows <paramref name="area"/> at <paramref name="section"/>, else at the section it was last on.
    /// <paramref name="asked"/>: a link or search wants that section open, though it is off; a rail click doesn't.</summary>
    void Go(string area, string? section = null, bool asked = true)
    {
        _sectionAsked = asked;
        _area = _areas.FirstOrDefault(a => a.Name == area) ?? _area;
        if (section is not null && _area.Sections.Any(s => s.Name == section)) (_area.Shown, _area.AllFolded, _area.FoldedForOff) = (section, false, false);
        foreach (var b in Nav.Children.OfType<RadioButton>()) b.IsChecked = (string)b.Tag == _area.Name;
        // An area picked from elsewhere (search, 기능 맵, --tab) may sit below the rail's fold: scroll its row into view once laid out.
        if (Nav.Children.OfType<RadioButton>().FirstOrDefault(b => b.IsChecked == true) is { } row)
            Dispatcher.BeginInvoke(() => row.BringIntoView(), DispatcherPriority.Loaded);
        ShowArea();
        _sectionAsked = false;   // a page with no sections to fold doesn't use it
    }

    /// <summary>설정 opened on <paramref name="area"/>: a balloon that names a page, clicked (ui-audit-2026-11-18, P2).</summary>
    public void OpenAt(string area, string? section = null)
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;   // else the click shows nothing
        Activate();
        Go(area, section);
    }

    string? _shownArea;
    bool _pageEntered, _sectionAsked;   // the next folding page: just entered, and a section asked for by name
    /// <summary>The area and section on screen, to tell a page change from a refill (<see cref="UiMotion.Arrive"/>).</summary>
    (string, string?)? _shownPage;

    /// <summary>The 전투 캔버스 canvas is on screen (설정 open, on that page): it draws the overlay windows, so the real ones hide.</summary>
    public bool CanvasShown => IsVisible && IsCanvasArea(_area.Name) && _canvas is not null;

    /// <summary>The two pages drawn on the canvas: 전투 캔버스 and 정보 캔버스 (its non-fight windows only; user, 2026-12-06).</summary>
    static bool IsCanvasArea(string area) => area is AreaOverlay or AreaInfoCanvas;

    /// <summary>정보 캔버스 is shown, not 전투 캔버스.</summary>
    bool InfoCanvas => _area.Name == AreaInfoCanvas;

    /// <summary>The page changed, so <see cref="CanvasShown"/> may be new (the window opening or closing raises IsVisibleChanged).</summary>
    public event Action? CanvasShownChanged;

    void ShowArea()
    {
        CloseQuickMenu();   // the menu belongs to the page left
        // 즐겨찾기 edits through its own copies of the rows: the sections show the new values only once rebuilt
        if (_shownArea == AreaFavorites && _area.Name != AreaFavorites) BuildAll();
        if (_area.Name is AreaRecords or AreaHomework && _shownArea != _area.Name) EnterRecords();   // the list, the current character's chip
        // 시스템 성능 shows rows of other pages (user, 2026-12-06): each side shows the other's edits once shown again.
        if (_area.Name == AreaPerformance) FillPerformance();
        else if (_perfEdited && _area.Name is AreaSupportHp or AreaMeter or AreaAmsu or AreaDurability or AreaSkills or AreaBuffs or AreaRaid)
        {
            _perfEdited = false;
            FillDisplay();   // 칸 모양 (스킬창 인식), 버프 막대, 암수 and 서포터
            FillMeter();
            FillRaid();
        }
        if (_area.Name != AreaApp) HideBuffLock();
        if (_shownArea != _area.Name) _pageEntered = true;
        _shownArea = _area.Name;
        // Another page (area or section) moves in; the same page shown again is a refill and stays still. The first page
        // of a window that just opened doesn't count.
        (string, string?) page = (_area.Name, _area.Shown);
        bool newPage = _shownPage is { } last && last != page;
        _shownPage = page;
        bool canvas = IsCanvasArea(_area.Name) && _canvas is not null;
        if (canvas) ShowCanvasMode();
        CanvasPage.Visibility = Shown(canvas);
        SectionPage.Visibility = Shown(!canvas);
        CanvasShownChanged?.Invoke();
        if (newPage) UiMotion.Arrive(canvas ? CanvasPage : SectionPage, UiMotion.PageRise, UiMotion.PageTime);
        if (canvas) { RefreshInspector(); RefreshRailOrbs(); return; }
        StopPlay();
        if (_area.Name == AreaFavorites) FillFavorites();
        ShowHeader();
        ShowBody();
        ShowPreview();
        Body.ScrollToTop();
        DiagnosticsMaybeChanged();
        RefreshRailOrbs();
    }

    void ShowHeader()
    {
        Header.Children.Clear();
        Header.Children.Add(Helped(new() { FontSize = Tokens.Font.Title, FontWeight = FontWeights.SemiBold }, Strings.T(_area.Name), _areaHelp.GetValueOrDefault(_area.Name)));
        Header.Children.Add(Note(Strings.T(_area.Lead)));
        if (_area.Name == AreaShow) Header.Children.Add(ReadChips);   // pinned above the scrolling map
        Header.Children.Add(Divider(4, 0));
    }

    void ShowBody()
    {
        ReleaseFold();   // the last page's panels are free again
        Form.ClearValue(WidthProperty);   // a folding page sets it (FitFoldWidth)
        Form.Children.Clear();
        // Several sections, or one that carries a scope mark or a main switch (shown in the header): the folding page.
        if (_area.Sections.Length > 1 || ScopeMarks.Of(_area.Name, _area.Sections[0].Name) is not null
            || _area.Sections[0].Panel is CardStack { HeaderSwitch: not null }) { ShowFoldedBody(); return; }
        var panel = _area.Sections.First(s => s.Name == _area.Shown).Panel;
        if (panel == _secCharacter && IsVisible) MarkSupportSeen();
        // Wide by nature: the scene, the timeline, the read-out table, the 숙제 grid.
        bool wide = _area.Name is AreaShow or AreaRecords or AreaHomework || _area.Shown is SecDetect;
        Form.MaxWidth = wide ? double.PositiveInfinity : FormMaxWidth;
        Form.HorizontalAlignment = wide ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
        Detach(panel);
        Form.Children.Add(panel);   // its own cards (CardStack)
        ShowCardBadges(panel, true);
        AddRowMarks(panel, _area.Name, _area.Shown);
    }

    /// <summary>A thin line across, in the cards' stroke colour: under the section buttons, and between the parts of a section.</summary>
    static Border Divider(double above = 28, double below = 16)
    {
        var line = new Border { Height = 1, Margin = new(0, above, 0, below) };
        line.SetResourceReference(Border.BackgroundProperty, StrokeBrushKey);
        return line;
    }

    /// <summary>Takes a persistent element out of wherever it was shown last.</summary>
    static void Detach(UIElement? e)
    {
        if (e is CardStack cards) cards.HidesLeadHeading = false;   // a folded page hid its lead heading; elsewhere it shows
        switch ((e as FrameworkElement)?.Parent)
        {
            case Panel p: p.Children.Remove(e); break;
            case ContentControl c: c.Content = null; break;
            case Decorator d: d.Child = null; break;
        }
    }

    /// <summary>--demo --tab: opens the area, or the section, with this name.</summary>
    internal void ShowTab(string name)
    {
        Show();
        Activate();
        var area = _areas.FirstOrDefault(a => a.Name == name) ?? _areas.FirstOrDefault(a => a.Sections.Any(s => s.Name == name));
        if (area is not null) Go(area.Name, area.Name == name ? null : name, asked: area.Name != name);
    }

    /// <summary>테마·업데이트's update rows (the zip copy): 업데이트 확인 / "vX 받기", 업데이트 채널, 시작할 때 자동 업데이트.</summary>
    void BuildUpdates()
    {
        _update.Click += (_, _) =>
        {
            if (_release is { } r) { UpdateRequested?.Invoke(r); return; }
            _checkMessage.Stop();
            (_update.IsEnabled, _update.Content) = (false, "확인 중…");
            CheckRequested?.Invoke();
        };
        _secApp.Children.Add(_update);
        // 업데이트 채널 (user, 2026-11-03): 베타 tries new features early; 안정 again takes a beta back to the stable release.
        var channel = EnumCombo([(UpdateChannel.Stable, "안정"), (UpdateChannel.Beta, "베타")], _s.Updates.Channel, v =>
        {
            _s.Updates.Channel = v;
            SetUpdate(null);
            _checkMessage.Stop();
            (_update.IsEnabled, _update.Content) = (false, "확인 중…");
            CheckRequested?.Invoke();
        });
        channel.ToolTip = "베타: 새 기능을 먼저 씁니다. 문제가 생기면 안정으로 바꿔 돌아갈 수 있습니다(설정 파일은 백업됩니다).";
        _secApp.Children.Add(Wrap(Label("업데이트 채널"), channel));
        _secApp.Children.Add(Check("시작할 때 자동 업데이트", _s.Updates.Check, v => _s.Updates.Check = v, Changed));
    }

    /// <summary>The Store copy's 업데이트 area (user-trust.plan.md).</summary>
    const string StoreUpdateNote = "Microsoft Store가 새 버전을 설치합니다.";
}
