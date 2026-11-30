/// <summary>
/// Steam 초기화를 다시 시도할 때를 정한다 (S-403). 버튼과 관계없이 일정 간격으로 시도해,
/// 게임 뒤에 켠 Steam에도 게임을 다시 켜지 않고 연결한다. 시각은 초 단위다.
/// </summary>
public sealed class SteamInitRetry
{
    private readonly double intervalSeconds;
    private double nextTryTime = double.NegativeInfinity;

    public SteamInitRetry(double intervalSeconds)
    {
        this.intervalSeconds = intervalSeconds;
    }

    /// <summary>
    /// 시도할 때가 되었으면 true를 돌려주고 다음 시도를 now부터 간격 뒤로 잡는다.
    /// 첫 호출은 바로 시도한다. 오래 지나도 밀린 횟수만큼 몰아서 시도하지 않는다.
    /// </summary>
    public bool ShouldTry(double now)
    {
        if (now < nextTryTime)
            return false;

        nextTryTime = now + intervalSeconds;
        return true;
    }
}
