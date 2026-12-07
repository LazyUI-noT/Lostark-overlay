namespace GaugeOverlay.Core.Net;

/// <summary>What the app tells the user when hole punching can't be used (hole-punch.plan.md, "Decisions"): the host falls
/// back to the port-forward code, the joiner is told to ask for it, and a rendezvous rejoin decides whether to try again.
/// Wording checked with the korean-ui-writing skill (phase 5): a short state, a colon, then one or two sentences.</summary>
public static class PunchNotices
{
    /// <summary>Host: STUN (null outcome) or the Worker failed, so the port-forward code is shown instead.</summary>
    public static string HostFallback(RendezvousOutcome? outcome) => outcome == RendezvousOutcome.Limited
        ? "연결 서버 사용량 초과: 포트 포워딩용 참가 코드를 만들었습니다."
        : "자동 연결 안 됨: 포트 포워딩용 참가 코드를 만들었습니다.";

    /// <summary>Host: the hosting port was taken, so the session runs on another port and has no port-forward code.</summary>
    public static string PortTaken(int port) =>
        $"UDP {port} 포트 사용 중: 이번 파티는 자동 연결로만 참가할 수 있고 포트 포워딩용 참가 코드는 만들 수 없습니다.";

    /// <summary>Host: the port was taken and hole punching failed too, so nothing can be hosted.</summary>
    public static string NothingToHost(int port) =>
        $"UDP {port} 포트 사용 중: 자동 연결도 안 되어 호스트를 시작하지 못했습니다. 그 포트를 쓰는 프로그램을 닫고 호스트 시작을 다시 누르세요.";

    /// <summary>Host: a joiner never got through and there is no port-forward code to offer (the port was taken).</summary>
    public const string JoinerUnreachableNoPort = "파티원 참가 실패: 자동 연결이 안 되었고 이번 파티는 포트 포워딩용 참가 코드도 만들 수 없습니다.";

    /// <summary>Hosting or joining stopped on an unexpected error (the App catches it so the app stays up).</summary>
    public const string StartFailed = "파티 공유 오류: 연결을 시작하지 못했습니다. 다시 시도하세요.";

    /// <summary>Host: the Worker no longer knows the session (its WebSocket reconnect got 404 after a long internet drop),
    /// so the party ended (<see cref="PartyPower"/>).</summary>
    public const string InternetLost = "인터넷 연결 끊김: 파티 공유가 끝났습니다. 호스트 시작을 다시 누르세요.";

    /// <summary>Joiner: STUN (null outcome) or the Worker's answer kept the join from starting.</summary>
    public static string JoinFailed(RendezvousOutcome? outcome) => outcome switch
    {
        RendezvousOutcome.Gone => "파티를 찾지 못함: 파티가 끝났거나 코드가 틀렸습니다. 호스트에게 새 참가 코드를 받으세요.",
        RendezvousOutcome.HostAway => "호스트 연결 끊김: 잠시 뒤 다시 참가하세요.",
        RendezvousOutcome.Limited => "연결 서버 사용량 초과: 호스트에게 포트 포워딩용 참가 코드를 받아 붙여 넣으세요.",
        _ => "자동 연결 안 됨: 호스트에게 포트 포워딩용 참가 코드를 받아 붙여 넣으세요.",
    };

    /// <summary>Rejoin through the Worker: try again after this outcome (within RejoinFor)? Not when the session is gone or
    /// the Worker refused the request: the same request would fail the same way.</summary>
    public static bool RetryRejoin(RendezvousOutcome outcome) => outcome is not (RendezvousOutcome.Gone or RendezvousOutcome.Rejected);
}
