using System.Diagnostics;
using System.IO;
using System.Windows;
using GaugeOverlay.App.Platform;
using GaugeOverlay.Core.Data;

namespace GaugeOverlay.App;

/// <summary>The Microsoft Store copy (user-trust.plan.md): its own data folders, and once, the zip copy's files.</summary>
public partial class App
{
    /// <summary>First thing at start: the stores read AppPaths once and keep the path.</summary>
    static void UsePackageFolders()
    {
        var (roaming, local) = PackageIdentity.Folders();
        AppPaths.UsePackage(roaming, local);
    }

    /// <summary>After the single-instance lock (so the zip copy isn't running) and before settings load: asks once whether
    /// to bring the zip copy's settings and records along. 아니요 starts fresh; the copy then saves its own and never asks again.</summary>
    static void OfferImport()
    {
        if (!DataImport.ShouldOffer(AppPaths.Roaming, AppPaths.ZipRoaming)) return;
        var answer = MessageBox.Show(
            "zip으로 받은 GaugeOverlay의 설정과 기록이 이 PC에 있습니다. 가져올까요?\n\n가져오지 않으면 처음 상태로 시작합니다. 이 질문은 처음 한 번만 나옵니다.",
            "GaugeOverlay", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;
        // Never stops the start: whatever goes wrong, the app starts with what was copied (settings.json last, so an import
        // that stopped early is offered again at the next start).
        try
        {
            var (copied, failed) = DataImport.Import(AppPaths.ZipRoaming, AppPaths.Roaming, AppPaths.ZipLocal, AppPaths.Local);
            Trace.WriteLine($"[store] imported {copied} files from the zip copy, {failed} failed");
            if (failed > 0)
                MessageBox.Show($"가져오기 일부 실패: 파일 {failed}개를 가져오지 못했습니다. 다음에 켤 때 나머지를 가져올지 다시 묻습니다.", "GaugeOverlay",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[store] import: {ex}");
        }
    }
}
