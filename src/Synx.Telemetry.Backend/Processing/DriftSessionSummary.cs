namespace Synx.Telemetry.Backend.Processing;

/// <summary>
/// Tamamlanmis bir drift oturumunun ozet istatistikleri. Slip Angle esigin
/// altina dustugunde (ve grace suresi de gectiginde) uretilir.
/// </summary>
public sealed class DriftSessionSummary
{
    public required double MaxAngleDeg { get; init; }
    public required double AvgAngleDeg { get; init; }
    public required double MaxSpeedKmh { get; init; }
    public required double MaxLateralG { get; init; }
    public required double DurationMs { get; init; }
    public required double DistanceMeters { get; init; }
    public required long StartedUtcMs { get; init; }
    public required long EndedUtcMs { get; init; }

    /// <summary>Basit bir puanlama: acisi ve suresiyle orantili (UI'da gosterim icin).</summary>
    public double Score => Math.Round(AvgAngleDeg * (DurationMs / 1000.0) * 10.0, 1);
}
