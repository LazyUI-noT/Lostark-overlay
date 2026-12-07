namespace GaugeOverlay.Core.Domain;

/// <summary>설정's three sizes the user approved (decision L12, 2026-11-16, ui-motion-tokens.plan.md): label column 160 px,
/// content width 720 px, smallest text 12 px. <c>App/UI/Tokens.cs</c> takes them from here.</summary>
public static class UiTokens
{
    public const double LabelColumn = 160, ContentWidth = SettingsPreview.FormWidest, SmallestText = 12;
}
