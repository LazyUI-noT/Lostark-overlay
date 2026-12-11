using System.Text.Json;
using System.Text.Json.Nodes;
using GaugeOverlay.Core.Data;

namespace GaugeOverlay.Core.Domain;

/// <summary>전투 캔버스's 되돌리기 (canvas-quick-menu.plan.md 2): a history of canvas changes only (places, sizes, 배치, the
/// card's switches but its tools, quick-menu picks). A step keeps only the values its change touched, so an undo puts those back and leaves
/// what changed elsewhere since (a 버프 colour on another page) as it is.</summary>
/// <remarks>Values are compared on a canonical form of the settings: the live places and looks kept into the active profile
/// (<see cref="OverlayProfile.Keep"/>), so a step holds both the live values and the stored ones, without what an undo never
/// brings back (<see cref="Settings.KeptByUndo"/>, 신뢰한 기기, learned HP). Undone on another character or profile than the
/// step's, the live values are then put back to that one's own. The newest step keeps its state before, so a change merged
/// into it is diffed again from there, not patched on top.</remarks>
public sealed class CanvasHistory(int capacity = CanvasHistory.MaxSteps, Func<DateTime>? now = null)
{
    public const int MaxSteps = 100;

    /// <summary>Changes closer than this are one step (a held arrow key).</summary>
    public const double MergeSeconds = 0.6;

    /// <summary>One changed value; <c>Had…</c> false: the key was not there (a null value is there).</summary>
    sealed record Patch(string[] Path, bool HadBefore, JsonNode? Before, bool HadAfter, JsonNode? After);

    sealed record Step(IReadOnlyList<Patch> Patches, int Profile, string? PlaceKey, DateTime At);

    readonly Func<DateTime> _now = now ?? (() => DateTime.UtcNow);
    readonly LinkedList<Step> _undo = new();
    readonly Stack<Step> _redo = new();
    JsonObject? _openBefore;   // the newest step's state before, while changes may still join it
    bool _separate;

    public int UndoCount => _undo.Count;
    public int RedoCount => _redo.Count;

    /// <summary>The newest step may still take a change (<see cref="Amend"/>): nothing else happened since it.</summary>
    public bool CanAmend => _openBefore is not null && _undo.Count > 0;

    /// <summary>No steps either way ([Test] on or off: what they would restore has gone).</summary>
    public void Clear()
    {
        _undo.Clear();
        _redo.Clear();
        _openBefore = null;
    }

    /// <summary>The next change is a step of its own, however soon it comes, and the newest step takes nothing more (another
    /// change came between).</summary>
    public void Separate()
    {
        _separate = true;
        _openBefore = null;
    }

    /// <summary>A canvas change from <paramref name="before"/> to <paramref name="after"/>: a step, merged into the newest one
    /// within <see cref="MergeSeconds"/>. A change that changed nothing is none. True when a step was added or changed.</summary>
    public bool Record(Settings before, Settings after)
    {
        if (before.ActiveProfile != after.ActiveProfile || before.PlaceKey != after.PlaceKey) return false;   // a switch, not a canvas change
        var t = _now();
        bool merge = !_separate && _openBefore is not null && _undo.Last is { } last && (t - last.Value.At).TotalSeconds < MergeSeconds
            && last.Value.Profile == after.ActiveProfile && last.Value.PlaceKey == after.PlaceKey;
        _separate = false;
        return merge ? Regrow(after, t) : Add(before, after, t);
    }

    /// <summary>A change that belongs to the newest step (프로필 모두 적용's copy of it), whenever it comes. Without
    /// <see cref="CanAmend"/> it is none: no step of another change takes it.</summary>
    public void Amend(Settings after)
    {
        if (CanAmend) Regrow(after, _undo.Last!.Value.At);
    }

    bool Add(Settings before, Settings after, DateTime t)
    {
        var from = Compared(Canon(before));
        var patches = Diff(from, Compared(Canon(after)));
        if (patches.Count == 0) return false;
        _redo.Clear();
        _undo.AddLast(new Step(patches, after.ActiveProfile, after.PlaceKey, t));
        while (_undo.Count > capacity) _undo.RemoveFirst();
        _openBefore = from;
        return true;
    }

    /// <summary>The newest step diffed again from its state before to <paramref name="after"/>; gone when that is no change.</summary>
    bool Regrow(Settings after, DateTime t)
    {
        var last = _undo.Last!;
        var patches = Diff(_openBefore, Compared(Canon(after)));
        _redo.Clear();
        if (patches.Count == 0)
        {
            _undo.RemoveLast();
            _openBefore = null;
            return false;
        }
        last.Value = last.Value with { Patches = patches, At = t };
        return true;
    }

    /// <summary>The settings with the newest step's values put back (the rest as in <paramref name="current"/>); null with none.</summary>
    public Settings? Undo(Settings current)
    {
        if (_undo.Last is not { } last) return null;
        _undo.RemoveLast();
        _redo.Push(last.Value);
        Separate();
        return Apply(current, last.Value, back: true);
    }

    /// <summary>The settings with the step undone last done again; null with none.</summary>
    public Settings? Redo(Settings current)
    {
        if (!_redo.TryPop(out var step)) return null;
        _undo.AddLast(step);
        Separate();
        return Apply(current, step, back: false);
    }

    static JsonObject Canon(Settings s)
    {
        var c = SettingsStore.Copy(s);
        if (c.ActiveProfile >= 0 && c.ActiveProfile < c.Profiles.Count) c.Profiles[c.ActiveProfile].Keep(c.PlaceKey, c);
        return JsonSerializer.SerializeToNode(c, SettingsStore.Json)!.AsObject();
    }

    /// <summary><paramref name="canon"/> without what an undo never brings back: those make no step and are never patched.</summary>
    static JsonObject Compared(JsonObject canon)
    {
        foreach (var name in Settings.KeptByUndo) canon.Remove(name);
        if (canon[nameof(Settings.Overlay)] is JsonObject overlay)
            foreach (var name in OverlaySettings.CanvasTools) overlay.Remove(name);   // 자석, 크기 연동, 크기 조절: tools, not changes
        if (canon[nameof(Settings.Party)] is JsonObject party) party.Remove(nameof(PartySettings.TrustedDevices));
        if (canon[nameof(Settings.Raids)]?[nameof(RaidSettings.Gates)] is JsonObject gates)
            foreach (var (_, gate) in gates)
                if (gate is JsonObject g) { g.Remove(nameof(GateSettings.LearnedHp)); g.Remove(nameof(GateSettings.PendingHp)); }
        return canon;
    }

    static Settings Apply(Settings current, Step step, bool back)
    {
        var root = Canon(current);
        foreach (var p in step.Patches)
            if (back) Put(root, p.Path, p.HadBefore, p.Before);
            else Put(root, p.Path, p.HadAfter, p.After);
        var s = root.Deserialize<Settings>(SettingsStore.Json) ?? SettingsStore.Copy(current);
        bool elsewhere = step.Profile != current.ActiveProfile || step.PlaceKey != current.PlaceKey;
        if (elsewhere && s.ActiveProfile >= 0 && s.ActiveProfile < s.Profiles.Count)
            s.Profiles[s.ActiveProfile].EntryOf(s.PlaceKey).ApplyTo(s);   // the step's live values were another's: this one's own
        return s;
    }

    /// <summary>Writes <paramref name="value"/> at <paramref name="path"/>, or removes the key when it was not there
    /// (<paramref name="has"/> false). A path whose parent has gone (a profile entry removed since) is skipped.</summary>
    static void Put(JsonObject root, string[] path, bool has, JsonNode? value)
    {
        JsonNode? node = root;
        for (int i = 0; i < path.Length - 1 && node is not null; i++)
            node = node switch
            {
                JsonObject o => o[path[i]],
                JsonArray a when int.TryParse(path[i], out var n) && n < a.Count => a[n],
                _ => null,
            };
        string leaf = path[^1];
        switch (node)
        {
            case JsonObject o when !has: o.Remove(leaf); break;
            case JsonObject o: o[leaf] = value?.DeepClone(); break;
            case JsonArray a when int.TryParse(leaf, out var n) && n < a.Count: a[n] = value?.DeepClone(); break;
        }
    }

    static List<Patch> Diff(JsonNode? before, JsonNode? after)
    {
        var patches = new List<Patch>();
        Walk(before, after, [], patches);
        return patches;
    }

    static void Walk(JsonNode? before, JsonNode? after, List<string> path, List<Patch> patches)
    {
        if (JsonNode.DeepEquals(before, after)) return;
        switch (before, after)
        {
            case (JsonObject b, JsonObject a):
                foreach (var key in b.Select(kv => kv.Key).Union(a.Select(kv => kv.Key)))
                {
                    path.Add(key);
                    bool hadB = b.ContainsKey(key), hadA = a.ContainsKey(key);
                    if (hadB && hadA) Walk(b[key], a[key], path, patches);
                    else patches.Add(new([.. path], hadB, hadB ? b[key]?.DeepClone() : null, hadA, hadA ? a[key]?.DeepClone() : null));
                    path.RemoveAt(path.Count - 1);
                }
                break;
            case (JsonArray b, JsonArray a) when b.Count == a.Count:
                for (int i = 0; i < b.Count; i++)
                {
                    path.Add(i.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    Walk(b[i], a[i], path, patches);
                    path.RemoveAt(path.Count - 1);
                }
                break;
            default:
                patches.Add(new([.. path], true, before?.DeepClone(), true, after?.DeepClone()));
                break;
        }
    }
}
