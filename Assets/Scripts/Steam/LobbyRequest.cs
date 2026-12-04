using System;

/// <summary>진행 중인 로비 요청의 종류. 한 번에 하나만 진행한다.</summary>
public enum LobbyRequestKind
{
    None,

    /// <summary>호스트: Steam 로비 생성 응답을 기다린다.</summary>
    Create,

    /// <summary>게스트: Steam 로비 참가 응답을 기다린다.</summary>
    Join,

    /// <summary>게스트: 로비에 들어간 뒤 호스트와 NGO 연결을 기다린다.</summary>
    ConnectToHost
}

/// <summary>
/// 한 번에 하나만 진행하는 로비 요청과 응답 대기 시간 (S-401, S-403). 생성·참가·호스트 연결 대기는 서로 배타적이다.
/// 요청마다 티켓을 주고, 끝난 요청(시간 초과·Steam 끊김·응답 처리)의 늦은 응답은 <see cref="IsCurrent"/>가 false라 정리 대상으로만 다룬다.
/// </summary>
public sealed class LobbyRequest
{
    public const double CREATE_TIMEOUT_SECONDS = 20.0;
    public const double JOIN_TIMEOUT_SECONDS = 20.0;
    public const double CONNECT_TIMEOUT_SECONDS = 30.0;

    private int ticket;
    private double deadline;

    public LobbyRequestKind Kind { get; private set; }

    /// <summary>참가: 요청한 로비, 호스트 연결 대기: 들어간 로비. 생성은 0이다.</summary>
    public ulong Lobby { get; private set; }

    /// <summary>요청을 시작하고 티켓을 돌려준다. 진행 중인 요청이 있으면 예외다(부르기 전에 <see cref="LobbyRequestRules"/>로 확인한다).</summary>
    public int Begin(LobbyRequestKind kind, ulong lobby, double now)
    {
        if (kind == LobbyRequestKind.None) throw new ArgumentOutOfRangeException(nameof(kind));
        if (Kind != LobbyRequestKind.None) throw new InvalidOperationException($"로비 요청 {Kind}가 이미 진행 중입니다.");

        Kind = kind;
        Lobby = lobby;
        deadline = now + TimeoutSeconds(kind);
        return ++ticket;
    }

    /// <summary>ticket이 지금 진행 중인 요청인지.</summary>
    public bool IsCurrent(int requestTicket)
    {
        return Kind != LobbyRequestKind.None && requestTicket == ticket;
    }

    /// <summary>진행 중인 요청을 끝낸다. 이후 그 요청의 응답은 늦은 응답이다.</summary>
    public void End()
    {
        Kind = LobbyRequestKind.None;
        Lobby = 0;
    }

    /// <summary>응답 대기 시간이 지났으면 요청을 끝내고 그 종류와 로비를 주며 true를 반환한다.</summary>
    public bool TryExpire(double now, out LobbyRequestKind kind, out ulong lobby)
    {
        kind = Kind;
        lobby = Lobby;
        if (Kind == LobbyRequestKind.None || now < deadline) return false;

        End();
        return true;
    }

    private static double TimeoutSeconds(LobbyRequestKind kind)
    {
        switch (kind)
        {
            case LobbyRequestKind.Create:
                return CREATE_TIMEOUT_SECONDS;
            case LobbyRequestKind.Join:
                return JOIN_TIMEOUT_SECONDS;
            case LobbyRequestKind.ConnectToHost:
                return CONNECT_TIMEOUT_SECONDS;
            default:
                throw new ArgumentOutOfRangeException(nameof(kind), kind, null);
        }
    }
}

/// <summary>방 만들기 요청을 받을 수 있는지.</summary>
public enum LobbyCreateCheck
{
    Free,

    /// <summary>생성 중 다시 누른 것. 조용히 무시한다.</summary>
    AlreadyCreating,

    /// <summary>참가 중이거나 로비·네트워크가 아직 사용 중이다. 방을 만들 수 없음을 알린다.</summary>
    InUse
}

/// <summary>로비 요청을 시작할 수 있는지와 늦은 응답의 정리 규칙 (S-401, S-403).</summary>
public static class LobbyRequestRules
{
    public static LobbyCreateCheck CheckCreate(LobbyRequestKind active, bool inLobby, bool networkListening, bool networkShuttingDown)
    {
        if (active == LobbyRequestKind.Create) return LobbyCreateCheck.AlreadyCreating;
        if (active != LobbyRequestKind.None || inLobby || networkListening || networkShuttingDown) return LobbyCreateCheck.InUse;
        return LobbyCreateCheck.Free;
    }

    /// <summary>로비 참가 요청을 시작할 수 있는지. Steam 준비를 기다리거나 다른 요청·로비·네트워크가 사용 중이면 false다.</summary>
    public static bool CanJoin(bool steamWaiting, LobbyRequestKind active, bool inLobby, bool networkListening, bool networkShuttingDown)
    {
        return !steamWaiting && active == LobbyRequestKind.None && !inLobby && !networkListening && !networkShuttingDown;
    }

    /// <summary>
    /// 끝난 요청의 늦은 응답으로 들어간 로비를 떠날지. entered는 응답이 성공했고 로비 ID가 유효한지다.
    /// 지금 쓰는 로비나 지금 참가 요청 중인 로비면 오래된 응답으로 연결을 끊지 않도록 떠나지 않는다.
    /// </summary>
    public static bool ShouldLeaveLateLobby(bool entered, ulong lateLobby, ulong currentLobby, LobbyRequestKind active, ulong activeLobby)
    {
        return entered && lateLobby != currentLobby && !(active == LobbyRequestKind.Join && lateLobby == activeLobby);
    }
}
