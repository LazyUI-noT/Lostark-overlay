namespace GaugeOverlay.Core.Net;

/// <summary>A power change of this PC, as the app sees it (App maps Windows' power modes onto it).</summary>
public enum PowerChange
{
    Suspend,
    Resume,
    /// <summary>Battery or AC changes and anything else: idle, screen off and lock never reach the app as a power mode.</summary>
    Other,
}

/// <summary>What sleep or hibernation does to 파티 공유 (user, 2026-12-07, hole-punch.plan.md): a host's suspend ends the
/// party as closing the app does (members get the host-left notice, the Worker session is deleted), so after resume
/// hosting starts fresh. A member keeps its session: its own rejoin covers the gap. A long internet drop is the same
/// (user, 2026-12-07): when the host's Worker link comes back to a session the Worker has dropped (2 min after the socket
/// closed), the party ends too; shorter drops reconnect and change nothing.</summary>
public static class PartyPower
{
    public static bool EndsParty(PowerChange change, bool isHost) => change == PowerChange.Suspend && isHost;

    /// <summary>Host: the Worker's answer to a link reconnect ends the party (the session is gone, so the code is dead).</summary>
    public static bool EndsParty(RendezvousOutcome reconnect) => reconnect == RendezvousOutcome.Gone;
}
