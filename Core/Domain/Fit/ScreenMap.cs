namespace GaugeOverlay.Core.Domain;

/// <summary>A screenshot stretched over the screen area it shows (<c>area</c>, physical pixels). Only an image of the area's shape links; any other is a backdrop.</summary>
public static class ScreenMap
{
    /// <summary>How far the shapes may differ (a cropped or other-monitor image differs by far more).</summary>
    const double ShapeTolerance = 0.01;

    public static bool Linked(int imageW, int imageH, PixelRect area) =>
        imageW > 0 && imageH > 0 && area.Width > 0 && area.Height > 0
        && Math.Abs((double)imageW / imageH - (double)area.Width / area.Height) <= ShapeTolerance;
}
