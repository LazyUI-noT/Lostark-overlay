using System.Diagnostics;

namespace GaugeOverlay.Core.Domain;

/// <summary>Where one read's areas sit in a step's capture: <see cref="Count"/> areas from <see cref="At"/> (0: not read this
/// step). Got from <see cref="CapturePlan"/> only, so a read can't name another read's picture.</summary>
public readonly record struct Shot
{
    internal Shot(int at, int count) => (At, Count) = (at, count);
    public int At { get; }
    public int Count { get; }
    public static readonly Shot None = default;
    public bool Taken => Count > 0;
}

/// <summary>One read step's areas and their pictures (Engine.Step, ecc-audit fix 8): each read adds its areas and keeps the
/// <see cref="Shot"/> it gets, then reads its picture through it after the capture. One plan is reused each step (no
/// per-step lists); <see cref="Rects"/> and <see cref="Images"/> go to the capture source as they are.</summary>
public sealed class CapturePlan
{
    public List<PixelRect> Rects { get; } = new(32);
    public List<Image> Images { get; } = new(32);

    public Shot Add(PixelRect? area)
    {
        if (area is not { } r) return new(Rects.Count, 0);
        Rects.Add(r);
        return new(Rects.Count - 1, 1);
    }

    /// <summary>One area per item, in order, as one shot (pass a static lambda: nothing allocated per step).</summary>
    public Shot AddEach<T>(IReadOnlyList<T> items, Func<T, PixelRect> area) => AddEach(items, area, static (f, item) => f(item));

    /// <inheritdoc cref="AddEach{T}(IReadOnlyList{T}, Func{T, PixelRect})"/>
    public Shot AddEach<T, TState>(IReadOnlyList<T> items, TState state, Func<TState, T, PixelRect> area)
    {
        int at = Rects.Count;
        for (int i = 0; i < items.Count; i++) Rects.Add(area(state, items[i]));
        return new(at, items.Count);
    }

    /// <summary>Both areas or neither (a panel read only with its corner).</summary>
    public Shot AddPair(PixelRect? first, PixelRect? second)
    {
        if (first is not { } a || second is not { } b) return new(Rects.Count, 0);
        Rects.Add(a);
        Rects.Add(b);
        return new(Rects.Count - 2, 2);
    }

    /// <summary>The shot's first picture, or null when it isn't read this step.</summary>
    public Image? this[Shot shot] => shot.Taken ? Get(shot) : null;

    public Image Get(Shot shot, int i = 0) => Images[Index(shot, i)];

    public PixelRect Area(Shot shot, int i = 0) => Rects[Index(shot, i)];

    static int Index(Shot shot, int i)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(i);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(i, shot.Count);
        return shot.At + i;
    }

    /// <summary>Checked before the capture: one picture per area.</summary>
    [Conditional("DEBUG")]
    public void AssertFilled() => Debug.Assert(Images.Count == Rects.Count, "one picture per area");

    public void Clear()
    {
        Rects.Clear();
        Images.Clear();
    }
}
