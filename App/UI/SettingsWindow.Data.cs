using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using GaugeOverlay.Core.Data;
using Microsoft.Win32;
using static GaugeOverlay.App.UI.UiBuild;

namespace GaugeOverlay.App.UI;

/// <summary>테마·업데이트 → 데이터 (portable-data.plan.md): where the files are, the zip copy's exe 폴더에 저장, 백업 내보내기 / 가져오기.</summary>
public partial class SettingsWindow
{
    /// <summary>A move or a 가져오기 is ready: save, restart, and the next start does it (App.Data.cs).</summary>
    public event Action? RestartRequested;

    /// <summary>백업 내보내기 to this file.</summary>
    public event Action<string>? ExportRequested;

    readonly TextBlock _dataNote = Note("");

    /// <summary>The result of an export or a failed restart, under the rows.</summary>
    public void SayData(string text)
    {
        _dataNote.Text = text;
        _dataNote.Visibility = Visibility.Visible;
    }

    void BuildData()
    {
        static string Exe() => Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;
        _secApp.Children.Add(SubHeading("데이터"));

        var where = AppPaths.Roaming == AppPaths.Local ? AppPaths.Roaming : $"{AppPaths.Roaming}\n{AppPaths.Local}";
        var open = new Button { Content = "폴더 열기", Margin = new(Tokens.Space.Gap, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        open.Click += (_, _) => Open(AppPaths.Roaming);
        _secApp.Children.Add(Row(Described("저장 위치", "설정, 전투 기록, 숙제가 저장되는 폴더입니다. 파티 키와 업데이트 파일은 이 PC에만 남습니다."), Value(where), open));

        const string PortableHelp = "켜면 GaugeOverlay.exe 옆 data 폴더에 설정과 기록을 저장합니다. GaugeOverlay 폴더째 다른 PC로 복사하면 그대로 씁니다. 바꾸면 GaugeOverlay가 다시 시작합니다.";
        if (Platform.PackageIdentity.ShowsStore)
            _secApp.Children.Add(Row(Described("exe 폴더에 저장", PortableHelp), Value("Microsoft Store 판은 쓸 수 없습니다. 백업으로 옮기세요.")));
        else
        {
            bool on = AppPaths.Portable is not null;
            var move = new Button { Content = on ? "AppData로 되돌리기" : "exe 폴더로 옮기기", Margin = new(Tokens.Space.Gap, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            move.IsEnabled = AppPaths.DataDir is null;   // the dev switch (replays) decides the folder then
            move.Click += (_, _) =>
            {
                var ask = on
                    ? "data 폴더의 설정과 기록을 AppData로 옮기고 다시 시작합니다. data 폴더는 data.old-날짜 이름으로 남습니다."
                    : "설정과 기록을 GaugeOverlay.exe 옆 data 폴더로 복사하고 다시 시작합니다. AppData의 파일은 그대로 남습니다.";
                if (MessageBox.Show(this, ask, "GaugeOverlay", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
                if ((on ? PortableData.TurnOff(Exe()) : PortableData.TurnOn(Exe())) is { } why)
                {
                    SayData($"이 폴더에는 쓸 수 없습니다: {why} GaugeOverlay 폴더를 Program Files 밖으로 옮기세요.");
                    return;
                }
                RestartRequested?.Invoke();
            };
            _secApp.Children.Add(Row(Described("exe 폴더에 저장", PortableHelp), Value(on ? "켜짐" : "꺼짐"), move));
        }

        var export = new Button { Content = "내보내기…", VerticalAlignment = VerticalAlignment.Center };
        var import = new Button { Content = "가져오기…", Margin = new(Tokens.Space.Gap, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        export.Click += (_, _) =>
        {
            var dialog = new SaveFileDialog
            {
                FileName = $"GaugeOverlay-백업-{DateTime.Now:yyyyMMdd-HHmm}.zip", Filter = "백업 파일 (*.zip)|*.zip", DefaultExt = ".zip",
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            };
            if (dialog.ShowDialog(this) != true) return;
            SayData("백업을 저장하는 중…");
            ExportRequested?.Invoke(dialog.FileName);
        };
        import.Click += async (_, _) =>
        {
            var dialog = new OpenFileDialog { Filter = "백업 파일 (*.zip)|*.zip" };
            if (dialog.ShowDialog(this) != true) return;
            if (Backup.Check(dialog.FileName) is { } bad) { SayData(bad); return; }
            if (MessageBox.Show(this, "백업의 설정과 숙제로 바꾸고 다시 시작합니다. 전투 기록은 합칩니다. 바뀌는 지금 파일은 저장 위치의 before-import-날짜 폴더에 남습니다.",
                    "GaugeOverlay", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
            SayData("백업 파일을 준비하는 중…");
            import.IsEnabled = false;
            try
            {
                var file = dialog.FileName;
                await Task.Run(() =>
                {
                    Directory.CreateDirectory(AppPaths.Machine);
                    File.Copy(file, Path.Combine(AppPaths.Machine, Backup.PendingName), overwrite: true);
                });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { SayData("백업 파일을 복사하지 못했습니다: " + ex.Message); import.IsEnabled = true; return; }
            RestartRequested?.Invoke();
        };
        _dataNote.Visibility = Visibility.Collapsed;   // the result of the last action, under the buttons (SayData)
        (_dataNote.Margin, _dataNote.MaxWidth, _dataNote.HorizontalAlignment) = (new(0, Tokens.Space.Tight, 0, 0), 420, HorizontalAlignment.Right);
        _secApp.Children.Add(Row(Described("백업", "설정, 전투 기록, 숙제를 zip 파일 하나로 저장합니다. 다른 PC나 Microsoft Store 판에서 가져오기로 불러옵니다. 가져오면 GaugeOverlay가 다시 시작합니다."),
            Stack(Wrap(export, import), _dataNote)));
    }

    static void Open(string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = false });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { Trace.WriteLine($"[data] open folder: {ex.Message}"); }
    }
}
