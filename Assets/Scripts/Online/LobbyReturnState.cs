using System;

/// <summary>
/// 인게임에서 대기방·메인 메뉴(방 만들기 화면)로 돌아가는 상태 (S-702, D-027). 인게임 씬이 들어오고 내려갈 때마다 새로 만든다.
/// 호스트가 Esc로 고르면 바로, 연결이 끊기면 그 자리에서 멈춘 화면을 <see cref="DISCONNECT_RETURN_DELAY_SECONDS"/>초 보여 준 뒤 돌아가고,
/// 도착한 화면에 원인 팝업을 띄운다. 인게임 씬을 내리지 못하면(다른 씬 이벤트 진행 중 등) <see cref="RETURN_RETRY_SECONDS"/>초 뒤 다시 시도한다.
/// 호스트는 Steam 로비에 남아 대기방으로, 게스트는 로비를 떠나 메인 메뉴로 간다.
/// </summary>
public sealed class LobbyReturnState
{
    /// <summary>연결이 끊긴 뒤 돌아가기 전까지 멈춘 화면(`Connection lost`)을 보여 주는 시간(초).</summary>
    public const double DISCONNECT_RETURN_DELAY_SECONDS = 3.0;

    /// <summary>인게임 씬을 내리지 못했으면 이만큼(초) 뒤에 다시 시도한다.</summary>
    public const double RETURN_RETRY_SECONDS = 1.0;

    private bool returnRequested;
    private double? disconnectedAt;
    private OnlineRole disconnectedRole;
    private double? retryAt;
    private bool returning;

    /// <summary>연결이 끊겼는지.</summary>
    public bool IsDisconnected => disconnectedAt != null;

    /// <summary>호스트가 복귀를 골랐거나 이미 돌아가기 시작했는지. 그 뒤에 끊기면 정해진 시간을 기다리지 않는다.</summary>
    public bool IsReturnChosen => returnRequested || returning;

    /// <summary>호스트가 Esc로 복귀를 골랐다. 다음 확인에서 바로 돌아간다.</summary>
    public void RequestReturn()
    {
        returnRequested = true;
    }

    /// <summary>연결이 끊긴 시각과 이 PC의 역할을 기록한다. 처음일 때만 true다.</summary>
    public bool MarkDisconnected(OnlineRole role, double now)
    {
        if (disconnectedAt != null) return false;

        disconnectedAt = now;
        disconnectedRole = role;
        return true;
    }

    /// <summary>
    /// 지금 인게임 씬을 내리기 시작할지. 호스트가 복귀를 골랐거나 연결이 끊긴 뒤 정해진 시간이 지났으면 돌아간다.
    /// 이미 돌아가기 시작했거나, 지난번에 내리지 못해 다시 시도할 시각 전이면 false다.
    /// </summary>
    public bool ShouldBeginReturn(double now)
    {
        if (returning) return false;

        bool due = returnRequested || disconnectedAt is double at && now - at >= DISCONNECT_RETURN_DELAY_SECONDS;
        return due && !(retryAt is double retry && now < retry);
    }

    /// <summary>인게임 씬을 내리기 시작했다.</summary>
    public void OnReturnStarted()
    {
        returning = true;
        retryAt = null;
    }

    /// <summary>인게임 씬을 내리지 못했다. now + <see cref="RETURN_RETRY_SECONDS"/>에 다시 시도한다.</summary>
    public void OnReturnFailed(double now)
    {
        retryAt = now + RETURN_RETRY_SECONDS;
    }

    /// <summary>
    /// 인게임 씬이 내려간 뒤 돌아온 화면에 띄울 팝업. 끊기지 않았으면 null이다. 복귀를 시작한 뒤에 끊겨도 띄운다.
    /// 호스트는 자기 NGO가 아직 실행 중이면 상대가 나간 것이고(대기방에 남음), 자기 네트워크가 멈췄으면 연결을 잃은 것이다(로비를 떠나 메인 메뉴).
    /// 게스트는 호스트와 끊겼음을 알린다. 인게임 씬을 불러오는 동안 NGO가 멈춰 역할을 정하지 못했으면(Local) 연결을 잃었다고만 알린다.
    /// </summary>
    public LobbyFailure? NoticeOnUnload(bool hostStillRunning)
    {
        if (disconnectedAt == null) return null;

        switch (disconnectedRole)
        {
            case OnlineRole.Host:
                return hostStillRunning ? LobbyFailure.OtherPlayerLeft : LobbyFailure.ConnectionLost;
            case OnlineRole.Guest:
                return LobbyFailure.HostConnectionLost;
            case OnlineRole.Local:
                return LobbyFailure.ConnectionLost;
            default:
                throw new ArgumentOutOfRangeException(nameof(disconnectedRole), disconnectedRole, null);
        }
    }
}
