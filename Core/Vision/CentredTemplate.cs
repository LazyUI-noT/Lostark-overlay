namespace GaugeOverlay.Core.Vision;

/// <summary>A template's values centred on their mean once, so a match scores each window without redoing the template's
/// side (matcher-alloc.plan.md). Scores exactly as <see cref="ImageOps.Correlate"/>: the same sums, in the same order.</summary>
internal sealed class CentredTemplate
{
    readonly double[] _centred;
    readonly double _sbb;

    CentredTemplate(double[] centred, double sbb) => (_centred, _sbb) = (centred, sbb);

    public static CentredTemplate Of(ReadOnlySpan<float> values)
    {
        double mean = 0;
        for (int i = 0; i < values.Length; i++) mean += values[i];
        mean /= values.Length;
        var centred = new double[values.Length];
        double sbb = 0;
        for (int i = 0; i < values.Length; i++) { double d = values[i] - mean; centred[i] = d; sbb += d * d; }
        return new(centred, sbb);
    }

    /// <summary>The normalised cross-correlation of <paramref name="window"/> with this template, −1..1 (0 when either is flat).</summary>
    public double Correlate(ReadOnlySpan<float> window)
    {
        if (window.Length != _centred.Length) throw new ArgumentException($"window has {window.Length} values, the template {_centred.Length}", nameof(window));
        double ma = 0;
        for (int i = 0; i < window.Length; i++) ma += window[i];
        ma /= window.Length;
        double sab = 0, saa = 0;
        for (int i = 0; i < window.Length; i++) { double da = window[i] - ma; sab += da * _centred[i]; saa += da * da; }
        return saa < 1e-6 || _sbb < 1e-6 ? 0 : sab / Math.Sqrt(saa * _sbb);
    }
}
