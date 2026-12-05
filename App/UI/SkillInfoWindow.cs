using System.Globalization;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using GaugeOverlay.App.Platform;
using GaugeOverlay.Core.Domain;
using static GaugeOverlay.App.UI.UiFreeze;

namespace GaugeOverlay.App.UI;

/// <summary>스킬 정보 (skill-info.plan.md): a popup in the middle of the game area with the character and its 전투력, what changed,
/// and under it its skills as a list by key with the picked tripods (blue, green, yellow by tier; a gold ring where one changed),
/// the real cooldown, 무력화 and mana with how each moved (red better, blue worse). Covers the game area, topmost, click-through
/// and left out of screen capture. Shown only when the user asks.</summary>
sealed class SkillInfoWindow : Window
{
    readonly View _view = new();
    PixelRect _at;

    public SkillInfoWindow()
    {
        (WindowStyle, AllowsTransparency, Background, Topmost, ShowInTaskbar, ShowActivated, ResizeMode) =
            (WindowStyle.None, true, Brushes.Transparent, true, false, false, ResizeMode.NoResize);
        (WindowStartupLocation, Left, Top, Width, Height) = (WindowStartupLocation.Manual, -32000, -32000, 1, 1);   // off screen until placed
        Content = _view;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        WindowStyles.Set(hwnd, ExStyle.ToolWindow | ExStyle.NoActivate | ExStyle.ClickThrough, true);
        WindowStyles.SetExcludeFromCapture(hwnd, true);   // it can lie over what the engine reads
    }

    internal void Show(Frame frame)
    {
        var area = new PixelRect(frame.Vp.X, frame.Vp.Y, frame.Vp.Width, frame.Vp.Height);
        _view.Set(frame);
        if (!IsVisible) base.Show();
        if (area != _at) WindowStyles.PlaceInPixels(new WindowInteropHelper(this).Handle, _at = area);
    }

    public new void Hide()
    {
        if (IsVisible) base.Hide();
    }

    /// <summary>A skill, its key ("" when not seen on the bar) and how it was before the last change (null: not known).</summary>
    internal sealed record SkillRow(string Key, SkillInfo Info, SkillSnap? Before);

    /// <summary>What to draw. <paramref name="Message"/>: a state (no key, loading …) under the title. <paramref name="Since"/>: when
    /// the build the changes are from was last seen, null when there is none to compare.</summary>
    internal sealed record Frame(Viewport Vp, string Title, double? Power, Role Role, string? Message, IReadOnlyList<SkillRow> Rows,
        IReadOnlyList<SkillInfoChangeLine> Changes, DateTime? Since, DateTime? At)
    {
        public static Frame Says(Viewport vp, string title, string message) => new(vp, title, null, Role.딜러, message, [], [], null, null);
    }

    /// <summary>Draws in the game area's pixels.</summary>
    internal sealed class View : FrameworkElement
    {
        static readonly Typeface Bold = new(new FontFamily("Malgun Gothic"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
        static readonly Typeface Plain = new(new FontFamily("Malgun Gothic"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        static readonly Brush Plate = Frozen(new SolidColorBrush(Color.FromArgb(0xE0, 0x12, 0x12, 0x16)));
        static readonly Brush Line = Frozen(new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)));
        static readonly Brush Ink = Frozen(new SolidColorBrush(Color.FromRgb(0xF2, 0xF2, 0xF2)));
        static readonly Brush Dim = Frozen(new SolidColorBrush(Color.FromRgb(0x9A, 0x9A, 0xA2)));
        static readonly Brush DotInk = Frozen(new SolidColorBrush(Color.FromRgb(0x10, 0x10, 0x14)));
        /// <summary>Tripod tiers: 1티어 blue, 2티어 green, 3티어 yellow (user, 2026-11-24).</summary>
        static readonly Brush[] Tier =
        [
            Frozen(new SolidColorBrush(Color.FromRgb(0x3D, 0x9B, 0xFF))),
            Frozen(new SolidColorBrush(Color.FromRgb(0x3F, 0xC8, 0x5A))),
            Frozen(new SolidColorBrush(Color.FromRgb(0xFF, 0xC4, 0x2E))),
        ];
        static readonly Brush Better = Frozen(new SolidColorBrush(Color.FromRgb(0xFF, 0x5C, 0x52)));   // a gain is red, a loss blue (user, 2026-11-24)
        static readonly Brush Worse = Frozen(new SolidColorBrush(Color.FromRgb(0x5A, 0xA9, 0xFF)));
        static readonly Brush Gold = Frozen(new SolidColorBrush(Color.FromRgb(0xFF, 0xD8, 0x66)));
        static readonly Brush Empty = Frozen(new SolidColorBrush(Color.FromArgb(0x50, 0xFF, 0xFF, 0xFF)));

        Frame? _frame;

        public void Set(Frame frame)
        {
            _frame = frame;
            InvalidateVisual();
        }

        /// <summary>The smallest scale (1 at 1080 lines): a small game window keeps readable text.</summary>
        const double MinScale = 0.85;
        const double Pad = 12, RowH = 24, ChangeH = 20, ColGap = 18, DotSize = 16, DotGap = 0.2, MoveGap = 4, HeadGap = 2, MaxName = 200;   // at 1080 lines

        protected override void OnRender(DrawingContext dc)
        {
            if (_frame is not { } f) return;
            double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
            Popup(dc, f, Math.Max(MinScale, f.Vp.Height / 1080.0) / dpi, dpi);
        }

        /// <summary>Title and 전투력, the state, what changed and the answer's time, then the list.</summary>
        static void Popup(DrawingContext dc, Frame f, double k, double dpi)
        {
            double pad = Pad * k, gap = 6 * k, space = 24 * k;
            var title = Text(f.Title, Bold, 15 * k, Ink, dpi);
            var power = f.Power is { } p ? Text($"전투력 {p.ToString("N2", CultureInfo.InvariantCulture)}", Bold, 15 * k, HomeworkWindow.RoleBrush(f.Role), dpi) : null;
            var message = f.Message is { Length: > 0 } m ? Text(m, Plain, 13 * k, Ink, dpi) : null;
            var list = new SkillList(f.Rows, k, dpi);
            string? head = f.At is null ? null : f.Since is { } since ? $"바뀐 점 ({since:MM-dd HH:mm} 이후)" : "바뀐 점: 비교할 이전 정보가 아직 없습니다.";
            var changeHead = head is null ? null : Text(head, Plain, 11 * k, Dim, dpi);
            var at = f.At is { } t ? Text($"로아 API {t:HH:mm} 기준", Plain, 11 * k, Dim, dpi) : null;
            var changes = f.Changes.Select(c => Text(c.Text + (c.Up is { } up ? up ? " ▲" : " ▼" : ""), Bold, 12.5 * k, c.Tripod ? Gold : SignInk(c.Sign), dpi)).ToList();

            double inner = new[]
            {
                title.Width + (power is null ? 0 : space + power.Width), message?.Width ?? 0, list.Width,
                (changeHead?.Width ?? 0) + (at is null ? 0 : space + at.Width), changes.Count == 0 ? 0 : changes.Max(c => c.Width),
            }.Max();
            double width = inner + 2 * pad, height = 2 * pad + title.Height + (message is null ? 0 : gap + message.Height)
                + (list.Height > 0 ? gap + list.Height : 0) + (changeHead is null ? 0 : gap + changeHead.Height) + changes.Count * ChangeH * k + (changes.Count > 0 ? HeadGap * k : 0);
            double x = Math.Max(0, (f.Vp.Width / dpi - width) / 2), y = Math.Max(0, (f.Vp.Height / dpi - height) / 2);
            dc.DrawRoundedRectangle(Plate, new Pen(Line, 1), new Rect(x, y, width, height), 6 * k, 6 * k);

            double left = x + pad, right = x + width - pad, cy = y + pad;
            dc.DrawText(title, new Point(left, cy));
            if (power is not null) dc.DrawText(power, new Point(right - power.Width, cy));
            cy += title.Height;
            if (message is not null)
            {
                dc.DrawText(message, new Point(left, cy + gap));
                cy += gap + message.Height;
            }
            if (changeHead is not null)
            {
                dc.DrawText(changeHead, new Point(left, cy + gap));
                if (at is not null) dc.DrawText(at, new Point(right - at.Width, cy + gap));
                cy += gap + changeHead.Height + (changes.Count > 0 ? HeadGap * k : 0);
            }
            foreach (var change in changes)
            {
                dc.DrawText(change, new Point(left, cy + (ChangeH * k - change.Height) / 2));
                cy += ChangeH * k;
            }
            if (list.Height > 0) list.Draw(dc, left, cy + gap, inner);
        }

        /// <summary>A list cell: a text, or the tripods' circles, and how the value moved.</summary>
        sealed record Cell(FormattedText? Text, FormattedText? Move, double Width);

        /// <summary>The skills (user's example, 2026-11-24): 키, 스킬, 트라이포드, 재사용, 무력화, 마나; each column as wide as its texts.</summary>
        sealed class SkillList
        {
            const int DotsColumn = 2;

            readonly double _k, _dpi;
            readonly IReadOnlyList<SkillRow> _rows;
            readonly FormattedText[] _heads = [];
            readonly List<Cell?[]> _cells = [];
            readonly double[] _columns = [];

            public SkillList(IReadOnlyList<SkillRow> rows, double k, double dpi)
            {
                (_rows, _k, _dpi) = (rows, k, dpi);
                if (rows.Count == 0) return;
                _heads = [.. new[] { "키", "스킬", "트라이포드", "재사용", "무력화", "마나" }.Select(h => View.Text(h, Plain, 11 * k, Dim, dpi))];
                _cells = [.. rows.Select(Cells)];
                _columns = [.. _heads.Select((h, i) => Math.Max(h.Width, _cells.Max(c => c[i]?.Width ?? 0)))];
                Width = _columns.Sum() + ColGap * k * (_columns.Length - 1);
                Height = RowH * k * (rows.Count + 1);
            }

            public double Width { get; }
            public double Height { get; }

            Cell?[] Cells(SkillRow row)
            {
                var (info, moves) = (row.Info, SkillInfoChange.Moves(row.Before, row.Info));
                var key = View.Text(row.Key.Length > 0 ? row.Key : "·", Bold, 13 * _k, row.Key.Length > 0 ? Ink : Dim, _dpi);
                var name = View.Text(info.Name, Bold, 13 * _k, Ink, _dpi);
                (name.MaxTextWidth, name.MaxLineCount, name.Trimming) = (MaxName * _k, 1, TextTrimming.CharacterEllipsis);
                Cell?[] cells = [new(key, null, key.Width), new(name, null, name.Width), null, Value(SkillInfoText.Cooldown(info.Cooldown), moves.Cooldown), null, null];
                if (info.SkillType == SkillInfoCalc.AdenType) return cells;   // its cooldown alone
                cells[DotsColumn] = new(null, null, DotsWidth(DotSize * _k));
                cells[4] = Value(SkillInfoText.Stagger(info.Grade, info.Stagger), moves.Stagger);
                cells[5] = Value(SkillInfoText.Mana(info.Mana, info.ManaFurnace), moves.Mana);
                return cells;
            }

            Cell Value(string value, SkillInfoMove move)
            {
                var text = View.Text(value, Bold, 13 * _k, Ink, _dpi);
                var by = move.Sign == 0 ? null : View.Text(move.Text, Bold, 11 * _k, SignInk(move.Sign), _dpi);
                return new(text, by, text.Width + (by is null ? 0 : MoveGap * _k + by.Width));
            }

            public void Draw(DrawingContext dc, double left, double top, double width)
            {
                double rowH = RowH * _k, x = left;
                for (int i = 0; i < _columns.Length; x += _columns[i++] + ColGap * _k)
                {
                    dc.DrawText(_heads[i], new Point(x, top + (rowH - _heads[i].Height) / 2));
                    for (int r = 0; r < _rows.Count; r++)
                        if (_cells[r][i] is { } cell) Draw(dc, cell, _rows[r], x, top + rowH * (r + 1), rowH);
                }
                for (int r = 1; r <= _rows.Count; r++) dc.DrawRectangle(Line, null, new Rect(left, top + rowH * r, width, Math.Max(1, _k * 0.6)));
            }

            void Draw(DrawingContext dc, Cell cell, SkillRow row, double x, double y, double rowH)
            {
                if (cell.Text is not { } text)
                {
                    Dots(dc, row, new Point(x, y + rowH / 2), DotSize * _k, _dpi);
                    return;
                }
                double baseline = y + (rowH - text.Height) / 2 + text.Baseline;
                dc.DrawText(text, new Point(x, baseline - text.Baseline));
                if (cell.Move is { } move) dc.DrawText(move, new Point(x + text.Width + MoveGap * _k, baseline - move.Baseline));
            }
        }

        static Brush SignInk(int sign) => sign > 0 ? Better : sign < 0 ? Worse : Ink;

        static double DotsWidth(double d) => 3 * d + 2 * d * DotGap;

        /// <summary>Three filled circles with the picked slot number (an empty ring: none), a gold outline where the pick changed.</summary>
        static void Dots(DrawingContext dc, SkillRow row, Point at, double d, double dpi)
        {
            var changed = SkillInfoChange.TripodsChanged(row.Before, row.Info);
            double gap = d * DotGap, x = at.X;
            for (int t = 0; t < 3; t++)
            {
                var c = new Point(x + d / 2, at.Y);
                if (row.Info.Tripods[t] is { } slot)
                {
                    dc.DrawEllipse(Tier[t], null, c, d / 2, d / 2);
                    var ft = Text(SkillInfoText.Tripod(slot), Bold, d * 0.72, DotInk, dpi);
                    dc.DrawText(ft, new Point(c.X - ft.Width / 2, c.Y - ft.Height / 2));
                }
                else dc.DrawEllipse(null, new Pen(Empty, Math.Max(1, d * 0.1)), c, d / 2 * 0.85, d / 2 * 0.85);
                if (changed[t])
                {
                    // A dark gap inside the gold, so it shows around the yellow tier too.
                    double ring = Math.Max(1.5, d * 0.13);
                    dc.DrawEllipse(null, new Pen(DotInk, ring), c, d / 2 - ring * 0.3, d / 2 - ring * 0.3);
                    dc.DrawEllipse(null, new Pen(Gold, ring), c, d / 2 + ring * 0.6, d / 2 + ring * 0.6);
                }
                x += d + gap;
            }
        }

        static FormattedText Text(string s, Typeface face, double size, Brush ink, double dpi) =>
            new(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, Math.Max(1, size), ink, dpi);
    }
}
