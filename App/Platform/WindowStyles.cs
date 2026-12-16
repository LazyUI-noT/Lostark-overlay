using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;

namespace GaugeOverlay.App.Platform;

/// <summary>Extended window styles for the overlay.</summary>
[Flags]
public enum ExStyle
{
    /// <summary>Mouse input passes through. Needs a layered window (WPF AllowsTransparency="True").</summary>
    ClickThrough = 0x20,        // WS_EX_TRANSPARENT
    /// <summary>Clicking or showing the window never takes focus from the game.</summary>
    NoActivate = 0x08000000,    // WS_EX_NOACTIVATE
    /// <summary>Not in the taskbar or Alt+Tab.</summary>
    ToolWindow = 0x80,          // WS_EX_TOOLWINDOW
}

public static partial class WindowStyles
{
    /// <summary>Turns the given extended styles on or off.</summary>
    public static void Set(IntPtr hwnd, ExStyle style, bool on)
    {
        nint cur = GetWindowLongPtrW(hwnd, GWL_EXSTYLE);
        SetWindowLongPtrW(hwnd, GWL_EXSTYLE, on ? cur | (nint)style : cur & ~(nint)style);
    }

    /// <summary>방송·캡처에서 숨김 as it is now (<c>Overlay.ExcludeFromCapture</c>; BuildUi sets where it comes from).</summary>
    public static Func<bool> HideFromCapture { get; set; } = () => true;

    static readonly List<(Window Window, Func<bool> Capturable)> Followers = [];

    /// <summary>A tooltip or menu is a window of its own, so each takes the switch as it opens, when it was opened from a
    /// following window; 설정's and the dialogs' stay as they are.</summary>
    static WindowStyles()
    {
        EventManager.RegisterClassHandler(typeof(ToolTip), ToolTip.OpenedEvent,
            new RoutedEventHandler((s, _) => ApplyPopup((ToolTip)s, ((ToolTip)s).PlacementTarget)));
        EventManager.RegisterClassHandler(typeof(ContextMenu), ContextMenu.OpenedEvent,
            new RoutedEventHandler((s, _) => ApplyPopup((ContextMenu)s, ((ContextMenu)s).PlacementTarget)));
    }

    /// <summary>A plain <see cref="Popup"/> (the right-click menu): it has no routed event of its own to hook for all.</summary>
    public static void FollowCapturePopup(Popup popup) =>
        popup.Opened += (_, _) => { if (popup.Child is { } shown) ApplyPopup(shown, popup.PlacementTarget); };

    static void ApplyPopup(Visual shown, DependencyObject? openedFrom)
    {
        // Up to the window it was opened from, through the popups between (a tooltip inside the menu).
        for (var at = openedFrom; at is not null;
             at = at is Popup p ? p.PlacementTarget : LogicalTreeHelper.GetParent(at) ?? (at is Visual v ? VisualTreeHelper.GetParent(v) : null))
        {
            if (at is not Window window) continue;
            int i = Followers.FindIndex(f => f.Window == window);
            if (i >= 0 && PresentationSource.FromVisual(shown) is HwndSource own) SetAffinity(own.Handle, Followers[i].Capturable);
            return;
        }
    }

    /// <summary>Every overlay window goes through here, and nothing else sets a window's capture affinity (user, 2026-12-13: the
    /// switch is for all overlays, new ones too; OverlayCaptureRuleTests). Out of all screen capture, our own Desktop Duplication
    /// included (WDA_EXCLUDEFROMCAPTURE, Windows 10 2004+), exactly while the switch is on: applied when the window gets its handle
    /// and again by <see cref="ApplyCapture"/>. Kept out, NVIDIA's desktop recording stops, so never with the switch off.</summary>
    /// <param name="capturable">True: --demo's windows, which screenshots may see whatever the switch says.</param>
    public static void FollowCapture(Window window, Func<bool>? capturable = null)
    {
        var follower = (window, capturable ?? (() => false));
        Followers.Add(follower);
        window.SourceInitialized += (_, _) => Apply(follower);
        window.Closed += (_, _) => Followers.Remove(follower);
        Apply(follower);
    }

    /// <summary>The switch changed: every open overlay window takes it at once.</summary>
    public static void ApplyCapture()
    {
        foreach (var follower in Followers) Apply(follower);
    }

    static void Apply((Window Window, Func<bool> Capturable) f)
    {
        var hwnd = new WindowInteropHelper(f.Window).Handle;
        if (hwnd != 0) SetAffinity(hwnd, f.Capturable);
    }

    static void SetAffinity(IntPtr hwnd, Func<bool> capturable) =>
        SetWindowDisplayAffinity(hwnd, HideFromCapture() && !capturable() ? WDA_EXCLUDEFROMCAPTURE : WDA_NONE);

    /// <summary>Takes every shown overlay window off the screen for a picture, until the result is disposed. Behind WPF's back, so
    /// each window's own visibility and fades are untouched; one closed or hidden meanwhile stays away.</summary>
    public static IDisposable StepAside()
    {
        var hidden = Followers.Select(f => f.Window).Where(w => w.IsVisible).ToList();
        foreach (var w in hidden) ShowWindow(new WindowInteropHelper(w).Handle, SW_HIDE);
        return new Return(hidden);
    }

    sealed class Return(List<Window> hidden) : IDisposable
    {
        public void Dispose()
        {
            foreach (var w in hidden)
                if (w.IsVisible) ShowWindow(new WindowInteropHelper(w).Handle, SW_SHOWNA);
        }
    }

    /// <summary>Puts the window at <paramref name="r"/> in screen pixels, topmost, without taking focus: a layer exactly over the
    /// game area whatever the monitor's DPI.</summary>
    public static void PlaceInPixels(IntPtr hwnd, GaugeOverlay.Core.Domain.PixelRect r) =>
        SetWindowPos(hwnd, HWND_TOPMOST, r.X + Displays.OffscreenShift, r.Y, r.Width, r.Height, SWP_NOACTIVATE);   // the dev switch: off screen with the rest

    private static readonly IntPtr HWND_TOPMOST = -1;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const int GWL_EXSTYLE = -20;
    private const uint WDA_NONE = 0, WDA_EXCLUDEFROMCAPTURE = 0x11;
    private const int SW_HIDE = 0, SW_SHOWNA = 8;

    [LibraryImport("user32.dll")] private static partial nint GetWindowLongPtrW(IntPtr hwnd, int index);
    [LibraryImport("user32.dll")] private static partial nint SetWindowLongPtrW(IntPtr hwnd, int index, nint value);
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindow(IntPtr hwnd, int show);
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
}
