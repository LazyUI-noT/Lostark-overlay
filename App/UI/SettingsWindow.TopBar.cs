using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.App.UI;

/// <summary>The top bar, always shown: the wordmark, 프로필 1–5 (the overlay's spots and sizes, as the tray and hotkeys
/// switch them) and 편집 중 (<see cref="_context"/>: which 직업각인 the class settings edit).</summary>
public partial class SettingsWindow
{
    /// <summary>The top bar's profile buttons only (not a window resource: that would replace the theme's): outline (clear fill,
    /// muted 1px line) unless picked (accent fill), with hover and keyboard focus kept visible.</summary>
    static readonly Style ProfileButtonStyle = (Style)System.Windows.Markup.XamlReader.Parse("""
<Style TargetType="RadioButton" xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
            <Setter Property="Foreground" Value="{DynamicResource TextFillColorPrimaryBrush}" />
            <Setter Property="Background" Value="Transparent" />
            <Setter Property="BorderBrush" Value="{DynamicResource ControlStrongStrokeColorDefaultBrush}" />
            <Setter Property="BorderThickness" Value="1" />
            <Setter Property="FocusVisualStyle" Value="{x:Null}" />
            <Setter Property="Template">
                <Setter.Value>
                    <ControlTemplate TargetType="RadioButton">
                        <Border x:Name="Box" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}"
                                BorderThickness="{TemplateBinding BorderThickness}" CornerRadius="4" Padding="{TemplateBinding Padding}">
                            <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center" />
                        </Border>
                        <ControlTemplate.Triggers>
                            <Trigger Property="IsMouseOver" Value="True">
                                <Setter TargetName="Box" Property="Background" Value="{DynamicResource SubtleFillColorSecondaryBrush}" />
                            </Trigger>
                            <Trigger Property="IsKeyboardFocused" Value="True">
                                <Setter TargetName="Box" Property="BorderBrush" Value="{DynamicResource AccentFillColorDefaultBrush}" />
                                <Setter TargetName="Box" Property="BorderThickness" Value="2" />
                            </Trigger>
                            <Trigger Property="IsChecked" Value="True">
                                <Setter TargetName="Box" Property="Background" Value="{DynamicResource AccentFillColorDefaultBrush}" />
                                <Setter TargetName="Box" Property="BorderBrush" Value="{DynamicResource AccentFillColorDefaultBrush}" />
                                <Setter Property="Foreground" Value="{DynamicResource TextOnAccentFillColorPrimaryBrush}" />
                            </Trigger>
                            <Trigger Property="IsEnabled" Value="False">
                                <Setter Property="Opacity" Value="0.5" />
                            </Trigger>
                        </ControlTemplate.Triggers>
                    </ControlTemplate>
                </Setter.Value>
            </Setter>
        </Style>
""");

    RadioButton[] _profileButtons = [];
    RadioButton _langKo = null!, _langEn = null!;
    TextBlock _profileTitle = null!, _autoTestText = null!;
    Button _autoTestOff = null!;

    /// <summary>프로필 n was picked in the top bar: App switches, as from the tray, and reloads 설정.</summary>
    public event Action<int>? ProfileRequested;
    /// <summary>Raised when the user toggles KO | EN in the top bar.</summary>
    public event Action? LanguageChanged;

    void BuildTopBar()
    {
        TopBar.SetResourceReference(Border.BackgroundProperty, NavBrushKey);
        TopBar.SetResourceReference(Border.BorderBrushProperty, StrokeBrushKey);
        var mark = new TextBlock
        {
            Text = "GaugeOverlay", FontFamily = Themes.Cinzel, FontSize = Tokens.Font.Title, FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center, Margin = new(Tokens.Space.Tight, 0, Tokens.Space.Page, 0),
        };
        mark.SetResourceReference(TextBlock.ForegroundProperty, "AccentTextFillColorPrimaryBrush");
        TopBarContent.Children.Add(mark);

        var profiles = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, Tokens.Space.Card, 0) };
        _profileTitle = UiBuild.Muted(new TextBlock { Text = Strings.T("프로필"), VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, Tokens.Space.Gap, 0) });
        profiles.Children.Add(_profileTitle);
        _profileButtons = new RadioButton[OverlayProfile.Count];
        for (int i = 0; i < OverlayProfile.Count; i++)
        {
            int n = i;
            var b = Toggle($"{i + 1}", "profile", i == _s.ActiveProfile);
            (b.Margin, b.MinWidth, b.Padding, b.Style) = (new(0, 0, 4, 0), 36, new(10, 4, 10, 4), ProfileButtonStyle);
            b.ToolTip = Strings.T(
                $"프로필 {i + 1}: 모든 창의 위치·크기와 모양(색, 불투명도, 표시 방식)을 프로필마다 따로 저장합니다.",
                $"Profile {i + 1}: saves window positions, sizes, and look (colors, opacity, styles) per profile.");
            b.Checked += (_, _) => { if (n != _s.ActiveProfile) { FlushSync(); RecordStep(); ProfileRequested?.Invoke(n); ShowProfileButtons(); } };
            profiles.Children.Add(_profileButtons[i] = b);
        }
        _testProfile.GroupName = "profile";
        _testProfile.Content = Strings.T("테스트");
        (_testProfile.Margin, _testProfile.Padding, _testProfile.IsHitTestVisible, _testProfile.Focusable, _testProfile.Style) =
            (new(6, 0, 2, 0), new(10, 4, 10, 4), false, false, ProfileButtonStyle);
        _testProfile.ToolTip = Strings.T("테스트 모드를 켜면 자동으로 이 프로필이 됩니다. 옵션과 위치가 따로 저장되고, 끄면 전에 쓰던 프로필로 돌아갑니다.");
        profiles.Children.Add(_testProfile);
        // 테스트 모드 끄기 beside [테스트], shown only in it (user, 2026-12-07); the tray's 테스트 모드 끄기 does the same.
        (_testOff.Content, _testOff.Padding, _testOff.Margin, _testOff.VerticalAlignment, _testOff.Visibility) =
            ("✕", new(8, 4, 8, 4), new(0, 0, 4, 0), VerticalAlignment.Center, Visibility.Collapsed);
        _testOff.ToolTip = Strings.T("테스트 모드 끄기: 전에 쓰던 프로필로 돌아갑니다.");
        UiBuild.Fill(_testOff, System.Windows.Media.Color.FromRgb(0xC4, 0x2B, 0x1C), System.Windows.Media.Brushes.White);   // a red box (user, 2026-12-07); white on it is about 5.5:1
        System.Windows.Automation.AutomationProperties.SetName(_testOff, Strings.T("테스트 모드 끄기"));
        _testOff.Click += (_, _) => TestOffRequested?.Invoke();
        profiles.Children.Add(_testOff);
        TopBarContent.Children.Add(profiles);

        // Global, not 편집 중's look; the tray has the same switch (user, 2026-11-17, status/decisions.md). Not a page row:
        // 설정 검색 lists it through ReportCaptureHidden.
        _captureHidden.Content = Strings.T(CaptureHiddenLabel);
        _captureHidden.ToolTip = Strings.T(CaptureHiddenHelp, "Hides overlays from screenshots, OBS streams, and Discord screen share while keeping them visible on your monitor.");
        (_captureHidden.VerticalAlignment, _captureHidden.Margin) = (VerticalAlignment.Center, new(0, 0, Tokens.Space.Card, 0));
        _captureHidden.Click += (_, _) => { _s.Overlay.ExcludeFromCapture = _captureHidden.IsChecked == true; Changed(); };
        ShowCaptureHidden();
        TopBarContent.Children.Add(_captureHidden);

        _context.VerticalAlignment = VerticalAlignment.Center;
        TopBarContent.Children.Add(_context);

        var langPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new(Tokens.Space.Card, 0, 0, 0) };
        _langKo = Toggle("KO", "uiLang", _s.Language == UiLanguage.Ko);
        _langEn = Toggle("EN", "uiLang", _s.Language == UiLanguage.En);
        foreach (var b in new[] { _langKo, _langEn })
        {
            (b.Margin, b.MinWidth, b.Padding, b.Style) = (new(0, 0, 4, 0), 30, new(6, 4, 6, 4), ProfileButtonStyle);
            b.ToolTip = "언어 전환 (한국어 / English)";
        }
        _langKo.Checked += (_, _) => SetLanguage(UiLanguage.Ko);
        _langEn.Checked += (_, _) => SetLanguage(UiLanguage.En);
        langPanel.Children.Add(_langKo);
        langPanel.Children.Add(_langEn);
        TopBarContent.Children.Add(langPanel);
        ShowLanguageButtons();

        BuildAutoTestBanner();
    }

    void SetLanguage(UiLanguage lang)
    {
        if (_s.Language == lang && Strings.Current == lang) return;
        _s.Language = lang;
        Strings.Current = lang;
        ShowLanguageButtons();
        ApplyLanguage();
        Changed();
        LanguageChanged?.Invoke();
    }

    void ShowLanguageButtons()
    {
        bool en = _s.Language == UiLanguage.En;
        (_langKo.IsChecked, _langKo.FontWeight) = (!en, !en ? FontWeights.Bold : FontWeights.Normal);
        (_langEn.IsChecked, _langEn.FontWeight) = (en, en ? FontWeights.Bold : FontWeights.Normal);
    }

    void RefreshTopBarLanguage()
    {
        _profileTitle.Text = Strings.T("프로필");
        for (int i = 0; i < _profileButtons.Length; i++)
            _profileButtons[i].ToolTip = Strings.T(
                $"프로필 {i + 1}: 모든 창의 위치·크기와 모양(색, 불투명도, 표시 방식)을 프로필마다 따로 저장합니다.",
                $"Profile {i + 1}: saves window positions, sizes, and look (colors, opacity, styles) per profile.");
        _testProfile.Content = Strings.T("테스트");
        _testProfile.ToolTip = Strings.T("테스트 모드를 켜면 자동으로 이 프로필이 됩니다. 옵션과 위치가 따로 저장되고, 끄면 전에 쓰던 프로필로 돌아갑니다.");
        _testOff.ToolTip = Strings.T("테스트 모드 끄기: 전에 쓰던 프로필로 돌아갑니다.");
        _captureHidden.Content = Strings.T(CaptureHiddenLabel);
        _captureHidden.ToolTip = Strings.T(CaptureHiddenHelp, "Hides overlays from screenshots, OBS streams, and Discord screen share while keeping them visible on your monitor.");
        _autoTestOff.Content = Strings.T("끄기");
        _autoTestText.Text = Strings.T("오버레이 항상 표시 중: 자동으로 둔 오버레이를 던전 밖에서도 표시합니다.");
    }

    /// <summary>The tray's 자동 → 항상 test turned 설정's 자동 parts on outside a raid; 끄기 asks the app to turn it off.</summary>
    public event Action? AutoAsAlwaysOff;

    void BuildAutoTestBanner()
    {
        AutoTestBanner.SetResourceReference(Border.BackgroundProperty, "SystemFillColorCautionBackgroundBrush");
        AutoTestBanner.SetResourceReference(Border.BorderBrushProperty, StrokeBrushKey);
        _autoTestOff = new Button { Content = Strings.T("끄기"), VerticalAlignment = VerticalAlignment.Center, Margin = new(Tokens.Space.Gap, 0, 0, 0) };
        _autoTestOff.Click += (_, _) => AutoAsAlwaysOff?.Invoke();
        DockPanel.SetDock(_autoTestOff, Dock.Right);
        AutoTestBannerContent.Children.Add(_autoTestOff);
        _autoTestText = new TextBlock
        {
            Text = Strings.T("오버레이 항상 표시 중: 자동으로 둔 오버레이를 던전 밖에서도 표시합니다."),
            VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap,
        };
        AutoTestBannerContent.Children.Add(_autoTestText);
    }

    /// <summary>Shows or hides the 수련장 테스트 banner (the app holds the state; the tray has the same switch).</summary>
    public void SetAutoAsAlways(bool on) => AutoTestBanner.Visibility = on ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>The profile buttons as the settings say (switched from the tray or a hotkey, or refused mid-drag).</summary>
    void ShowProfileButtons()
    {
        for (int i = 0; i < _profileButtons.Length; i++)
        {
            bool picked = !_inTestProfile && i == _s.ActiveProfile;
            var btn = _profileButtons[i];
            (btn.IsChecked, btn.IsEnabled) = (picked, !_inTestProfile);
            // The picked one is filled and bold, the others outline only (user, 2026-11-13).
            btn.FontWeight = picked ? FontWeights.Bold : FontWeights.Normal;
        }
        _testProfile.IsChecked = _inTestProfile;
        _testOff.Visibility = _inTestProfile ? Visibility.Visible : Visibility.Collapsed;
    }

    readonly CheckBox _captureHidden = new();

    /// <summary>The top bar's 방송·캡처에서 숨김 as the settings say. The tray calls only this, not <see cref="Reload"/>: a
    /// reload would close the zoom window and drop its placement.</summary>
    public void ShowCaptureHidden()
    {
        _captureHidden.IsChecked = _s.Overlay.ExcludeFromCapture;
        if (_captureHiddenCopy is not null) _captureHiddenCopy.IsChecked = _s.Overlay.ExcludeFromCapture;   // 즐겨찾기's, shown under the top bar
    }

    CheckBox? _captureHiddenCopy;   // the one in 즐겨찾기, built last by FillFavorites

    /// <summary>Where 설정 검색 says the top bar's rows are; their ids begin with it, and RailKeys leaves them out (no tab).</summary>
    const string TopBarPath = "설정 맨 위";
    const string CaptureHiddenLabel = "방송·캡처에서 숨김";
    const string CaptureHiddenHelp = "스크린샷, OBS 방송, 디스코드 화면 공유에 오버레이가 찍히지 않습니다. 내 화면에는 그대로 보입니다. "
        + "Windows 10에서는 인식 방법 때문에 '숨김 켬' 권장(끌 경우 읽는 데 오류가 있을 수 있음). NVIDIA 앱 녹화가 멈추면 끄세요.";

    /// <summary>The top bar's 방송·캡처에서 숨김 as a 설정 검색 and ★ row. It is on every page, so picking it only flashes it
    /// where it is; 즐겨찾기 gets a working copy.</summary>
    void ReportCaptureHidden()
    {
        var entry = _registry.Add(new SettingEntry($"{TopBarPath}/{CaptureHiddenLabel}", CaptureHiddenLabel, TopBarPath, CaptureHiddenHelp),
            _captureHidden,
            () => _captureHiddenCopy = UiBuild.Check(CaptureHiddenLabel, _s.Overlay.ExcludeFromCapture, v => _s.Overlay.ExcludeFromCapture = v,
                () => { ShowCaptureHidden(); Changed(); }, CaptureHiddenHelp),
            () => { });
        StarMenu(_captureHidden, entry.Id);
    }

    readonly RadioButton _testProfile = new() { Content = "테스트" };
    readonly Button _testOff = new();

    /// <summary>The ✕ beside [테스트]: the app turns 테스트 모드 off.</summary>
    public event Action? TestOffRequested;
    bool _inTestProfile;

    /// <summary>The live settings are now [Test]'s or the ones before it: everything is shown afresh, and undo can't reach across.</summary>
    public void SettingsSwapped(bool test)
    {
        _inTestProfile = test;
        DropCanvas();
        _history.Clear();
        RefreshUndoBars();
        _lastCopy = null;
        _history.Separate();
        BuildAll();
        ShowProfileButtons();
        ResetBaseline();
        SettingsChanged?.Invoke();
        LayoutChanged?.Invoke();
    }
}
