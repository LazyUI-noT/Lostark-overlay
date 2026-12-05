using System.Text.Json;
using GaugeOverlay.Core.Data;

namespace GaugeOverlay.Core.Domain;

/// <summary>프로필 전체 복사 and 되돌리기; 복사 of windows is <c>Settings.WindowCopy.cs</c>.</summary>
public sealed partial class Settings
{
    static byte[] Bytes<T>(T value) => JsonSerializer.SerializeToUtf8Bytes(value, SettingsStore.Json);
    static T? Read<T>(byte[] bytes) => JsonSerializer.Deserialize<T>(bytes, SettingsStore.Json);

    static string GaugeKeyOf(string classKey)
    {
        var parts = classKey.Split(" · ", 2);
        return GaugeBar.Key(parts[0], parts.Length > 1 ? parts[1] : "");
    }

    /// <summary>프로필 전체: <see cref="CopyProfile(int, int)"/>, with what <see cref="UndoCopy"/> needs; null when it can't run.</summary>
    public CopyUndo? CopyWholeProfile(int from, int to)
    {
        if (WindowCopy.RefusalWhole(from, to, Profiles.Count) is not null) return null;
        if (to == ActiveProfile) KeepLive(Profiles[to]);
        var undo = new CopyUndo(to, Bytes(Profiles[to]));
        return CopyProfile(from, to) ? undo : null;
    }

    static void TakeLookKeepingSpot(ProfileEntry e, LookGroup look, Settings from)
    {
        // 암수 and 단심 hold their window's spot and size: the entry's own stays (the source's never gets in with a first look).
        var (amsu, judgment) = (e.Amsu is { } a ? WindowPlace.Of(a) : new(), e.Judgment is { } j ? WindowPlace.Of(j) : new());
        e.TakeLook(look, from);
        if (look == LookGroup.암수) amsu.To(e.Amsu!);
        if (look == LookGroup.단심) judgment.To(e.Judgment!);
    }

    /// <summary>Puts back the whole target profile of a 복사 (edits made in it since go too), and shows it at
    /// once when that profile is the active one, and puts each 직업각인 the 복사 turned 개별 back on following 기본. False when the
    /// profile is gone.</summary>
    public bool UndoCopy(CopyUndo u)
    {
        if (u.Profile < 0 || u.Profile >= Profiles.Count) return false;
        Profiles[u.Profile] = Read<OverlayProfile>(u.Before)!;
        // One for all profiles: an edit made to such an entry since goes too, but following 기본 it showed nowhere anyway, and
        // a bare entry put back makes a later 개별 start from 기본 as it is then.
        foreach (var (key, entry) in u.Followed ?? [])
            if (entry is null) Classes.Remove(key);
            else Classes[key] = Read<ClassSettings>(entry)!;
        if (u.Profile == ActiveProfile) PutOn(Profiles[u.Profile]);
        return true;
    }
}
