using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;
using GaugeOverlay.Core.Vision;
using Windows.Graphics.Imaging;

namespace GaugeOverlay.App.Services;

/// <summary>The place name left of the channel box (location-read.plan.md): the label's strip is captured with the step's other
/// reads (once a second, in a dungeon, <see cref="PlaceLabel.Area"/>), read with the one Windows Korean OCR engine
/// (<see cref="OcrGate"/>, off the engine thread as the dungeon panel is) only when its pixels changed (<see cref="PlaceHash"/>), and
/// voted over several reads (<see cref="PlaceVotes"/>) so a misread never switches the name. What a settled name changes is
/// <see cref="LocationRule"/>'s: a gate hint for raid recognition (Engine.Raid), 카던's end of a stay, a log line for an unknown
/// name. Without Korean OCR the whole read does nothing; the tabs and the arrow (Engine.Presence) go on.</summary>
public sealed partial class Engine
{
    static readonly Lazy<LocationBook> Locations = new(() =>
    {
        var book = LocationData.Load(CharacterService.DefaultProfilesDir);
        if (book.Places.Count == 0) Trace.WriteLine("[place] no place list (Profiles/locations.json missing or broken): the place name is not read");
        return book;
    });

    readonly PlaceHash _placeHash = new();
    readonly object _placeLock = new();
    PlaceVotes _placeVotes = PlaceVotes.None;   // written on the pool (ReadPlace) and by Reset: under _placeLock
    volatile PlaceRead? _placeShown;            // the settled name, read by the engine thread
    TimeSpan _lastPlace = TimeSpan.MinValue;
    int _placeBusy, _placeNew, _placeGen;
    int _placeBurst;   // engine thread only (ReadPlaceLabel, PlaceReset)
    bool _placeJudged;   // the settled name's rule has acted (StepPlace): a 카던 or unknown name waits out a boss bar
    readonly HashSet<string> _unknownLogged = [];

    /// <summary>The settled place name now (null: none read yet, or left the dungeon): the place's own name, an unknown one by its
    /// text. Read by the record (Engine → App.Wiring.Records) from the UI thread.</summary>
    public string? Place => _placeShown?.Name;

    PixelRect? PlaceRect(in StepView v) =>
        PlaceLabel.Area(v, _lastPlace, Volatile.Read(ref _placeBusy) == 0 && Locations.Value.Places.Count > 0 && Ocr.Value is not null);   // no list or no Korean OCR: nothing read

    /// <summary>The label's strip of this step: unchanged pixels start nothing; a change starts <see cref="PlaceLabel.Burst"/> reads.</summary>
    void ReadPlaceLabel(Image strip, TimeSpan t)
    {
        _lastPlace = t;
        if (_placeHash.Changed(strip)) _placeBurst = PlaceLabel.Burst;
        if (_placeBurst == 0 || Interlocked.CompareExchange(ref _placeBusy, 1, 0) != 0) return;
        _placeBurst--;
        var img = strip.Copy();   // the capture buffer is reused next step
        int gen = Volatile.Read(ref _placeGen);
        _ = Task.Run(() => ReadPlace(img, gen));
    }

    async Task ReadPlace(Image img, int gen)
    {
        long t0 = Stopwatch.GetTimestamp();
        try
        {
            int factor = PlaceLabel.Factor(img.Height);
            var big = factor == 1 ? img : OcrScratch.Upscale(img, factor);
            SoftwareBitmap bmpMade;
            try { bmpMade = SoftwareBitmap.CreateCopyFromBuffer(big.Bgra.AsBuffer(), BitmapPixelFormat.Bgra8, big.Width, big.Height, BitmapAlphaMode.Premultiplied); }
            finally { if (factor != 1) OcrScratch.Return(big); }
            using var bmp = bmpMade;
            var lines = await RecognizeLines(bmp, "OCR 장소");
            if (gen != Volatile.Read(ref _placeGen)) return;   // read across a loading screen or the end of the dungeon
            var read = Locations.Value.Match(lines);
            lock (_placeLock)
            {
                if (gen != _placeGen) return;
                var was = _placeVotes.Shown;
                _placeVotes = PlaceVotes.Next(_placeVotes, read);
                if (ReferenceEquals(_placeVotes.Shown, was)) return;
                _placeShown = _placeVotes.Shown;
            }
            Volatile.Write(ref _placeNew, 1);
        }
        catch (Exception ex) { Trace.WriteLine($"[place] OCR failed: {ex.GetBaseException().GetType().Name} {ex.GetBaseException().Message}"); }
        finally { Volatile.Write(ref _placeBusy, 0); Perf.Add("장소 이름 (Windows OCR)", Stopwatch.GetTimestamp() - t0); }
    }

    /// <summary>Forget the place (a loading screen, leaving the dungeon): the next label is read afresh and votes afresh.</summary>
    void PlaceReset()
    {
        lock (_placeLock)
        {
            Interlocked.Increment(ref _placeGen);
            (_placeVotes, _placeShown, _placeBurst) = (PlaceVotes.None, null, 0);
            _placeJudged = true;
        }
        _placeHash.Reset();
    }

    /// <summary>On the engine thread, each step: what a newly settled name changes (<see cref="LocationRule"/>).</summary>
    void StepPlace(TimeSpan now)
    {
        if (Interlocked.Exchange(ref _placeNew, 0) == 1 && _placeShown is { } fresh)
        {
            _placeJudged = false;
            var q = fresh.Place;
            Trace.WriteLine($"[place] {fresh.Name}" + (q is null ? " (unknown)" : $" → {q.Kind} {q.Raid ?? "-"} {q.Gate ?? "-"}"));
        }
        if (_placeJudged || _placeShown is not { } shown) return;
        var p = shown.Place;
        bool bossUp = _presence.BossUp(now);
        if (bossUp && (p is null || p.Kind == PlaceKind.NonRaid)) return;   // judged once the bar is gone: the rules ask for no fight
        _placeJudged = true;
        if (LocationRule.EndsStay(p, bossUp) && _presence.InDungeon(now))
        {
            _presence = _presence.Outside(now);
            Trace.WriteLine($"[presence] outside (the place name {shown.Name}): left");
            Publish(now);
        }
        if (LocationRule.LogUnknown(shown, outsideCue: _channelHits > 0, bossUp) && _unknownLogged.Count < 100 && _unknownLogged.Add(LocationBook.Letters(shown.Text)))
            LogUnknownPlace(shown.Text);
    }

    /// <summary>The gate the settled name gives raid recognition when nothing else does (Engine.Raid), null for none.</summary>
    string? PlaceGateHint(TimeSpan now) => LocationRule.GateHint(_placeShown?.Place, _presence.BossUp(now), _raidRec.Gate);

    /// <summary>An unknown name, once per name: the trace, and a line in a small file the user can read later (and send with a
    /// bug report to name the place). Never worth the read: a failed write is only traced.</summary>
    static void LogUnknownPlace(string text)
    {
        Trace.WriteLine($"[place] unknown name, no fight: {text}");
        try
        {
            string file = Path.Combine(AppPaths.Local, "unknown-places.txt");
            Directory.CreateDirectory(AppPaths.Local);
            File.AppendAllText(file, $"{DateTime.Now:yyyy-MM-dd HH:mm} {text}{Environment.NewLine}");
        }
        catch (Exception e) { Trace.WriteLine($"[place] list not written: {e.Message}"); }
    }
}
