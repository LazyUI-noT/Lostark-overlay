using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using GaugeOverlay.Core.Data;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.App.UI;

/// <summary>전투 기록 내보내기 / 가져오기 (homework.plan.md, user 2026-11-04): fights saved as one .gofight file for another user;
/// a file opened here (가져오기, or dropped on the page) lands under its own [가져옴] chip, never mixed with mine, kept until
/// deleted, and can be compared with my fights of the same raid and difficulty.</summary>
public partial class SettingsWindow
{
    const string ImportChip = "[가져옴]";
    const string ImportKey = "import/";   // an imported record's key in the list (its file names may repeat mine)
    const string ShareFilter = "전투 기록 (*" + RecordExport.Extension + ")|*" + RecordExport.Extension;
    bool _dropHooked;

    /// <summary>Fights opened from another user's file: their own folder, never pruned.</summary>
    public RecordStore? ImportedRecords { get; set; }

    /// <summary>A .gofight file dropped anywhere on the page is imported.</summary>
    void HookDrop()
    {
        if (_dropHooked) return;
        _dropHooked = true;
        _secRecords.AllowDrop = true;
        _secRecords.DragOver += (_, e) =>
        {
            e.Effects = e.Data.GetData(DataFormats.FileDrop) is string[] f && f.Any(IsShare) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        };
        _secRecords.Drop += (_, e) => { if (e.Data.GetData(DataFormats.FileDrop) is string[] f) ImportFiles(f.Where(IsShare)); };
    }

    static bool IsShare(string path) => path.EndsWith(RecordExport.Extension, StringComparison.OrdinalIgnoreCase);

    void ExportFights(IReadOnlyList<FightRecord> fights)
    {
        if (fights.Count == 0) return;
        var first = fights[0];
        var save = new Microsoft.Win32.SaveFileDialog
        {
            Filter = ShareFilter, DefaultExt = RecordExport.Extension,
            FileName = $"{first.StartedAt:yyyyMMdd}_{first.Gate ?? "전투"}{(fights.Count > 1 ? $"_외{fights.Count - 1}" : "")}".Replace(':', '-').Replace('·', '-'),
        };
        if (save.ShowDialog(this) != true) return;
        try
        {
            using var file = File.Create(save.FileName);
            RecordExport.Write(file, fights);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.WriteLine($"[records] export failed: {ex.Message}");
            MessageBox.Show(this, "파일을 저장하지 못했습니다.", AreaRecords);
        }
    }

    void ImportFiles(IEnumerable<string> paths)
    {
        if (ImportedRecords is not { } store) return;
        int added = 0;
        foreach (var path in paths)
        {
            try
            {
                using var file = File.OpenRead(path);
                foreach (var r in RecordExport.Read(file)) { store.Save(r with { Kept = true }, RecordStore.MaxKeep); added++; }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Trace.WriteLine($"[records] import of {path} failed: {ex.Message}"); }
        }
        MessageBox.Show(this, added > 0 ? $"전투 {added}개를 가져왔습니다. {ImportChip}에서 봅니다." : "가져올 전투가 없습니다(전투 기록 파일이 아니거나 읽을 수 없습니다).", AreaRecords);
        if (added > 0) { (_recordChar, _opened, _allChars) = (ImportChip, null, false); _compare.Clear(); }
        FillRecords();
    }
}
