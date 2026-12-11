# Synx Telemetry — Masaustu Uygulamasi (Electron)

Bu klasor, `Synx.Telemetry.Dashboard`'un HTML/JS/CSS'ini **hic degistirmeden**,
bagimsiz bir Windows penceresinde (tarayici acmadan) calistiran ince bir
Electron sarmalayicisidir. Dashboard'un kendisi hala backend icine gomulu
statik dosyalar olarak servis edilir (bkz. `../Synx.Telemetry.Backend`); bu
uygulama sadece backend'i baslatir ve `http://localhost:8181` adresini bir
masaustu penceresinde acar.

## Kurulum (bir kere)

```powershell
cd "d:\Synx Telemetry\src\Synx.Telemetry.Desktop"
npm install
```

## Gelistirme sirasinda calistirma

Backend'i (Release veya Debug) en az bir kez derlemis olmaniz yeterli — masaustu
uygulamasi onu otomatik bulup baslatir:

```powershell
cd "d:\Synx Telemetry\src\Synx.Telemetry.Backend"
dotnet build -c Release

cd "d:\Synx Telemetry\src\Synx.Telemetry.Desktop"
npm start
```

Acilinca ne olur:

1. `http://localhost:8181` zaten yaniyorsa (ör. elle `dotnet run` ile baslattiysaniz)
   ikinci bir kopya BASLATMAZ, dogrudan o adrese baglanir.
2. Yanit vermiyorsa, asagidaki siraya gore ilk bulunan `.exe`'yi arka planda baslatir:
   - `bin\Release\net8.0\win-x64\publish\Synx.Telemetry.Backend.exe` (tek-dosya AOT yayini)
   - `bin\Release\net8.0\win-x64\Synx.Telemetry.Backend.exe`
   - `bin\Debug\net8.0\win-x64\Synx.Telemetry.Backend.exe`
3. Backend hazir olana kadar kisa bir yukleniyor ekrani gosterir, sonra pencereyi
   dogrudan dashboard'a yonlendirir.
4. Pencere kapatildiginda, backend'i BU uygulama baslattiysa onu da kapatir
   (elle baslatilmis bir kopyaya dokunmaz).

> **Yonetici/URL rezervasyonu notu:** backend `http://+:8181/` (joker host) uzerinde
> dinledigi icin ya Yonetici olarak calistirilmali ya da bir kere
> `netsh http add urlacl url=http://+:8181/ user=Everyone` calistirilmis olmalidir
> (ayrintili bilgi: `../Synx.Telemetry.Backend/README.md`). Bu, Electron sarmalayicisi icin degil, backend
> icin gecerlidir — sarmalayici sadece var olan sinirlamayi miras alir.

## Dagitim icin paketleme (opsiyonel, .exe kurulum dosyasi)

```powershell
cd "d:\Synx Telemetry\src\Synx.Telemetry.Backend"
dotnet publish -c Release -r win-x64 --self-contained -p:PublishAot=true

cd "d:\Synx Telemetry\src\Synx.Telemetry.Desktop"
npm run dist
```

`npm run dist`, `electron-builder` ile `dist\Synx Telemetry-Setup-1.0.0.exe`
kurulum dosyasini uretir. Bu kurulum, backend'i **paketlemez** — yukaridaki
`dotnet publish` adiminin backend klasorunde onceden calistirilmis olmasi
gerekir, cunku masaustu uygulamasi calisma anda backend `.exe`'sini yukarida
listelenen goreli yoldan (`..\Synx.Telemetry.Backend\bin\...`) arar. Yani her
iki proje de (Backend + Desktop) ayni `src\` klasoru altinda birlikte
dagitilmalidir.

## Neden bu yaklasim?

- Mevcut `index.html`/`app.js`/`buttonbox.js`/`style.css`/`qrcode.js` dosyalarina
  TEK satir bile dokunulmadi — backend onlari zaten ayni sekilde servis ediyor.
- Electron burada sadece bir "yerel tarayici penceresi + surec yoneticisi"
  rolünde; dashboard'un WebSocket mantigi (`ws://localhost:8181`) hicbir
  degisiklik gerektirmeden oldugu gibi calisir.
- Telefon/tablet baglantisi (QR kod ile) etkilenmez — backend hala ayni anda
  hem bu masaustu penceresine hem de LAN'daki diger cihazlara ayni portta
  hizmet vermeye devam eder.
