namespace GaugeOverlay.Core.Domain;

/// <summary>Fills a box with a picture at one scale (base-image.plan.md): the part of the picture to show, centred, so the
/// overflow is cut and nothing is stretched. Pure.</summary>
public static class CoverCrop
{
    /// <summary>The rect of a <paramref name="srcW"/>×<paramref name="srcH"/> picture that, scaled evenly, fills a
    /// <paramref name="dstW"/>×<paramref name="dstH"/> box. Always inside the picture, at least 1×1.</summary>
    public static PixelRect Source(int srcW, int srcH, int dstW, int dstH)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(srcW);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(srcH);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(dstW);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(dstH);
        // Compare ratios by cross-multiplying: no rounding in the decision.
        if ((long)srcW * dstH > (long)dstW * srcH)
        {
            int w = (int)Math.Clamp((long)Math.Round((double)srcH * dstW / dstH), 1, srcW);
            return new((srcW - w) / 2, 0, w, srcH);
        }
        int h = (int)Math.Clamp((long)Math.Round((double)srcW * dstH / dstW), 1, srcH);
        return new(0, (srcH - h) / 2, srcW, h);
    }
}
