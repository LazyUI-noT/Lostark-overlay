using System.Diagnostics;
using System.IO;
using GaugeOverlay.App.Services;
using GaugeOverlay.Core.Data;

namespace GaugeOverlay.App;

public partial class App
{
    /// <summary>설정 → 테마·업데이트 → 데이터 (portable-data.plan.md): 백업 내보내기 and the restart a move or a 가져오기 needs.</summary>
    sealed partial class AppSession
    {
        void WireData()
        {
            _app._settingsWindow.RestartRequested += Restart;
            _app._settingsWindow.ExportRequested += path => _ = Export(path);
        }

        // Saved first, then the new process waits for this one's lock (--updated, as after an update) and does the move at its start.
        void Restart()
        {
            try
            {
                Save(now: true);
                Process.Start(new ProcessStartInfo(Environment.ProcessPath ?? Path.Combine(_appDir, UpdateInstaller.ExeName), "--updated") { UseShellExecute = false });
                _app.Quit();
            }
            catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                Trace.WriteLine($"[data] restart: {ex}");
                _app._settingsWindow.SayData("다시 시작하지 못했습니다. GaugeOverlay를 껐다 켜면 바뀝니다.");
            }
        }

        async Task Export(string path)
        {
            try
            {
                Save(now: true);
                var (files, failed) = await Task.Run(() => Backup.Export(AppPaths.Roaming, AppPaths.Local, path, Updater.CurrentTag, DateTime.Now));
                Trace.WriteLine($"[data] backup exported to {path}: {files} files, {failed} failed");
                _app._settingsWindow.SayData(failed == 0
                    ? $"백업을 저장했습니다: 파일 {files}개."
                    : $"백업을 저장했습니다: 파일 {files}개. {failed}개는 읽지 못해 뺐습니다.");
            }
            catch (Exception ex)   // fire and forget: nothing may go unobserved, and the note must not stay on "저장하는 중"
            {
                Trace.WriteLine($"[data] backup export: {ex}");
                _app._settingsWindow.SayData("백업을 저장하지 못했습니다: " + ex.Message);
            }
        }
    }
}
