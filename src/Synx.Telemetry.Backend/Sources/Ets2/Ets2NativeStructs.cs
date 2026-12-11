using System.Runtime.InteropServices;

namespace Synx.Telemetry.Backend.Sources.Ets2;

// =====================================================================================
// ETS2 / ATS, SCS Software'in resmi SDK'sinda dogrudan bir memory-mapped struct SUNMAZ;
// SDK yalnizca oyunun icine yuklenen bir native plugin DLL'i (callback tabanli) tanimlar.
// Bu plugin'i yazip oyunun "plugins" klasorune koymak ve paylasimli bellege yazdirmak
// gerekir. Topluluğun facto-standardi olan, SCS'in kendi forumlarinda da onerilen
// ACIK KAYNAK plugin RenCloud/scs-sdk-plugin'dir:
//   https://github.com/RenCloud/scs-sdk-plugin
// Bu plugin, ETS2/ATS'e kopyalandiginda "Local\SCSTelemetry" adinda 32KB'lik bir
// MemoryMappedFile acar ve icine `scsTelemetryMap_t` struct'ini yazar.
//
// Asagidaki struct'lar, o projenin "scs-telemetry/inc/scs-telemetry-common.hpp"
// dosyasindaki GERCEK alan sirasi/boyutlarindan BIREBIR (offset offset dogrulanarak)
// tasinmistir. Bilincli tasarim kararlari:
//   1) Struct, bizim ihtiyacimiz olmayan son bolumlerde (10-14. "zone": is/ekonomi
//      verileri, dorse/trailer'lar, kargo maddeleri) KESILMISTIR - toplam 4000 byte
//      (orijinalin ilk 9 "zone"si). MemoryMappedViewAccessor sadece bu struct'in
//      boyutu kadar okudugu icin bu guvenlidir (dosyanin geri kalani yoksayilir).
//   2) C++ tarafinda TUM string alanlari `char` (1 byte, ASCII/UTF8) oldugu icin
//      C#'ta `fixed byte` kullanildi - AC struct'inin aksine burada `fixed char`
//      KULLANILMAMALIDIR (C# char = 2 byte UTF-16, yanlis boyut hesaplanmasina yol acar).
//   3) [StructLayout(Pack = 1)] ile HER seviyede tam (byte-exact) paketleme zorlandi;
//      orijinal .hpp dosyasindaki her "zone" kendi elle hesaplanmis `buffer_*[N]`
//      dolgu alanlarina sahip oldugu icin (derleyicinin otomatik hizalamasina
//      guvenilmeden), C# tarafinda da CLR'nin kendi hizalama sezgilerine birakmiyoruz.
// =====================================================================================

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct Ets2ScsValuesBlock
{
    public uint TelemetryPluginRevision;
    public uint VersionMajor;
    public uint VersionMinor;
    public uint Game; // 0=Unknown, 1=ETS2, 2=ATS
    public uint TelemetryVersionGameMajor;
    public uint TelemetryVersionGameMinor;
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct Ets2CommonUiBlock
{
    public uint TimeAbs;
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct Ets2ConfigUiBlock
{
    public uint Gears;
    public uint GearsReverse;
    public uint RetarderStepCount;
    public uint TruckWheelCount;
    public uint SelectorCount;
    public uint TimeAbsDelivery;
    public uint MaxTrailerCount;
    public uint UnitCount;
    public uint PlannedDistanceKm;
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public unsafe struct Ets2TruckUiBlock
{
    public uint ShifterSlot;
    public uint RetarderBrake;
    public uint LightsAuxFront;
    public uint LightsAuxRoof;
    public fixed uint TruckWheelSubstance[16];
    public fixed uint HshifterPosition[32];
    public fixed uint HshifterBitmask[32];
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct Ets2GameplayUiBlock
{
    public uint JobDeliveredDeliveryTime;
    public uint JobStartingTime;
    public uint JobFinishedTime;
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct Ets2CommonIntBlock
{
    public int RestStop;
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public unsafe struct Ets2TruckIntBlock
{
    /// <summary>&gt;0 ileri vites, 0 bosta, &lt;0 geri vites.</summary>
    public int Gear;
    public int GearDashboard;
    public fixed int HshifterResulting[32];
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct Ets2GameplayIntBlock
{
    public int JobDeliveredEarnedXp;
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct Ets2CommonFloatBlock
{
    public float Scale;
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public unsafe struct Ets2ConfigFloatBlock
{
    public float FuelCapacity;
    public float FuelWarningFactor;
    public float AdblueCapacity;
    public float AdblueWarningFactor;
    public float AirPressureWarning;
    public float AirPressureEmergency;
    public float OilPressureWarning;
    public float WaterTemperatureWarning;
    public float BatteryVoltageWarning;
    public float EngineRpmMax;
    public float GearDifferential;
    public float CargoMass;
    public fixed float TruckWheelRadius[16];
    public fixed float GearRatiosForward[24];
    public fixed float GearRatiosReverse[8];
    public float UnitMass;
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public unsafe struct Ets2TruckFloatBlock
{
    /// <summary>Metre/saniye. Geri viteste negatif.</summary>
    public float Speed;
    public float EngineRpm;
    public float UserSteer;
    public float UserThrottle;
    public float UserBrake;
    public float UserClutch;
    public float GameSteer;
    public float GameThrottle;
    public float GameBrake;
    public float GameClutch;
    public float CruiseControlSpeed;
    public float AirPressure;
    public float BrakeTemperature;
    public float Fuel;
    public float FuelAvgConsumption;
    public float FuelRange;
    public float Adblue;
    public float OilPressure;
    public float OilTemperature;
    public float WaterTemperature;
    public float BatteryVoltage;
    public float LightsDashboard;
    public float WearEngine;
    public float WearTransmission;
    public float WearCabin;
    public float WearChassis;
    public float WearWheels;
    public float TruckOdometer;
    public float RouteDistance;
    public float RouteTime;
    public float SpeedLimit;
    public fixed float TruckWheelSuspDeflection[16];
    public fixed float TruckWheelVelocity[16];
    public fixed float TruckWheelSteering[16];
    public fixed float TruckWheelRotation[16];
    public fixed float TruckWheelLift[16];
    public fixed float TruckWheelLiftOffset[16];
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct Ets2GameplayFloatBlock
{
    public float JobDeliveredCargoDamage;
    public float JobDeliveredDistanceKm;
    public float RefuelAmount;
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct Ets2JobFloatBlock
{
    public float CargoDamage;
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public unsafe struct Ets2ConfigBoolBlock
{
    public fixed bool TruckWheelSteerable[16];
    public fixed bool TruckWheelSimulated[16];
    public fixed bool TruckWheelPowered[16];
    public fixed bool TruckWheelLiftable[16];
    public bool IsCargoLoaded;
    public bool SpecialJob;
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public unsafe struct Ets2TruckBoolBlock
{
    public bool ParkBrake;
    public bool MotorBrake;
    public bool AirPressureWarning;
    public bool AirPressureEmergency;
    public bool FuelWarning;
    public bool AdblueWarning;
    public bool OilPressureWarning;
    public bool WaterTemperatureWarning;
    public bool BatteryVoltageWarning;
    public bool ElectricEnabled;
    public bool EngineEnabled;
    public bool Wipers;
    public bool BlinkerLeftActive;
    public bool BlinkerRightActive;
    public bool BlinkerLeftOn;
    public bool BlinkerRightOn;
    public bool LightsParking;
    public bool LightsBeamLow;
    public bool LightsBeamHigh;
    public bool LightsBeacon;
    public bool LightsBrake;
    public bool LightsReverse;
    public bool LightsHazard;
    public bool CruiseControl;
    public fixed bool TruckWheelOnGround[16];
    public fixed bool ShifterToggle[2];
    public bool DifferentialLock;
    public bool LiftAxle;
    public bool LiftAxleIndicator;
    public bool TrailerLiftAxle;
    public bool TrailerLiftAxleIndicator;
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct Ets2GameplayBoolBlock
{
    public bool JobDeliveredAutoparkUsed;
    public bool JobDeliveredAutoloadUsed;
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public unsafe struct Ets2ConfigFVectorBlock
{
    public float CabinPositionX, CabinPositionY, CabinPositionZ;
    public float HeadPositionX, HeadPositionY, HeadPositionZ;
    public float TruckHookPositionX, TruckHookPositionY, TruckHookPositionZ;
    public fixed float TruckWheelPositionX[16];
    public fixed float TruckWheelPositionY[16];
    public fixed float TruckWheelPositionZ[16];
}

/// <summary>
/// ONEMLI ISIM DUZELTMESI: RenCloud plugin'inin kendi kaynak kodunda (scs_telemetry.cpp,
/// REGISTER_CHANNEL cagrilari) dogrulandigi uzere alan adlari YANILTICIDIR:
///   - "LvAcceleration*" alanlari aslinda TRUCK_CHANNEL_local_linear_VELOCITY'yi tasir
///     (arac-lokal hiz, m/s) - ISIM "acceleration" dese de icerik HIZ'dir.
///   - "Acceleration*" (on eksiz) alanlari TRUCK_CHANNEL_local_linear_acceleration'i
///     tasir (arac-lokal ivme, m/s^2) - bu GERCEKTEN ivmedir.
/// Struct alan adlarini orijinal .hpp dosyasiyla birebir tutmak icin degistirmedik,
/// ancak Ets2TelemetrySource bu alanlari DOGRU anlamlarina gore kullanir (bkz. yorumlar).
/// Eksen kabulu (X=yanal/sag, Z=ileri) SCS/AC ile tutarli genel konvansiyona dayanir;
/// resmi olarak dokumante edilmemistir - drift/lateral degerleri beklenmedik gorunurse
/// once bu kabulu dogrulayin.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct Ets2TruckFVectorBlock
{
    /// <summary>GERCEKTE: arac-lokal LINEAR HIZ (m/s). X=yanal, Y=dikey, Z=ileri.</summary>
    public float LvAccelerationX, LvAccelerationY, LvAccelerationZ;
    public float AvAccelerationX, AvAccelerationY, AvAccelerationZ;
    /// <summary>GERCEKTE de arac-lokal LINEAR IVME (m/s^2). X=yanal, Y=dikey, Z=ileri.</summary>
    public float AccelerationX, AccelerationY, AccelerationZ;
    public float AaAccelerationX, AaAccelerationY, AaAccelerationZ;
    public float CabinAvX, CabinAvY, CabinAvZ;
    public float CabinAaX, CabinAaY, CabinAaZ;
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct Ets2TruckFPlacementBlock
{
    public float CabinOffsetX, CabinOffsetY, CabinOffsetZ;
    public float CabinOffsetRotationX, CabinOffsetRotationY, CabinOffsetRotationZ;
    public float HeadOffsetX, HeadOffsetY, HeadOffsetZ;
    public float HeadOffsetRotationX, HeadOffsetRotationY, HeadOffsetRotationZ;
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct Ets2TruckDPlacementBlock
{
    public double CoordinateX;
    public double CoordinateY;
    public double CoordinateZ;

    /// <summary>
    /// Birim araligi &lt;0,1) -&gt; &lt;0,360) dereceye karsilik gelir (SCS SDK "scs_value_euler_t" tanimi).
    /// Derece = RotationX * 360.
    /// </summary>
    public double RotationX;
    /// <summary>Birim araligi &lt;-0.25,0.25&gt; -&gt; &lt;-90,90&gt; dereceye karsilik gelir.</summary>
    public double RotationY;
    /// <summary>Birim araligi &lt;-0.5,0.5&gt; -&gt; &lt;-180,180&gt; dereceye karsilik gelir.</summary>
    public double RotationZ;
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public unsafe struct Ets2ConfigStringBlock
{
    public fixed byte TruckBrandId[64];
    public fixed byte TruckBrand[64];
    public fixed byte TruckId[64];
    public fixed byte TruckName[64];
    public fixed byte CargoId[64];
    public fixed byte Cargo[64];
    public fixed byte CityDstId[64];
    public fixed byte CityDst[64];
    public fixed byte CompDstId[64];
    public fixed byte CompDst[64];
    public fixed byte CitySrcId[64];
    public fixed byte CitySrc[64];
    public fixed byte CompSrcId[64];
    public fixed byte CompSrc[64];
    public fixed byte ShifterType[16];
    public fixed byte TruckLicensePlate[64];
    public fixed byte TruckLicensePlateCountryId[64];
    public fixed byte TruckLicensePlateCountry[64];
    public fixed byte JobMarket[32];
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public unsafe struct Ets2GameplayStringBlock
{
    public fixed byte FineOffence[32];
    public fixed byte FerrySourceName[64];
    public fixed byte FerryTargetName[64];
    public fixed byte FerrySourceId[64];
    public fixed byte FerryTargetId[64];
    public fixed byte TrainSourceName[64];
    public fixed byte TrainTargetName[64];
    public fixed byte TrainSourceId[64];
    public fixed byte TrainTargetId[64];
}

/// <summary>
/// scsTelemetryMap_t'nin, bu projenin ihtiyaci olan ilk 9 "zone"unu (offset 0..3999)
/// kapsayan kesilmis (truncated) karsiligi. 10-14. zone'lar (is/ekonomi, ozel olaylar,
/// kargo maddeleri, dorse/trailer telemetrisi - toplamda ~17.6KB daha) bilincli olarak
/// disarida birakildi (bkz. dosya basindaki aciklama).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public unsafe struct ScsTelemetryMapTruncated
{
    // ---- ZONE 1 (offset 0-39) ----
    public bool SdkActive;
    public fixed byte PlaceHolder[3];
    public bool Paused;
    public fixed byte PlaceHolder2[3];
    public ulong Time;
    public ulong SimulatedTime;
    public ulong RenderTime;
    public long MultiplayerTimeOffset;

    // ---- ZONE 2 (offset 40-499) ----
    public Ets2ScsValuesBlock ScsValues;
    public Ets2CommonUiBlock CommonUi;
    public Ets2ConfigUiBlock ConfigUi;
    public Ets2TruckUiBlock TruckUi;
    public Ets2GameplayUiBlock GameplayUi;
    public fixed byte BufferUi[48];

    // ---- ZONE 3 (offset 500-699) ----
    public Ets2CommonIntBlock CommonInt;
    public Ets2TruckIntBlock TruckInt;
    public Ets2GameplayIntBlock GameplayInt;
    public fixed byte BufferInt[56];

    // ---- ZONE 4 (offset 700-1499) ----
    public Ets2CommonFloatBlock CommonFloat;
    public Ets2ConfigFloatBlock ConfigFloat;
    public Ets2TruckFloatBlock TruckFloat;
    public Ets2GameplayFloatBlock GameplayFloat;
    public Ets2JobFloatBlock JobFloat;
    public fixed byte BufferFloat[28];

    // ---- ZONE 5 (offset 1500-1639) ----
    public Ets2ConfigBoolBlock ConfigBool;
    public Ets2TruckBoolBlock TruckBool;
    public Ets2GameplayBoolBlock GameplayBool;
    public fixed byte BufferBool[25];

    // ---- ZONE 6 (offset 1640-1999) ----
    public Ets2ConfigFVectorBlock ConfigFVector;
    public Ets2TruckFVectorBlock TruckFVector;
    public fixed byte BufferFVector[60];

    // ---- ZONE 7 (offset 2000-2199) ----
    public Ets2TruckFPlacementBlock TruckFPlacement;
    public fixed byte BufferFPlacement[152];

    // ---- ZONE 8 (offset 2200-2299) ----
    public Ets2TruckDPlacementBlock TruckDPlacement;
    public fixed byte BufferDPlacement[52];

    // ---- ZONE 9 (offset 2300-3999) ----
    public Ets2ConfigStringBlock ConfigString;
    public Ets2GameplayStringBlock GameplayString;
    public fixed byte BufferString[20];

    // ZONE 10-14 (is/ekonomi, ozel olaylar, kargo maddeleri, dorseler) bilincli olarak alinmadi.
}
