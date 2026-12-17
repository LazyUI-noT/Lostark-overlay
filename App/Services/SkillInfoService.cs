using System.Diagnostics;
using System.Net.Http;
using System.Windows.Threading;
using GaugeOverlay.App.Platform;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.App.Services;

/// <summary>스킬 정보's armory answers (skill-info.plan.md): one call per character when the view opens, after a
/// loading screen and on a character change (<see cref="Refresh"/>), else every <see cref="Fresh"/>. The last two different
/// builds are kept on disk for 바뀐 점. The key is
/// read from the vault per call and goes nowhere else.</summary>
public sealed class SkillInfoService(Dispatcher ui)
{
    static readonly LostArkApi Api = new(new HttpClientHandler { AllowAutoRedirect = false });   // the bearer key goes to the API host only
    public static readonly TimeSpan Fresh = TimeSpan.FromMinutes(10);
    /// <summary>Wait before retrying once when an armory answer drops a single combat stat by 160 (user, 2026-12-17).</summary>
    public static readonly TimeSpan PetRetryDelay = TimeSpan.FromSeconds(2);
    /// <summary>A refresh this soon after an answer is skipped (the view toggled on and off).</summary>
    static readonly TimeSpan MinGap = TimeSpan.FromSeconds(10);

    readonly Dictionary<string, (DateTime At, ApiBuild Build)> _cache = [];
    readonly HashSet<string> _loading = [];
    readonly HashSet<string> _petRetry = [];   // 1-shot missing-pet retry pending for this character
    readonly Dictionary<string, ApiStatus> _failed = [];
    readonly HashSet<string> _stale = [];
    readonly HashSet<string> _again = [];   // refreshed while a call was out: its answer may be from before, so one more
    readonly SkillInfoStore _store = new(SkillInfoStore.DefaultPath);
    Dictionary<string, SkillInfoHistory>? _history;   // read when first asked for
    Dictionary<string, SkillInfoHistory> History => _history ??= _store.Load();

    /// <summary>The character's last two different builds; null before its first answer.</summary>
    public SkillInfoHistory? HistoryOf(string name) => History.GetValueOrDefault(name);

    /// <summary>What the view shows for a character: its build (with when it was fetched), or a state.</summary>
    public sealed record Result(ApiBuild? Build, DateTime At, ApiStatus? Failed, bool Loading, bool NoKey);

    /// <summary>The character's build when fresh; otherwise starts a call (one per name at a time) and answers loading with the
    /// stale build if there is one, and <paramref name="done"/> runs on the UI thread when it lands. A failure is answered until
    /// <see cref="Retry"/>, so the redraws never call again. UI thread.</summary>
    public Result Get(string name, Action done)
    {
        bool has = _cache.TryGetValue(name, out var hit);
        if (has && DateTime.UtcNow - hit.At < Fresh && !_stale.Contains(name) && !_failed.ContainsKey(name)) return new(hit.Build, hit.At, null, false, false);
        if (!CredentialVault.Saved) return new(has ? hit.Build : null, hit.At, null, false, true);
        if (_failed.TryGetValue(name, out var failed)) return new(has ? hit.Build : null, hit.At, failed, false, false);
        if (_petRetry.Contains(name)) return new(has ? hit.Build : null, hit.At, null, true, false);
        if (_loading.Add(name)) _ = Fetch(name, done);
        return new(has ? hit.Build : null, hit.At, null, true, false);
    }

    async Task Fetch(string name, Action done, bool isRetry = false)
    {
        ApiStatus status = ApiStatus.연결;
        ApiBuild? build = null;
        try
        {
            if (ApiKey.Clean(CredentialVault.Read()) is { } key)
                (status, build) = await Api.BuildAsync(key, name, CancellationToken.None).ConfigureAwait(false);
            else status = ApiStatus.키오류;
        }
        catch (Exception e) { Trace.WriteLine($"[skillinfo] lookup failed: {e.GetType().Name}"); }   // the type only: a message could carry request details
        _ = ui.BeginInvoke(() =>
        {
            _loading.Remove(name);
            _stale.Remove(name);
            bool again = _again.Remove(name);
            if (status == ApiStatus.정상 && build is not null)
            {
                var snap = TrySnap(build);
                if (!isRetry && snap is not null && SkillInfoChange.MissingPet(HistoryOf(name)?.Current, snap))
                {
                    Trace.WriteLine("[skillinfo] missing-pet (-160) held for retry");
                    SchedulePetRetry(name, done);
                    return;
                }
                _cache[name] = (DateTime.UtcNow, build);
                _failed.Remove(name);
                if (snap is not null) Remember(name, snap);
            }
            else _failed[name] = status == ApiStatus.정상 ? ApiStatus.연결 : status;
            if (again)
            {
                _failed.Remove(name);
                if (_cache.ContainsKey(name)) _stale.Add(name);
            }
            Trace.WriteLine($"[skillinfo] lookup {status}: {build?.Skills.Count ?? 0} skills");
            done();
        });
    }

    void SchedulePetRetry(string name, Action done)
    {
        if (!_petRetry.Add(name)) return;
        var timer = new DispatcherTimer(DispatcherPriority.Normal, ui) { Interval = PetRetryDelay };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            _petRetry.Remove(name);
            if (_loading.Add(name)) _ = Fetch(name, done, isRetry: true);
        };
        timer.Start();
    }

    static SkillInfoSnapshot? TrySnap(ApiBuild build)
    {
        try
        {
            var infos = SkillInfoCalc.All(build, StaggerTable.Shipped, AdenCooldownTable.Shipped);
            return SkillInfoChange.Snap(build, infos, DateTime.UtcNow);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Trace.WriteLine($"[skillinfo] history failed: {e.GetType().Name}");
            return null;
        }
    }

    /// <summary>Adds the answer to the character's history; an odd one that can't be worked out is logged and left out.</summary>
    void Remember(string name, SkillInfoSnapshot snap)
    {
        try
        {
            History[name] = SkillInfoChange.Advance(HistoryOf(name), snap);
            _store.Save(History);
        }
        catch (Exception e) when (e is not OutOfMemoryException) { Trace.WriteLine($"[skillinfo] history failed: {e.GetType().Name}"); }
    }

    /// <summary>The next <see cref="Get"/> asks the API again, also after a failure (the view opened, a loading screen ended, the
    /// character changed). The build there is stays shown meanwhile.</summary>
    public void Refresh(string name)
    {
        _failed.Remove(name);
        if (_loading.Contains(name)) _again.Add(name);
        else if (_cache.TryGetValue(name, out var hit) && DateTime.UtcNow - hit.At >= MinGap) _stale.Add(name);
    }
}
