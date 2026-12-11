using System.IO.MemoryMappedFiles;
using Synx.Telemetry.Backend.Core;

namespace Synx.Telemetry.Backend.Sources.Ets2;

/// <summary>
/// ETS2 / ATS icin, RenCloud/scs-sdk-plugin'in ("Local\SCSTelemetry") yazdigi
/// paylasimli bellegi okuyan kaynak. Bu plugin ETS2'de OYUN TARAFINDAN DEGIL,
/// kullanicinin oyunun "plugins" klasorune elle kopyalamasi gereken bir DLL
/// tarafindan saglanir - kurulum talimati asagida.
/// </summary>
public sealed unsafe class Ets2TelemetrySource : ITelemetrySource
{
    private const string MapName = "Local\\SCSTelemetry";

    private MemoryMappedFile? _mmf;
    private MemoryMappedViewAccessor? _accessor;

    public GameSource Source => GameSource.Ets2;
    public bool IsConnected { get; private set; }

    public bool TryConnect()
    {
        if (IsConnected)
        {
            return true;
        }

        try
        {
            _mmf = MemoryMappedFile.OpenExisting(MapName, MemoryMappedFileRights.Read);
            _accessor = _mmf.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
            IsConnected = true;
            return true;
        }
        catch
        {
            // ETS2 kapali VEYA scs-sdk-plugin.dll oyunun plugins klasorune kurulmamis.
            // Kurulum: RenCloud/scs-sdk-plugin release'inden win_x64/plugins/scs-telemetry.dll
            // dosyasini "...Euro Truck Simulator 2/bin/win_x64/plugins/" klasorune kopyalayin.
            Disconnect();
            return false;
        }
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
            _accessor!.Read(0, out ScsTelemetryMapTruncated t);

            if (!t.SdkActive)
            {
                // scs-sdk-plugin, oyun kapanirken/plugin unload olurken bu bayragi false yapar.
                // Paylasimli bellek biz kendi handle'imizi (mmf/accessor) da kapatana kadar OS
                // tarafindan yasatilir - bunu basarili bir okuma gibi degerlendirip IsValid=false
                // dondurmek, GameSourceManager'in baglantiyi hic dusurmemesine (dashboard'un
                // sonsuza dek "ETS2 bagli" gostermeye devam etmesine) yol aciyordu. Bunun yerine
                // burayi da normal bir baglanti kopmasi gibi ele alip Disconnect() cagiriyoruz -
                // boylece bir sonraki probe'da mapping gercekten kapanmissa yeniden baglanma da
                // dogru sekilde basarisiz olur.
                Disconnect();
                frame = default;
                return false;
            }

            // bkz. Ets2NativeStructs.cs: "LvAcceleration*" alani gercekte arac-lokal HIZ'i
            // (local_linear_velocity), duz "Acceleration*" alani ise gercek IVME'yi
            // (local_linear_acceleration) tasir - RenCloud plugin kaynak kodunda dogrulandi.
            float localVelX = t.TruckFVector.LvAccelerationX;
            float localVelZ = t.TruckFVector.LvAccelerationZ;
            float localAccX = t.TruckFVector.AccelerationX;
            float localAccZ = t.TruckFVector.AccelerationZ;

            // t bir yerel degisken (struct kopyasi) oldugu icin fixed-size buffer alanlarina
            // erisim zaten dogrudan bir pointer verir; ayrica 'fixed' ile sarmalamaya gerek yoktur.
            string truckName = Ets2FixedStringExtensions.ReadFixedString(t.ConfigString.TruckName, 64);
            string cityDst = Ets2FixedStringExtensions.ReadFixedString(t.ConfigString.CityDst, 64);

            frame = new VehicleFrame
            {
                IsValid = true,
                // truck_f.speed m/s'dir ve geri viteste negatiftir; gostergede mutlak km/h kullaniyoruz.
                SpeedKmh = MathF.Abs(t.TruckFloat.Speed) * 3.6f,
                Gear = t.TruckInt.Gear, // SCS SDK: >0 ileri, 0 bosta, <0 geri (AC'nin aksine ayrica normalize gerekmez).
                RpmCurrent = t.TruckFloat.EngineRpm,
                RpmMax = t.ConfigFloat.EngineRpmMax,
                Throttle = t.TruckFloat.GameThrottle,
                Brake = t.TruckFloat.GameBrake,
                Clutch = t.TruckFloat.GameClutch,
                Handbrake = t.TruckBool.ParkBrake ? 1f : 0f,
                // SCS SDK bu araclar icin gercek bir direksiyon acisi (derece) yayinlamaz;
                // -1..1 normalize edilmis "userSteer/gameSteer" degerini kaba bir gosterge
                // olarak dereceye olcekliyoruz (gercek lastik acisi degildir).
                SteerAngleDeg = t.TruckFloat.GameSteer * 100f,
                // <0,1) birim araligi -> <0,360) derece (scs_value_euler_t sozlesmesi).
                HeadingDeg = (float)(t.TruckDPlacement.RotationX * 360.0),
                LocalVelocityLateral = localVelX,
                LocalVelocityForward = localVelZ,
                LateralG = localAccX / 9.81f,
                LongitudinalG = localAccZ / 9.81f,
                WorldPositionX = (float)t.TruckDPlacement.CoordinateX,
                WorldPositionY = (float)t.TruckDPlacement.CoordinateY,
                WorldPositionZ = (float)t.TruckDPlacement.CoordinateZ,
                VehicleName = truckName,
                LocationName = cityDst,

                // AC ile ortak birim (litre) oldugu icin genel Fuel/FuelMax alanlarina yaziliyor.
                Fuel = t.TruckFloat.Fuel,
                FuelMax = t.ConfigFloat.FuelCapacity,
                FuelAvgConsumption = t.TruckFloat.FuelAvgConsumption,
                FuelRangeKm = t.TruckFloat.FuelRange,
                FuelWarning = t.TruckBool.FuelWarning,

                SpeedLimitKmh = t.TruckFloat.SpeedLimit,

                CruiseControlActive = t.TruckBool.CruiseControl,
                CruiseControlSpeedKmh = t.TruckFloat.CruiseControlSpeed * 3.6f,

                RetarderLevel = (int)t.TruckUi.RetarderBrake,
                RetarderMax = (int)t.ConfigUi.RetarderStepCount,

                AirPressurePsi = t.TruckFloat.AirPressure,
                AirPressureWarning = t.TruckBool.AirPressureWarning,
                AirPressureEmergency = t.TruckBool.AirPressureEmergency,
                OilPressurePsi = t.TruckFloat.OilPressure,
                OilPressureWarning = t.TruckBool.OilPressureWarning,

                LightsParking = t.TruckBool.LightsParking,
                LightsBeamLow = t.TruckBool.LightsBeamLow,
                LightsBeamHigh = t.TruckBool.LightsBeamHigh,
                LightsBeacon = t.TruckBool.LightsBeacon,
                LightsBrake = t.TruckBool.LightsBrake,
                LightsReverse = t.TruckBool.LightsReverse,
                LightsHazard = t.TruckBool.LightsHazard,
                LightsAuxFront = (int)t.TruckUi.LightsAuxFront,
                LightsAuxRoof = (int)t.TruckUi.LightsAuxRoof,
                LightsDashboard = t.TruckFloat.LightsDashboard,

                Wipers = t.TruckBool.Wipers,
                DiffLock = t.TruckBool.DifferentialLock,
                LiftAxle = t.TruckBool.LiftAxle,
                LiftAxleIndicator = t.TruckBool.LiftAxleIndicator,
                TrailerLiftAxle = t.TruckBool.TrailerLiftAxle,
                TrailerLiftAxleIndicator = t.TruckBool.TrailerLiftAxleIndicator,

                GameTimeMinutes = t.CommonUi.TimeAbs,
                JobStartingTimeMinutes = t.GameplayUi.JobStartingTime,
                JobFinishedTimeMinutes = t.GameplayUi.JobFinishedTime,
                JobDeliveredDeliveryTimeMinutes = t.GameplayUi.JobDeliveredDeliveryTime,
                RestStopMinutes = t.CommonInt.RestStop,
                JobDeliveredEarnedXp = t.GameplayInt.JobDeliveredEarnedXp,
                JobDeliveredCargoDamage = t.GameplayFloat.JobDeliveredCargoDamage,
                JobDeliveredDistanceKm = t.GameplayFloat.JobDeliveredDistanceKm,
                CargoDamage = t.JobFloat.CargoDamage,
                CargoMass = t.ConfigFloat.CargoMass,
                IsCargoLoaded = t.ConfigBool.IsCargoLoaded,
                SpecialJob = t.ConfigBool.SpecialJob,

                OilTemperature = t.TruckFloat.OilTemperature,
                WaterTemperature = t.TruckFloat.WaterTemperature,
                WaterTemperatureWarning = t.TruckBool.WaterTemperatureWarning,
                BatteryVoltage = t.TruckFloat.BatteryVoltage,
                BatteryVoltageWarning = t.TruckBool.BatteryVoltageWarning,
                Adblue = t.TruckFloat.Adblue,
                AdblueCapacity = t.ConfigFloat.AdblueCapacity,
                AdblueWarning = t.TruckBool.AdblueWarning,
                WearEngine = t.TruckFloat.WearEngine,
                WearTransmission = t.TruckFloat.WearTransmission,
                WearCabin = t.TruckFloat.WearCabin,
                WearChassis = t.TruckFloat.WearChassis,
                WearWheels = t.TruckFloat.WearWheels,
                TruckOdometerKm = t.TruckFloat.TruckOdometer,
                BrakeTemperature = t.TruckFloat.BrakeTemperature,
            };
            return true;
        }
        catch
        {
            Disconnect();
            frame = default;
            return false;
        }
    }

    public void Disconnect()
    {
        _accessor?.Dispose();
        _mmf?.Dispose();
        _accessor = null;
        _mmf = null;
        IsConnected = false;
    }

    public void Dispose() => Disconnect();
}
