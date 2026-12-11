using Synx.Telemetry.Backend.Core;

namespace Synx.Telemetry.Backend.Processing;

/// <summary>
/// 0-100, 100-200, 0-200 km/h ve 1/4 mil (402.336m) cekis (drag) sureleri.
///
/// Durum makinesi:
///   Idle              -> arac durmus (speed &lt; StandstillKmh) ve surucu gaza bastigi
///                        an (throttle &gt;= LaunchThrottleThreshold) "Armed"e gecer.
///   Armed             -> tekerlekler donmeye baslar baslamaz (speed &gt; StandstillKmh)
///                        Stopwatch/mesafe sifirlanir, "Running"e gecilir. Bu, gercek
///                        0-100 olcumlerinde standart baslangic anidir (reaksiyon
///                        suresi degil, ilk hareket ani).
///   Running           -> her tick'te mesafe entegre edilir (hiz*dt), esikler
///                        (100/200 km/h, 1/4 mil) asildikca ilgili sure damgalanir.
///                        1/4 mil tamamlaninca VEYA surucu gazi tamamen birakip
///                        arac yavaslayinca kosu kapanir ve Idle'a donulur.
/// </summary>
public sealed class PerformanceEngine
{
    private const float StandstillKmh = 1.0f;
    private const float LaunchThrottleThreshold = 0.95f;
    private const float AbortThrottleThreshold = 0.10f;
    private const double QuarterMileMeters = 402.336;
    private const double MaxRunDurationSeconds = 60.0;

    private enum State { Idle, Armed, Running }

    private State _state = State.Idle;
    private double _elapsedSeconds;
    private double _distanceMeters;
    private double? _t100;
    private double? _t200;
    private long _startedUtcMs;

    /// <summary>En son (devam eden veya tamamlanmis) kosu sonucu. Hic kosu olmadiysa null.</summary>
    public PerformanceResult? Current { get; private set; }

    public void Update(in VehicleFrame frame, double dtSeconds, long nowUtcMs)
    {
        if (!frame.IsValid)
        {
            return;
        }

        switch (_state)
        {
            case State.Idle:
                if (frame.SpeedKmh < StandstillKmh && frame.Throttle >= LaunchThrottleThreshold)
                {
                    _state = State.Armed;
                }
                break;

            case State.Armed:
                if (frame.SpeedKmh < StandstillKmh)
                {
                    // Hala durgun, gaza basili bekliyor (launch control / tork konvertoru dolumu).
                    if (frame.Throttle < LaunchThrottleThreshold)
                    {
                        _state = State.Idle; // gazdan vazgecildi, kosu iptal.
                    }
                }
                else
                {
                    StartRun(nowUtcMs);
                }
                break;

            case State.Running:
                UpdateRun(frame, dtSeconds, nowUtcMs);
                break;
        }
    }

    private void StartRun(long nowUtcMs)
    {
        _state = State.Running;
        _elapsedSeconds = 0;
        _distanceMeters = 0;
        _t100 = null;
        _t200 = null;
        _startedUtcMs = nowUtcMs;

        Current = new PerformanceResult
        {
            IsRunning = true,
            StartedUtcMs = nowUtcMs,
        };
    }

    private void UpdateRun(in VehicleFrame frame, double dtSeconds, long nowUtcMs)
    {
        _elapsedSeconds += dtSeconds;
        _distanceMeters += (frame.SpeedKmh / 3.6) * dtSeconds;

        if (_t100 is null && frame.SpeedKmh >= 100f)
        {
            _t100 = _elapsedSeconds;
        }

        if (_t200 is null && frame.SpeedKmh >= 200f)
        {
            _t200 = _elapsedSeconds;
        }

        bool quarterMileDone = _distanceMeters >= QuarterMileMeters;
        bool aborted = frame.Throttle < AbortThrottleThreshold && frame.SpeedKmh < StandstillKmh * 2;
        bool timedOut = _elapsedSeconds >= MaxRunDurationSeconds;

        Current = new PerformanceResult
        {
            IsRunning = !(quarterMileDone || aborted || timedOut),
            Ms0To100 = _t100 * 1000.0,
            Ms100To200 = (_t100.HasValue && _t200.HasValue) ? (_t200 - _t100) * 1000.0 : null,
            Ms0To200 = _t200 * 1000.0,
            MsQuarterMile = quarterMileDone ? _elapsedSeconds * 1000.0 : null,
            DistanceMeters = _distanceMeters,
            StartedUtcMs = _startedUtcMs,
            CompletedUtcMs = (quarterMileDone || aborted || timedOut) ? nowUtcMs : null,
        };

        if (!Current.IsRunning)
        {
            _state = State.Idle;
        }
    }
}
