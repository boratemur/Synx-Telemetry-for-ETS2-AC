# Synx Telemetry Backend

AC + ETS2 canli telemetrisini 60Hz'de `ws://0.0.0.0:8181/` uzerinden yayinlayan
VE ayni hat uzerinden Button Box (mobil/tablet) dokunmatik komutlarini dinleyip
SendInput ile oyuna basan, .NET 8 Native AOT uyumlu, sifir NuGet bagimlilikli
konsol servisi.

## Kurulum ve calistirma (Windows)

1. **Assetto Corsa**: Ekstra kurulum gerekmez. Oyunun kendisi `Local\acpmf_*`
   paylasimli bellek bloklarini otomatik yayinlar.

2. **ETS2**: Oyun, telemetri paylasimli bellegini KENDISI yayinlamaz — resmi
   olmayan ama topluluğun standart kabul ettigi acik kaynak plugin'i kurmaniz
   gerekir:
   - https://github.com/RenCloud/scs-sdk-plugin (Releases sekmesinden son surumu indirin)
   - Zip icindeki `bin/win_x64/plugins/scs-telemetry.dll` dosyasini
     `...\Euro Truck Simulator 2\bin\win_x64\plugins\` klasorune kopyalayin
     (klasor yoksa olusturun).
   - Oyunu baslattiginizda plugin otomatik olarak `Local\SCSTelemetry` paylasimli
     bellegini yazmaya baslar.

3. **WebSocket portu (8181) icin joker host izni** (tek seferlik, Yonetici CMD'de):
   ```
   netsh http add urlacl url=http://+:8181/ user=Everyone
   ```
   (Alternatif: uygulamayi her zaman Yonetici olarak calistirmak.)

3b. **Button Box icin ONEMLI (Windows UIPI notu):** `Input/InputSimulator.cs`,
    `user32.dll SendInput` ile sanal tus enjekte eder. Windows'un UIPI (User
    Interface Privilege Isolation) korumasi geregi, DUSUK butunluk seviyesindeki
    (normal) bir surec YUKSEK butunluk seviyesindeki (Yonetici olarak calisan)
    bir pencereye girdi GONDEREMEZ - istek sessizce yutulur, hata firlatilmaz.
    - AC/ETS2'yi **Yonetici olarak calistirmiyorsaniz**: bu backend'i de normal
      kullanici olarak calistirmaniz yeterlidir.
    - Oyunu **Yonetici olarak calistiriyorsaniz**: bu backend'i de Yonetici
      olarak calistirmaniz GEREKIR, aksi halde Button Box tuslari oyuna ulasmaz
      (konsolda `[Input] SendInput basarisiz...` uyarisi gorursunuz).

4. **Derleme (gelistirme sirasinda, hizli):**
   ```
   dotnet run -c Release
   ```

5. **Native AOT tek-dosya .exe yayinlama (dagitim icin):**
   ```
   dotnet publish -c Release -r win-x64 --self-contained -p:PublishAot=true
   ```
   Cikti: `bin/Release/net8.0-windows10.0.19041.0/win-x64/publish/Synx.Telemetry.Backend.exe`
   (tek basina calisir, .NET runtime kurulumu gerektirmez). TFM'in
   `-windows10.0.19041.0` sonekini tasimasi kasitlidir - GSMTC medya API'sine
   (bkz. Media/MediaSessionController.cs) bu sekilde erisiliyor; `Synx.Telemetry.Desktop/main.js`'teki
   `BACKEND_EXE_CANDIDATES` de AYNI yolu bekler.

## Mimari ozeti

```
Program.cs                     -> giris noktasi, kaynaklari + sunucuyu baglar
Core/
  VehicleFrame.cs               -> oyundan bagimsiz "ham" arac verisi (dahili)
  TelemetryData.cs               -> WebSocket'e giden nihai DTO (JSON)
  TelemetryJsonContext.cs        -> System.Text.Json kaynak-uretimli context (AOT icin)
  GameSource.cs
Sources/
  ITelemetrySource.cs             -> oyun kaynagi sozlesmesi
  AssettoCorsa/                   -> acpmf_physics/graphics/static okuyucusu
  Ets2/                           -> RenCloud scs-sdk-plugin (Local\SCSTelemetry) okuyucusu
Processing/
  PerformanceEngine.cs            -> 0-100 / 100-200 / 0-200 / 1/4 mil (drag)
  DriftEngine.cs                  -> Slip Angle + drift oturumu tespiti/ozeti
Engine/
  GameSourceManager.cs             -> dusuk frekansli (1Hz) oyun tespiti
  TelemetryEngine.cs                -> 60Hz oku->isle->yayinla dongusu
Networking/
  TelemetryWebSocketServer.cs        -> HttpListener tabanli, CIFT YONLU WebSocket sunucusu
  CommandDispatcher.cs                -> gelen Button Box komutlarini yorumlar/yonlendirir
Media/
  MediaSessionController.cs            -> GSMTC ile gercek medya oturumu kontrolu + kapak resmi
  MediaAppNameResolver.cs               -> ham GSMTC kimligini kisa bir etikete sadelestirir
Input/
  VirtualKeyCodes.cs                   -> KeyboardEvent.code -> Windows VK kodu eslemesi (kombinasyon-farkindali)
  InputSimulator.cs                    -> user32.dll SendInput sarmalayicisi (kombinasyon-farkindali)
  ActionCatalog.cs                     -> TUM yerlesik Button Box aksiyonlarinin tek kaynagi (veri-odakli)
  KeybindingStore.cs                   -> kalici tus atama deposu (keybindings.json)
  CustomActionStore.cs                 -> kullanici-uretimi ozel butonlar (customActions.json)
  BoxLayoutStore.cs                    -> etiket/gizleme tercihleri (boxLayout.json)
```

## Button Box & Kisayol Atama (Sektor 5)

- `ActionCatalog.All`, AC (ust/orta/alt bant) ve ETS2 icin TUM YERLESIK Button
  Box kontrollerini (stepper/latching/momentary/cycle) tek bir veri listesi
  olarak tanimlar - hem backend hem frontend (`src/Synx.Telemetry.Dashboard/app.js`
  icindeki `ACTIONS` dizisi - AYRI bir `buttonbox.js` dosyasi YOK) buradaki
  Id/Label/Band degerlerine gore CALISIR; yeni bir yerlesik buton eklemek icin
  bu listeye (ve frontend'deki esdegerine) bir satir eklemek yeterlidir.
  Kullanicinin runtime'da kendi olusturdugu ozel butonlar ayrica
  `Input/CustomActionStore.cs`'te (momentary/latching/stepper) tutulur.
- Varsayilan tus atamalari **ornek/baslangic** degerleridir - kendi AC/ETS2
  klavye ayarlarinizla birebir eslesmeyebilir. Uygulama ilk acildiginda
  `keybindings.json` (exe ile ayni klasorde) bu varsayilanlarla olusturulur;
  Kisayol Atama ekranindan (Button Box'ta bir tus etiketine tiklayip fiziksel
  tusa/kombinasyona basmak) yaptiginiz her degisiklik bu dosyaya kalici yazilir.
  Tus atamalari TEK bir koda (`"KeyT"`) veya `+` ile birlestirilmis bir
  kombinasyona (`"ControlLeft+ShiftLeft+KeyT"`) karsilik gelebilir - hem
  yakalama (frontend) hem cozumleme (`VirtualKeyCodes.TryGetVks`) hem de
  gonderim (`InputSimulator`'in dizi asiri yuklemeleri) bunu destekler.
- Istemciden gelen mesajlar: `{"type":"tap"|"buttonDown"|"buttonUp"|"rebind"|"saveCustomAction"|"deleteCustomAction"|"setActionVisible"|"saveBoxLayout", "actionId":"...", ...}`
  (bkz. `Core/ClientCommandMessage.cs` alan listesi icin - "saveBoxLayout" HARIC
  hepsi `actionId` gonderir). Sunucudan istemciye giden
  `{"type":"keybindings","bindings":{...}}` ve `{"type":"customActions","actions":{...}}`
  mesajlari, BAGLANTI KURULUR KURULMAZ ve HER basarili degisiklik sonrasi TUM
  istemcilere (coklu cihaz senkronizasyonu icin) yeniden yayinlanir. Etiket
  yeniden adlandirma ve gizleme (`Input/BoxLayoutStore.cs`, boxLayout.json)
  ise SADECE backend'de kalici tutulur - istemciye geri yayinlanmaz, bu yuzden
  su an her cihazin kendi `localStorage`'i bu tercihlerin GORUNEN tek kaynagidir.

## Bilinen sinirlamalar / bir sonraki adimda ele alinacaklar

- AC Graphics/Static struct'lari sadece bu projenin ihtiyaci olan alanlarla
  sinirlandirildi (bkz. `AcNativeStructs.cs` basindaki not) — pit/flag/wind
  gibi ek veriler gerekirse resmi PDF'e gore genisletilebilir.
- ETS2 struct'i (`ScsTelemetryMapTruncated`) RenCloud plugin'inin ilk 9
  "zone"'una kadar (offset 0-3999) alinir; is/ekonomi ve dorse (trailer)
  verileri bilincli olarak disarida birakildi.
- ETS2'de gercek bir "lastik acisi" (steering lock) kanali yok; `SteerAngleDeg`
  kaba bir normalize-deger olceklemesidir, gercek dereceyi temsil etmez.
- Drift Engine mimarisi ETS2 icin de calisir ama SCS SDK gercek bir yanal
  kayma (slip) verisi saglamadigindan (sadece skaler hiz + konum/oryantasyon),
  bir kamyonun "drift" tespiti pratikte hep esigin altinda kalir — bu beklenen
  ve dogru davranistir.
