namespace Synx.Telemetry.Backend.Processing;

/// <summary>
/// Bir cekis (drag) kosusunun anlik/nihai olcum sonuclari. Her esik asildikca
/// ilgili alan doldurulur; kosu bitene kadar diger alanlar null kalir.
/// </summary>
public sealed class PerformanceResult
{
    /// <summary>Kosu hala devam ediyor mu (0-200 veya 1/4 mil tamamlanmadi).</summary>
    public bool IsRunning { get; set; }

    public double? Ms0To100 { get; set; }
    public double? Ms100To200 { get; set; }
    public double? Ms0To200 { get; set; }
    public double? MsQuarterMile { get; set; }

    /// <summary>Kalkistan itibaren kat edilen mesafe (metre).</summary>
    public double DistanceMeters { get; set; }

    /// <summary>Kosunun basladigi UTC zaman damgasi (epoch ms).</summary>
    public long StartedUtcMs { get; set; }

    /// <summary>Kosunun tamamlandigi (1/4 mil bitti) UTC zaman damgasi (epoch ms). Devam ediyorsa null.</summary>
    public long? CompletedUtcMs { get; set; }

    public PerformanceResult Clone() => new()
    {
        IsRunning = IsRunning,
        Ms0To100 = Ms0To100,
        Ms100To200 = Ms100To200,
        Ms0To200 = Ms0To200,
        MsQuarterMile = MsQuarterMile,
        DistanceMeters = DistanceMeters,
        StartedUtcMs = StartedUtcMs,
        CompletedUtcMs = CompletedUtcMs,
    };
}
