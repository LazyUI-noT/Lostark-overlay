using System.Diagnostics;
using System.Runtime.InteropServices.WindowsRuntime;
using GaugeOverlay.Core.Domain;
using GaugeOverlay.Core.Vision;
using Windows.Graphics.Imaging;

namespace GaugeOverlay.App.Services;

/// <summary>My name off my party panel's first slot (prep-character.plan.md step 2): while the app asks for it
/// (<see cref="WantPanelName"/>: the meter waits at --:-- and no name is known this stay), the strip <see cref="PanelName.Area"/>
/// places is cut from the panel read's own capture and read with the shared Windows OCR, at most <see cref="MaxNameReads"/>
/// times a stay. The app snaps the lines to a 숙제 name.</summary>
public sealed partial class Engine
{
    const int MaxNameReads = 10;

    /// <summary>Set by the app while the prep line wants my name; the stay ending (<see cref="ResetPartyPanel"/>) clears the count.</summary>
    public volatile bool WantPanelName;

    /// <summary>The OCR lines of my name strip (thread pool).</summary>
    public event Action<IReadOnlyList<string>>? PanelNameRead;

    int _nameBusy, _nameReads;

    /// <summary>After a fresh panel read: starts the name OCR on <paramref name="img"/> (captured at <paramref name="area"/> of the
    /// game area) when it is wanted and the layout shows names.</summary>
    void StartPanelName(PartyPanel? panel, Image img, PixelRect area, int gen)
    {
        if (!WantPanelName || PanelNameRead is null || panel is null or { Stale: true } || Volatile.Read(ref _nameReads) >= MaxNameReads
            || PanelName.Area(panel) is not { } strip) return;
        var cut = new PixelRect(strip.X - area.X, strip.Y - area.Y, strip.Width, strip.Height);
        if (cut.X < 0 || cut.Y < 0 || cut.Right > img.Width || cut.Bottom > img.Height) return;
        if (Interlocked.CompareExchange(ref _nameBusy, 1, 0) != 0) return;
        Interlocked.Increment(ref _nameReads);
        var name = ImageOps.Crop(img, cut);
        _ = Task.Run(() => ReadPanelName(name, gen));
    }

    /// <param name="gen">The stay it was captured in: a read landing after the stay ended names nobody.</param>
    async Task ReadPanelName(Image strip, int gen)
    {
        long t0 = Stopwatch.GetTimestamp();
        try
        {
            if (Ocr.Value is null) return;
            var big = OcrScratch.Upscale(strip, 2);   // small Hangul reads far better at 2×
            using var bmp = SoftwareBitmap.CreateCopyFromBuffer(big.Bgra.AsBuffer(), BitmapPixelFormat.Bgra8, big.Width, big.Height, BitmapAlphaMode.Premultiplied);
            OcrScratch.Return(big);   // CreateCopyFromBuffer copied it
            var lines = await RecognizeLines(bmp, "OCR 파티 이름");
            if (gen != Volatile.Read(ref _panelGen)) return;
            Trace.WriteLine($"[party] name strip read: {lines.Count} line(s)");   // not the text: a character name
            PanelNameRead?.Invoke(lines);
        }
        catch (Exception ex)
        {
            var e = ex.GetBaseException();
            Trace.WriteLine($"[party] name OCR failed: {e.GetType().Name} {e.Message}");
        }
        finally { Volatile.Write(ref _nameBusy, 0); Perf.Add("파티 이름 (Windows OCR)", Stopwatch.GetTimestamp() - t0); }
    }
}
