namespace GaugeOverlay.Core.Domain;

/// <summary>Where the HUD size a layout uses came from (<see cref="ScreenSummary.HudPick"/>): a fit read on screen, the user's
/// 수동 조정, the user's typed 직접 입력, or nothing known yet (the 인게임 설정 defaults).</summary>
public enum LayoutSource { Read, Adjusted, Typed, Assumed }
