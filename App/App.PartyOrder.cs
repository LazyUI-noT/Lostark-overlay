using System.Collections.Frozen;
using GaugeOverlay.App.Platform;
using GaugeOverlay.App.Services;
using GaugeOverlay.App.UI;
using GaugeOverlay.Core.Domain;
using GaugeOverlay.Core.Net;

namespace GaugeOverlay.App;

/// <summary>게임 순서 따르기 (party-order-meter.plan.md): my party panel read off the screen (Engine.PartyPanel.cs) becomes the
/// party and order of the members: what I send, the party windows' order, the meter's order, and the host's 순서 page.
/// Off, or with no panel read yet, everything keeps the host's party and join order.</summary>
public partial class App
{
    IReadOnlyList<PlacedMember> _placed = [];
    FrozenDictionary<ulong, int> _gameSlots = FrozenDictionary<ulong, int>.Empty;
    int? _placedParty;

    int _lastMemberCount;

    /// <summary>The meter's order with the tick on (my party first, each in slot order), null with it off.</summary>
    MeterOrder? _meterOrder;

    /// <summary>My party as the placement has it (the game's), null before a placement.</summary>
    int? PlacedParty => _placedParty;

    void WirePartyOrder(Engine engine, PartyService party, Settings settings, Action save, CharacterService characters)
    {
        engine.SetupPartyPanel(characters.Classes.GroupBy(c => c.Name).ToDictionary(g => g.Key, g => g.First().Id), settings.Party.PanelSpot,
            settings.Party.PanelBars, settings.Party.OtherPanelSpot);
        engine.OtherPanelSpotChanged += spot => Dispatcher.BeginInvoke(() =>
        {
            settings.Party.OtherPanelSpot = spot;
            save();
        });
        engine.PanelBarsLearned += rows => Dispatcher.BeginInvoke(() =>
        {
            settings.Party.PanelBars = [.. rows];
            save();
        });
        engine.PanelSpotChanged += (spot, _) => Dispatcher.BeginInvoke(() =>
        {
            settings.Party.PanelSpot = spot;
            save();
        });
        engine.PanelAsk += () => Dispatcher.BeginInvoke(() =>
        {
            if (settings.Party.FollowGameOrder)   // the notice is about 게임 순서: the read runs for everyone, the notice only for it
                Tell(NoticeTopic.PartyPanel, "파티 창 못 찾음: 게임 속 파티 순서를 읽지 않습니다. 내 파티 창에 ⚙ 버튼이 보이게 두세요.", kind: NoticeKind.Party);
        });
    }

    /// <summary>Once per drawn frame: asks the engine for the panel while it is needed, places the members, and returns what I
    /// send as my own place (null: nothing, the tick is off).</summary>
    GamePlace? RefreshPartyOrder(Engine engine, PartyService party, Snapshot? mine, CharacterService characters)
    {
        var settings = _settings.Party;
        var members = party.Members;
        bool follow = settings.FollowGameOrder;
        // Always on (user, 2026-11-29): a dealer with the 서포터 창 off and 게임 순서 따르기 off still has the panel read, for the
        // records' 파티 자리 and the meter's class. The engine reads it only in a dungeon with the skill bar shown, and backs off
        // up to 30 s while it finds none (solo play). 게임 순서 still uses it only with the tick on (follow, below).
        engine.ReadPartyPanel = true;
        bool support = characters.Role == Role.서포터;
        if (_settings.ActiveCharacter is { } played && characters.ActiveClass is not null) _settings.SupportHp.Seed(played, support);   // its role's 표시, kept once played (not while the role is unknown)
        bool readHp = _settings.SupportHp.Wanted(_settings.ActiveCharacter, support);   // 자동 reads out of a dungeon too: the panel read itself waits for one
        if (readHp != engine.ReadSupportHp)
            System.Diagnostics.Trace.WriteLine($"[support] read {(readHp ? "on" : "off")}: {_settings.ActiveCharacter ?? "no character"}, {_settings.SupportHp.ModeOf(_settings.ActiveCharacter, support)}");
        engine.ReadSupportHp = readHp;
        engine.SupportHpRate = FeatureRates.Capped(_settings.SupportHp.SafeRate, _settings.ReadsPerSecond);   // 인식 속도 상한
        engine.WatchSupport = SupportBuffLock.Watched(_inDungeon, support);   // the 각성기 lock (Engine.Support.cs): read in a dungeon as a dealer, reset when it ends
        engine.ReadsProof = support && !GameWindow.TestMode;   // 서포터 확인 (support-proof.plan.md): the 전분's support columns

        var panel = follow ? mine?.PartyPanel : null;
        settings.GameNumber = panel?.MySlot;
        ulong me = party.MyId;
        var hints = new PlaceHints(c => Emblems.Class(c) is { } k ? k.Role == Role.서포터 : null, engine.SupportClass);
        if (members.Count != _lastMemberCount)
        {
            _lastMemberCount = members.Count;
            engine.PartyRosterChanged();
        }
        try
        {
            _placed = GamePlacement.Place([.. members.DistinctBy(m => m.Id).Select(m => new PlacementMember(m.Id, m.Party, m.Place ?? GamePlace.Unread, m.Pinned))], panel, follow, me, hints);
        }
        catch (ArgumentException e)   // an id twice: the placement refuses; keep the last one rather than end the snapshot handler
        {
            System.Diagnostics.Trace.WriteLine($"[party] placement refused: {e.Message}");
        }
        _meterOrder = follow && _placed.Count > 0 ? MeterOrder.From(_placed) : null;
        _placedParty = _placed.FirstOrDefault(p => p.Id == me)?.Party;
        _gameSlots = _placed.Where(p => p.ByGame && p.Slot is not null).ToFrozenDictionary(p => p.Id, p => p.Slot!.Value);

        // The windows list my party only: the game's, with its slot order, when anyone was placed by it.
        bool byGame = follow && panel is not null && _placed.Any(p => p.ByGame);
        party.SetPeerOrder(byGame && _placedParty is { } mineParty
            ? [.. _placed.Where(p => p.Id != me && p.Party == mineParty).Select(p => p.Id)]
            : null);
        _settingsWindow.SetPartyPlaced(_placed);
        return follow ? GamePlace.From(panel, characters.ClassId > 0 ? characters.ClassId : null) : null;
    }
}
