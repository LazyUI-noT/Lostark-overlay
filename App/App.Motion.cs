using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using GaugeOverlay.App.UI;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.App;

/// <summary>--demo --motion=&lt;name&gt; [--motion-out=&lt;folder&gt;] [--motion-slow=4]: plays one 설정 or tray motion and grabs its frames
/// (<see cref="MotionRecorder"/>, PrintWindow: no screen capture, no input sent; <see cref="UiMotion.DemoMouse"/> stands in for the
/// click), writes them with a contact sheet, then exits. Names: page, page-off (애니메이션 off), map-open, raid-open, press,
/// first-run, status-card, search-flash, map-line, tray. Normal starts never get here.</summary>
public partial class App
{
    async Task RecordMotion(string name, string folder, Settings settings, double slow)
    {
        try
        {
            if (name.EndsWith("-off", StringComparison.Ordinal)) settings.Animations = false;
            UiMotion.DemoMouse = true;
            Func<nint> window = () => _settingsWindow.DemoHandle;
            Func<double?>? probe = _settingsWindow.DemoMinOpacity;   // what a frame shows is read against the number: the lowest opacity on the page
            bool fromFirstFrame = false;
            Action start = () => { };
            Func<Rectangle?> crop = () => null;
            double[] marks = [0, 20, 40, 60, 80, 110, 160, 220];
            double after = 500, before = 150;

            switch (name)
            {
                case "page" or "page-off":
                    _settingsWindow.ShowTab("키·단축키");
                    start = () => _settingsWindow.ShowTab("테마·업데이트");
                    break;
                case "fold" or "fold-off":   // a section folded shut, then open again (user, 2026-12-03)
                    _settingsWindow.DemoFoldPage();
                    probe = _settingsWindow.DemoFoldHeight;
                    start = () =>
                    {
                        _settingsWindow.DemoFoldClick();
                        _ = Task.Delay(500).ContinueWith(_ => Dispatcher.Invoke(_settingsWindow.DemoFoldClick));
                    };
                    marks = [0, 40, 80, 120, 200, 300, 500, 560, 620, 700];
                    after = 1200;
                    break;
                case "map-open":
                    _settingsWindow.ShowTab("기능 맵");
                    start = () => _settingsWindow.DemoMapToggle("boss");
                    marks = [0, 20, 40, 70, 100, 140, 180, 260];
                    break;
                case "raid-open":
                    _settingsWindow.ShowTab("레이드");
                    start = _settingsWindow.DemoOpenFirstRaid;
                    marks = [0, 20, 40, 70, 100, 140, 180, 260];
                    break;
                case "press":
                    probe = _settingsWindow.DemoPressScale;
                    _settingsWindow.ShowTab("테마·업데이트");
                    start = () =>
                    {
                        _settingsWindow.DemoPress();
                        _ = Task.Delay(300).ContinueWith(_ => Dispatcher.Invoke(_settingsWindow.DemoRelease));
                    };
                    crop = () => _settingsWindow.DemoPressBounds();
                    marks = [0, 40, 100, 200, 300, 340, 400, 460];
                    after = 700;
                    break;
                case "first-run":
                    var guide = new SetupGuideWindow(settings, capturable: true);   // 시작하기 opens over the game
                    guide.Set(SetupGuide.Rows(DemoGuide(2), new HashSet<string>()));
                    window = () => guide.DemoHandle;
                    probe = () => guide.DemoOpacity;
                    start = () => guide.Update(DemoView(), [], shown: true);
                    fromFirstFrame = true;
                    break;
                case "status-card":
                    var card = new StatusCardWindow(settings, capturable: true);
                    var (title, rows) = DemoCard(2);
                    window = () => card.DemoHandle;
                    probe = () => card.DemoOpacity;
                    start = () =>
                    {
                        card.Show(title, rows, DemoView(), []);
                        _ = Task.Delay(400).ContinueWith(_ => Dispatcher.Invoke(() => card.Hide(atOnce: false)));   // in, then out
                    };
                    fromFirstFrame = true;
                    marks = [0, 40, 80, 120, 200, 420, 480, 540];
                    after = 800;
                    break;
                case "search-flash":
                    _settingsWindow.ShowTab("테마·업데이트");
                    probe = _settingsWindow.DemoRowOpacity;
                    start = _settingsWindow.DemoFlashRow;
                    crop = () => _settingsWindow.DemoRowBounds();
                    marks = [0, 50, 100, 150, 200, 300, 400, 520];
                    break;
                case "map-line":
                    _settingsWindow.DemoMap(null, null, seen: string.Join(',', FeatureMap.Boxes.Select(b => b.Id)));
                    _settingsWindow.ShowTab("기능 맵");
                    marks = [0, 150, 300, 450, 600, 750, 900, 1050];
                    before = 0;
                    after = 1200;
                    break;
                case "tray":
                    window = () => _tray.DemoMenu is { IsHandleCreated: true, Visible: true } m ? m.Handle : 0;
                    probe = () => _tray.DemoMenu.Visible ? _tray.DemoMenu.Opacity : null;
                    start = () => _tray.DemoShowMenu(null);
                    fromFirstFrame = true;
                    marks = [0, 15, 30, 45, 60, 80, 100, 140];
                    after = 400;
                    break;
                default:
                    throw new ArgumentException($"--motion={name}: page, page-off, fold, fold-off, map-open, raid-open, press, first-run, status-card, search-flash, map-line or tray");
            }

            await Task.Delay(1800);   // the window up and laid out before the first frame
            var recorder = new MotionRecorder(window, probe);
            await recorder.Record(Dispatcher, start, before, after);
            recorder.Save(folder, slow, marks, crop(), fromFirstFrame);
            Trace.WriteLine($"[motion] {name}: saved to {folder}");
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[motion] {name} failed: {ex}");
            Environment.ExitCode = 1;
        }
        Shutdown();
    }
}
