using System.Collections.Generic;

/// <summary>
/// 누른 시각이 붙은 이동·분리 입력을 반영할 시각까지 모았다가 시각 순서대로 <see cref="CoopLanes"/>에 넣는다
/// (D-018, Game_Design §4 네트워크 입력과 지연 처리).
/// 제때 도착한 입력은 반영 예정 시각(누른 시각 + 전송 여유)에 판정하므로 도착 순서와 관계없이 누른 시각 순서를 따른다.
/// 반영 예정 시각보다 늦게 도착한 입력은 추가 지연이 한도 미만이면 도착한 순간에 판정하고, 한도 이상이면 그 입력만 버린다.
/// 판정 시각은 쿨타임 검사·합체 확인·분리한 플레이어 비교에 그대로 쓰인다. 롤백하지 않으므로 이미 반영한 결과는 바뀌지 않는다.
/// 같은 시각은 한 번만 판정한다. 그 시각의 판정이 끝난 뒤 받은 입력은 다음 판정 시각에 판정한다.
/// 한 기기 로컬 플레이는 전송 여유 0이라 누른 시각에 바로 판정한다.
/// </summary>
public class CoopInputTimeline
{
    private readonly CoopLanes lanes;

    // 판정 시각 순서로 정렬해 둔, 아직 판정하지 않은 입력.
    private readonly List<ScheduledInput> scheduled = new List<ScheduledInput>();
    private readonly List<CoopInput> batch = new List<CoopInput>();
    private readonly List<TimedCoopStep> steps = new List<TimedCoopStep>();

    // 마지막으로 CoopLanes에 넘긴 판정 시각.
    private float judgedTime = float.NegativeInfinity;

    public CoopInputTimeline(CoopLanes lanes)
    {
        this.lanes = lanes;
    }

    /// <summary>
    /// arrivalTime에 도착한 입력을 받고, 반영 예정 시각까지 도착했는지(제때), 한도 미만으로 늦었는지(늦음), 한도 이상 늦어 버렸는지(버림)를 돌려준다.
    /// 호스트 자신의 입력은 누른 순간 도착한 것으로 넘긴다. 알 수 없는 플레이어 번호와 이미 판정한 시각보다 앞선 도착 시각은 예외다.
    /// </summary>
    public InputArrival Receive(CoopInput input, float pressedTime, float arrivalTime, float transmissionMarginSeconds, float lateInputLimitSeconds)
    {
        // 판정 중에 예외가 나면 앞서 판정한 입력이 목록에 남아 다시 판정되므로, 잘못된 입력은 받을 때 거부한다.
        if (input.Player != 0 && input.Player != 1)
            throw new System.ArgumentOutOfRangeException(nameof(input), input.Player, "플레이어 번호는 0(Player1)·1(Player2)이어야 합니다.");

        // 이미 판정한 시각 앞에 끼워 넣으면 시각 순서대로 판정한다는 전제가 깨진다.
        if (arrivalTime < judgedTime)
            throw new System.ArgumentOutOfRangeException(nameof(arrivalTime), arrivalTime, "이미 판정한 시각보다 앞선 도착 시각입니다.");

        // float로 맞춰 두어야 같은 시각에 누른 입력의 반영 예정 시각이 정확히 같아 한 번에 판정된다.
        float dueTime = (float)(pressedTime + transmissionMarginSeconds);
        if (arrivalTime > dueTime)
        {
            // 늦게 도착한 만큼이 추가 지연이다. 정확히 한도만큼 늦어도 버린다.
            // 한도 시각도 float로 맞춰, 반영 예정 시각 + 한도에 도착한 입력이 반올림에 따라 갈리지 않게 한다.
            if (arrivalTime >= (float)(dueTime + lateInputLimitSeconds)) return InputArrival.Dropped;

            Schedule(arrivalTime, input);
            return InputArrival.Late;
        }

        Schedule(dueTime, input);
        return InputArrival.OnTime;
    }

    /// <summary>
    /// now까지 판정할 입력을 시각 순서대로, 같은 시각의 입력은 한 번에 <see cref="CoopLanes.Step"/>에 넣는다.
    /// 입력이 없어도 now에서 판정해 확인 시간이 지난 합체를 확정한다. 매 프레임 호출한다.
    /// now가 이미 판정한 시각보다 늘지 않았으면 아무것도 판정하지 않는다.
    /// 반환값은 이번 호출에서 입력을 판정한 시각과 결과다 (암살 판정, D-015·D-019). 다음 호출 때 내용이 바뀐다.
    /// </summary>
    public IReadOnlyList<TimedCoopStep> Advance(float now, float cooldownSeconds, float mergeConfirmSeconds)
    {
        steps.Clear();
        if (now <= judgedTime) return steps;

        // 이미 판정한 시각에 받은 입력은 그 시각의 판정에 넣을 수 없어(같은 시각을 두 번 판정하지 않는다) 바로 다음 판정 시각,
        // 즉 남은 입력 중 가장 이른 판정 시각이나 now에 함께 판정한다.
        // 판정 시각은 도착 시각 이상이고 도착 시각은 judgedTime 이상이라 이런 입력은 목록 맨 앞에 모여 있다.
        int stale = 0;
        while (stale < scheduled.Count && scheduled[stale].Time <= judgedTime) stale++;
        if (stale > 0)
        {
            batch.Clear();
            for (int i = 0; i < stale; i++) batch.Add(scheduled[i].Input);
            scheduled.RemoveRange(0, stale);
            float nextJudgeTime = scheduled.Count > 0 && scheduled[0].Time < now ? scheduled[0].Time : now;
            for (int i = 0; i < batch.Count; i++) Schedule(nextJudgeTime, batch[i]);
        }

        int next = 0;
        while (next < scheduled.Count && scheduled[next].Time <= now)
        {
            float time = scheduled[next].Time;
            batch.Clear();
            while (next < scheduled.Count && scheduled[next].Time == time)
            {
                batch.Add(scheduled[next].Input);
                next++;
            }

            steps.Add(new TimedCoopStep(time, lanes.Step(time, batch, cooldownSeconds, mergeConfirmSeconds)));
            judgedTime = time;
        }
        scheduled.RemoveRange(0, next);

        if (now > judgedTime)
        {
            batch.Clear();
            lanes.Step(now, batch, cooldownSeconds, mergeConfirmSeconds);
            judgedTime = now;
        }

        return steps;
    }

    /// <summary>
    /// 아직 판정하지 않은 입력을 버린다 (재시도). 이미 판정한 시각은 그대로 이어지므로, 재시도 뒤에도 같은 시계로 늘어나는 시각을 넘긴다.
    /// </summary>
    public void Clear()
    {
        scheduled.Clear();
    }

    /// <summary>같은 판정 시각의 입력 뒤에 넣는다 (같은 시각의 입력은 한 번에 판정하므로 순서는 결과에 영향이 없다).</summary>
    private void Schedule(float judgeTime, CoopInput input)
    {
        int index = scheduled.Count;
        while (index > 0 && scheduled[index - 1].Time > judgeTime) index--;
        scheduled.Insert(index, new ScheduledInput(judgeTime, input));
    }

    private readonly struct ScheduledInput
    {
        public readonly float Time;
        public readonly CoopInput Input;

        public ScheduledInput(float time, CoopInput input)
        {
            Time = time;
            Input = input;
        }
    }
}

/// <summary><see cref="CoopInputTimeline.Receive"/>가 정한 입력의 도착 결과 (D-018, D-024).</summary>
public enum InputArrival
{
    /// <summary>반영 예정 시각(누른 시각 + 전송 여유)까지 도착해 그 시각에 판정한다.</summary>
    OnTime,

    /// <summary>늦게 도착했지만 한도 미만이라 도착한 순간에 판정한다.</summary>
    Late,

    /// <summary>한도 이상 늦어 버렸다.</summary>
    Dropped
}

/// <summary><see cref="CoopInputTimeline.Advance"/>에서 입력을 판정한 시각과 그 결과.</summary>
public readonly struct TimedCoopStep
{
    public readonly float Time;
    public readonly CoopStepResult Result;

    public TimedCoopStep(float time, CoopStepResult result)
    {
        Time = time;
        Result = result;
    }
}
