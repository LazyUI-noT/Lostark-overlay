namespace GaugeOverlay.Core.Domain;

/// <summary>One step of 리소스 검사's graph: the CPU over the seconds since the step before (of one core, as the table), each row's
/// CPU by id, and the GPU read then (null: 측정할 수 없음).</summary>
public sealed record ResourcePoint(double T, double Total, IReadOnlyDictionary<string, double> Rows, double? Gpu);

/// <summary>A band of the 부분별 CPU graph: a row id (or <see cref="ResourceHistory.Rest"/>) and its title.</summary>
public sealed record ResourceBand(string Id, string Title);

/// <summary>리소스 검사's graph (user, 2026-12-06): the check's running totals turned into one point per sample, the last
/// <see cref="Keep"/> seconds kept in memory while the check is on (never written or sent).</summary>
public sealed class ResourceHistory
{
    /// <summary>The ranges the graph offers, in seconds: 30초, 1분, 5분, 10분 (user 2026-12-08: 10초 out, 10분 in).</summary>
    public static readonly IReadOnlyList<double> Ranges = [30, 60, 300, 600];

    public const double Keep = 600;
    public const string Rest = "rest";
    const string RestTitle = "그 밖";

    readonly List<ResourcePoint> _points = [];
    readonly Dictionary<string, string> _titles = [];
    (double T, Dictionary<string, double> Parts, double Cpu)? _last;

    public IReadOnlyList<ResourcePoint> Points => _points;

    /// <summary>A sample of the running totals (as <see cref="ResourceCheck.Build"/> takes them) at <paramref name="t"/> seconds;
    /// the first only sets the start. A sample not after the last is ignored.</summary>
    public void Add(double t, IReadOnlyDictionary<string, double> parts, double processCpu, int cores, double? gpu)
    {
        if (_last is { } prev)
        {
            if (t <= prev.T) return;
            var delta = parts.ToDictionary(p => p.Key, p => Math.Max(0, p.Value - prev.Parts.GetValueOrDefault(p.Key)));
            var report = ResourceCheck.Build(delta, Math.Max(0, processCpu - prev.Cpu), t - prev.T, cores);
            foreach (var row in report.Rows) _titles[row.Id] = row.Title;
            _points.Add(new(t, report.Total, report.Rows.Where(r => r.Ran).ToDictionary(r => r.Id, r => r.Percent), gpu));
            _points.RemoveAll(p => p.T < t - Keep);
        }
        _last = (t, new Dictionary<string, double>(parts), processCpu);
    }

    /// <summary>The graph's scale top for <paramref name="max"/>: the next of 1, 1.5, 2, 2.5, 3, 4, 5, 6, 8 × 10ⁿ at or above it, at least 1.</summary>
    public static double NiceTop(double max)
    {
        if (!(max > 1)) return 1;
        double tens = Math.Pow(10, Math.Floor(Math.Log10(max)));
        foreach (double step in new[] { 1, 1.5, 2, 2.5, 3, 4, 5, 6, 8, 10 })
            if (max <= step * tens + 1e-9) return step * tens;
        return 10 * tens;
    }

    /// <summary>The points of the last <paramref name="range"/> seconds.</summary>
    public IReadOnlyList<ResourcePoint> In(double range) =>
        _points.Count == 0 ? [] : [.. _points.Where(p => p.T >= _points[^1].T - range)];

    /// <summary>The 부분별 graph's bands, bottom first: the <paramref name="max"/> rows highest on average over the points, then
    /// <see cref="Rest"/> when other rows ran too.</summary>
    public IReadOnlyList<ResourceBand> Bands(IReadOnlyList<ResourcePoint> points, int max)
    {
        var averages = points.SelectMany(p => p.Rows).GroupBy(r => r.Key).Select(g => (Id: g.Key, Avg: g.Sum(r => r.Value) / points.Count))
            .Where(x => x.Avg > 0).OrderByDescending(x => x.Avg).ThenBy(x => x.Id, StringComparer.Ordinal).ToList();
        var bands = averages.Take(max).Select(x => new ResourceBand(x.Id, _titles.GetValueOrDefault(x.Id, x.Id))).ToList();
        if (averages.Count > max) bands.Add(new(Rest, RestTitle));
        return bands;
    }

    /// <summary>A point's value in a band (<see cref="Rest"/>: every row not in <paramref name="bands"/>).</summary>
    public static double ValueOf(ResourcePoint p, ResourceBand band, IReadOnlyList<ResourceBand> bands) =>
        band.Id == Rest ? p.Rows.Where(r => bands.All(b => b.Id != r.Key)).Sum(r => r.Value) : p.Rows.GetValueOrDefault(band.Id);
}
