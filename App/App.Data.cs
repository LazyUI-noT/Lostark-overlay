using System.Diagnostics;
using System.IO;
using System.Windows;
using GaugeOverlay.App.Platform;
using GaugeOverlay.Core.Data;

namespace GaugeOverlay.App;

/// <summary>Where the data lives (portable-data.plan.md): the zip copy's portable folder beside the exe, and a 백업 가져오기 left
/// for this start. Both act before anything loads the files.</summary>
public partial class App
{
    static string ExeDir => Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;

    /// <summary>The single-instance lock, taken early when a portable move waits: the move must not run while the copy that asked
    /// for it is still saving on its way out (it restarts with --updated). <see cref="AcquireSingleInstance"/> keeps it.</summary>
    static Mutex? _earlyLock;

    /// <summary>From the static constructor, like the Store copy's folders (the stores read AppPaths once, some before OnStartup):
    /// finishes a pending move under the lock, then uses the folder when its files are whole (<see cref="PortableData.Choose"/>).
    /// Never with the dev switch (replays) or in the Store copy. A failure is said and the start goes on in AppData.</summary>
    static void UsePortableFolder()
    {
        if (AppPaths.DataDir is not null) return;
        try
        {
            if (PortableData.Pending(ExeDir) && TakeEarlyLock() &&
                PortableData.Finish(ExeDir, AppPaths.ZipRoaming, AppPaths.ZipLocal, DateTime.Now) is { } done)
            {
                Trace.WriteLine($"[data] portable move {done.Moved}: {done.Copied} copied, {done.Failed} failed");
                if (done.Failed > 0)
                    MessageBox.Show(done.Moved == "in"
                            ? $"설정과 기록을 exe 폴더로 옮기지 못했습니다: 파일 {done.Failed}개를 복사하지 못했습니다. 이번에는 AppData를 쓰고, 다음에 켤 때 다시 옮깁니다."
                            : $"설정과 기록을 AppData로 되돌리지 못했습니다: 파일 {done.Failed}개를 처리하지 못했습니다. 이번에는 data 폴더를 쓰고, 다음에 켤 때 다시 되돌립니다.",
                        "GaugeOverlay", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            if (PortableData.Choose(ExeDir) is { } dir) AppPaths.UsePortable(dir);
        }
        catch (Exception ex)
        {
            // Before OnUnhandled is hooked: an escape here would end the app before any window. AppData it is, this time.
            Trace.WriteLine($"[data] portable folder: {ex}");
        }
    }

    /// <summary>The single-instance lock, taken early for a pending move. Waits for the old copy only after an update or a
    /// data restart (--updated); a plain second start gives up at once. Also runs for --demo and the dev modes, which take the
    /// same lock later anyway.</summary>
    static bool TakeEarlyLock()
    {
        var mutex = new Mutex(true, AppPaths.InstanceName(null), out bool created);
        if (!created)
        {
            var wait = Environment.GetCommandLineArgs().Contains("--updated") ? UpdateHandover : TimeSpan.Zero;
            try { created = mutex.WaitOne(wait); }
            catch (AbandonedMutexException) { created = true; }
        }
        if (created) _earlyLock = mutex; else mutex.Dispose();   // another copy runs: the move waits for a start that gets the lock
        return created;
    }

    /// <summary>After the single-instance lock, before settings load: a 백업 가져오기 left for this start. Never stops the start:
    /// whatever fails is said, the file set aside, and the app starts with what is there.</summary>
    static void ApplyPendingImport()
    {
        var pending = Path.Combine(AppPaths.Machine, Backup.PendingName);
        try
        {
            if (!File.Exists(pending)) return;
            if (Backup.Check(pending) is { } why) { SetAside(pending, why); return; }
            var (copied, failed) = Backup.Apply(pending, AppPaths.Roaming, AppPaths.Local, DateTime.Now);
            Trace.WriteLine($"[data] backup imported: {copied} written, {failed} failed");
            if (failed > 0) { SetAside(pending, $"파일 {failed}개를 쓰지 못해 설정은 그대로 두었습니다."); return; }
            File.Delete(pending);
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[data] backup import: {ex}");
            SetAside(pending, ex.Message);
        }
    }

    /// <summary>A 가져오기 that failed is kept, renamed so it isn't tried at every start, and said.</summary>
    static void SetAside(string pending, string why)
    {
        var aside = Path.Combine(Path.GetDirectoryName(pending)!, $"import.failed-{DateTime.Now:yyyyMMdd-HHmmss}.zip");
        try { File.Move(pending, aside, overwrite: true); }
        catch (Exception ex) { Trace.WriteLine($"[data] set aside: {ex.Message}"); aside = pending; }
        MessageBox.Show($"백업을 가져오지 못했습니다: {why}\n\n백업 파일: {aside}", "GaugeOverlay", MessageBoxButton.OK, MessageBoxImage.Warning);
    }
}
