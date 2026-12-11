using System.IO.MemoryMappedFiles;
using Synx.Telemetry.Backend.Core;

namespace Synx.Telemetry.Backend.Sources.AssettoCorsa;

/// <summary>
/// Assetto Corsa'nin resmi Shared Memory arayuzunu okuyan kaynak.
/// Baglanti kurulumu (TryConnect) DUSUK frekansta (bkz. Engine/GameSourceManager),
/// kare okuma (TryReadFrame) ise 60Hz dongude cagrilir.
/// </summary>
public sealed unsafe class AssettoCorsaTelemetrySource : ITelemetrySource
{
    private const string PhysicsMapName = "Local\\acpmf_physics";
    private const string GraphicsMapName = "Local\\acpmf_graphics";
    private const string StaticMapName = "Local\\acpmf_static";

    private MemoryMappedFile? _physicsMmf;
    private MemoryMappedFile? _graphicsMmf;
    private MemoryMappedFile? _staticMmf;
    private MemoryMappedViewAccessor? _physicsAccessor;
    private MemoryMappedViewAccessor? _graphicsAccessor;
    private MemoryMappedViewAccessor? _staticAccessor;

    // Static sayfa oturum basina bir kez yazildigi icin bagliligi kurulunca tek sefer okunup
    // 60Hz dongude tekrar tekrar okunmaz (gereksiz maliyet).
    private string _cachedCarModel = string.Empty;
    private string _cachedTrack = string.Empty;
    private int _cachedMaxRpm;
    private float _cachedMaxFuel;

    // acs.exe kapandiktan sonra da Windows, BIZIM ac tuttugumuz handle yuzunden shared memory
    // section'ini yasatmaya devam eder - bu yuzden OpenExisting/Read hicbir zaman exception
    // firlatmaz ve normalde "baglanti koptu" hic tetiklenmez. Bunun yerine graphics.PacketId'nin
    // (acs.exe hayattayken menude bile her render karesinde artar) donup donmedigini izliyoruz.
    private static readonly TimeSpan StaleTimeout = TimeSpan.FromSeconds(2);
    private int _lastGraphicsPacketId = -1;
    private DateTime _lastGraphicsPacketChangeUtc = DateTime.MinValue;

    public GameSource Source => GameSource.AssettoCorsa;
    public bool IsConnected { get; private set; }

    public bool TryConnect()
    {
        if (IsConnected)
        {
            return true;
        }

        try
        {
            _physicsMmf = MemoryMappedFile.OpenExisting(PhysicsMapName, MemoryMappedFileRights.Read);
            _graphicsMmf = MemoryMappedFile.OpenExisting(GraphicsMapName, MemoryMappedFileRights.Read);
            _staticMmf = MemoryMappedFile.OpenExisting(StaticMapName, MemoryMappedFileRights.Read);

            _physicsAccessor = _physicsMmf.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
            _graphicsAccessor = _graphicsMmf.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
            _staticAccessor = _staticMmf.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);

            CacheStaticData();

            _lastGraphicsPacketId = -1;
            _lastGraphicsPacketChangeUtc = DateTime.UtcNow;

            IsConnected = true;
            return true;
        }
        catch
        {
            // Oyun kapali veya shared memory henuz olusmamis - hata firlatmadan sessizce basarisiz ol.
            Disconnect();
            return false;
        }
    }

    private void CacheStaticData()
    {
        _staticAccessor!.Read(0, out SPageFileStatic s);

        // s bir yerel degisken (struct kopyasi) oldugu icin fixed-size buffer alanlarina
        // erisim zaten dogrudan bir pointer verir; ayrica 'fixed' ile sarmalamaya gerek
        // yoktur (CS0213: "already fixed expression").
        _cachedCarModel = AcFixedStringExtensions.ReadFixedString(s.CarModel, 33);
        _cachedTrack = AcFixedStringExtensions.ReadFixedString(s.Track, 33);
        _cachedMaxRpm = s.MaxRpm;
        _cachedMaxFuel = s.MaxFuel;
    }

    public bool TryReadFrame(out VehicleFrame frame)
    {
        if (!IsConnected)
        {
            frame = default;
            return false;
        }

        try
        {
            _physicsAccessor!.Read(0, out SPageFilePhysics physics);
            _graphicsAccessor!.Read(0, out SPageFileGraphics graphics);

            if (graphics.PacketId != _lastGraphicsPacketId)
            {
                _lastGraphicsPacketId = graphics.PacketId;
                _lastGraphicsPacketChangeUtc = DateTime.UtcNow;
            }
            else if (DateTime.UtcNow - _lastGraphicsPacketChangeUtc > StaleTimeout)
            {
                // graphics.PacketId StaleTimeout suresince hic degismedi - acs.exe artik
                // yazmiyor (kapandi), sadece bizim eski handle'imiz section'i ayakta tutuyordu.
                Disconnect();
                frame = default;
                return false;
            }

            // Oyun menude / replay izliyorsa veri anlamsizdir; baglantiyi KOPARMIYORUZ
            // (oyun hala acik), sadece bu karenin gecersiz oldugunu isaretliyoruz.
            if (graphics.Status != AcStatus.Live)
            {
                frame = new VehicleFrame { IsValid = false, SpeedKmh = 0, Gear = 0, RpmCurrent = 0, RpmMax = _cachedMaxRpm, Throttle = 0, Brake = 0 };
                return true;
            }

            // Static sayfa HER YENI OTURUMDA (Content Manager'dan pist/arac degistirip
            // "Drive"a basildiginda) yeniden yazilir - ama acs.exe surecinin KENDISI
            // yeniden baslamayabilir (ayni shared memory bagliligi acik kalir). Bu
            // yuzden pist/arac adini SADECE TryConnect'te BIR KEZ onbellege almak,
            // kullanici oyun icinde pist degistirdiginde eski isimde takili kalmaya
            // sebep olurdu - bu yuzden her karede (ucuz bir bellek kopyasi) tazelenir.
            CacheStaticData();

            // AC'nin resmi dokumantasyonuna gore accG bileşenleri arac lokal eksenindedir:
            // X = yanal (lateral) G, Y = dikey, Z = boyuna (longitudinal) G.
            float lateralG = physics.AccG.X;
            float longitudinalG = physics.AccG.Z;

            frame = new VehicleFrame
            {
                IsValid = true,
                SpeedKmh = physics.SpeedKmh,
                // AC ham Gear degeri: 0=Geri, 1=Bosta, 2=1.vites... -1 ile normalize ediyoruz:
                // -1=Geri, 0=Bosta, 1=1.vites, 2=2.vites, ...
                Gear = physics.Gear - 1,
                RpmCurrent = physics.Rpms,
                RpmMax = _cachedMaxRpm,
                Throttle = physics.Gas,
                Brake = physics.Brake,
                Clutch = physics.Clutch,
                // physics.SteerAngle zaten derece cinsinden gelir (araca gore kilit acisiyla olceklenir).
                SteerAngleDeg = physics.SteerAngle,
                // physics.Heading radyan cinsindendir (yaw, dunya eksenine gore).
                HeadingDeg = physics.Heading * (180f / MathF.PI),
                LocalVelocityLateral = physics.LocalVelocity.X,
                LocalVelocityForward = physics.LocalVelocity.Z,
                LateralG = lateralG,
                LongitudinalG = longitudinalG,
                // graphics.carCoordinates: dunya konumu (metre) - canli harita (map.png + map.ini) icin.
                WorldPositionX = graphics.CarCoordinates.X,
                WorldPositionY = graphics.CarCoordinates.Y,
                WorldPositionZ = graphics.CarCoordinates.Z,
                LapSplinePosition = graphics.NormalizedCarPosition,
                VehicleName = _cachedCarModel,
                LocationName = _cachedTrack,

                Fuel = physics.Fuel,
                FuelMax = _cachedMaxFuel,

                // Kunos sirasi: [0]=on-sol (FL), [1]=on-sag (FR), [2]=arka-sol (RL), [3]=arka-sag (RR).
                TyreTempFl = physics.TyreCoreTemperature[0],
                TyreTempFr = physics.TyreCoreTemperature[1],
                TyreTempRl = physics.TyreCoreTemperature[2],
                TyreTempRr = physics.TyreCoreTemperature[3],
                TyrePressureFl = physics.WheelsPressure[0],
                TyrePressureFr = physics.WheelsPressure[1],
                TyrePressureRl = physics.WheelsPressure[2],
                TyrePressureRr = physics.WheelsPressure[3],
                TyreWearFl = physics.TyreWear[0],
                TyreWearFr = physics.TyreWear[1],
                TyreWearRl = physics.TyreWear[2],
                TyreWearRr = physics.TyreWear[3],

                // Kunos sirasi: [0]=on, [1]=arka, [2]=sol, [3]=sag, [4]=govde (merkez).
                DamageFront = physics.CarDamage[0],
                DamageRear = physics.CarDamage[1],
                DamageLeft = physics.CarDamage[2],
                DamageRight = physics.CarDamage[3],
                DamageCenter = physics.CarDamage[4],

                TcLevel = physics.Tc,
                AbsLevel = physics.Abs,
                BrakeBias = physics.BrakeBias,
            };
            return true;
        }
        catch
        {
            // Bellek erisimi sirasinda hata = oyun kapandi/crash oldu -> baglantiyi tamamen kopar.
            Disconnect();
            frame = default;
            return false;
        }
    }

    public void Disconnect()
    {
        _physicsAccessor?.Dispose();
        _graphicsAccessor?.Dispose();
        _staticAccessor?.Dispose();
        _physicsMmf?.Dispose();
        _graphicsMmf?.Dispose();
        _staticMmf?.Dispose();

        _physicsAccessor = null;
        _graphicsAccessor = null;
        _staticAccessor = null;
        _physicsMmf = null;
        _graphicsMmf = null;
        _staticMmf = null;

        IsConnected = false;
    }

    public void Dispose() => Disconnect();
}
