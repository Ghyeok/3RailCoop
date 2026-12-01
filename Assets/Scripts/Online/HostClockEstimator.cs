using System;
using System.Collections.Generic;

/// <summary>
/// 게스트가 호스트와 주고받은 핑으로 호스트의 현재 시각을 추정한다 (S-402, D-024).
/// Steam Transport는 NGO에 왕복 시간을 주지 않아(<c>GetCurrentRtt</c>가 항상 0) 게스트의 NGO ServerTime이
/// 실제 호스트 시각보다 편도 지연 + 버퍼만큼 늦다. 그래서 왕복 시간을 직접 재서 시차를 구한다.
/// 최근 표본 중 왕복 시간이 가장 짧은 표본의 시차를 쓰고(지연이 튄 표본을 거름), 바뀐 시차는 조금씩 따라가며
/// 크게 어긋나면 바로 맞춘다.
/// </summary>
public class HostClockEstimator
{
    /// <summary>시차를 고를 최근 표본 수.</summary>
    public const int SAMPLE_WINDOW = 10;

    /// <summary>이만큼 표본을 모으면 추정을 마친 것으로 본다.</summary>
    public const int READY_SAMPLE_COUNT = 3;

    /// <summary>쓰는 시차와 새 시차가 이 값(초) 이상 다르면 바로 맞춘다.</summary>
    public const double SNAP_THRESHOLD_SECONDS = 0.25;

    /// <summary>그보다 작게 다르면 1초에 이만큼(초)씩 따라간다.</summary>
    public const double SLEW_SECONDS_PER_SECOND = 0.05;

    private readonly Queue<Sample> samples = new Queue<Sample>();
    private double targetOffset;
    private double currentOffset;
    private bool hasOffset;
    private double? lastLocalTime;

    /// <summary>지금까지 받은 표본 수.</summary>
    public int SampleCount { get; private set; }

    /// <summary>추정을 마쳤는지. 게스트는 이때 호스트에 알린다.</summary>
    public bool IsReady => SampleCount >= READY_SAMPLE_COUNT;

    /// <summary>최근 표본 중 가장 짧은 왕복 시간(초). 표본이 없으면 NaN이다.</summary>
    public double MinRoundTripSeconds { get; private set; } = double.NaN;

    /// <summary>가장 최근 표본의 왕복 시간(초). 표본이 없으면 NaN이다.</summary>
    public double LastRoundTripSeconds { get; private set; } = double.NaN;

    /// <summary>
    /// 게스트가 sentLocalTime에 보낸 핑에 호스트가 hostTime을 적어 답했고, 게스트가 receivedLocalTime에 받았다.
    /// 답이 오는 데 왕복 시간의 절반이 걸렸다고 보고 시차를 구한다. 받은 시각이 보낸 시각보다 앞서면 버리고 false를 반환한다.
    /// </summary>
    public bool AddSample(double sentLocalTime, double hostTime, double receivedLocalTime)
    {
        double roundTrip = receivedLocalTime - sentLocalTime;
        if (double.IsNaN(roundTrip) || double.IsInfinity(roundTrip) || roundTrip < 0 || double.IsNaN(hostTime) || double.IsInfinity(hostTime))
            return false;

        samples.Enqueue(new Sample(roundTrip, hostTime + roundTrip / 2 - receivedLocalTime));
        if (samples.Count > SAMPLE_WINDOW) samples.Dequeue();

        // 왕복 시간이 같으면 더 최근 표본을 쓴다.
        Sample best = default;
        bool first = true;
        foreach (Sample sample in samples)
        {
            if (first || sample.RoundTrip <= best.RoundTrip) best = sample;
            first = false;
        }

        targetOffset = best.Offset;
        MinRoundTripSeconds = best.RoundTrip;
        LastRoundTripSeconds = roundTrip;
        if (!hasOffset)
        {
            currentOffset = targetOffset;
            hasOffset = true;
        }

        SampleCount++;
        return true;
    }

    /// <summary>
    /// 게스트 시계 localTime에 해당하는 호스트 시각. 부를 때마다 지난 시간만큼 시차를 새 값 쪽으로 따라간다.
    /// localTime은 늘어나기만 해야 한다. 표본이 없으면 시차 0이다.
    /// </summary>
    public double HostTimeAt(double localTime)
    {
        double elapsed = lastLocalTime is double last ? Math.Max(0, localTime - last) : 0;
        lastLocalTime = localTime;

        double difference = targetOffset - currentOffset;
        if (Math.Abs(difference) >= SNAP_THRESHOLD_SECONDS)
        {
            currentOffset = targetOffset;
        }
        else
        {
            double step = SLEW_SECONDS_PER_SECOND * elapsed;
            currentOffset += Math.Max(-step, Math.Min(step, difference));
        }

        return localTime + currentOffset;
    }

    private readonly struct Sample
    {
        public readonly double RoundTrip;
        public readonly double Offset;

        public Sample(double roundTrip, double offset)
        {
            RoundTrip = roundTrip;
            Offset = offset;
        }
    }
}
