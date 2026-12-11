namespace Synx.Telemetry.Backend.Core;

/// <summary>
/// Bir oyun okuyucusunun (AC / ETS2) her tick'te uraettigi, oyuna ozel
/// olmayan, normalize edilmis "ham" arac verisi. PerformanceEngine ve
/// DriftEngine SADECE bu tipe bagimlidir; boylece yeni bir oyun eklemek
/// icin sadece yeni bir ITelemetrySource yazmak yeterli olur.
///
/// Aci birimleri: derece (deg). Hiz: km/h. Konum/hiz vektorleri: metre / metre-saniye.
/// </summary>
public readonly record struct VehicleFrame
{
    public required bool IsValid { get; init; }

    public required float SpeedKmh { get; init; }
    public required int Gear { get; init; }
    public required float RpmCurrent { get; init; }
    public required float RpmMax { get; init; }

    /// <summary>0..1 araliginda gaz pedali.</summary>
    public required float Throttle { get; init; }
    /// <summary>0..1 araliginda fren pedali.</summary>
    public required float Brake { get; init; }
    /// <summary>0..1 araliginda debriyaj (varsa).</summary>
    public float Clutch { get; init; }

    /// <summary>0..1 araliginda el freni. AC'nin shared memory struct'inda karsiligi
    /// yok (native seviyede yayinlanmiyor) - bu yuzden AC icin daima 0. ETS2'de
    /// scs-sdk-plugin'in TruckBool.ParkBrake (bool) alanindan 0/1 olarak gelir.</summary>
    public float Handbrake { get; init; }

    /// <summary>Direksiyon acisi, derece (isaret: sol -, sag +).</summary>
    public float SteerAngleDeg { get; init; }

    /// <summary>Aracin burnunun baktigi yon (yaw), derece, dunya eksenine gore.</summary>
    public float HeadingDeg { get; init; }

    /// <summary>
    /// Aracin kendi lokal eksenine gore hiz bileseni: X = yanal (lateral), Z = ileri (forward).
    /// Slip Angle hesaplamasi bu iki bilesenden turetilir: atan2(lateral, forward).
    /// AC bunu dogrudan saglar (localVelocity). ETS2 icin dunya-uzayi hiz vektoru
    /// aracin heading'ine gore lokale cevrilerek elde edilir (bkz. Ets2TelemetrySource).
    /// </summary>
    public float LocalVelocityLateral { get; init; }
    public float LocalVelocityForward { get; init; }

    /// <summary>Yanal (lateral) G kuvveti - drift siddetinin gostergesi.</summary>
    public float LateralG { get; init; }
    /// <summary>Boyuna (longitudinal) G kuvveti - hizlanma/frenleme siddeti.</summary>
    public float LongitudinalG { get; init; }

    /// <summary>Dunya konumu (metre). Mesafe entegrasyonu icin yedek olarak tutulur.</summary>
    public float WorldPositionX { get; init; }
    public float WorldPositionY { get; init; }
    public float WorldPositionZ { get; init; }

    /// <summary>AC'ye ozel: aracin AI spline'i (fast_lane.ai - bkz. AiSplineProvider) uzerindeki
    /// ilerlemesi, 0..1 (tur basi/sonu = 0/1). AC'nin graphics.normalizedCarPosition alanindan
    /// dogrudan gelir; MapRouteMessage'daki nokta dizisiyle AYNI spline uzerinde oldugundan,
    /// index = round(LapSplinePosition * (PointCount-1)) ile en yakin nokta arama YAPMADAN
    /// dogrudan bulunabilir. ETS2'de karsiligi yok, daima 0.</summary>
    public float LapSplinePosition { get; init; }

    public string? VehicleName { get; init; }
    public string? LocationName { get; init; }

    // ---- Su an SADECE AC'de doldurulan alanlar (ETS2 icin varsayilan 0 kalir -
    // ETS2'nin shared memory'sinde bunlarin karsiligi yok/bu proje icin okunmuyor) ----

    /// <summary>Yakit, litre. AC: physics.fuel. ETS2 de ayni birimi (litre) paylastigi icin
    /// truck_f.fuel buraya yazilir (bkz. Ets2TelemetrySource) - ETS2'ye ozel ek yakit
    /// alanlari (tuketim/menzil/uyari) icin asagidaki ETS2-only bolumune bakin.</summary>
    public float Fuel { get; init; }
    /// <summary>Depo kapasitesi, litre (oturum basina sabit). AC: static.maxFuel. ETS2: config_f.fuelCapacity.</summary>
    public float FuelMax { get; init; }

    /// <summary>Lastik ic sicakligi, santigrat derece (FL/FR/RL/RR). AC: physics.tyreCoreTemperature[0..3].</summary>
    public float TyreTempFl { get; init; }
    public float TyreTempFr { get; init; }
    public float TyreTempRl { get; init; }
    public float TyreTempRr { get; init; }

    /// <summary>Lastik basinci, PSI (FL/FR/RL/RR). AC: physics.wheelsPressure[0..3].</summary>
    public float TyrePressureFl { get; init; }
    public float TyrePressureFr { get; init; }
    public float TyrePressureRl { get; init; }
    public float TyrePressureRr { get; init; }

    /// <summary>Lastik asinma seviyesi (AC'de 100=sifir/yeni lastik, asindikca azalir).
    /// AC: physics.tyreWear[0..3].</summary>
    public float TyreWearFl { get; init; }
    public float TyreWearFr { get; init; }
    public float TyreWearRl { get; init; }
    public float TyreWearRr { get; init; }

    /// <summary>Govde hasari (0=hasarsiz, deger arttikca hasar artar - mutlak bir birim
    /// degil, gorsel deformasyon siddeti). AC: physics.carDamage[0..4] (on/arka/sol/sag/govde).</summary>
    public float DamageFront { get; init; }
    public float DamageRear { get; init; }
    public float DamageLeft { get; init; }
    public float DamageRight { get; init; }
    public float DamageCenter { get; init; }

    /// <summary>Traction control/ABS'in O ANKI seviyesi, 0..1 (aracin TC/ABS basamak sayisina
    /// gore normalize) - Button Box'taki TC +/- ABS +/- kontrolleriyle degisir.
    /// AC: physics.tc / physics.abs.</summary>
    public float TcLevel { get; init; }
    public float AbsLevel { get; init; }
    /// <summary>Fren dengesi, 0..1 (0.5=eşit, 1'e yaklaştikca on agirlikli). AC: physics.brakeBias.</summary>
    public float BrakeBias { get; init; }

    // ---- Su an SADECE ETS2'de doldurulan alanlar (AC icin varsayilan 0/false kalir -
    // AC'nin shared memory'sinde bunlarin karsiligi yok) ----

    /// <summary>Ortalama yakit tuketimi, litre/km (SDK ham birimi). ETS2: truck_f.fuelAvgConsumption.</summary>
    public float FuelAvgConsumption { get; init; }
    /// <summary>Mevcut yakitla gidilebilecek tahmini mesafe, km. ETS2: truck_f.fuelRange.</summary>
    public float FuelRangeKm { get; init; }
    /// <summary>Dusuk yakit uyarisi. ETS2: truck_bool.fuelWarning.</summary>
    public bool FuelWarning { get; init; }

    /// <summary>O anki yoldaki hiz limiti tabelasi, km/h (0 = tabela alginlanmadi). ETS2: truck_f.speedLimit.</summary>
    public float SpeedLimitKmh { get; init; }

    /// <summary>Hiz sabitleyici acik mi. ETS2: truck_bool.cruiseControl.</summary>
    public bool CruiseControlActive { get; init; }
    /// <summary>Hiz sabitleyicinin hedef hizi, km/h. ETS2: truck_f.cruiseControlSpeed (m/s, *3.6 ile cevrildi).</summary>
    public float CruiseControlSpeedKmh { get; init; }

    /// <summary>Retarder'in o anki kademesi (0 = kapali). ETS2: truck_ui.retarderBrake.</summary>
    public int RetarderLevel { get; init; }
    /// <summary>Retarder'in toplam kademe sayisi (arac basina sabit). ETS2: config_ui.retarderStepCount.</summary>
    public int RetarderMax { get; init; }

    /// <summary>Hava tanki basinci, PSI. ETS2: truck_f.airPressure.</summary>
    public float AirPressurePsi { get; init; }
    /// <summary>Hava basinci dusuk uyarisi. ETS2: truck_bool.airPressureWarning.</summary>
    public bool AirPressureWarning { get; init; }
    /// <summary>Hava basinci kritik/acil seviyede. ETS2: truck_bool.airPressureEmergency.</summary>
    public bool AirPressureEmergency { get; init; }
    /// <summary>Yag basinci, PSI. ETS2: truck_f.oilPressure.</summary>
    public float OilPressurePsi { get; init; }
    /// <summary>Yag basinci dusuk uyarisi. ETS2: truck_bool.oilPressureWarning.</summary>
    public bool OilPressureWarning { get; init; }

    /// <summary>Park/sinyal isigi. ETS2: truck_bool.lightsParking.</summary>
    public bool LightsParking { get; init; }
    /// <summary>Kisa far. ETS2: truck_bool.lightsBeamLow.</summary>
    public bool LightsBeamLow { get; init; }
    /// <summary>Uzun far. ETS2: truck_bool.lightsBeamHigh.</summary>
    public bool LightsBeamHigh { get; init; }
    /// <summary>Tepe lambasi (beacon). ETS2: truck_bool.lightsBeacon.</summary>
    public bool LightsBeacon { get; init; }
    /// <summary>Fren isigi (o an frene basiliyor mu gostergesi). ETS2: truck_bool.lightsBrake.</summary>
    public bool LightsBrake { get; init; }
    /// <summary>Geri vites isigi. ETS2: truck_bool.lightsReverse.</summary>
    public bool LightsReverse { get; init; }
    /// <summary>Dortlu flasor. ETS2: truck_bool.lightsHazard.</summary>
    public bool LightsHazard { get; init; }
    /// <summary>On yardimci isik seviyesi (0=kapali, arac basina degisen adim sayisi). ETS2: truck_ui.lightsAuxFront.</summary>
    public int LightsAuxFront { get; init; }
    /// <summary>Tavan yardimci isik seviyesi. ETS2: truck_ui.lightsAuxRoof.</summary>
    public int LightsAuxRoof { get; init; }
    /// <summary>Gosterge paneli aydinlatma parlakligi, 0..1. ETS2: truck_f.lightsDashboard.</summary>
    public float LightsDashboard { get; init; }

    /// <summary>Silecekler calisiyor mu. ETS2: truck_bool.wipers.</summary>
    public bool Wipers { get; init; }
    /// <summary>Diferansiyel kilidi acik mi. ETS2: truck_bool.differentialLock.</summary>
    public bool DiffLock { get; init; }
    /// <summary>Kaldirilabilir aks kaldirilmis mi. ETS2: truck_bool.liftAxle.</summary>
    public bool LiftAxle { get; init; }
    /// <summary>Kaldirilabilir aks gostergesi (panel isigi). ETS2: truck_bool.liftAxleIndicator.</summary>
    public bool LiftAxleIndicator { get; init; }
    /// <summary>Dorsenin kaldirilabilir aksi kaldirilmis mi. ETS2: truck_bool.trailerLiftAxle.</summary>
    public bool TrailerLiftAxle { get; init; }
    /// <summary>Dorse kaldirilabilir aks gostergesi. ETS2: truck_bool.trailerLiftAxleIndicator.</summary>
    public bool TrailerLiftAxleIndicator { get; init; }

    /// <summary>Oyun ici gecen mutlak zaman, dakika - Job zaman damgalariyla ayni referans,
    /// kalan/gecen sure hesaplamak icin kullanilir (baslibasina bir takvim tarihi degildir).
    /// ETS2: common_ui.timeAbs.</summary>
    public long GameTimeMinutes { get; init; }
    /// <summary>Aktif isin baslama zamani, mutlak dakika. ETS2: gameplay_ui.jobStartingTime.</summary>
    public long JobStartingTimeMinutes { get; init; }
    /// <summary>Aktif isin teslim son tarihi, mutlak dakika. ETS2: gameplay_ui.jobFinishedTime.</summary>
    public long JobFinishedTimeMinutes { get; init; }
    /// <summary>En son tamamlanan teslimatin gerceklestigi zaman, mutlak dakika. ETS2: gameplay_ui.jobDeliveredDeliveryTime.</summary>
    public long JobDeliveredDeliveryTimeMinutes { get; init; }
    /// <summary>Zorunlu mola oncesi kalan sure, dakika (negatifse mola gecikmis demektir). ETS2: common_int.restStop.</summary>
    public int RestStopMinutes { get; init; }
    /// <summary>En son teslimatta kazanilan XP. ETS2: gameplay_int.jobDeliveredEarnedXp.</summary>
    public int JobDeliveredEarnedXp { get; init; }
    /// <summary>En son teslimatta kargonun ugradigi hasar, 0..1. ETS2: gameplay_f.jobDeliveredCargoDamage.</summary>
    public float JobDeliveredCargoDamage { get; init; }
    /// <summary>En son teslimatta kat edilen mesafe, km. ETS2: gameplay_f.jobDeliveredDistanceKm.</summary>
    public float JobDeliveredDistanceKm { get; init; }
    /// <summary>Aktif kargonun O ANKI hasari, 0..1. ETS2: job_f.cargoDamage.</summary>
    public float CargoDamage { get; init; }
    /// <summary>Aktif kargonun kutlesi, kg. ETS2: config_f.cargoMass.</summary>
    public float CargoMass { get; init; }
    /// <summary>Su an yuklu bir kargo/is var mi. ETS2: config_bool.isCargoLoaded.</summary>
    public bool IsCargoLoaded { get; init; }
    /// <summary>Aktif is "ozel" (fragile/agir yuk vb.) olarak isaretli mi. ETS2: config_bool.specialJob.</summary>
    public bool SpecialJob { get; init; }

    /// <summary>Yag sicakligi, santigrat derece. ETS2: truck_f.oilTemperature.</summary>
    public float OilTemperature { get; init; }
    /// <summary>Sogutma suyu sicakligi, santigrat derece. ETS2: truck_f.waterTemperature.</summary>
    public float WaterTemperature { get; init; }
    /// <summary>Su sicakligi asiri yuksek uyarisi. ETS2: truck_bool.waterTemperatureWarning.</summary>
    public bool WaterTemperatureWarning { get; init; }
    /// <summary>Aku voltaji, volt. ETS2: truck_f.batteryVoltage.</summary>
    public float BatteryVoltage { get; init; }
    /// <summary>Aku voltaji dusuk uyarisi. ETS2: truck_bool.batteryVoltageWarning.</summary>
    public bool BatteryVoltageWarning { get; init; }
    /// <summary>AdBlue seviyesi, litre. ETS2: truck_f.adblue.</summary>
    public float Adblue { get; init; }
    /// <summary>AdBlue depo kapasitesi, litre. ETS2: config_f.adblueCapacity.</summary>
    public float AdblueCapacity { get; init; }
    /// <summary>AdBlue seviyesi dusuk uyarisi. ETS2: truck_bool.adblueWarning.</summary>
    public bool AdblueWarning { get; init; }
    /// <summary>Motor asinmasi, 0 (yeni) .. 1 (tamamen asinmis). ETS2: truck_f.wearEngine.</summary>
    public float WearEngine { get; init; }
    /// <summary>Sanziman asinmasi, 0..1. ETS2: truck_f.wearTransmission.</summary>
    public float WearTransmission { get; init; }
    /// <summary>Kabin asinmasi, 0..1. ETS2: truck_f.wearCabin.</summary>
    public float WearCabin { get; init; }
    /// <summary>Sasi asinmasi, 0..1. ETS2: truck_f.wearChassis.</summary>
    public float WearChassis { get; init; }
    /// <summary>Tekerlek asinmasi, 0..1. ETS2: truck_f.wearWheels.</summary>
    public float WearWheels { get; init; }
    /// <summary>Toplam kilometre sayaci, km. ETS2: truck_f.truckOdometer.</summary>
    public float TruckOdometerKm { get; init; }
    /// <summary>Fren sicakligi, santigrat derece. ETS2: truck_f.brakeTemperature.</summary>
    public float BrakeTemperature { get; init; }
}
