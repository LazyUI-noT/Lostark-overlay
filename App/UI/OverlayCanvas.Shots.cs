using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GaugeOverlay.App.Platform;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.App.UI;

/// <summary>The picture under the overlays: a profile's screenshot (<see cref="ProfilePictures"/>), one waiting to be saved, or
/// the 기본 화면 (<see cref="BaseScene"/>, base-image.plan.md). A picture of the screen's shape lies where it was on screen; any
/// other is cropped to the screen.</summary>
public sealed partial class OverlayCanvas
{
    // UI thread only (not synchronised): Compose and Asset run there
    static readonly Dictionary<string, BitmapSource> BaseAssets = [];
    static (string Key, BitmapSource Picture)? _baseScene;   // the last one composed: a preview rebuild reuses it

    /// <summary>The primary monitor (the canvas's screen, <see cref="_screen"/>) and, while the game runs on it and isn't
    /// minimised, the game's client rect (physical px). A game on another monitor counts as closed here.</summary>
    internal static (PixelRect Monitor, PixelRect? Client) GameScreen()
    {
        var b = System.Windows.Forms.Screen.PrimaryScreen!.Bounds;
        var primary = new PixelRect(b.X, b.Y, b.Width, b.Height);
        if (GameWindow.Find() is var game && game != 0 && GameWindow.MonitorBounds(GameWindow.MonitorOf(game)) == primary)
            return (primary, GameWindow.ClientRect(game));
        return (primary, null);
    }

    /// <summary>The 기본 화면 for <paramref name="s"/> over the whole screen: the background cropped to the game area (black
    /// outside it) and the HUD pieces where the game draws them. Returns the layout, for its note.</summary>
    public BaseSceneLayout ShowBaseScene(Settings s)
    {
        var (monitor, client) = GameScreen();
        PixelRect? local = client is { } c ? c with { X = c.X - monitor.X, Y = c.Y - monitor.Y } : null;
        var layout = BaseScene.From(s, monitor with { X = 0, Y = 0 }, local);
        ShowPicture(Compose(layout, monitor.Width, monitor.Height), null);
        return layout;
    }

    /// <summary>One bitmap of the scene at the monitor's pixel size, cached by what it shows.</summary>
    static BitmapSource Compose(BaseSceneLayout layout, int width, int height)
    {
        string key = $"{width}×{height}|{layout.Game}|{string.Join(';', layout.Pieces.Select(p => p.Dest))}";
        if (_baseScene is var (k, cached) && k == key) return cached;
        static Rect R(int x, int y, int w, int h) => new(x, y, w, h);
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(Brushes.Black, null, R(0, 0, width, height));
            var back = Asset("background.jpg");
            var g = layout.Game;
            var crop = CoverCrop.Source(back.PixelWidth, back.PixelHeight, g.Width, g.Height);
            dc.DrawImage(new CroppedBitmap(back, new Int32Rect(crop.X, crop.Y, crop.Width, crop.Height)), R(g.X, g.Y, g.Width, g.Height));
            foreach (var p in layout.Pieces)
                dc.DrawImage(Asset(BasePieces.Of(p.Piece).Asset), R(p.Dest.X, p.Dest.Y, p.Dest.Width, p.Dest.Height));
        }
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        _baseScene = (key, bitmap);
        return bitmap;
    }

    static BitmapSource Asset(string name)
    {
        if (BaseAssets.TryGetValue(name, out var cached)) return cached;
        var image = new BitmapImage();
        image.BeginInit();
        (image.UriSource, image.CacheOption) = (new Uri($"pack://application:,,,/Assets/base/{name}"), BitmapCacheOption.OnLoad);
        image.EndInit();
        image.Freeze();
        return BaseAssets[name] = image;
    }

    /// <summary>One colour under the overlays, no picture (설정 → 미리보기 배경화면).</summary>
    public void ShowColour(Color colour)
    {
        _shot.Source = null;
        var brush = new SolidColorBrush(colour);
        Background = brush;
        if (_frame is not null) _frame.Fill = brush;   // the scene's game backdrop lies over the canvas background
    }

    /// <summary>Over the screen area it shows (physical pixels → DIP), or over the whole screen.</summary>
    public void ShowPicture(BitmapSource picture, PixelRect? area)
    {
        _shot.Source = picture;
        var dpi = VisualTreeHelper.GetDpi(this);
        var r = area is { } a ? new Rect(a.X / dpi.DpiScaleX - _screen.Left, a.Y / dpi.DpiScaleY - _screen.Top, a.Width / dpi.DpiScaleX, a.Height / dpi.DpiScaleY)
            : new Rect(0, 0, _screen.Width, _screen.Height);
        (_shot.Width, _shot.Height) = (r.Width, r.Height);
        Canvas.SetLeft(_shot, r.X);
        Canvas.SetTop(_shot, r.Y);
    }

    /// <summary>The picture in <paramref name="uri"/>, read at once (the file isn't locked, so 덮어쓰기 can replace it);
    /// null when it can't be read or is too big (checked before the pixels are decoded).</summary>
    public static BitmapSource? Decode(Uri uri)
    {
        try
        {
            var frame = BitmapDecoder.Create(uri, BitmapCreateOptions.IgnoreImageCache | BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
            if (!ScreenShots.SizeOk(frame.PixelWidth, frame.PixelHeight)) return null;
            var image = new BitmapImage();
            image.BeginInit();
            (image.UriSource, image.CacheOption, image.CreateOptions) = (uri, BitmapCacheOption.OnLoad, BitmapCreateOptions.IgnoreImageCache);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)   // WIC also throws COMException, OverflowException, … on a damaged file
        {
            return null;
        }
    }
}
