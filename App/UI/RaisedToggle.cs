using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;

namespace GaugeOverlay.App.UI;

/// <summary>A toggle with depth (user, 2026-12-08: the timeline side list's 비교, 다른 캐릭터, 동일관문, 동시 비교): raised
/// with a lit top and a dark bottom edge; pressed in while on (a dark top edge, sunk 2 px, the accent's text and border).
/// Theme brushes only, so it reads on light and dark.</summary>
static class RaisedToggle
{
    const string TemplateXaml = """
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                         xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="ToggleButton">
          <Grid x:Name="root" Background="Transparent">
            <Border x:Name="face" CornerRadius="5" BorderThickness="1,1,1,3" Background="{DynamicResource SubtleFillColorSecondaryBrush}">
              <Border.BorderBrush>
                <LinearGradientBrush StartPoint="0,0" EndPoint="0,1">
                  <GradientStop Color="#40FFFFFF" Offset="0"/>
                  <GradientStop Color="#30000000" Offset="0.5"/>
                  <GradientStop Color="#A0000000" Offset="1"/>
                </LinearGradientBrush>
              </Border.BorderBrush>
              <Border x:Name="sheen" CornerRadius="4">
                <Border.Background>
                  <LinearGradientBrush StartPoint="0,0" EndPoint="0,1">
                    <GradientStop Color="#22FFFFFF" Offset="0"/>
                    <GradientStop Color="#00FFFFFF" Offset="1"/>
                  </LinearGradientBrush>
                </Border.Background>
                <ContentPresenter x:Name="text" Margin="{TemplateBinding Padding}" HorizontalAlignment="Center" VerticalAlignment="Center"
                                  TextElement.Foreground="{DynamicResource TextFillColorPrimaryBrush}"/>
              </Border>
            </Border>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True">
              <Setter TargetName="sheen" Property="Background">
                <Setter.Value>
                  <LinearGradientBrush StartPoint="0,0" EndPoint="0,1">
                    <GradientStop Color="#38FFFFFF" Offset="0"/>
                    <GradientStop Color="#0AFFFFFF" Offset="1"/>
                  </LinearGradientBrush>
                </Setter.Value>
              </Setter>
            </Trigger>
            <Trigger Property="IsChecked" Value="True">
              <Setter TargetName="face" Property="BorderThickness" Value="1,3,1,1"/>
              <Setter TargetName="face" Property="Margin" Value="0,2,0,0"/>
              <Setter TargetName="face" Property="BorderBrush" Value="{DynamicResource AccentFillColorDefaultBrush}"/>
              <Setter TargetName="sheen" Property="Background">
                <Setter.Value>
                  <LinearGradientBrush StartPoint="0,0" EndPoint="0,1">
                    <GradientStop Color="#70000000" Offset="0"/>
                    <GradientStop Color="#10000000" Offset="0.6"/>
                    <GradientStop Color="#00000000" Offset="1"/>
                  </LinearGradientBrush>
                </Setter.Value>
              </Setter>
              <Setter TargetName="text" Property="TextElement.Foreground" Value="{DynamicResource AccentTextFillColorPrimaryBrush}"/>
            </Trigger>
            <Trigger Property="IsEnabled" Value="False">
              <Setter TargetName="root" Property="Opacity" Value="0.4"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """;

    static readonly ControlTemplate Template = (ControlTemplate)XamlReader.Parse(TemplateXaml);

    /// <summary>A raised toggle reading <paramref name="text"/>, pressed in while <paramref name="on"/>.</summary>
    public static ToggleButton Of(string text, bool on, string? tip = null) => new()
    {
        Content = text, IsChecked = on, ToolTip = tip, Template = Template, Cursor = System.Windows.Input.Cursors.Hand,
        Padding = new(Tokens.Space.Gap, Tokens.Space.Hair, Tokens.Space.Gap, Tokens.Space.Hair), MinHeight = 26,
        VerticalAlignment = VerticalAlignment.Center, Focusable = true,
    };
}
