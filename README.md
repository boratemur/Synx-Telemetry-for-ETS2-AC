<p align="center"><img src="src/Synx.Telemetry.Dashboard/assets/logo.svg" alt="Synx Telemetry" width="96"></p>

# Synx Telemetry

**[🇹🇷 Türkçe](#-türkçe) · [🇬🇧 English](#-english)** · 📖 [Showcase: resimli kurulum ve kullanım / illustrated setup & usage](showcase.md)

---

## 🇹🇷 Türkçe

**Assetto Corsa** ve **Euro Truck Simulator 2** telemetrisini paylaşımlı bellekten okuyup saniyede 60 kez tarayıcıdaki canlı bir gösterge paneline aktaran bir Windows uygulamasıdır. Aynı WebSocket bağlantısı üzerinden telefon veya tablettaki **Button Box** komutlarını alır ve `SendInput` ile oyuna gerçek klavye tuşu olarak gönderir.

### Hızlı başlangıç

1. Kurulum dosyasını çalıştırın (`Synx Telemetry-Setup-<sürüm>.exe`). Kurulum 8181 portu iznini ve ETS2 eklentisini (varsayılan Steam konumunda ise) otomatik ayarlar.
2. Synx Telemetry'yi açın, oyunu başlatın.
3. Telefondan bağlanmak için **Telefonla Bağla** düğmesindeki QR kodu okutun.

Adım adım, görselli anlatım için [showcase.md](showcase.md) dosyasına bakın.

### Depo yapısı

| Klasör | İçerik |
| --- | --- |
| `src/Synx.Telemetry.Backend/` | .NET 8 Native AOT konsol uygulaması: telemetri okuma, WebSocket sunucusu, Button Box → `SendInput`, gömülü dashboard |
| `src/Synx.Telemetry.Dashboard/` | Derleme gerektirmeyen saf HTML/JS/CSS gösterge paneli |
| `src/Synx.Telemetry.Desktop/` | Backend'i başlatıp dashboard'u masaüstü penceresinde açan Electron sarmalayıcı ve kurulum paketi |
| `src/Synx.Telemetry.OpenScene/` | Açılış animasyonu prototipi |
| `telemetry.md` | Ağ üzerinden giden verinin alan alan sözleşmesi |

### Kaynaktan derleme

```powershell
# Backend
cd src\Synx.Telemetry.Backend
dotnet run -c Release
dotnet publish -c Release -r win-x64 --self-contained -p:PublishAot=true   # dağıtım .exe

# Masaüstü uygulaması
cd ..\Synx.Telemetry.Desktop
npm install
npm start
npm run dist      # NSIS kurulum dosyası (önce backend publish edilmiş olmalı)
```

Tek seferlik, Yönetici PowerShell'de (kurulum dosyasını kullanmıyorsanız): `netsh http add urlacl url=http://+:8181/ user=Everyone`

### Notlar

- Oyunu **Yönetici olarak** çalıştırıyorsanız Synx Telemetry'yi de Yönetici olarak çalıştırın (Windows UIPI). Aksi halde Button Box tuşları sessizce oyuna ulaşmaz.
- ETS2 için `scs-telemetry.dll` eklentisi gerekir. Eklenti üçüncü taraf bir projeye aittir ([RenCloud/scs-sdk-plugin](https://github.com/RenCloud/scs-sdk-plugin), MIT); lisans metni [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) dosyasındadır.
- Uygulama henüz dijital olarak imzalanmamıştır. Windows SmartScreen uyarı gösterebilir.
- Testler yoktur ve bu erken bir sürümdür.

### Lisans

[MIT](LICENSE). Üçüncü taraf bileşenler için bkz. [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

---

## 🇬🇧 English

A Windows app that reads **Assetto Corsa** and **Euro Truck Simulator 2** telemetry from shared memory and streams it 60 times per second to a live dashboard in the browser. Over the same WebSocket it receives **Button Box** commands from a phone or tablet and injects them into the game as real keystrokes via `SendInput`.

### Quick start

1. Run the installer (`Synx Telemetry-Setup-<version>.exe`). It sets up the port 8181 permission and the ETS2 plugin (if ETS2 is in a default Steam location) automatically.
2. Open Synx Telemetry and start your game.
3. To connect a phone, scan the QR code behind the **Telefonla Bağla** (connect phone) button.

For a step-by-step illustrated guide, see [showcase.md](showcase.md).

### Repository layout

| Folder | Contents |
| --- | --- |
| `src/Synx.Telemetry.Backend/` | .NET 8 Native AOT console app: telemetry readers, WebSocket server, Button Box → `SendInput`, embedded dashboard |
| `src/Synx.Telemetry.Dashboard/` | Plain HTML/JS/CSS dashboard, no build step |
| `src/Synx.Telemetry.Desktop/` | Electron wrapper that starts the backend and shows the dashboard in a desktop window, plus the installer |
| `src/Synx.Telemetry.OpenScene/` | Intro animation prototype |
| `telemetry.md` | Field-by-field wire contract of the data sent over the network |

### Building from source

```powershell
# Backend
cd src\Synx.Telemetry.Backend
dotnet run -c Release
dotnet publish -c Release -r win-x64 --self-contained -p:PublishAot=true   # distributable .exe

# Desktop app
cd ..\Synx.Telemetry.Desktop
npm install
npm start
npm run dist      # NSIS installer (publish the backend first)
```

One-time, in an elevated PowerShell (if you don't use the installer): `netsh http add urlacl url=http://+:8181/ user=Everyone`

### Notes

- If you run the game **as administrator**, run Synx Telemetry as administrator too (Windows UIPI). Otherwise Button Box keystrokes silently never reach the game.
- ETS2 needs the `scs-telemetry.dll` plugin. It belongs to a third-party project ([RenCloud/scs-sdk-plugin](https://github.com/RenCloud/scs-sdk-plugin), MIT); its license text is in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
- The app is not yet digitally signed, so Windows SmartScreen may show a warning.
- There are no tests, and this is an early release.

### License

[MIT](LICENSE). For third-party components see [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
