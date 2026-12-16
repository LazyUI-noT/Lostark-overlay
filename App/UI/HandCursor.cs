using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace GaugeOverlay.App.UI;

/// <summary>The hand pointer over everything a click acts on (user, 2026-12-14), in every window: buttons, switches, boxes to tick,
/// drop-downs and list rows, tabs, menu entries. One rule for the whole app, so a new button needs nothing. A control with a pointer
/// of its own keeps it, and the arrow buttons inside scroll bars and sliders stay plain.</summary>
public static class HandCursor
{
    static readonly Type[] Clickable = [typeof(ButtonBase), typeof(ComboBox), typeof(ListBoxItem), typeof(TabItem), typeof(MenuItem)];

    public static void Register()
    {
        foreach (var type in Clickable) EventManager.RegisterClassHandler(type, Mouse.QueryCursorEvent, new QueryCursorEventHandler(Query));
    }

    static void Query(object sender, QueryCursorEventArgs e)
    {
        if (e.Handled || sender is not FrameworkElement { IsEnabled: true, Cursor: null } element) return;
        if (element is RepeatButton { TemplatedParent: ScrollBar or Slider }) return;
        (e.Cursor, e.Handled) = (Cursors.Hand, true);
    }
}
