using System.Windows;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.App.UI;

/// <summary>Shows the just-generated host token as selectable text, so it can be copied by hand if the
/// clipboard auto-copy silently failed (clipboard locked by another app) or was missed. Two views (hole-punch.plan.md):
/// the rendezvous code (no router setup, no port line), and the port-forward code, shown only after hole punching or the
/// Worker failed, which names the UDP port to open.</summary>
public partial class TokenDialog : Window
{
    TokenDialog(string token, int? port, UiTheme theme)
    {
        InitializeComponent();
        if (port is not null) Title = "포트 포워딩용 참가 코드";
        Themes.Apply(this, theme, Root);
        Themes.Primary(CopyButton);
        TokenBox.Text = token;
        _port = port;
        ShowCopied(TryCopy());   // before showing: SizeToContent measures the window with its hint
        Loaded += (_, _) => { TokenBox.Focus(); TokenBox.SelectAll(); };
        _copiedReset.Tick += (_, _) => { _copiedReset.Stop(); CopyButton.Content = "복사"; };
    }

    readonly int? _port;   // null: the rendezvous view
    readonly System.Windows.Threading.DispatcherTimer _copiedReset = new() { Interval = TimeSpan.FromSeconds(2) };

    void OnCopy(object sender, RoutedEventArgs e) => ShowCopied(TryCopy());

    bool TryCopy()
    {
        try { Clipboard.SetText(TokenBox.Text); return true; }
        catch (System.Runtime.InteropServices.COMException) { return false; }   // clipboard held by another app
    }

    /// <summary>The hint says whether the token is on the clipboard: the auto-copy can fail, and then it must be copied by hand.</summary>
    void ShowCopied(bool copied)
    {
        Hint.Text = (copied ? "참가 코드를 복사했습니다. 파티원에게 보내세요."
            : "참가 코드를 복사하지 못했습니다(클립보드를 쓸 수 없음). 파티원에게 보내세요. [복사]를 다시 누르거나 직접 선택해 복사하세요.")
            + (_port is { } port ? $"\n공유기에서 UDP {port} 포트를 열어야 파티원이 들어옵니다." : "")
            + "\n파티원이 참가하면 서로의 IP 주소를 알게 됩니다.";   // privacy: both sides see each other's address (docs/privacy.md)   // own line: the step that matters after a failure
        CopyButton.Content = copied ? "복사됨" : "복사";
        if (copied) { _copiedReset.Stop(); _copiedReset.Start(); }   // back to 복사, so a second press shows again
    }

    /// <summary>The rendezvous code: the joiner pastes it, no router setup.</summary>
    public static void ShowToken(string token, UiTheme theme) => new TokenDialog(token, null, theme).ShowDialog();

    /// <summary>The port-forward code, after hole punching or the Worker failed: UDP <paramref name="port"/> must be forwarded.</summary>
    public static void ShowPortForward(string token, int port, UiTheme theme) => new TokenDialog(token, port, theme).ShowDialog();
}
