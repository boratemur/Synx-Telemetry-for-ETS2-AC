using System.Diagnostics;
using System.Linq;
using System.Text.Json;
using System.Threading;
using Synx.Telemetry.Backend.Core;
using Synx.Telemetry.Backend.Logging;
using Synx.Telemetry.Backend.Networking;
using Synx.Telemetry.Backend.Processing;
using Synx.Telemetry.Backend.Sources;
using Synx.Telemetry.Backend.Sources.AssettoCorsa;

namespace Synx.Telemetry.Backend.Engine;

/// <summary>
/// Uygulamanin kalbi: sabit 60Hz (~16.6ms) dongude
///   oku (aktif oyun kaynagindan) -> isle (drag+drift motorlari) -> yayinla (WebSocket)
/// zincirini calistirir. PeriodicTimer, .NET'te bu tur sabit-adimli dongulerdeki
/// standart, dusuk-jitter arac; tam mikrosaniye hassasiyeti gerekmeyen (Wi-Fi uzerinden
/// JSON yayini) bu senaryo icin yeterlidir.
/// </summary>
public sealed class TelemetryEngine : IAsyncDisposable
{
    private static readonly TimeSpan TickInterval = TimeSpan.FromSeconds(1.0 / 60.0);
    private static readonly TimeSpan ProbeInterval = TimeSpan.FromSeconds(1.0);

    private readonly TelemetryWebSocketServer _server;
    private readonly GameSourceManager _sourceManager;
    private readonly PerformanceEngine _performanceEngine = new();
    private readonly DriftEngine _driftEngine = new();
    private readonly TelemetryData _data = new();

    // AC canli harita: pist degistiginde secilen duzenin harita verisi (fast_lane.ai VARSA
    // mapRoute, YOKSA map.png fallback'i olarak trackMap - bkz. Tick()) BIR KEZ gonderilir -
    // bkz. RunAsync. _lastLayoutAttempt, ayni pist icin (hicbir kaynak bulunamasa dahi) her
    // tick'te diski tekrar taramamak icindir.
    private string? _lastLayoutAttempt;
    private string? _pendingLayoutTrack;
    // LoadTrackLayoutCandidates (ayri thread) TUM duzen adaylarini (fast_lane.ai VE/VEYA
    // map.png verisiyle birlikte) buraya yukler; Tick() (60Hz thread) GERCEK aktif duzeni
    // secip uygun mesaji olusturur - bkz. TryMatchConfigTrack/SelectBestTrackLayoutCandidate.
    //
    // TrackId de birlikte saklanir - KRITIK bir yaris durumunu (race condition) onlemek
    // icin: adaylar diskten YUKLENIRKEN (Task.Run, birkac yuz ms surebilir) kullanici
    // BASKA bir pist'e geçebilir. Bu durumda adaylar gelip Tick()'e ulastiginda, o anki
    // frame ARTIK farkli bir pistin (LocationName) telemetrisini tasiyor olur - eger
    // TrackId kontrolu OLMASAYDI, kod eski pistin duzen adaylarini YENI pistin canli
    // carX/carZ'ina gore "en iyi uyan" diye secip yanlislikla uygulardi.
    private (string TrackId, IReadOnlyList<TrackLayoutCandidate> Candidates, string? ConfigTrack)? _pendingCandidates;

    // AC AI spline (fast_lane.ai - bkz. AiSplineProvider/MapRouteMessage): istemcideki
    // CANLI HARITA, VARSA dogrudan bu nokta dizisinden cizilir (TERCIH EDILEN kaynak).
    private byte[]? _lastMapRouteJson;
    private byte[]? _pendingMapRouteBroadcast;

    // AC map.png/map.ini FALLBACK'i: SADECE secilen duzende fast_lane.ai bulunamazsa
    // kullanilir (ör. Shuto Revival Project gibi AI-line'siz touge/highway mod'lari) -
    // bkz. TrackMapMessage/TrackLayoutProvider dosya-ustu yorumlari.
    private byte[]? _lastTrackMapJson;
    private byte[]? _pendingTrackMapBroadcast;

    // AC AI spline: pit_lane.ai (pit seridinin KENDI cizgisi - fast_lane.ai'den ayri,
    // pistin racing line'indan yanal olarak geri cekilmis) AYNI dosya formatini/AYNI
    // "pist basina bir kez" yasam dongusunu paylasir - bkz. AiSplineProvider.TryLoad'in
    // fileName parametresi. MapRouteMessage SINIFI tekrar kullanilir, sadece Type alani
    // "pitLaneRoute" olarak degistirilir (istemci "type" alanindan ayirt eder).
    private byte[]? _lastPitLaneRouteJson;
    private byte[]? _pendingPitLaneRouteBroadcast;

    public TelemetryEngine(TelemetryWebSocketServer server, IEnumerable<ITelemetrySource> sources)
    {
        _server = server;
        _sourceManager = new GameSourceManager(sources, ProbeInterval);
        _server.RegisterWelcomePayloadProvider(() => _lastMapRouteJson);
        _server.RegisterWelcomePayloadProvider(() => _lastTrackMapJson);
        _server.RegisterWelcomePayloadProvider(() => _lastPitLaneRouteJson);
    }

    public async Task RunAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TickInterval);
        var stopwatch = Stopwatch.StartNew();
        double lastElapsedSeconds = 0;

        while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
        {
            double nowElapsedSeconds = stopwatch.Elapsed.TotalSeconds;
            double dtSeconds = nowElapsedSeconds - lastElapsedSeconds;
            lastElapsedSeconds = nowElapsedSeconds;
            if (dtSeconds <= 0)
            {
                dtSeconds = 1.0 / 60.0;
            }

            byte[]? json;
            try
            {
                Tick(dtSeconds);
                json = JsonSerializer.SerializeToUtf8Bytes(_data, TelemetryJsonContext.Default.TelemetryData);
            }
            catch (Exception ex)
            {
                // Tick() oyunun paylasimli bellegini/diskteki pist dosyalarini okuyor -
                // ör. oyun tam bu anda kapanirken/pist degistirirken beklenmedik bir
                // durum (torn read, kilitli dosya vb.) exception'a donusebilir. Bu TEK
                // kare'yi loglayip atlamak, WebSocket'e bagli TUM istemcilerin
                // baglantisini koparan bir process-crash'e tercih edilir - bkz.
                // "oyun acildiktan bir sure sonra coker" hata raporu.
                CrashLogger.LogException("TelemetryEngine.Tick", ex);
                json = null;
            }

            if (json is not null)
            {
                await _server.BroadcastAsync(json, ct).ConfigureAwait(false);
            }

            if (_pendingLayoutTrack is { } trackToLoad)
            {
                _pendingLayoutTrack = null;
                // LoadTrackLayoutCandidates'in ic kismi (AC klasoru arama + dosya okuma)
                // SENKRON/bloklayici IO'dur; Task.Run OLMADAN cagirmak bu senkron kismi
                // YINE DE bu (60Hz) thread'de calistirirdi - Task.Run ile gercekten
                // thread pool'a devredilir, 60Hz dongusu bloklanmaz.
                _ = Task.Run(() => LoadTrackLayoutCandidates(trackToLoad), ct);
            }

            if (_pendingMapRouteBroadcast is { } routeJson)
            {
                _pendingMapRouteBroadcast = null;
                await _server.BroadcastAsync(routeJson, ct).ConfigureAwait(false);
            }

            if (_pendingTrackMapBroadcast is { } mapJson)
            {
                _pendingTrackMapBroadcast = null;
                await _server.BroadcastAsync(mapJson, ct).ConfigureAwait(false);
            }

            if (_pendingPitLaneRouteBroadcast is { } pitRouteJson)
            {
                _pendingPitLaneRouteBroadcast = null;
                await _server.BroadcastAsync(pitRouteJson, ct).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Pist icin TUM duzen (layout) adaylarini (fast_lane.ai'den cikarilmis nokta
    /// dizileriyle birlikte) VE (varsa) race.ini'nin bildirdigi aktif CONFIG_TRACK degerini
    /// diskten yukler - secim Tick() tarafinda yapilir, bkz. TryMatchConfigTrack/
    /// SelectBestTrackLayoutCandidate.</summary>
    private void LoadTrackLayoutCandidates(string trackId)
    {
        try
        {
            var tracksFolder = AcInstallLocator.TryFindTracksFolder();
            var candidates = tracksFolder is null ? null : TrackLayoutProvider.TryGetCandidates(tracksFolder, trackId);
            _pendingCandidates = candidates is { Count: > 0 } ? (trackId, candidates, ReadActiveConfigTrackWithRetry(trackId)) : null;
        }
        catch
        {
            // Cizgi bulunamadi/okunamadi - AC klasoru beklenmedik bir sekilde yapilandirilmis
            // olabilir; canli telemetriyi etkilememesi icin sessizce yutulur.
            _pendingCandidates = null;
        }
    }

    /// <summary>Pist degisimi algilandigi anda Content Manager/AC race.ini'yi HENUZ
    /// guncellememis olabilir (yazma islemi bizim okumamizla yaris halinde) - bu yuzden
    /// TRACK alani beklenen trackId ile eslesene kadar (ya da vazgecme suresi dolana
    /// kadar) kisa araliklarla tekrar denenir. Bu metod zaten arka plan thread'inde
    /// (Task.Run) calisiyor, Thread.Sleep 60Hz dongusunu ETKİLEMEZ.</summary>
    private static string? ReadActiveConfigTrackWithRetry(string trackId)
    {
        const int maxAttempts = 12;
        const int delayMs = 500;

        for (int attempt = 0; attempt < maxAttempts; attempt++)
        {
            var configTrack = TryReadActiveConfigTrack(trackId);
            if (configTrack is not null)
            {
                return configTrack;
            }

            if (attempt < maxAttempts - 1)
            {
                Thread.Sleep(delayMs);
            }
        }

        return null;
    }

    /// <summary>AC/Content Manager'in HER oturum basinda yazdigi Documents\Assetto Corsa\
    /// cfg\race.ini dosyasindan, [RACE] bolumunun TRACK'i istenen trackId ile eslesiyorsa
    /// CONFIG_TRACK degerini (bos string dahil - "kok/varsayilan duzen" anlamina gelir)
    /// dondurur; dosya yoksa, okunamazsa ya da TRACK BASKA bir pist icin ise (eski/durgun
    /// veri - ör. cok daha once baska bir sunucuda oynanmis bir online oturumdan kalma)
    /// null doner - bu durumda arayan taraf SelectBestTrackLayoutCandidate'e duser. Bu,
    /// AC'nin shared memory'sinin hic vermedigi "hangi duzen (layout) aktif" bilgisini
    /// GUVENILIR sekilde saglayan tek kaynak (bkz. TrackLayoutProvider dosya-ustu yorumu) -
    /// CSP'nin kendi Lua API'si (ac.getTrackFullID) de muhtemelen ayni kaynaga dayanir,
    /// ama Lua sadece AC'nin kendi surecinde calisir, bizim disaridaki C# backend'imiz
    /// bu API'yi cagiramaz; dosyayi dogrudan okumak bizim icin ayni bilgiye ulasmanin
    /// tek yolu. FileShare.ReadWrite ile aciyoruz - AC/CM dosyayi TAM O ANDA yaziyor
    /// olabilir, paylasimli okumadan salt-okunur acmak IOException fırlatabilirdi.</summary>
    private static string? TryReadActiveConfigTrack(string trackId)
    {
        try
        {
            var raceIniPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "Assetto Corsa", "cfg", "race.ini");
            if (!File.Exists(raceIniPath))
            {
                return null;
            }

            string? track = null;
            string? configTrack = null;
            string currentSection = string.Empty;

            using var fileStream = new FileStream(raceIniPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(fileStream);
            string? rawLine;
            while ((rawLine = reader.ReadLine()) is not null)
            {
                var line = rawLine.Trim();
                if (line.Length == 0 || line[0] == ';')
                {
                    continue;
                }

                if (line.Length > 1 && line[0] == '[' && line[^1] == ']')
                {
                    currentSection = line[1..^1];
                    continue;
                }

                if (!currentSection.Equals("RACE", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var eq = line.IndexOf('=');
                if (eq <= 0)
                {
                    continue;
                }

                var key = line[..eq].Trim();
                var value = line[(eq + 1)..].Trim();
                if (key.Equals("TRACK", StringComparison.OrdinalIgnoreCase))
                {
                    track = value;
                }
                else if (key.Equals("CONFIG_TRACK", StringComparison.OrdinalIgnoreCase))
                {
                    configTrack = value;
                }
            }

            return track is not null && track.Equals(trackId, StringComparison.OrdinalIgnoreCase)
                ? configTrack ?? string.Empty
                : null;
        }
        catch (IOException)
        {
            // Dosya tam o an baska bir islem tarafindan yaziliyor/kilitli olabilir -
            // bu tick'te yoksay, bir sonraki denemede (hala pending ise) tekrar dener.
            return null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>configTrack null ise (race.ini bulunamadi/eslesmedi) ya da adaylar arasinda
    /// bu LayoutId'ye sahip biri yoksa null doner - arayan taraf bu durumda konum-tabanli
    /// tahmine (SelectBestTrackLayoutCandidate) duser.</summary>
    private static TrackLayoutCandidate? TryMatchConfigTrack(IReadOnlyList<TrackLayoutCandidate> candidates, string? configTrack)
    {
        if (configTrack is null)
        {
            return null;
        }

        foreach (var candidate in candidates)
        {
            if (candidate.LayoutId.Equals(configTrack, StringComparison.OrdinalIgnoreCase))
            {
                return candidate;
            }
        }

        return null;
    }

    /// <summary>AC'nin resmi shared memory'si hangi PIST DUZENI'nin (layout) aktif oldugunu
    /// bildirmez (bkz. TrackLayoutProvider) - birden fazla aday varsa (ör. ks_monza66'nin
    /// full/junior/road duzenleri), ilk canli carX/carZ ornegini HER adayin KENDI dunya
    /// sinir kutusuna (bounding box - VARSA fast_lane.ai noktalarindan, YOKSA map.ini'nin
    /// SCALE_FACTOR/OFFSET'inden, bkz. CandidateWorldBounds) gore normalize edip [0,1]
    /// araligina en az tasan (yani aracin GERCEKTEN icinde bulundugu) adayi kazanan
    /// sayariz - bu SADECE race.ini'den bir cevap gelmeyince (bkz. TryMatchConfigTrack)
    /// son care olarak kullanilir; ayni fiziksel alani paylasan duzenlerde (ör. Monza'nin
    /// farkli konfigurasyonlari) yanilabilir.</summary>
    private static TrackLayoutCandidate SelectBestTrackLayoutCandidate(IReadOnlyList<TrackLayoutCandidate> candidates, float worldX, float worldZ)
    {
        if (candidates.Count == 1)
        {
            return candidates[0];
        }

        var best = candidates[0];
        float bestScore = float.MaxValue;
        foreach (var candidate in candidates)
        {
            var (minX, maxX, minZ, maxZ) = CandidateWorldBounds(candidate);
            float dx = maxX - minX;
            float dz = maxZ - minZ;
            float rx = dx > 0f ? (worldX - minX) / dx : 0.5f;
            float rz = dz > 0f ? (worldZ - minZ) / dz : 0.5f;
            // Aralik disina her ne kadar tastiysa (0 ise tam icinde) - en dusuk skor kazanir.
            float score = Math.Max(0f, -rx) + Math.Max(0f, rx - 1f) + Math.Max(0f, -rz) + Math.Max(0f, rz - 1f);
            if (score < bestScore)
            {
                bestScore = score;
                best = candidate;
            }
        }

        return best;
    }

    /// <summary>Bir adayin dunya-koordinati sinir kutusu - VARSA fast_lane.ai noktalarindan
    /// (dogrudan, en guvenilir kaynak), YOKSA map.ini'nin SCALE_FACTOR/OFFSET'inden
    /// (piksel = (worldX+offsetX)/scale formulunun tersi, bkz. TrackMapMessage) turetilir.</summary>
    private static (float MinX, float MaxX, float MinZ, float MaxZ) CandidateWorldBounds(TrackLayoutCandidate candidate)
    {
        if (candidate.FastLanePoints is { Length: > 0 } points)
        {
            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            foreach (var p in points)
            {
                if (p.X < minX) minX = p.X;
                if (p.X > maxX) maxX = p.X;
                if (p.Z < minZ) minZ = p.Z;
                if (p.Z > maxZ) maxZ = p.Z;
            }
            return (minX, maxX, minZ, maxZ);
        }

        return (-candidate.PngXOffset, candidate.PngWidth * candidate.PngScaleFactor - candidate.PngXOffset,
                -candidate.PngZOffset, candidate.PngHeight * candidate.PngScaleFactor - candidate.PngZOffset);
    }

    /// <summary>AiSplinePoint[] (fast_lane.ai ya da pit_lane.ai'den) MapRouteMessage'in
    /// paralel-dizi (structure-of-arrays) formatina cevrilir - iki cagiran (mapRoute/
    /// pitLaneRoute) da AYNI donusumu paylasir, sadece "type" degeri farklidir.</summary>
    private static MapRouteMessage BuildRouteMessage(AiSplinePoint[] points, string track, string type)
    {
        var message = new MapRouteMessage
        {
            Type = type,
            Track = track,
            X = new float[points.Length],
            Y = new float[points.Length],
            Z = new float[points.Length],
            LengthM = new float[points.Length],
        };
        for (int i = 0; i < points.Length; i++)
        {
            message.X[i] = points[i].X;
            message.Y[i] = points[i].Y;
            message.Z[i] = points[i].Z;
            message.LengthM[i] = points[i].LengthM;
        }
        return message;
    }

    private void Tick(double dtSeconds)
    {
        long nowUtcMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        _sourceManager.ProbeIfDue(DateTime.UtcNow);

        var active = _sourceManager.Active;
        VehicleFrame frame = default;
        bool haveFrame = false;

        if (active is not null)
        {
            haveFrame = active.TryReadFrame(out frame);
            if (!haveFrame)
            {
                _sourceManager.NotifyReadFailed();
                active = null;
            }
        }

        _data.TimestampUtcMs = nowUtcMs;
        _data.Source = active?.Source ?? GameSource.None;
        _data.IsGameRunning = active is not null;

        if (!haveFrame || !frame.IsValid)
        {
            // Oyun kapali VEYA menude/replay'de - hiz/gaz/vites gibi anlik degerleri
            // sifirla ama son drag/drift OZETLERINI (Performance/LastDriftSession)
            // koru, boylece istemci kosu bittikten sonra da sonucu gorebilsin.
            _data.SpeedKmh = 0;
            _data.Throttle = 0;
            _data.Brake = 0;
            _data.Handbrake = 0;
            return;
        }

        _data.Gear = frame.Gear;
        _data.SpeedKmh = frame.SpeedKmh;
        _data.RpmCurrent = frame.RpmCurrent;
        _data.RpmMax = frame.RpmMax;
        _data.Throttle = frame.Throttle;
        _data.Brake = frame.Brake;
        _data.Clutch = frame.Clutch;
        _data.Handbrake = frame.Handbrake;

        _data.Fuel = frame.Fuel;
        _data.FuelMax = frame.FuelMax;
        _data.TyreTempFl = frame.TyreTempFl;
        _data.TyreTempFr = frame.TyreTempFr;
        _data.TyreTempRl = frame.TyreTempRl;
        _data.TyreTempRr = frame.TyreTempRr;
        _data.TyrePressureFl = frame.TyrePressureFl;
        _data.TyrePressureFr = frame.TyrePressureFr;
        _data.TyrePressureRl = frame.TyrePressureRl;
        _data.TyrePressureRr = frame.TyrePressureRr;
        _data.TyreWearFl = frame.TyreWearFl;
        _data.TyreWearFr = frame.TyreWearFr;
        _data.TyreWearRl = frame.TyreWearRl;
        _data.TyreWearRr = frame.TyreWearRr;
        _data.DamageFront = frame.DamageFront;
        _data.DamageRear = frame.DamageRear;
        _data.DamageLeft = frame.DamageLeft;
        _data.DamageRight = frame.DamageRight;
        _data.DamageCenter = frame.DamageCenter;
        _data.TcLevel = frame.TcLevel;
        _data.AbsLevel = frame.AbsLevel;
        _data.BrakeBias = frame.BrakeBias;
        _data.SteerAngleDeg = frame.SteerAngleDeg;
        _data.LateralG = frame.LateralG;
        _data.LongitudinalG = frame.LongitudinalG;
        _data.VehicleName = frame.VehicleName ?? string.Empty;
        _data.LocationName = frame.LocationName ?? string.Empty;
        _data.WorldX = frame.WorldPositionX;
        _data.WorldZ = frame.WorldPositionZ;
        _data.HeadingDeg = frame.HeadingDeg;
        _data.LapSplinePosition = frame.LapSplinePosition;

        _data.FuelAvgConsumption = frame.FuelAvgConsumption;
        _data.FuelRangeKm = frame.FuelRangeKm;
        _data.FuelWarning = frame.FuelWarning;
        _data.SpeedLimitKmh = frame.SpeedLimitKmh;
        _data.CruiseControlActive = frame.CruiseControlActive;
        _data.CruiseControlSpeedKmh = frame.CruiseControlSpeedKmh;
        _data.RetarderLevel = frame.RetarderLevel;
        _data.RetarderMax = frame.RetarderMax;
        _data.AirPressurePsi = frame.AirPressurePsi;
        _data.AirPressureWarning = frame.AirPressureWarning;
        _data.AirPressureEmergency = frame.AirPressureEmergency;
        _data.OilPressurePsi = frame.OilPressurePsi;
        _data.OilPressureWarning = frame.OilPressureWarning;
        _data.LightsParking = frame.LightsParking;
        _data.LightsBeamLow = frame.LightsBeamLow;
        _data.LightsBeamHigh = frame.LightsBeamHigh;
        _data.LightsBeacon = frame.LightsBeacon;
        _data.LightsBrake = frame.LightsBrake;
        _data.LightsReverse = frame.LightsReverse;
        _data.LightsHazard = frame.LightsHazard;
        _data.LightsAuxFront = frame.LightsAuxFront;
        _data.LightsAuxRoof = frame.LightsAuxRoof;
        _data.LightsDashboard = frame.LightsDashboard;
        _data.Wipers = frame.Wipers;
        _data.DiffLock = frame.DiffLock;
        _data.LiftAxle = frame.LiftAxle;
        _data.LiftAxleIndicator = frame.LiftAxleIndicator;
        _data.TrailerLiftAxle = frame.TrailerLiftAxle;
        _data.TrailerLiftAxleIndicator = frame.TrailerLiftAxleIndicator;
        _data.GameTimeMinutes = frame.GameTimeMinutes;
        _data.JobStartingTimeMinutes = frame.JobStartingTimeMinutes;
        _data.JobFinishedTimeMinutes = frame.JobFinishedTimeMinutes;
        _data.JobDeliveredDeliveryTimeMinutes = frame.JobDeliveredDeliveryTimeMinutes;
        _data.RestStopMinutes = frame.RestStopMinutes;
        _data.JobDeliveredEarnedXp = frame.JobDeliveredEarnedXp;
        _data.JobDeliveredCargoDamage = frame.JobDeliveredCargoDamage;
        _data.JobDeliveredDistanceKm = frame.JobDeliveredDistanceKm;
        _data.CargoDamage = frame.CargoDamage;
        _data.CargoMass = frame.CargoMass;
        _data.IsCargoLoaded = frame.IsCargoLoaded;
        _data.SpecialJob = frame.SpecialJob;
        _data.OilTemperature = frame.OilTemperature;
        _data.WaterTemperature = frame.WaterTemperature;
        _data.WaterTemperatureWarning = frame.WaterTemperatureWarning;
        _data.BatteryVoltage = frame.BatteryVoltage;
        _data.BatteryVoltageWarning = frame.BatteryVoltageWarning;
        _data.Adblue = frame.Adblue;
        _data.AdblueCapacity = frame.AdblueCapacity;
        _data.AdblueWarning = frame.AdblueWarning;
        _data.WearEngine = frame.WearEngine;
        _data.WearTransmission = frame.WearTransmission;
        _data.WearCabin = frame.WearCabin;
        _data.WearChassis = frame.WearChassis;
        _data.WearWheels = frame.WearWheels;
        _data.TruckOdometerKm = frame.TruckOdometerKm;
        _data.BrakeTemperature = frame.BrakeTemperature;

        // AC'de pist degistiginde (ör. oyun ilk acildi / kullanici baska pist yukledi)
        // gercek pist merkez cizgisini istemciye BIR KEZ gondermek icin isaretle (bkz. RunAsync).
        if (active?.Source == GameSource.AssettoCorsa
            && !string.IsNullOrEmpty(frame.LocationName)
            && frame.LocationName != _lastLayoutAttempt)
        {
            // Tesisi/kalibrasyonun oturum ortasinda BEKLENMEDIK sekilde sifirlanip
            // sifirlanmadigini (ör. AC'nin static shared memory'sinden bir "torn read"
            // yuzunden LocationName'in aninda GARBLED bir deger okunmasi - CacheStaticData
            // HER karede yenilendigi icin teorik olarak mumkun) izlemek icin loglanir -
            // pist gercekten degismedigi halde bu satir tekrar tekrar basiliyorsa, harita
            // izinin/ikonun kalibrasyonu bir turun ortasinda degisiyor demektir.
            Console.WriteLine($"[Harita] Pist degisimi algilandi: '{_lastLayoutAttempt}' -> '{frame.LocationName}'");
            _lastLayoutAttempt = frame.LocationName;
            _pendingLayoutTrack = frame.LocationName;
            // Yeni pist icin harita henuz yuklenmedi - eski pistin haritasi yanlislikla
            // yeni baglanan bir istemciye "dogruymus gibi" gonderilmesin.
            _lastMapRouteJson = null;
            _lastTrackMapJson = null;
            _lastPitLaneRouteJson = null;
            _pendingCandidates = null;
        }

        if (active?.Source == GameSource.AssettoCorsa && _pendingCandidates is { } pending)
        {
            if (pending.TrackId != frame.LocationName)
            {
                // Baska (artik terk edilmis) bir pist icin gelmis adaylar - kullanma, at.
                // Guncel pist icin yeni bir yukleme zaten yukaridaki degisim-tespitinden
                // tetiklenmis olmali (ya da tetiklenecek).
                _pendingCandidates = null;
            }
            else
            {
                var matched = TryMatchConfigTrack(pending.Candidates, pending.ConfigTrack);
                var winner = matched ?? SelectBestTrackLayoutCandidate(pending.Candidates, frame.WorldPositionX, frame.WorldPositionZ);
                var track = frame.LocationName ?? string.Empty;
                _pendingCandidates = null;

                if (winner.FastLanePoints is { Length: > 0 } fastLanePoints)
                {
                    // Tercih edilen kaynak: gercek vektorel merkez cizgisi (bkz. MapRouteMessage).
                    Console.WriteLine($"[Harita] Duzen secildi: '{winner.LayoutId}' ({(matched is not null ? "race.ini" : "konum-tahmini")}), " +
                        $"{fastLanePoints.Length} nokta - mapRoute (adaylar: {string.Join(", ", pending.Candidates.Select(c => $"'{c.LayoutId}'"))})");

                    byte[] routeJson = JsonSerializer.SerializeToUtf8Bytes(
                        BuildRouteMessage(fastLanePoints, track, "mapRoute"), TelemetryJsonContext.Default.MapRouteMessage);
                    _lastMapRouteJson = routeJson;
                    _pendingMapRouteBroadcast = routeJson;

                    // pit_lane.ai (pit seridinin KENDI cizgisi) fast_lane.ai ile AYNI (secilen)
                    // duzen klasorunden ayrica okunur - TrackLayoutProvider bunu onceden
                    // yuklemez (sadece fast_lane.ai adaylar icin gerekli, ve SADECE mapRoute
                    // modunda anlamli - bkz. app.js), bu yuzden burada tek seferlik bir disk
                    // okumasi daha var; pist basina bir kez oldugundan ucuzdur.
                    if (AcInstallLocator.TryFindTracksFolder() is { } tracksFolder)
                    {
                        var layoutFolder = Path.Combine(tracksFolder, track, winner.LayoutId);
                        if (AiSplineProvider.TryLoad(layoutFolder, "pit_lane.ai", out var pitPoints, out _))
                        {
                            byte[] pitJson = JsonSerializer.SerializeToUtf8Bytes(
                                BuildRouteMessage(pitPoints, track, "pitLaneRoute"), TelemetryJsonContext.Default.MapRouteMessage);
                            _lastPitLaneRouteJson = pitJson;
                            _pendingPitLaneRouteBroadcast = pitJson;
                        }
                    }
                }
                else if (winner.PngBytes is { } pngBytes)
                {
                    // Fallback: fast_lane.ai yok (ör. Shuto Revival Project gibi AI-line'siz
                    // touge/highway mod'lari) - map.png/map.ini'den raster harita (bkz. TrackMapMessage).
                    Console.WriteLine($"[Harita] Duzen secildi: '{winner.LayoutId}' ({(matched is not null ? "race.ini" : "konum-tahmini")}), " +
                        $"fast_lane.ai yok - map.png fallback (adaylar: {string.Join(", ", pending.Candidates.Select(c => $"'{c.LayoutId}'"))})");

                    var message = new TrackMapMessage
                    {
                        Track = track,
                        PngBase64 = Convert.ToBase64String(pngBytes),
                        Width = winner.PngWidth,
                        Height = winner.PngHeight,
                        Scale = winner.PngScaleFactor,
                        OffsetX = winner.PngXOffset,
                        OffsetZ = winner.PngZOffset,
                    };
                    byte[] json = JsonSerializer.SerializeToUtf8Bytes(message, TelemetryJsonContext.Default.TrackMapMessage);
                    _lastTrackMapJson = json;
                    _pendingTrackMapBroadcast = json;
                }
            }
        }

        _performanceEngine.Update(frame, dtSeconds, nowUtcMs);
        _driftEngine.Update(frame, dtSeconds, nowUtcMs);

        _data.SlipAngleDeg = _driftEngine.CurrentSlipAngleDeg;
        _data.IsDrifting = _driftEngine.IsDrifting;
        _data.CurrentDriftDurationMs = _driftEngine.CurrentDurationMs;
        _data.LastDriftSession = _driftEngine.LastCompletedSession;
        _data.Performance = _performanceEngine.Current;
    }

    public async ValueTask DisposeAsync()
    {
        _sourceManager.Dispose();
        await _server.DisposeAsync().ConfigureAwait(false);
    }
}
