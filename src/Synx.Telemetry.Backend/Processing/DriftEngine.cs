using Synx.Telemetry.Backend.Core;

namespace Synx.Telemetry.Backend.Processing;

/// <summary>
/// Slip Angle: aracin burnunun baktigi yon ile hareket ettigi yon arasindaki aci.
/// VehicleFrame.LocalVelocityLateral/Forward (arac-lokal eksende hiz) kullanilarak
/// atan2 ile hesaplanir - bu, dunya-eksenindeki heading'i hiz vektorunden ayrica
/// cikarmaya gerek birakmayan, sim-racing telemetri araclarinda standart yontemdir.
///
/// Durum makinesi (histerezisli - esik etrafinda titremeyi/flickering'i onlemek icin):
///   Drift disi -> |slipAngle| &gt; EnterThresholdDeg ve hiz &gt; MinDriftSpeedKmh oldugu
///                 anda oturum baslar.
///   Drift ici  -> |slipAngle| esigin altina dustugunde HEMEN bitirmek yerine
///                 ExitGraceSeconds kadar bekler (kisa acisal dususlerde oturumun
///                 gereksiz yere bolunmesini onler); grace suresi dolunca oturum
///                 kapanir ve ozet uretilir.
/// </summary>
public sealed class DriftEngine
{
    private const float EnterThresholdDeg = 15f;
    private const float MinDriftSpeedKmh = 20f;
    private const double ExitGraceSeconds = 0.3;

    private bool _inSession;
    private double _graceTimer;
    private long _startedUtcMs;
    private double _elapsedSeconds;
    private double _distanceMeters;
    private float _maxAngle;
    private double _sumAngle;
    private long _sampleCount;
    private float _maxSpeed;
    private float _maxLateralG;

    /// <summary>O anki (isaretli) slip acisi, derece. Drift esigi altinda da her zaman hesaplanir (canli gosterge icin).</summary>
    public float CurrentSlipAngleDeg { get; private set; }

    public bool IsDrifting => _inSession;

    public double CurrentDurationMs => _inSession ? _elapsedSeconds * 1000.0 : 0.0;

    /// <summary>En son tamamlanan drift oturumunun ozeti. Yeni oturum bitene kadar sabit kalir.</summary>
    public DriftSessionSummary? LastCompletedSession { get; private set; }

    /// <summary>
    /// Arac-lokal yanal/ileri hiz bilesenlerinden (derece cinsinden, isaretli) slip acisi.
    /// Pozitif = bir yone kayma, negatif = diger yone (UI'da yon oku icin kullanilabilir).
    /// </summary>
    public static float ComputeSlipAngleDeg(float localVelocityLateral, float localVelocityForward)
    {
        // Cok dusuk hizda atan2 gurultulu/anlamsiz sonuclar uretir (park manevrasi, duraklama).
        if (MathF.Abs(localVelocityLateral) < 0.05f && MathF.Abs(localVelocityForward) < 0.05f)
        {
            return 0f;
        }

        float radians = MathF.Atan2(localVelocityLateral, MathF.Abs(localVelocityForward));
        return radians * (180f / MathF.PI);
    }

    public void Update(in VehicleFrame frame, double dtSeconds, long nowUtcMs)
    {
        if (!frame.IsValid)
        {
            return;
        }

        CurrentSlipAngleDeg = ComputeSlipAngleDeg(frame.LocalVelocityLateral, frame.LocalVelocityForward);
        float absAngle = MathF.Abs(CurrentSlipAngleDeg);

        if (!_inSession)
        {
            if (absAngle > EnterThresholdDeg && frame.SpeedKmh > MinDriftSpeedKmh)
            {
                StartSession(nowUtcMs);
                AccumulateSample(frame, dtSeconds, absAngle);
            }

            return;
        }

        // Oturum devam ediyor.
        if (absAngle > EnterThresholdDeg)
        {
            _graceTimer = 0;
        }
        else
        {
            _graceTimer += dtSeconds;
            if (_graceTimer >= ExitGraceSeconds)
            {
                EndSession(nowUtcMs);
                return;
            }
        }

        AccumulateSample(frame, dtSeconds, absAngle);
    }

    private void StartSession(long nowUtcMs)
    {
        _inSession = true;
        _graceTimer = 0;
        _startedUtcMs = nowUtcMs;
        _elapsedSeconds = 0;
        _distanceMeters = 0;
        _maxAngle = 0;
        _sumAngle = 0;
        _sampleCount = 0;
        _maxSpeed = 0;
        _maxLateralG = 0;
    }

    private void AccumulateSample(in VehicleFrame frame, double dtSeconds, float absAngle)
    {
        _elapsedSeconds += dtSeconds;
        _distanceMeters += (frame.SpeedKmh / 3.6) * dtSeconds;
        _maxAngle = MathF.Max(_maxAngle, absAngle);
        _sumAngle += absAngle;
        _sampleCount++;
        _maxSpeed = MathF.Max(_maxSpeed, frame.SpeedKmh);
        _maxLateralG = MathF.Max(_maxLateralG, MathF.Abs(frame.LateralG));
    }

    private void EndSession(long nowUtcMs)
    {
        LastCompletedSession = new DriftSessionSummary
        {
            MaxAngleDeg = _maxAngle,
            AvgAngleDeg = _sampleCount > 0 ? _sumAngle / _sampleCount : 0,
            MaxSpeedKmh = _maxSpeed,
            MaxLateralG = _maxLateralG,
            DurationMs = _elapsedSeconds * 1000.0,
            DistanceMeters = _distanceMeters,
            StartedUtcMs = _startedUtcMs,
            EndedUtcMs = nowUtcMs,
        };

        _inSession = false;
        _graceTimer = 0;
    }
}
