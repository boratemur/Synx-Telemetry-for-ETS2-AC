using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Synx.Telemetry.Backend.Sources.AssettoCorsa;

// =====================================================================================
// Assetto Corsa, oyun calisirken 3 adet isimlendirilmis MemoryMappedFile uzerinden
// telemetri yayinlar (Kunos'un resmi "Shared Memory" arayuzu):
//   "Local\acpmf_physics"  -> SPageFilePhysics   (yuksek frekans, her frame)
//   "Local\acpmf_graphics" -> SPageFileGraphics  (orta frekans, session/lap durumu)
//   "Local\acpmf_static"   -> SPageFileStatic    (oturum basina 1 kez yazilir)
//
// TASARIM NOTU (Native AOT icin kritik):
// Bu struct'lar BILINCLI OLARAK "unmanaged" (fully blittable) tutuldu: string alanlar
// yerine `fixed char[]`, dizi alanlar yerine `fixed float[]` (primitifler) veya C# 12
// [InlineArray] (Vector3F gibi struct dizileri icin) kullanildi. Boylece:
//   - MemoryMappedViewAccessor.Read<T>() ham bellek kopyasi ile calisir,
//   - Marshal.PtrToStructure / reflection tabanli interop marshaling'e HIC gerek kalmaz,
//   - PublishAot=true altinda hicbir trim/AOT uyarisi uretmez.
//
// Alan sirasi Kunos'un resmi dokumantasyonuna (AC kurulumunda
// "sdk/dev/shared_memory_docs" altinda bulunur) gore dizilmistir; StructLayout(Sequential)
// oldugu icin sira KRITIKTIR. Physics struct (drag + drift hesaplarinin tamami buradan
// besleniyor) yillardir topluluk tarafindan dogrulanmis, stabil bir layouttur.
// Graphics/Static struct'lari bilincli olarak stabil/cekirdek alanlarla sinirlandirildi;
// oyun surumune gore sonradan eklenen alanlari eklemeden once resmi PDF ile dogrulayin.
// =====================================================================================

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct AcVector3F
{
    public float X;
    public float Y;
    public float Z;
}

/// <summary>C# 12 InlineArray: 4 adet AcVector3F'i struct icinde blittable bir dizi gibi tutar (tekerlek basina 1).</summary>
[InlineArray(4)]
public struct AcVector3FQuad
{
    private AcVector3F _element0;
}

public enum AcStatus
{
    Off = 0,
    Replay = 1,
    Live = 2,
    Pause = 3,
}

public enum AcSessionType
{
    Unknown = -1,
    Practice = 0,
    Qualify = 1,
    Race = 2,
    Hotlap = 3,
    TimeAttack = 4,
    Drift = 5,
    Drag = 6,
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public unsafe struct SPageFilePhysics
{
    public int PacketId;
    public float Gas;
    public float Brake;
    public float Fuel;
    public int Gear;
    public int Rpms;
    public float SteerAngle;
    public float SpeedKmh;
    public AcVector3F Velocity;
    public AcVector3F AccG;

    public fixed float WheelSlip[4];
    public fixed float WheelLoad[4];
    public fixed float WheelsPressure[4];
    public fixed float WheelAngularSpeed[4];
    public fixed float TyreWear[4];
    public fixed float TyreDirtyLevel[4];
    public fixed float TyreCoreTemperature[4];
    public fixed float CamberRad[4];
    public fixed float SuspensionTravel[4];

    public float Drs;
    public float Tc;
    public float Heading;
    public float Pitch;
    public float Roll;
    public float CgHeight;

    public fixed float CarDamage[5];

    public int NumberOfTyresOut;
    public int PitLimiterOn;
    public float Abs;
    public float KersCharge;
    public float KersInput;
    public int AutoShifterOn;

    public fixed float RideHeight[2];

    public float TurboBoost;
    public float Ballast;
    public float AirDensity;
    public float AirTemp;
    public float RoadTemp;
    public AcVector3F LocalAngularVel;
    public float FinalFF;
    public float PerformanceMeter;
    public int EngineBrake;
    public int ErsRecoveryLevel;
    public int ErsPowerLevel;
    public int ErsHeatCharging;
    public int ErsIsCharging;
    public float KersCurrentKJ;
    public int DrsAvailable;
    public int DrsEnabled;

    public fixed float BrakeTemp[4];

    public float Clutch;

    public fixed float TyreTempI[4];
    public fixed float TyreTempM[4];
    public fixed float TyreTempO[4];

    public int IsAIControlled;

    public AcVector3FQuad TyreContactPoint;
    public AcVector3FQuad TyreContactNormal;
    public AcVector3FQuad TyreContactHeading;

    public float BrakeBias;

    /// <summary>Arac lokal eksenine gore hiz: X = yanal (lateral), Y = dikey, Z = ileri (forward). Slip Angle bundan turetilir.</summary>
    public AcVector3F LocalVelocity;
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public unsafe struct SPageFileGraphics
{
    public int PacketId;
    public AcStatus Status;
    public AcSessionType Session;

    public fixed char CurrentTime[15];
    public fixed char LastTime[15];
    public fixed char BestTime[15];
    public fixed char Split[15];

    public int CompletedLaps;
    public int Position;
    public int ICurrentTime;
    public int ILastTime;
    public int IBestTime;
    public float SessionTimeLeft;
    public float DistanceTraveled;
    public int IsInPit;
    public int CurrentSectorIndex;
    public int LastSectorTime;
    public int NumberOfLaps;

    public fixed char TyreCompound[33];

    public float ReplayTimeMultiplier;
    public float NormalizedCarPosition;

    /// <summary>Aracin dunya konumu (metre): X, Y (yukseklik), Z. Canli harita icin kullanilir.</summary>
    public AcVector3F CarCoordinates;

    // NOT: AC guncellemeleriyle buradan sonra "penaltyTime", "flag", "idealLineOn",
    // "isInPitLane", "surfaceGrip", "mandatoryPitDone" gibi alanlar eklendi. Bu proje
    // onlara ihtiyac duymadigi icin struct bilincli olarak burada kesildi
    // (MemoryMappedViewAccessor'dan sadece bu struct'in boyutu kadar okunur; dosyanin
    // geri kalani yoksayilir - guvenlidir).
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public unsafe struct SPageFileStatic
{
    public fixed char SmVersion[15];
    public fixed char AcVersion[15];

    public int NumberOfSessions;
    public int NumCars;

    public fixed char CarModel[33];
    public fixed char Track[33];
    public fixed char PlayerName[33];
    public fixed char PlayerSurname[33];
    public fixed char PlayerNick[33];

    public int SectorCount;
    public float MaxTorque;
    public float MaxPower;
    public int MaxRpm;
    public float MaxFuel;

    // NOT: Resmi struct'ta bu noktadan sonra suspensionMaxTravel[4], tyreRadius[4] ve
    // dev/aid bayraklari (aidFuelRate, aidTireRate, aidAllowTyreBlankets, ...) gelir.
    // Bu proje icin gerekli olmadiklari icin dahil edilmedi (bkz. yukaridaki not).
}
