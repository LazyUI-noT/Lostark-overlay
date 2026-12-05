using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GaugeOverlay.App.UI;

/// <summary>Frozen WPF objects (shareable across threads, cheaper to draw); imported with <c>using static</c>.</summary>
static class UiFreeze
{
    public static T Frozen<T>(T f) where T : Freezable
    {
        f.Freeze();
        return f;
    }

    public static SolidColorBrush Frozen(Color c) => Frozen(new SolidColorBrush(c));

    /// <summary>A frozen bitmap of <paramref name="img"/>: Bgr32 (alpha ignored) unless <paramref name="alpha"/>.</summary>
    public static BitmapSource ToBitmap(this Core.Domain.Image img, bool alpha = false) =>
        Frozen(BitmapSource.Create(img.Width, img.Height, 96, 96, alpha ? PixelFormats.Bgra32 : PixelFormats.Bgr32, null, img.Bgra, img.Stride));
}
