namespace GaugeOverlay.Core.Domain;

/// <summary>What toggling 테스트 모드 turns to: on or off, and the window watched (0: whichever was last in front). With 창 밖에서도
/// 읽기 the window in front now is pinned, so working in another app doesn't change what is read. Pure.</summary>
public static class TestModeSwitch
{
    /// <summary>The tray's toggle: following the window in front turns off; a picked window turns to following.</summary>
    public static (bool On, nint Window) ByTray(bool on, nint picked, bool readBehind, Func<nint> front) =>
        readBehind ? ByHotkey(on, readBehind, front) : (!(on && picked == 0), 0);

    /// <summary>The hotkey's toggle: on turns off whatever is watched.</summary>
    public static (bool On, nint Window) ByHotkey(bool on, bool readBehind, Func<nint> front) =>
        (!on, !on && readBehind ? front() : 0);
}
