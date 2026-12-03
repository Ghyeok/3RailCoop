public enum StageState
{
    Playing,
    GameOver,

    /// <summary>클리어가 확정되고 클리어 화면을 띄우기 전의 여유 시간. 충돌은 무시하고 전진·조작은 계속된다 (D-017).</summary>
    Clearing,

    /// <summary>클리어 화면을 띄운 상태.</summary>
    Cleared
}

/// <summary>
/// 한 스테이지 진행의 상태 전이(진행·게임 오버·클리어)와 진행 거리를 관리한다 (Game_Design §3 승리와 패배).
/// 두 플레이어가 상태를 공유하므로 한 명만 부딪혀도 공동 게임 오버가 된다.
/// </summary>
public class StageRun
{
    public StageState State { get; private set; } = StageState.Playing;
    public float Distance { get; private set; }
    public float TargetDistance { get; private set; }

    private float? gameOverTime;

    /// <summary>클리어 판정 전 진행 중인지. 진행 거리와 충돌은 이때만 받는다.</summary>
    public bool IsPlaying => State == StageState.Playing;

    public StageRun(float targetDistance)
    {
        TargetDistance = targetDistance;
    }

    /// <summary>
    /// 목표 거리를 바꾼다. 두 모드 모두 마지막 장애물을 생성한 뒤에 클리어 지점이 정해진다 (D-012, D-017).
    /// </summary>
    public void SetTargetDistance(float targetDistance)
    {
        TargetDistance = targetDistance;
    }

    /// <summary>
    /// 진행 거리를 늘린다. 목표 거리에 도달하면 클리어를 확정하고 화면 표시를 기다린다. 진행 중이 아니면 무시한다.
    /// </summary>
    public void Advance(float deltaDistance)
    {
        if (!IsPlaying) return;

        Distance += deltaDistance;
        if (Distance >= TargetDistance) State = StageState.Clearing;
    }

    /// <summary>
    /// 거리와 관계없이 클리어를 확정한다. 게스트가 호스트의 클리어 확정을 받을 때 쓴다 (S-402). 진행 중이 아니면 무시하고 false를 반환한다.
    /// </summary>
    public bool ConfirmClear()
    {
        if (!IsPlaying) return false;

        State = StageState.Clearing;
        return true;
    }

    /// <summary>
    /// 클리어 확정 뒤 클리어 화면을 띄운다. 여유 시간 중이 아니면 무시하고 false를 반환한다 (D-017).
    /// </summary>
    public bool ShowClear()
    {
        if (State != StageState.Clearing) return false;

        State = StageState.Cleared;
        return true;
    }

    /// <summary>
    /// 플레이어가 time(물리 단계 시각)에 장애물에 부딪혔다. 진행 중이면 게임 오버로 바꾸고 true를 반환한다.
    /// </summary>
    public bool ReportCollision(float time)
    {
        if (!IsPlaying) return false;

        State = StageState.GameOver;
        gameOverTime = time;
        return true;
    }

    /// <summary>
    /// time에 일어난 충돌을 사망으로 셀지 판정한다. 진행 중이거나 게임 오버가 된 물리 단계와 같은 시각이면 true다.
    /// 합체 중이거나 두 플레이어가 함께 부딪히면 같은 단계에 충돌이 여러 번 들어온다 (D-015).
    /// </summary>
    public bool CountsAsDeath(float time)
    {
        return IsPlaying || (State == StageState.GameOver && time == gameOverTime);
    }

    /// <summary>
    /// 게임 오버나 클리어 화면 뒤 스테이지 처음부터 다시 시작한다. 진행 중이거나 클리어 화면을 띄우기 전이면 무시하고 false를 반환한다.
    /// </summary>
    public bool Restart()
    {
        if (State != StageState.GameOver && State != StageState.Cleared) return false;

        Reset();
        return true;
    }

    /// <summary>
    /// 상태와 관계없이 처음 상태(진행 중, 거리 0)로 되돌린다. 온라인 시도는 호스트가 정하므로 이전 시도가 끝나지 않았어도 새로 시작한다 (S-402).
    /// </summary>
    public void Reset()
    {
        Distance = 0f;
        State = StageState.Playing;
        gameOverTime = null;
    }
}
