using Synx.Telemetry.Backend.Processing;

namespace Synx.Telemetry.Backend.Core;

/// <summary>
/// 60Hz'de WebSocket uzerinden mobil/tablet istemcilere gonderilen tek,
/// birlesik JSON paketi. AC ve ETS2'den gelen veriler bu ortak sozlesme
/// altinda toplanir; istemci hangi oyunun aktif oldugunu <see cref="Source"/>
/// alanindan anlar.
/// </summary>
public sealed class TelemetryData
{
    public GameSource Source { get; set; } = GameSource.None;
    public bool IsGameRunning { get; set; }
    public long TimestampUtcMs { get; set; }

    // ---- Ortak arac verisi ----
    public float SpeedKmh { get; set; }
    public int Gear { get; set; }
    public float RpmCurrent { get; set; }
    public float RpmMax { get; set; }
    public float Throttle { get; set; }
    public float Brake { get; set; }
    public float Clutch { get; set; }
    public float Handbrake { get; set; }
    public float SteerAngleDeg { get; set; }
    public float LateralG { get; set; }
    public float LongitudinalG { get; set; }

    public string VehicleName { get; set; } = string.Empty;
    public string LocationName { get; set; } = string.Empty;

    // ---- Dunya konumu (canli harita icin - AC ve ETS2 ortak) ----
    public float WorldX { get; set; }
    public float WorldZ { get; set; }
    public float HeadingDeg { get; set; }

    // ---- AC AI spline (fast_lane.ai - bkz. AiSplineProvider/MapRouteMessage) uzerindeki
    // ilerleme, 0..1 - MapRouteMessage'daki nokta dizisine index=round(LapSplinePosition*(N-1))
    // ile dogrudan eslesir. AC-only, ETS2'de daima 0 ----
    public float LapSplinePosition { get; set; }

    // ---- Drift Engine ciktilari ----
    public float SlipAngleDeg { get; set; }
    public bool IsDrifting { get; set; }
    /// <summary>Aktif drift oturumunun o anki (henuz bitmemis) suresi, ms.</summary>
    public double CurrentDriftDurationMs { get; set; }
    /// <summary>En son tamamlanan drift oturumunun ozeti. Yeni bir oturum bitene kadar sabit kalir.</summary>
    public DriftSessionSummary? LastDriftSession { get; set; }

    // ---- Performance (Drag) Engine ciktilari ----
    public PerformanceResult? Performance { get; set; }

    // ---- Su an SADECE AC'de dolu gelen alanlar (ETS2'de daima 0 - bkz. VehicleFrame) ----
    public float Fuel { get; set; }
    public float FuelMax { get; set; }

    public float TyreTempFl { get; set; }
    public float TyreTempFr { get; set; }
    public float TyreTempRl { get; set; }
    public float TyreTempRr { get; set; }

    public float TyrePressureFl { get; set; }
    public float TyrePressureFr { get; set; }
    public float TyrePressureRl { get; set; }
    public float TyrePressureRr { get; set; }

    public float TyreWearFl { get; set; }
    public float TyreWearFr { get; set; }
    public float TyreWearRl { get; set; }
    public float TyreWearRr { get; set; }

    public float DamageFront { get; set; }
    public float DamageRear { get; set; }
    public float DamageLeft { get; set; }
    public float DamageRight { get; set; }
    public float DamageCenter { get; set; }

    public float TcLevel { get; set; }
    public float AbsLevel { get; set; }
    public float BrakeBias { get; set; }

    // ---- Su an SADECE ETS2'de dolu gelen alanlar (AC'de daima 0/false - bkz. VehicleFrame) ----
    public float FuelAvgConsumption { get; set; }
    public float FuelRangeKm { get; set; }
    public bool FuelWarning { get; set; }

    public float SpeedLimitKmh { get; set; }

    public bool CruiseControlActive { get; set; }
    public float CruiseControlSpeedKmh { get; set; }

    public int RetarderLevel { get; set; }
    public int RetarderMax { get; set; }

    public float AirPressurePsi { get; set; }
    public bool AirPressureWarning { get; set; }
    public bool AirPressureEmergency { get; set; }
    public float OilPressurePsi { get; set; }
    public bool OilPressureWarning { get; set; }

    public bool LightsParking { get; set; }
    public bool LightsBeamLow { get; set; }
    public bool LightsBeamHigh { get; set; }
    public bool LightsBeacon { get; set; }
    public bool LightsBrake { get; set; }
    public bool LightsReverse { get; set; }
    public bool LightsHazard { get; set; }
    public int LightsAuxFront { get; set; }
    public int LightsAuxRoof { get; set; }
    public float LightsDashboard { get; set; }

    public bool Wipers { get; set; }
    public bool DiffLock { get; set; }
    public bool LiftAxle { get; set; }
    public bool LiftAxleIndicator { get; set; }
    public bool TrailerLiftAxle { get; set; }
    public bool TrailerLiftAxleIndicator { get; set; }

    public long GameTimeMinutes { get; set; }
    public long JobStartingTimeMinutes { get; set; }
    public long JobFinishedTimeMinutes { get; set; }
    public long JobDeliveredDeliveryTimeMinutes { get; set; }
    public int RestStopMinutes { get; set; }
    public int JobDeliveredEarnedXp { get; set; }
    public float JobDeliveredCargoDamage { get; set; }
    public float JobDeliveredDistanceKm { get; set; }
    public float CargoDamage { get; set; }
    public float CargoMass { get; set; }
    public bool IsCargoLoaded { get; set; }
    public bool SpecialJob { get; set; }

    public float OilTemperature { get; set; }
    public float WaterTemperature { get; set; }
    public bool WaterTemperatureWarning { get; set; }
    public float BatteryVoltage { get; set; }
    public bool BatteryVoltageWarning { get; set; }
    public float Adblue { get; set; }
    public float AdblueCapacity { get; set; }
    public bool AdblueWarning { get; set; }
    public float WearEngine { get; set; }
    public float WearTransmission { get; set; }
    public float WearCabin { get; set; }
    public float WearChassis { get; set; }
    public float WearWheels { get; set; }
    public float TruckOdometerKm { get; set; }
    public float BrakeTemperature { get; set; }
}
