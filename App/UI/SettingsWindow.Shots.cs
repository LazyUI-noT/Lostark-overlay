using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GaugeOverlay.App.Platform;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;
using Forms = System.Windows.Forms;
using static GaugeOverlay.App.UI.UiFreeze;

namespace GaugeOverlay.App.UI;

/// <summary>이미지 (canvas tools): each profile's own picture (<see cref="ProfilePictures"/>, base-image.plan.md). A picture is
/// loaded from a file or taken of the game after a 3-second countdown, then saved to this profile (이 프로필에 저장), taken again
/// (다시 찍기) or dropped (취소). A picture of the screen's shape lies where it was on screen (<see cref="Settings.PictureAreas"/>);
/// any other is cropped to the screen, never stretched.</summary>
public partial class SettingsWindow
{
    /// <summary>게임 화면 찍기, from App: hides what must not be in the picture, asks the engine for one and gives back the
    /// picture (null: none) and where it lies on screen. Null (the demo): no game to take.</summary>
    public Func<Task<(Core.Domain.Image? Picture, PixelRect Area)>>? TakeShot { get; set; }

    readonly StackPanel _confirm = new() { Orientation = Orientation.Horizontal, Visibility = Visibility.Collapsed };
    readonly Button _again = new() { Content = "다시 찍기", Margin = new(0, Tokens.Space.Hair, Tokens.Space.Gap, Tokens.Space.Hair) };
    (BitmapSource Picture, PixelRect? Area)? _pending;
    bool _taking;   // a countdown or capture is under way

    readonly TextBlock _shotName = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, Tokens.Space.Gap, 0) };
    Button _toBase = new();

    /// <summary>The canvas tools' image row: which picture this profile shows, 이미지 불러오기, 화면 캡처, 새 캡처, 기본 화면으로,
    /// and 이 프로필에 저장 / 다시 찍기 / 취소 for a new picture.</summary>
    UIElement ShotButtons()
    {
        Button Tool(string text, string? tip) => new() { Content = text, Margin = new(0, Tokens.Space.Hair, Tokens.Space.Gap, Tokens.Space.Hair), ToolTip = tip };
        var load = Tool("이미지 불러오기", "png, jpg, bmp 그림 파일을 가져옵니다. 저장하면 이 프로필의 이미지가 됩니다.");
        var take = Tool("화면 캡처", "3초 뒤 게임 화면을 찍습니다. 저장하면 이 프로필의 이미지가 됩니다.");
        _newShotsButton.Click += (_, _) => ShowNewShotsPopup();
        _toBase = Tool("기본 화면으로", "이 프로필의 이미지를 지우고 기본 화면으로 돌아갑니다.");
        load.Click += (_, _) => LoadShot();
        take.Click += async (_, _) => await Take();
        _toBase.Click += (_, _) => ClearShot();
        var keep = Tool("이 프로필에 저장", null);
        var cancel = Tool("취소", null);
        Themes.Primary(keep);
        keep.Click += (_, _) => KeepShot();
        _again.Click += async (_, _) => await Take();
        cancel.Click += (_, _) => { _pending = null; ShowCanvasShot(); };
        _confirm.Children.Add(keep);
        _confirm.Children.Add(_again);
        _confirm.Children.Add(cancel);
        return new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 0, Tokens.Space.Card, 0), Children = { _shotName, load, take, _newShotsButton, _toBase, _confirm } };
    }

    /// <summary>The name of the picture this profile shows (기본 화면, or 내 캡처 and its date), and 기본 화면으로 whenever it shows one.</summary>
    void ShowShotName()
    {
        int profile = _s.ActiveProfile;
        var path = ProfilePictures.ShownPath(ScreenShots.Dir, _s, profile);
        if (NoPictures) path = null;
        _shotName.Text = path is null ? $"프로필 {profile + 1} 이미지: 기본 화면" : $"프로필 {profile + 1} 이미지: 내 캡처 ({File.GetLastWriteTime(path):M월 d일})";
        _toBase.IsEnabled = path is not null;   // its own picture, or the old slot one it still shows before the copy ran
    }

    /// <summary>The picture waiting to be saved, else the profile's picture, else the 기본 화면 with its note when unconfirmed.</summary>
    void ShowCanvasShot()
    {
        if (_canvas is null) return;
        RefreshPlacement();
        _confirm.Visibility = _pending is null ? Visibility.Collapsed : Visibility.Visible;
        ShowShotName();
        _baseNote = null;
        if (_pending is var (picture, area))
        {
            _canvas.ShowPicture(picture, area);
            _canvasNote.Text = "새 화면입니다. 이 프로필에 저장을 누르면 이 프로필의 이미지가 됩니다." + Relative(area);
            return;
        }
        if (SavedShot() is var (saved, shot))
        {
            _canvas.ShowPicture(saved, shot);
            _canvasNote.Text = $"프로필 {_s.ActiveProfile + 1}의 이미지입니다." + Relative(shot);
            return;
        }
        _baseNote = BaseScene.Note(_canvas.ShowBaseScene(_s));
        ShowCanvasNote();
    }

    /// <summary>--demo --no-picture: the profiles' pictures are left out, for shots of the 기본 화면.</summary>
    internal static bool NoPictures { get; set; }

    /// <summary>The 기본 화면's note while it shows unconfirmed (BaseScene.Note), else null.</summary>
    string? _baseNote;

    /// <summary>The picture the active profile shows and the screen area it covers, or null (none: the 기본 화면). Before the
    /// slots were moved (<see cref="ProfilePictures.Migrate"/>) it is the old slot's, with its area.</summary>
    (BitmapSource Picture, PixelRect? Area)? SavedShot()
    {
        int profile = _s.ActiveProfile;
        var path = ProfilePictures.ShownPath(ScreenShots.Dir, _s, profile);
        if (NoPictures || path is null || OverlayCanvas.Decode(new Uri(path)) is not { } saved) return null;
        return (saved, path == ProfilePictures.PathOf(ScreenShots.Dir, profile) ? _s.PictureArea : _s.ShotArea);
    }

    static string Relative(PixelRect? area) => area is null ? " 모니터와 모양이 달라 화면에 맞게 잘라 보여 줍니다 (창 위치는 모니터 기준)." : "";

    void LoadShot()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "그림 파일 (png, jpg, bmp)|*.png;*.jpg;*.jpeg;*.bmp", CheckFileExists = true };
        if (dialog.ShowDialog(this) != true) return;
        if (!ScreenShots.CanLoad(dialog.FileName) || OverlayCanvas.Decode(new Uri(dialog.FileName)) is not { } picture)
        {
            _canvasNote.Text = $"그림을 읽지 못했습니다 (png, jpg, bmp, 한 변 {ScreenShots.MaxSide}픽셀까지).";
            return;
        }
        _pending = (picture, ScreenShots.AreaFor(picture.PixelWidth, picture.PixelHeight, GameMonitor()));
        _again.Visibility = Visibility.Collapsed;
        ShowCanvasShot();
    }

    /// <summary>The game's monitor (physical pixels), the primary one while there is no game.</summary>
    static PixelRect GameMonitor()
    {
        if (GameWindow.Find() is var game && game != 0) return GameWindow.MonitorBounds(GameWindow.MonitorOf(game));
        return OverlayCanvas.GameScreen().Monitor;
    }

    /// <summary>게임 화면 찍기: the picture comes back here, for the profile it was taken for.</summary>
    async Task Take()
    {
        int profile = _s.ActiveProfile;
        if (await CountdownShot(text => _canvasNote.Text = text) is not var (img, area)) return;
        if (profile != _s.ActiveProfile) return;   // switched meanwhile: the picture was for the other profile
        var bitmap = img.ToBitmap(alpha: true);
        _pending = (bitmap, area);
        _again.Visibility = Visibility.Visible;
        ShowCanvasShot();
    }

    /// <summary>설정 steps aside, the game comes to the front, 3, 2, 1, and the game's picture comes back with where it lies on
    /// screen. Null: none (a second click while the countdown runs, no game, a failed capture), with why told through <paramref name="say"/>.</summary>
    async Task<(Core.Domain.Image Picture, PixelRect Area)?> CountdownShot(Action<string> say)
    {
        if (_taking) return null;   // a second click while the countdown runs
        var game = GameWindow.Find();
        if (TakeShot is null || game == 0)
        {
            say("로스트아크 실행 중에만 찍을 수 있습니다.");
            return null;
        }
        var dpi = VisualTreeHelper.GetDpi(this);
        var m = GameWindow.MonitorBounds(GameWindow.MonitorOf(game));
        // ponytail: the countdown uses this window's DPI; on a mixed-DPI setup it may sit off centre on the game's monitor
        var monitor = new Rect(m.X / dpi.DpiScaleX, m.Y / dpi.DpiScaleY, m.Width / dpi.DpiScaleX, m.Height / dpi.DpiScaleY);
        var state = WindowState;
        _taking = true;
        WindowState = WindowState.Minimized;
        GameWindow.Activate();
        (Core.Domain.Image? Picture, PixelRect Area) shot;
        try
        {
            await CountdownWindow.Run(monitor, _s.Overlay.ExcludeFromCapture);
            shot = await TakeShot();
        }
        finally
        {
            _taking = false;
            WindowState = state;
            Activate();
        }
        if (shot.Picture is not { } picture)
        {
            say("화면을 찍지 못했습니다. 게임 창이 보이는 상태에서 다시 찍으세요.");
            return null;
        }
        return (picture, shot.Area);
    }

    /// <summary>이 프로필에 저장: the picture becomes this profile's (file first, through a temp file; then where it lies). A file
    /// is no undo step.</summary>
    void KeepShot()
    {
        if (_pending is not var (picture, area)) return;
        int profile = _s.ActiveProfile;
        var path = ProfilePictures.PathOf(ScreenShots.Dir, profile);
        try
        {
            Directory.CreateDirectory(ScreenShots.Dir);
            var temp = path + ".tmp";
            try
            {
                Platform.Png.Save(temp, picture);
                File.Move(temp, path, overwrite: true);
            }
            finally { File.Delete(temp); }   // gone after the move; a half-written one after a failure
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _canvasNote.Text = $"화면을 저장하지 못했습니다: {ex.Message}";
            return;
        }
        _s.PictureAreas[profile] = area;
        _pending = null;
        PictureChanged();
    }

    /// <summary>기본 화면으로: this profile's picture is deleted (asked first: no undo), and it shows the 기본 화면.</summary>
    void ClearShot()
    {
        int profile = _s.ActiveProfile;
        if (MessageBox.Show(this, $"프로필 {profile + 1}의 이미지를 지우고 기본 화면으로 돌아갈까요? 되돌릴 수 없습니다.", "기본 화면으로", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        if (!ProfilePictures.Clear(ScreenShots.Dir, _s, profile))
        {
            _canvasNote.Text = "화면을 지우지 못했습니다: 이미지를 연 다른 프로그램을 닫고 다시 누르세요.";
            return;
        }
        _pending = null;
        PictureChanged();
    }

    /// <summary>A picture file changed: the canvas and previews show it, and the next undo step starts from here.</summary>
    void PictureChanged()
    {
        ResetBaseline();
        SettingsChanged?.Invoke();
        ShowCanvasShot();
        PreviewChanged();
    }
}
