using System.Windows;
using GaugeOverlay.App.UI;
using GaugeOverlay.Core.Domain;

namespace GaugeOverlay.App;

public partial class App
{
    /// <summary>파티 공유: its events, hosting, joining and the code.</summary>
    sealed partial class AppSession
    {
        void WireParty()
        {
            // Party (background threads → dispatcher). Handlers read the latest values when they run, so the last one wins.
            _party.PeersChanged += _ => _app.Dispatcher.BeginInvoke(() => { _peers = _party.Peers; Draw(); });
            _party.StatusChanged += _ => _app.Dispatcher.BeginInvoke(() =>
            {
                _app._tray.SetParty(_party.Status);
                _app._settingsWindow.SetPartyState(_party.Status, _party.Token, isHost: _party.IsHost);
            });
            _party.Notice += text => _app.Dispatcher.BeginInvoke(() =>
            {
                _app._tray.Notify(text, kind: NoticeKind.Party);
                _app._settingsWindow.SetPartyState(_party.Status, _party.Token, text, _party.IsHost);
            });
            _app._tray.HostParty += HostParty;
            _app._tray.JoinParty += () => JoinParty(JoinDialog.Ask(_settings.Theme));
            _app._tray.CopyToken += CopyTokenWithNotice;
            _app._tray.LeaveParty += _party.Leave;
            _app._settingsWindow.HostRequested += HostParty;
            _app._settingsWindow.JoinRequested += JoinParty;
            _app._settingsWindow.LeaveRequested += _party.Leave;
            _app._settingsWindow.CopyTokenRequested += CopyTokenWithNotice;
            _app._settingsWindow.LookUpdateRequested += () => _party.PublishLook(MyLook());
            _app._settingsWindow.KickRequested += name => _app._tray.Notify(_party.Kick(name) ? $"{name}님을 내보냈습니다." : $"{name}님을 내보내지 못했습니다.", kind: NoticeKind.Party);
            _app.WireAdmission(_party, _settings, () => Save(now: false));
            _app.WirePartyOrder(_engine, _party, _settings, () => Save(now: false), _characters);
        }

        bool CopyToken()
        {
            if (_party.Token is not { } t) return false;
            try { Clipboard.SetText(t); return true; }
            catch (System.Runtime.InteropServices.COMException) { return false; }
        }

        void CopyTokenWithNotice() => _app._tray.Notify(_party.Token is null ? "참가 코드는 호스트만 복사할 수 있습니다."
            : CopyToken() ? "참가 코드를 복사했습니다." : "클립보드를 쓸 수 없습니다. 잠시 뒤 다시 누르세요.", kind: NoticeKind.Party);

        async void HostParty()
        {
            _party.PublishLook(MyLook());
            if (!await _party.Host(_settings.Party.HostPort, PartyName())) return;
            if (_party.Token is { } t) TokenDialog.ShowToken(t, _settings.Party.HostPort, _settings.Theme);
            else _app._tray.Notify("파티 공유를 열었습니다.", kind: NoticeKind.Party);
        }

        async void JoinParty(string? token)
        {
            if (token is null) return;
            _party.PublishLook(MyLook());
            if (await _party.Join(token, PartyName())) _app._tray.Notify("파티 공유에 참가했습니다.", kind: NoticeKind.Party);
        }
    }
}
