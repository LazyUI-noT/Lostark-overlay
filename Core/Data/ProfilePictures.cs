using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.Core.Data;

/// <summary>Each profile's own picture (base-image.plan.md): <c>profile-1.png</c> … <c>profile-5.png</c> in the pictures folder
/// (<see cref="ScreenShots.Dir"/>), its area in <see cref="Settings.PictureAreas"/>. Replaces the 5 shared image slots
/// (<c>1.png</c> … <c>5.png</c>), which stay on disk, read only, for a downgrade until two minors after base-image ships.</summary>
public static class ProfilePictures
{
    public static string PathOf(string dir, int profile)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(profile);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(profile, OverlayProfile.Count);
        return Path.Combine(dir, $"profile-{profile + 1}.png");
    }

    static int SlotOf(Settings s, int profile) => Math.Clamp(s.Profiles[profile].ShotSlot, 0, OverlayProfile.Count - 1);

    static PixelRect? Sized(PixelRect? a) => a is { } r && ScreenShots.SizeOk(r.Width, r.Height) ? r : null;

    /// <summary>Copies what each profile showed (its slot's file and area) to its own, once: a target already there is kept, the slot
    /// files are never moved. True and <see cref="Settings.PicturesMigrated"/> set only when every copy worked; an IO failure gives
    /// false with the flag unset, and the next start tries the rest (nothing done twice).</summary>
    [SettingsMigration("0.29", "one picture per profile", Pivot = "0.31")]
    public static bool Migrate(string dir, Settings s)
    {
        try
        {
            for (int i = 0; i < OverlayProfile.Count; i++)
            {
                var target = PathOf(dir, i);
                if (File.Exists(target)) continue;   // its own already: never overwritten
                if (Cleared(s, i)) { s.PictureAreas[i] = null; continue; }   // set back to 기본 화면 before the copy ran
                int slot = SlotOf(s, i);
                var source = ScreenShots.PathOf(dir, slot);
                if (File.Exists(source))
                {
                    Copy(source, target);
                    s.PictureAreas[i] = Sized(s.SlotAreas[slot]);
                }
                else s.PictureAreas[i] = null;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException) { return false; }   // a dir that can't be used too
        s.PicturesMigrated = true;
        return true;
    }

    /// <summary>The file profile <paramref name="profile"/> shows: its own, else (before <see cref="Migrate"/> ran) the slot file it
    /// used to show; null when there is none.</summary>
    public static string? ShownPath(string dir, Settings s, int profile)
    {
        var own = PathOf(dir, profile);
        if (File.Exists(own)) return own;
        if (s.PicturesMigrated || Cleared(s, profile)) return null;
        var slot = ScreenShots.PathOf(dir, SlotOf(s, profile));
        return File.Exists(slot) ? slot : null;
    }

    /// <summary>기본 화면으로: profile <paramref name="profile"/>'s picture is deleted and its area dropped, and it shows none from
    /// then on (not the old slot it showed before <see cref="Migrate"/> ran, which may keep failing). False on an IO failure,
    /// with nothing changed.</summary>
    public static bool Clear(string dir, Settings s, int profile)
    {
        try { File.Delete(PathOf(dir, profile)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
        s.PictureAreas[profile] = null;
        if (s.PicturesCleared?.Length != OverlayProfile.Count) s.PicturesCleared = [.. Enumerable.Range(0, OverlayProfile.Count).Select(i => Cleared(s, i))];
        s.PicturesCleared[profile] = true;
        return true;
    }

    static bool Cleared(Settings s, int profile) => s.PicturesCleared is { } c && profile < c.Length && c[profile];

    /// <summary>프로필 전체 복사: profile <paramref name="to"/> gets the picture and area of <paramref name="from"/> (a profile with
    /// none leaves <paramref name="to"/> with none). False on an IO failure, with the target as it was.</summary>
    public static bool CopyPicture(string dir, int from, int to, Settings s)
    {
        if (from == to) return true;
        var source = ShownPath(dir, s, from);
        var target = PathOf(dir, to);
        try
        {
            if (source is null) return Clear(dir, s, to);
            Copy(source, target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
        s.PictureAreas[to] = source == PathOf(dir, from) ? s.PictureAreas[from] : Sized(s.SlotAreas[SlotOf(s, from)]);
        return true;
    }

    /// <summary>Through a temp file, so a half-written picture never stands as the target.</summary>
    static void Copy(string source, string target)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var temp = target + ".tmp";
        try
        {
            File.Copy(source, temp, overwrite: true);
            File.Move(temp, target, overwrite: true);
        }
        finally { try { File.Delete(temp); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }
    }
}
