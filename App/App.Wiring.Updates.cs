using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using GaugeOverlay.App.Services;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.App;

public partial class App
{
    /// <summary>업데이트: checked, installed, and what changed shown once.</summary>
    sealed partial class AppSession
    {
        readonly string _appDir = Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;
        readonly Updater _updater = new();

        void StartUpdates()
        {
            if (Platform.PackageIdentity.IsPackaged) return;   // the Store copy updates through the Store only (user-trust.plan.md)
            // 업데이트: checked once per start and installed straight away (user, 2026-10-29); 설정's button does the same by hand.
            UpdateInstaller.Cleanup(_appDir, Updater.UpdateDir);   // what the last update left (the old exe and Profiles)
            _app._owned.Add(_updater);
            _app._settingsWindow.UpdateRequested += async release => await Install(release);
            _app._settingsWindow.CheckRequested += async () =>
            {
                try
                {
                    var (ok, newer) = await _updater.CheckAsync(_settings.Updates.Channel);
                    _app._settingsWindow.SetCheckResult(ok, newer);
                }
                catch (Exception ex) { Trace.WriteLine($"[update] check: {ex}"); _app._settingsWindow.SetCheckResult(false, null); }
            };
            if (_settings.Updates.Check) _ = CheckForUpdate();
            ShowWhatsNew();
        }

        // Download, verify, swap and restart into the new version. Nothing may escape it, or the app goes down mid-update.
        async Task Install(Release release)
        {
            try
            {
                _app._settingsWindow.SetUpdateBusy(true);
                if (UpdateCheck.IsDowngrade(release, Updater.CurrentTag)) BackUpSettings(release.Tag);
                if (await _updater.InstallAsync(release, _appDir) is { } why) { _app._settingsWindow.SetUpdateBusy(false); _app.Tell(NoticeTopic.App, why, kind: NoticeKind.Problem); return; }
                (_settings.Updates.WhatsNewTag, _settings.Updates.WhatsNew) = (release.Tag, UpdateCheck.PlainNotes(release.Notes));   // shown once by the new version
                Save(now: true);
                Process.Start(new ProcessStartInfo(Path.Combine(_appDir, UpdateInstaller.ExeName), "--updated") { UseShellExecute = false });
                _app.Quit();
            }
            catch (Exception ex)
            {
                // Installed or not, this version keeps running (its exe was only renamed); a restart picks up whatever is in place.
                Trace.WriteLine($"[update] failed: {ex}");
                _app._settingsWindow.SetUpdateBusy(false);
                MessageBox.Show($"업데이트를 마치지 못했습니다. GaugeOverlay를 다시 실행하세요.\n\n{ex.Message}", "GaugeOverlay 업데이트",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        // Back to an older (stable) version: it may not read what this one saved, so the file is kept beside it as it is
        // ("settings.before-v0.15.3.json"). The older version then opens settings.json as far as it understands it.
        void BackUpSettings(string tag)
        {
            try
            {
                Save(now: true);
                File.Copy(SettingsStore.DefaultPath, Path.Combine(Path.GetDirectoryName(SettingsStore.DefaultPath)!, $"settings.before-{tag}.json"), overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Trace.WriteLine($"[update] settings backup: {ex.Message}"); }
        }

        // The first start after an update: 설정 opens again, as it was when the update was started from it (user, 2026-10-13),
        // with what changed over it, once. The notes are dropped if this isn't the version that was installed.
        void ShowWhatsNew()
        {
            var (tag, notes) = (_settings.Updates.WhatsNewTag, _settings.Updates.WhatsNew);
            if (tag.Length == 0) return;
            (_settings.Updates.WhatsNewTag, _settings.Updates.WhatsNew) = ("", "");
            Save(now: true);
            bool installed = tag == Updater.CurrentTag;
            _app.Dispatcher.BeginInvoke(() =>
            {
                _app._settingsWindow.Show();
                _app._settingsWindow.Activate();
                if (installed)
                    MessageBox.Show(_app._settingsWindow, notes.Length > 0 ? $"{Josa.By(tag)} 업데이트했습니다.\n\n{notes}" : $"{Josa.By(tag)} 업데이트했습니다.",
                        "GaugeOverlay 업데이트", MessageBoxButton.OK, MessageBoxImage.Information);
            }, DispatcherPriority.ApplicationIdle);
        }

        async Task CheckForUpdate()
        {
            try
            {
                if ((await _updater.CheckAsync(_settings.Updates.Channel)).Newer is not { } release) return;
                _app._settingsWindow.SetUpdate(release);
                if (UpdateCheck.IsDowngrade(release, Updater.CurrentTag)) return;   // going back waits for the button
                _app.Tell(NoticeTopic.App, $"GaugeOverlay {Josa.By(release.Tag)} 업데이트하는 중입니다. 끝나면 다시 켜집니다.");
                await Install(release);
            }
            catch (Exception ex) { Trace.WriteLine($"[update] check: {ex}"); }   // never shown: the app runs on as it is
        }
    }
}
