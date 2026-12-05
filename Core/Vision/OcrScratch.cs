using System.Collections.Concurrent;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.Core.Vision;

/// <summary>The enlarged pictures the Windows OCR reads (game menu, 던전 panel, boss name, 파티 창 name). Each is 1–9 MB, so a new
/// one every read lands on the large object heap, which is rarely collected: about 700 MB of dead buffers piled up in a long
/// session (2026-12-02). One is kept per size: rented (taken out, so two reads never share one), written by
/// <see cref="ImageOps.Resample"/>, given back once the OCR's bitmap has copied it. Thread-safe.</summary>
public static class OcrScratch
{
    /// <summary>Sizes kept; past it all go (they change only with the game area, so a reset is rare).</summary>
    public const int MaxKept = 8;

    static readonly ConcurrentDictionary<(int W, int H), Image> Kept = new();

    /// <summary><paramref name="img"/> scaled by <paramref name="f"/>, as <see cref="ImageOps.Resample"/> gives it, into a kept
    /// picture of that size when there is one. The caller owns it until <see cref="Return"/>.</summary>
    public static Image Upscale(Image img, double f)
    {
        var whole = new PixelRect(0, 0, img.Width, img.Height);
        var (w, h) = ImageOps.ResampledSize(whole, f);
        Kept.TryRemove((w, h), out var spare);
        return ImageOps.Resample(img, whole, f, spare);
    }

    /// <summary>Gives <paramref name="big"/> back for the next read of its size. Not to be used after.</summary>
    public static void Return(Image big)
    {
        if (Kept.Count >= MaxKept) Kept.Clear();
        Kept[(big.Width, big.Height)] = big;
    }

    /// <summary>Tests: the sizes kept now.</summary>
    internal static int Count => Kept.Count;

    /// <summary>Tests: starts from none kept.</summary>
    internal static void Reset() => Kept.Clear();
}
