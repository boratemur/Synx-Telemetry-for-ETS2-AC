# Synx Telemetry — Backend Veri Sözleşmesi (Design Referansı)

Bu doküman, `Synx.Telemetry.Backend`'in **şu an gerçekten** AC (Assetto Corsa)
ve ETS2'den (Euro Truck Simulator 2) çektiği ve WebSocket üzerinden dashboard'a
yayınladığı verilerin tam listesidir — tasarım (design) çalışmasında hangi
alanın gerçek olduğunu, hangisinin henüz olmadığını netleştirmek için hazırlandı.

Kaynak dosyalar (güncel/doğru bilgi için her zaman buraya bakılabilir):
`Core/TelemetryData.cs`, `Core/VehicleFrame.cs`, `Engine/TelemetryEngine.cs`,
`Processing/DriftEngine.cs`, `Processing/PerformanceEngine.cs`,
`Sources/AssettoCorsa/AssettoCorsaTelemetrySource.cs`,
`Sources/Ets2/Ets2TelemetrySource.cs`, `Input/ActionCatalog.cs`,
`Networking/CommandDispatcher.cs`.

---

## 1) Bağlantı ve mesaj tipleri

Tek WebSocket (`ws://<host>:8181/`, dashboard ile aynı port). Sunucudan istemciye
birden fazla mesaj tipi gelir, istemci bunları JSON'daki `type` alanından (yoksa
düzenli telemetri paketidir) ayırt eder:

| Mesaj | `type` alanı | Sıklık | İçerik |
|---|---|---|---|
| Telemetri | *(yok — düz paket)* | 60Hz, sürekli | Aşağıdaki §2 |
| Pist merkez çizgisi | `"mapRoute"` | Sadece AC'de pist/düzen değişince, 1 kez | §4.1 |
| Pit şeridi çizgisi | `"pitLaneRoute"` | Sadece AC'de pist/düzen değişince, 1 kez (varsa) | §4.1 |
| Tuş ataması senkronu | `"keybindings"` | Bağlanınca + her rebind sonrası | §5.4 |
| Özel buton senkronu | `"customActions"` | Bağlanınca + her ekle/sil sonrası | §5.4 |
| Medya durumu | `"mediaState"` | Olay tabanlı (parça/oynatma değişince) | §4.2 |

İstemciden sunucuya **tek** mesaj tipi gider: `ClientCommandMessage` (Button Box
komutları + medya kontrolü) — bkz. §5.3.

**Erişim kontrolü.** WebSocket el sıkışması, tarayıcı kaynaklı isteklerde
`Origin` host'unun istekteki `Host` ile aynı (ya da loopback) olmasını ve `Host`'un
bir IP / `localhost` / tek etiketli ad / `.local` olmasını ister (aksi halde `403`).
İstemci mesajı en fazla 256 KB olabilir. **İsteğe bağlı parola** ayarlıysa, bu PC'nin
kendisi (loopback) dışındaki istemciler `ws://<host>:8181/?key=<parola>` ile bağlanmalıdır
(yanlış/eksik anahtar `401`, çok fazla yanlış deneme `429`). Yardımcı uçlar:
`GET /api/auth?key=…` → `{"required","ok","blocked"}`; `GET /api/status` → `{"connectedClients","remoteClients"}` (`remoteClients` bu PC'nin kendi bağlantılarını saymaz); `GET /api/clients` (yalnızca bu PC'den, `Origin` olmadan, `X-Synx-Local: 1` ile) → her bağlantı için `{id,isThisPc,name,device,browser,ip,mac,connectedAt}` dizisi (hostname/MAC en iyi çabayla, `mac` yoksa `null`); `POST /api/password`
(`{"password":"…"}`, boş = kaldır) yalnızca bu PC'den, `Origin` başlığı olmadan ve
`X-Synx-Local: 1` başlığıyla çalışır. Parola ayarlanmamışsa hiçbiri davranışı değiştirmez.

---

## 2) Düzenli telemetri paketi (60Hz, `TelemetryData`)

### 2.1 Ortak zarf

| Alan | Tip | Açıklama |
|---|---|---|
| `source` | int (enum) | `0`=Yok, `1`=Assetto Corsa, `2`=ETS2 |
| `isGameRunning` | bool | Aktif/bağlı bir oyun kaynağı var mı |
| `timestampUtcMs` | long | Sunucu tarafı UTC epoch ms |

Oyun kapalıyken veya menüde/replay'deyken (`isGameRunning=false` ya da AC
`Live` durumunda değilse) `speedKmh`/`throttle`/`brake`/`handbrake` sıfırlanır, **ama**
`lastDriftSession` ve `performance` son değerlerini korur (kullanıcı koşu
bitince sonucu görebilsin diye).

### 2.2 Araç durumu (AC + ETS2 ortak alanlar)

| Alan | Tip | Birim / Aralık | AC | ETS2 |
|---|---|---|---|---|
| `speedKmh` | float | km/h, ≥0 | `physics.speedKmh` doğrudan | `\|truck_f.speed\| * 3.6` (SDK m/s, geri viteste negatif — mutlak değeri alınır) |
| `gear` | int | **negatif=geri, 0=boşta, pozitif=ileri vites** | `physics.gear - 1` ile normalize edilir (ham: 0=geri,1=boş,2=1.vites...) | SDK zaten bu sözleşmede (`>0` ileri, `0` boş, `<0` geri) |
| `rpmCurrent` | float | rpm | `physics.rpms` | `truck_f.engineRpm` |
| `rpmMax` | float | rpm | Statik sayfadan `MaxRpm` (araca özel, oturum başında 1 kez okunur) | `config_f.engineRpmMax` |
| `throttle` | float | 0..1 | `physics.gas` | `truck_f.gameThrottle` |
| `brake` | float | 0..1 | `physics.brake` | `truck_f.gameBrake` |
| `clutch` | float | 0..1 | `physics.clutch` | `truck_f.gameClutch` |
| `handbrake` | float | 0..1 | Yok — AC'nin shared memory struct'ında el freni alanı yok, daima `0` | `truck_bool.parkBrake` (bool → `0`/`1`) |
| `steerAngleDeg` | float | derece | **Gerçek** direksiyon açısı (`physics.steerAngle`) | ⚠️ **Yaklaşık** — SDK gerçek lastik açısı vermiyor; `gameSteer (-1..1) * 100` ile kabaca ölçekleniyor, gerçek derece değil |
| `lateralG` / `longitudinalG` | float | g (~ -1..3 tipik) | `physics.accG` (X=yanal, Z=boyuna) | Yerel ivme / 9.81 |
| `vehicleName` | string | — | `acpmf_static.carModel` | Dorse hariç çekici adı (`config_string.truckName`) |
| `locationName` | string | — | Pist adı (`acpmf_static.track`) | Varış şehri (`config_string.cityDst`) — rota hedefi, "şu an neredeyim" değil |
| `worldX` / `worldZ` | float | metre | `graphics.carCoordinates.{x,z}` | `truck_d_placement.coordinate{X,Z}` |
| `headingDeg` | float | 0..360 derece | `physics.heading` (radyan) × 180/π | `truck_d_placement.rotationX` (0..1 birim) × 360 |

`worldX`/`worldZ`/`headingDeg` canlı harita/rota çizimi için var; **AC'de ek
olarak** pist değişince gerçek pist anahatı görseli de ayrıca gelir (§4.1).
ETS2 için backend'den ayrıca bir harita mesajı **gelmez** — dashboard
(`app.js`, `ETS2_MAP` sabiti) gerçek dünya haritası karolarını **doğrudan
tarayıcıdan**, `Unicor-p/SCS_Map_Tiles` adlı halka açık/aktif bakımlı bir
GitHub projesinden çeker (`raw.githubusercontent.com/.../ets2/latest/Tiles/
{z}/{x}/{y}.png`, 512px karo, zoom 0-8), kalibrasyonu (dünya X/Z sınırları) da
o projenin kendi `TileMapInfo.json`'undan alınıp koda gömülü sabit olarak
kullanılır — backend'in bu konuda hiçbir rolü yoktur. Harita "heading-up"
modda çalışır: kamyon ikonu her zaman ekranın yukarısına sabit bakar, harita
kamyonun o anki yönüne göre altında döner (rota izi ve karolar aynı
döndürülmüş uzayda çizilir); kullanıcı sürükleyerek pan, tekerlekle/+/−
butonlarıyla zoom yapabilir, "merkez" butonu tekrar takip moduna döner.

### 2.2b Yakıt / lastik / hasar / TC-ABS-Bias — **SADECE AC** (yakıt hariç)

`fuel`/`fuelMax` DIŞINDAKİ bu alanların ETS2'de karşılığı okunmuyor, daima
`0` gelir. `fuel`/`fuelMax` ise ortak birim (litre) taşıdığı için ETS2'de de
doldurulur (`truck_f.fuel` / `config_f.fuelCapacity`) — ETS2'ye özel ek yakıt
alanları (tüketim/menzil/uyarı) için §2.2c'ye bakın.

| Alan | Tip | Birim / Aralık | AC kaynağı |
|---|---|---|---|
| `fuel` / `fuelMax` | float | litre | `physics.fuel` / `static.maxFuel` (ETS2: `truck_f.fuel` / `config_f.fuelCapacity`) |
| `tyreTempFl/Fr/Rl/Rr` | float | °C | `physics.tyreCoreTemperature[0..3]` (Kunos sırası: ön-sol, ön-sağ, arka-sol, arka-sağ) |
| `tyrePressureFl/Fr/Rl/Rr` | float | PSI | `physics.wheelsPressure[0..3]` |
| `tyreWearFl/Fr/Rl/Rr` | float | 0..100 — **100 = sıfır/yeni lastik**, aşındıkça azalır | `physics.tyreWear[0..3]` |
| `damageFront/Rear/Left/Right/Center` | float | 0=hasarsız, arttıkça hasar artar (mutlak bir birim değil) | `physics.carDamage[0..4]` |
| `tcLevel` / `absLevel` | float | 0..1 | `physics.tc` / `physics.abs` — Button Box TC±/ABS± ile değişen o anki seviye |
| `brakeBias` | float | 0..1 (0.5=eşit, 1'e yaklaştıkça ön ağırlıklı) | `physics.brakeBias` |

### 2.2c ETS2'ye özel genişletilmiş alanlar — artık bağlı

Aşağıdaki alanlar **SADECE ETS2'de** dolu gelir (AC için karşılıkları yok,
daima `0`/`false`). Kaynak: RenCloud `scs-sdk-plugin` paylaşımlı belleği
(`Ets2NativeStructs.cs`), okunma noktası `Ets2TelemetrySource.TryReadFrame`.
Dashboard'da ETS2 Drive panelindeki "Fuel/AdBlue", "Truck systems", "Engine
health" ve "Job & cargo" kartları bu alanlardan beslenir.

| Alan | Tip | Birim / Aralık | Kaynak (SDK) |
|---|---|---|---|
| `fuelAvgConsumption` | float | litre/km (ham SDK birimi — L/100km için ×100) | `truck_f.fuelAvgConsumption` |
| `fuelRangeKm` | float | km | `truck_f.fuelRange` |
| `fuelWarning` | bool | düşük yakıt uyarısı | `truck_bool.fuelWarning` |
| `speedLimitKmh` | float | km/h (0 = tabela algılanmadı) | `truck_f.speedLimit` |
| `cruiseControlActive` | bool | hız sabitleyici açık mı | `truck_bool.cruiseControl` |
| `cruiseControlSpeedKmh` | float | km/h (SDK m/s, ×3.6) | `truck_f.cruiseControlSpeed` |
| `retarderLevel` / `retarderMax` | int | o anki kademe / toplam kademe | `truck_ui.retarderBrake` / `config_ui.retarderStepCount` |
| `airPressurePsi` | float | PSI | `truck_f.airPressure` |
| `airPressureWarning` / `airPressureEmergency` | bool | düşük / kritik hava basıncı | `truck_bool.airPressureWarning` / `airPressureEmergency` |
| `oilPressurePsi` | float | PSI | `truck_f.oilPressure` |
| `oilPressureWarning` | bool | düşük yağ basıncı | `truck_bool.oilPressureWarning` |
| `lightsParking/BeamLow/BeamHigh/Beacon/Brake/Reverse/Hazard` | bool | ışık durumları | `truck_bool.lights*` |
| `lightsAuxFront` / `lightsAuxRoof` | int | yardımcı ışık seviyesi (0=kapalı) | `truck_ui.lightsAuxFront` / `lightsAuxRoof` |
| `lightsDashboard` | float | 0..1, panel aydınlatma parlaklığı | `truck_f.lightsDashboard` |
| `wipers` | bool | silecekler çalışıyor mu | `truck_bool.wipers` |
| `diffLock` | bool | diferansiyel kilidi | `truck_bool.differentialLock` |
| `liftAxle` / `liftAxleIndicator` | bool | kaldırılabilir aks (durum/panel ışığı) | `truck_bool.liftAxle` / `liftAxleIndicator` |
| `trailerLiftAxle` / `trailerLiftAxleIndicator` | bool | dorse kaldırılabilir aksı | `truck_bool.trailerLiftAxle` / `trailerLiftAxleIndicator` |
| `gameTimeMinutes` | long | oyun içi mutlak zaman, dakika — Job zaman damgalarıyla aynı referans, kalan/geçen süre hesaplamak için kullanılır | `common_ui.timeAbs` |
| `jobStartingTimeMinutes` / `jobFinishedTimeMinutes` / `jobDeliveredDeliveryTimeMinutes` | long | mutlak dakika damgaları (bkz. yukarı — `gameTimeMinutes` ile farkı alınarak kalan/geçen süreye çevrilir) | `gameplay_ui.jobStartingTime` / `jobFinishedTime` / `jobDeliveredDeliveryTime` |
| `restStopMinutes` | int | zorunlu molaya kalan süre, dakika (negatif = mola gecikmiş) | `common_int.restStop` |
| `jobDeliveredEarnedXp` | int | en son teslimatta kazanılan XP | `gameplay_int.jobDeliveredEarnedXp` |
| `jobDeliveredCargoDamage` | float | 0..1, en son teslimatta kargo hasarı | `gameplay_f.jobDeliveredCargoDamage` |
| `jobDeliveredDistanceKm` | float | km, en son teslimatta kat edilen mesafe | `gameplay_f.jobDeliveredDistanceKm` |
| `cargoDamage` | float | 0..1, aktif kargonun O ANKI hasarı | `job_f.cargoDamage` |
| `cargoMass` | float | kg, aktif kargonun kütlesi | `config_f.cargoMass` |
| `isCargoLoaded` | bool | şu an yüklü bir kargo/iş var mı | `config_bool.isCargoLoaded` |
| `specialJob` | bool | aktif iş "özel" olarak işaretli mi | `config_bool.specialJob` |
| `oilTemperature` / `waterTemperature` | float | °C | `truck_f.oilTemperature` / `waterTemperature` |
| `waterTemperatureWarning` | bool | su sıcaklığı aşırı yüksek uyarısı | `truck_bool.waterTemperatureWarning` |
| `batteryVoltage` | float | volt | `truck_f.batteryVoltage` |
| `batteryVoltageWarning` | bool | akü voltajı düşük uyarısı | `truck_bool.batteryVoltageWarning` |
| `adblue` / `adblueCapacity` | float | litre | `truck_f.adblue` / `config_f.adblueCapacity` |
| `adblueWarning` | bool | AdBlue seviyesi düşük uyarısı | `truck_bool.adblueWarning` |
| `wearEngine/Transmission/Cabin/Chassis/Wheels` | float | 0 (yeni) .. 1 (tamamen aşınmış) | `truck_f.wear*` |
| `truckOdometerKm` | float | km, toplam kilometre sayacı | `truck_f.truckOdometer` |
| `brakeTemperature` | float | °C | `truck_f.brakeTemperature` |

Not: `liftAxleIndicator` / `trailerLiftAxleIndicator` (panel gösterge ışığı,
fiili aks durumundan ayrı bir kanal) `TelemetryData`'ya taşındı ama dashboard
şu an sadece `liftAxle`/`trailerLiftAxle`'ı gösteriyor (indicator ayrı bir
UI elemanı olarak henüz yok — pratikte ikisi de aynı anda değişir).

### 2.3 Drift Engine çıktıları (`slipAngleDeg`, `isDrifting`, ...)

Slip angle = "aracın burnunun baktığı yön" ile "hareket ettiği yön" arasındaki
açı; `atan2(yanalHız, ileriHız)` ile hesaplanır (AC ve ETS2 için ortak motor —
yani ETS2 kamyonu için de teknik olarak çalışır, sonuç anlamlı olmayabilir).

| Alan | Tip | Açıklama |
|---|---|---|
| `slipAngleDeg` | float | O anki **işaretli** açı, derece. Eşik altında da her zaman hesaplanır (canlı gösterge için) |
| `isDrifting` | bool | Oturum aktif mi |
| `currentDriftDurationMs` | double | Aktif oturumun süresi, ms (oturum yokken 0) |
| `lastDriftSession` | object \| null | En son **tamamlanmış** oturumun özeti — yeni oturum bitene kadar sabit kalır |

**Durum makinesi eşikleri** (histerezisli — titremeyi önlemek için):
- Giriş: `|slipAngleDeg| > 15°` **VE** `speedKmh > 20`
- Çıkış: açı eşiğin altına düşünce **hemen değil**, 0.3 saniye grace süresi
  sonunda oturum kapanır ve özet üretilir.

`lastDriftSession` şeması:

| Alan | Tip | Açıklama |
|---|---|---|
| `maxAngleDeg` | double | Oturum boyunca en yüksek \|açı\| |
| `avgAngleDeg` | double | Ortalama \|açı\| |
| `maxSpeedKmh` | double | Oturum boyunca en yüksek hız |
| `maxLateralG` | double | Oturum boyunca en yüksek \|yanal G\| |
| `durationMs` | double | Toplam süre |
| `distanceMeters` | double | Kat edilen mesafe |
| `startedUtcMs` / `endedUtcMs` | long | Zaman damgaları |
| `score` | double | *(hesaplanmış, ayrı alan değil)* `round(avgAngleDeg × (durationMs/1000) × 10, 1)` |

### 2.4 Performance / Drag Engine çıktıları (`performance`)

0-100, 100-200, 0-200 km/h ve 1/4 mil (402.336 m) çekiş süreleri. **AC ve ETS2
ortak motor** (kamyon için de teknik olarak çalışır).

**Durum makinesi:**
1. **Idle → Armed**: araç durgun (`speedKmh < 1`) VE gaz ≥ %95 basılı (launch
   control / tork konvertörü dolumu bekleniyor).
2. **Armed → Running**: tekerlekler dönmeye başlar başlamaz (`speedKmh` 1'i
   geçince) kronometre/mesafe sıfırlanır — bu gerçek 0-100 ölçümlerindeki
   standart başlangıç anıdır (reaksiyon süresi değil, ilk hareket anı).
3. **Running → Idle**: 1/4 mil tamamlanınca, **veya** gaz < %10 iken hız < 2
   km/h'ye düşünce (vazgeçme), **veya** 60 saniye sınırı aşılınca kapanır.

| Alan | Tip | Açıklama |
|---|---|---|
| `isRunning` | bool | Koşu devam ediyor mu |
| `ms0To100` | double? | 0→100 km/h süresi, ms — eşik geçilene kadar `null` |
| `ms100To200` | double? | 100→200 km/h süresi, ms |
| `ms0To200` | double? | 0→200 km/h süresi, ms |
| `msQuarterMile` | double? | 1/4 mil süresi, ms — sadece tamamlanınca dolar |
| `distanceMeters` | double | Kalkıştan itibaren kat edilen mesafe |
| `startedUtcMs` / `completedUtcMs` | long / long? | Zaman damgaları — devam ediyorsa `completedUtcMs = null` |

Hiç koşu olmadıysa `performance` tamamen `null` gelir.

---

## 3) Henüz gelmeyen ama native seviyede mevcut olan alanlar

Aşağıdakiler **shared-memory/SDK seviyesinde zaten okunabilir durumda** ama
`VehicleFrame`/`TelemetryData`'ya taşınmadı — yani dashboard'a **hiç
gelmiyor**. Design bu alanları "yakında eklenebilir" olarak işaretlemeli, şu an
için gerçek veri yok, sadece "—" placeholder gösterilmeli.

**AC** (`AcNativeStructs.cs`) — okunabilir ama taşınmamış (yakıt zaten §2.2b'de
AC+ETS2 ortak olarak bağlı, burada tekrar listelenmiyor):
- Lastik: `WheelSlip[4]`, `WheelLoad[4]`, `WheelsPressure[4]`, `TyreCoreTemperature[4]`,
  `TyreTempI/M/O[4]` (iç/orta/dış), `TyreWear[4]`, `TyreCompound`
- Hasar: `CarDamage[5]`, `NumberOfTyresOut`
- TC/ABS/Fren dengesi (`physics.Tc`, `physics.Abs`, `physics.BrakeBias`) — kod
  içinde referans var ama DTO'ya bağlanmamış

**ETS2** (`Ets2NativeStructs.cs`) — **artık hepsi bağlı**, bkz. §2.2c (yakıt/hız
limiti/cruise/retarder/basınç/ışıklar/diğer/iş-rota/motor sağlığı). Bu bölümde
sadece AC tarafında hâlâ eksik kalan lastik/hasar/TC-ABS-Bias listelenmektedir.

---

## 4) Ayrık (telemetriden bağımsız) mesajlar

### 4.1 `mapRoute` / `pitLaneRoute` — sadece AC, pist/düzen değişince 1 kez

Canlı harita artık `map.png`/`map.ini` KULLANMAZ — doğrudan `content/tracks/<track>/
[düzen]/ai/fast_lane.ai` (ve varsa `pit_lane.ai`) dosyasından çıkarılan GERÇEK
vektörel merkez çizgisinden çizilir (bkz. `AiSplineProvider`/`TrackLayoutProvider`).
İki mesaj da AYNI şemayı paylaşır, sadece `type` değeri farklıdır (`pitLaneRoute`
sadece o pist/düzende `pit_lane.ai` varsa gönderilir).

| Alan | Tip | Açıklama |
|---|---|---|
| `track` | string | Pist id'si |
| `x` / `y` / `z` | float[] | Dünya konumu (metre), paralel diziler — `x`/`z` canlı telemetri paketindeki `worldX`/`worldZ` ile AYNI eksen/birim sistemindedir, doğrudan karşılaştırılabilir. `y` = yükseklik, 2D harita çiziminde kullanılmaz. |
| `lengthM` | float[] | Spline başından o noktaya kadar kümülatif mesafe, metre — sektör/mesafe analitiği için |

İstemci tarafında ölçekleme/merkezleme tamamen client-side yapılır: `x`/`z`
dizilerinin kendi sınır kutusu (bounding box) hesaplanır, harita bu kutuya göre
(küçük bir kenar payıyla) bir SVG `<path>` olarak bir kez çizilir; canlı araç
ikonunun konumu da her karede aynı sınır kutusuna göre `worldX`/`worldZ`'den
normalize edilir (bkz. `app.js` `applyMapRoute`/`boundsFromPoints`/`drawDrive`).

Pist için `fast_lane.ai` bulunamazsa/parse edilemezse `mapRoute` hiç gelmez
(sessizce atlanır, canlı harita o pist için kullanılamaz olur). En son başarıyla
yüklenen mesajlar önbellekte tutulur ve yeni bağlanan her istemciye de (pist
değişmemiş olsa bile) "hoş geldin" mesajı olarak tekrar gönderilir.

### 4.2 `mediaState` — Windows GSMTC, gerçek medya oturumu

Herhangi bir uygulamanın (Spotify masaüstü, tarayıcı, ...) o anki oynatma
durumu — telemetriden tamamen bağımsız. Olay tabanlı yayınlanır (parça/oynatma
durumu değişince), **ayrıca** her yeni istemci bağlandığında "hoş geldin"
mesajı olarak da bir kez gönderilir — yani sayfa açılır açılmaz mevcut medya
durumunu gösterebilirsiniz, bir sonraki değişikliği beklemeye gerek yok.

| Alan | Tip | Açıklama |
|---|---|---|
| `hasSession` | bool | Aktif bir medya oturumu var mı |
| `isPlaying` | bool | Oynatılıyor mu |
| `title` / `artist` / `album` | string | Parça bilgisi |
| `sourceApp` | string | Oynatan kaynağın KISA etiketi (ör. `"Spotify"`, `"Chrome"`) - ham GSMTC kimliği (AUMID) değil, `Media.MediaAppNameResolver` tarafından sadeleştirilmiş hali. Bir tarayıcı algılanırsa (Chrome/Edge/Firefox) ve parça başlığı/sanatçısı bilinen bir platform adı içeriyorsa (ör. "... - YouTube") o platformun adı (`"Youtube"`, `"Netflix"`, ...) tercih edilir - bu bir SEZGİ, Windows hangi web sitesinin açık olduğunu doğrudan söylemez, o yüzden garanti değildir. |
| `thumbnailDataUrl` | string\|null | Kapak resmi, varsa `"data:<mime>;base64,..."` biçiminde - yoksa/okunamazsa `null`, alan hiç yazılmaz |
| `positionMs` / `durationMs` | long | İlerleme çubuğu için |

İstemciden geri komut: `{type:"mediaPlay"|"mediaPause"|"mediaNext"|"mediaPrev", actionId:"MEDIA"}`
(`actionId` zorunlu alan olduğu için placeholder değer taşır, medya işleyicisi
değerini kullanmaz — bkz. §5.3).

---

## 5) Button Box — tuş tetikleme bilgileri

### 5.1 Üç bant (davranış tipi)

| Bant | Davranış | Örnek |
|---|---|---|
| **Stepper** (üst) | Basılı tutulunca tekrar eder: ilk basış anında, 380ms sonra başlayıp 130ms aralıklarla tekrar tuş basar | `TRACTION +/-`, `ABS +/-` |
| **Latching** (orta) | Tek dokunuş = aç/kapa (tuşu bas-bırak) | `HEADLIGHTS`, `PARK BRAKE` |
| **Momentary** (alt) | Parmak bastığı sürece tuş "basılı" kalır, kaldırınca bırakılır | `HORN`, `FLASH` |
| **Cycle** | Tek dokunuşla bir sonraki kademeye geçer (N adım, sonda başa sarar) | `WIPERS` (AC, 4 adım: OFF/INT/LOW/HIGH) |

`AC_RESET_CAR` gibi bazı Momentary kontroller `HoldConfirmMs` taşır (ör. 2000ms) —
yanlışlıkla basılmaya karşı, istemcinin butonu bu süre basılı tutulmadan
tetiklememesi beklenir (UI tarafı sorumluluğu, backend sadece bu süreyi iletir).

### 5.2 Tam aksiyon kataloğu (`ActionCatalog.All`)

**Assetto Corsa** (`sim: "ac"`):

| Id | Bant | Etiket | Varsayılan tuş |
|---|---|---|---|
| `AC_TC_MINUS` / `AC_TC_PLUS` | Stepper | TRACTION -/+ | F9 / F10 |
| `AC_ABS_MINUS` / `AC_ABS_PLUS` | Stepper | ABS -/+ | F7 / F8 |
| `AC_BRAKE_BIAS_MINUS` / `_PLUS` | Stepper | BRAKE BIAS -/+ | F5 / F6 |
| `AC_ENGINE_MAP_MINUS` / `_PLUS` | Stepper | ENGINE MAP -/+ | F3 / F4 |
| `AC_PIT_LIMITER` | Latching | PIT LIMITER | N |
| `AC_HEADLIGHTS` | Latching | HEADLIGHTS | L |
| `AC_WIPERS` | Cycle (4 adım) | WIPERS | J |
| `AC_DRS` | Latching | DRS | R |
| `AC_AUTO_CLUTCH` | Latching | AUTO CLUTCH | C |
| `AC_FLASH` | Momentary | FLASH | F |
| `AC_HORN` | Momentary | HORN | G |
| `AC_NEUTRAL` | Momentary | NEUTRAL | 0 |
| `AC_RADIO_HOLD` | Momentary | RADIO HOLD | T |
| `AC_RESET_CAR` | Momentary (Hold 2s) | RESET CAR | Backspace |
| `AC_CAMERA_CYCLE` | Momentary | CAMERA | F1 |

**Euro Truck Simulator 2** (`sim: "ets2"`):

| Id | Bant | Etiket | Varsayılan tuş |
|---|---|---|---|
| `ETS2_RETARDER_MINUS` / `_PLUS` | Stepper | RETARDER -/+ | PageDown / PageUp |
| `ETS2_CRUISE_MINUS` / `_PLUS` | Stepper | CRUISE -/+ | Numpad - / + |
| `ETS2_WIPERS_MINUS` / `_PLUS` | Stepper | WIPERS -/+ | , / . |
| `ETS2_CABIN_LIGHT_MINUS` / `_PLUS` | Stepper | CABIN LIGHT -/+ | [ / ] |
| `ETS2_PARK_BRAKE` | Latching | PARK BRAKE | P |
| `ETS2_LOW_BEAM` | Latching | LOW BEAM LIGHTS | L |
| `ETS2_HIGH_BEAM` | Latching | HIGH BEAM | K |
| `ETS2_BEACON` | Latching | BEACON | O |
| `ETS2_DIFF_LOCK` | Latching | DIFF LOCK | X |
| `ETS2_ENGINE` | Momentary | ENGINE | E |
| `ETS2_AIR_HORN` | Momentary | AIR HORN | H |
| `ETS2_HAZARD` | Momentary | HAZARD | Z |
| `ETS2_TRAILER_ATTACHED` | Momentary | TRAILER ATTACHED | Y |
| `ETS2_GPS_ROUTE_RECALC` | Momentary | GPS ROUTE RECALC | U |
| `ETS2_CAMERA_CYCLE` | Momentary | CAMERA | C |

Varsayılan tuşlar **örnek/başlangıç** değerleridir — kullanıcı Kısayol Atama
ekranından (`rebind`) kendi oyun içi kontrol şemasına göre değiştirebilir;
`KeybindingStore` bu değişiklikleri diskte (`keybindings.json`) kalıcı tutar.

### 5.3 İstemci → sunucu komut şeması (`ClientCommandMessage`)

| `type` | Zorunlu alanlar | Ne yapar |
|---|---|---|
| `"tap"` | `actionId` | Tuşa tek kısa bas-bırak gönderir |
| `"buttonDown"` | `actionId` | Stepper ise tekrar döngüsü başlatır; Momentary ise tuşu basılı tutar |
| `"buttonUp"` | `actionId` | Stepper ise tekrar döngüsünü durdurur; Momentary ise tuşu bırakır |
| `"rebind"` | `actionId`, `keyCode` | Bu aksiyona yeni fiziksel tuş/kombinasyon atar |
| `"saveCustomAction"` | `actionId`, `sim`, `band`("momentary"\|"latching"\|"stepper"), `keyCode`, `label`?, `pair`?("-"\|"+", sadece band="stepper" ise zorunlu) | Kullanıcı-üretimi özel kontrolü oluşturur/üzerine yazar (upsert — var olan bir `actionId` ile yeniden gönderilirse yeniden adlandırma/tuş değiştirme olur) |
| `"deleteCustomAction"` | `actionId` | Özel kontrolü siler (etiket/gizleme tercihini de temizler) |
| `"setActionVisible"` | `actionId`, `visible`(bool) | Aksiyonu Button Box'ta gizler/gösterir — SADECE backend'de (`boxLayout.json`) kalıcı tutulur, istemciye geri YAYINLANMAZ |
| `"saveBoxLayout"` | `sim`, `labels`?(`{actionId: label}`), `hidden`?(`actionId[]`), `custom`?(`{actionId, band, pair?, label, keyCode}[]`) — **`actionId` GÖNDERMEZ**, bkz. aşağıdaki istisna | Düzenleme oturumu kapanırken gönderilen toplu senkron/dogrulama - etiket+gizleme durumunu bu sim için tek seferde uygular, `custom` dizisini de (zaten `saveCustomAction` ile senkronize edilmiş olması beklenen) idempotent olarak yeniden uygular |
| `"mediaPlay"` / `"mediaPause"` / `"mediaNext"` / `"mediaPrev"` | `actionId` *(zorunlu ama içerik önemsiz — sabit `"MEDIA"` gönderilir)* | GSMTC medya kontrolü |

⚠️ **Önemli:** `actionId`, **`"saveBoxLayout"` HARİÇ** her mesaj tipinde
zorunludur — boş/eksikse `CommandDispatcher.Handle` mesajı tamamen sessizce
yok sayar (medya komutları dahil, kendi handler'ları `actionId` içeriğini hiç
kullanmasa bile). `"saveBoxLayout"` bu alanı hiç göndermez ve özel olarak
serbest bırakılmıştır.

`keyCode`, tarayıcının `KeyboardEvent.code` değeridir (ör. `"KeyP"`, `"F9"`,
`"Digit0"`), klavye düzeninden bağımsız fiziksel tuş konumunu temsil eder;
kombinasyon için `"ControlLeft+KeyT"` gibi `+` ile ayrılmış yazılır — hem
yakalama (dashboard rebind UI'ı basılı tutulan modifier'ları biriktirir) hem
çözümleme (`VirtualKeyCodes.TryGetVks`) hem gönderim (`InputSimulator`) bunu
uçtan uca destekler.

### 5.4 Sunucu → istemci senkron mesajları

- `keybindingSyncMessage` (`type:"keybindings"`): `{actionId: keyCode}` sözlüğü
  — tüm `ActionCatalog` aksiyonlarının GÜNCEL tuş atamaları. Bağlanınca ve her
  başarılı `rebind` sonrası tüm bağlı istemcilere yeniden yayınlanır.
- `customActionsSyncMessage` (`type:"customActions"`): `{actionId: {sim, band, label, keyCode, pair?}}`
  sözlüğü — kullanıcının oluşturduğu özel kontroller (`pair` sadece
  band="stepper" olan girişlerde bulunur, "-"/"+"). Bağlanınca ve her
  `saveCustomAction`/`deleteCustomAction` sonrası yeniden yayınlanır.

Özel kontroller (`saveCustomAction`) **Momentary**, **Latching** veya
**Stepper** olabilir (Stepper için iki ayrı `actionId` — biri `pair:"-"`,
biri `pair:"+"` — gönderilir, aynı `label` altında eşlenir); Cycle davranışı
kullanıcı-üretimi butonlar için desteklenmiyor.

Etiket yeniden adlandırma ve tile gizleme (`setActionVisible`, ve
`saveBoxLayout`'un `labels`/`hidden` alanları) **hiçbir server→client senkron
mesajıyla geri yayınlanmaz** — sadece backend'de (`boxLayout.json`) kalıcı
tutulur. Pratikte bu, her cihazın kendi `localStorage`'ının bu tercihler için
GÖRÜNEN tek kaynağı olduğu, backend'in ise sadece "arşiv" görevi gördüğü
anlamına gelir.

---

## 6) Design için özet öneri

- **Şimdi gerçek veriyle bağlanabilecek** widget'lar: hız, vites, RPM (+
  redline rengi), gaz/fren/debriyaj, direksiyon açısı (AC'de gerçek, ETS2'de
  yaklaşık — belirtilmeli), G-force, drift açısı/skoru/geçmiş oturum, 0-100/
  100-200/çeyrek mil süreleri, canlı konum/rota (worldX/worldZ/heading), AC
  gerçek pist anahatı, gerçek medya oynatıcı, yakıt (AC+ETS2 ortak) ve ETS2'ye
  özel hız limiti/cruise/retarder/hava-yağ basıncı/ışıklar/iş-rota-mola/motor
  sağlığı bilgileri (bkz. §2.2c — dashboard'da "Fuel/AdBlue", "Truck systems",
  "Engine health", "Job & cargo" kartları).
- **Henüz "—" placeholder olarak tasarlanmalı** (native'de var, DTO'ya
  bağlanmadı, sadece AC için geçerli): lastik sıcaklığı/basıncı/aşınma, hasar,
  TC/ABS/fren dengesi değerleri.
