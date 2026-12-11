<p align="center"><img src="src/Synx.Telemetry.Dashboard/assets/logo.svg" alt="Synx Telemetry" width="120"></p>

# Synx Telemetry

**[🇹🇷 Türkçe](#-türkçe) · [🇬🇧 English](#-english)**

> Görseller şematik çizimlerdir, gerçek ekran görüntüsü değildir. / The images are schematic illustrations, not real screenshots.

---

# 🇹🇷 Türkçe

![Synx Telemetry](docs/images/banner.tr.jpg)

Synx Telemetry; **Assetto Corsa** ve **Euro Truck Simulator 2** telemetrisini saniyede 60 kez okuyup tarayıcıda canlı bir gösterge paneline aktarır. Aynı bağlantı üzerinden telefon veya tablettaki **Button Box** tuşlarını oyuna gerçek klavye tuşu olarak geri gönderir.

![Nasıl çalışır](docs/images/02-architecture.tr.svg)

Her şey tek bir portta (`8181`) çalışır: telemetri akışı, Button Box komutları ve gösterge paneli. Ayrıca bir web sunucusu kurmanız gerekmez.

## 1. Gereksinimler

- Windows 10/11 (64 bit)
- Assetto Corsa ve/veya Euro Truck Simulator 2
- Telefon/tablet kullanacaksanız, bilgisayarla **aynı Wi-Fi ağı**

## 2. Kurulum (önerilen: kurulum dosyası)

![Kurulum akışı](docs/images/01-install-flow.tr.svg)

1. `Synx Telemetry-Setup-1.1.2.exe` dosyasını çalıştırın.
2. Windows **SmartScreen** "Bilinmeyen Yayımcı" uyarısı gösterebilir. Uygulama henüz dijital olarak imzalanmamış bir demo sürümüdür. **Diğer bilgiler → Yine de çalıştır** seçeneğiyle devam edin.
3. Yönetici izni (UAC) isteğine **Evet** deyin. Kurulum tüm kullanıcılar için yapılır.
4. Kurulum klasörünü seçip **İleri**'ye tıklayın.
5. Kurulum sırasında şunlar **otomatik** yapılır:
   - 8181 portu için Windows URL izni eklenir (`netsh http add urlacl`). Elle bir şey çalıştırmanız gerekmez.
   - ETS2 varsayılan Steam konumundaysa `scs-telemetry.dll` eklentisi oyunun `plugins` klasörüne kopyalanır.
6. **Assetto Corsa** için ek kurulum gerekmez. Oyun telemetrisini kendisi yayınlar.

> **ETS2 farklı bir Steam kütüphanesindeyse** eklenti otomatik kurulamaz. Uygulamada **Yardım → Kurulum Rehberi** menüsündeki adımları izleyin. Elle kurulumda `scs-telemetry.dll` dosyasını `...\Euro Truck Simulator 2\bin\win_x64\plugins\` klasörüne kopyalayın. Klasör yoksa oluşturun.

## 3. İlk çalıştırma

1. Başlat menüsünden **Synx Telemetry**'yi açın. Backend arka planda kendiliğinden başlar ve pencere gösterge paneline bağlanır.
2. Oyunu başlatın. Uygulama hangi oyunun açık olduğunu saniyede bir kontrol eder ve doğru görünüme geçer.
3. Üstteki sekmeler:
   - **AC:** Drive, Drift, Button box
   - **ETS2:** Drive, Button box

![Gösterge paneli](docs/images/03-dashboard.tr.svg)

Drive ekranında hız, vites, devir, pedal geçmişi (6 sn) ve Assetto Corsa için araç durumu (yakıt, lastik sıcaklık/basınç/aşınma, hasar, TC/ABS/fren dengesi) görünür. Drift sekmesi kayma açısını ve drift oturum özetlerini gösterir. 0-100, 100-200, 0-200 ve ¼ mil süreleri otomatik ölçülür.

> **Önemli (Windows UIPI):** Oyunu **Yönetici olarak** çalıştırıyorsanız Synx Telemetry'yi de Yönetici olarak çalıştırın. Aksi halde Button Box tuşları oyuna hiçbir hata vermeden ulaşmaz.

> **Güvenlik:** Varsayılan olarak bağlantıda parola yoktur, aynı ağdaki herkes Button Box'a erişip oyuna tuş gönderebilir. Güvenmediğiniz bir ağdaysanız aşağıdaki isteğe bağlı parolayı açın.

## 4. Telefon veya tablet bağlama

![Telefonla bağlan](docs/images/04-phone-connect.tr.svg)

1. Masaüstü uygulamasında sağ alttaki **Telefonla Bağla** düğmesine tıklayın. Menüden **Bağlantı → Telefon Bağla (QR)** de aynı pencereyi açar.
2. Telefonunuzun kamerasıyla QR kodu okutun.
3. Telefonda gösterge paneli ve Button Box açılır. QR penceresi bağlı cihaz sayısını canlı gösterir.

QR kod okutamıyorsanız telefon tarayıcısına `http://<bilgisayar-IP>:8181` adresini elle yazabilirsiniz.

### Bağlı cihazları görme

**Telefonla Bağla** penceresindeki durum satırı yalnızca **uzak** cihazları sayar ("1 uzak cihaz bağlı"). Bu bilgisayarın kendi bağlantıları (uygulama penceresi, `localhost` ya da bu PC'nin kendi IP'sinden açılan tarayıcı) sayılmaz. Satıra tıklayınca cihaz listesi açılır: **ad** (ağdan çözülebiliyorsa cihaz adı, yoksa "iPhone", "Android (Pixel 8)" gibi tahmin), **tarayıcı**, **IP**, bulunabilirse **MAC adresi** ve ne zaman bağlandığı. "Bu bilgisayar" ayrı bir grupta gösterilir.

> Cihaz türü ve tarayıcı, tarayıcının kendini tanıtma bilgisinden tahmin edilir. Adı ve MAC adresi yalnızca aynı yerel ağdaki cihazlar için ve ağ izin verirse bulunur. Telefonlar çoğu zaman rastgele (özel) bir MAC kullanır, yani gerçek donanım adresi görünmeyebilir.

### İsteğe bağlı parola

Masaüstü uygulamasında pencerenin sağ altındaki **🔒 düğmesine** tıklayın (menüden de açılır: `Alt` tuşuna basın, **Bağlantı → Parola Ayarla...**) ve 4-64 karakterlik bir parola belirleyin. Koruma açıkken düğmenin üstündeki nokta yeşil yanar. Parola yalnızca özeti (PBKDF2) olarak bu bilgisayarda saklanır.

- Bu bilgisayardaki pencere parola **sormaz**. Telefon veya tablet bağlanırken bir kez parola sorar ve tarayıcıya kaydeder.
- Parolayı ayarladığınızda bağlı telefonların bağlantısı kesilir, tekrar bağlanırken parolayı girerler.
- Çok fazla yanlış denemeden sonra o cihaz bir dakika engellenir.
- Koruma kapalıyken (varsayılan) hiçbir şey değişmez. Menüden **Korumayı kaldır** ile kapatabilirsiniz.

## 5. Button Box ve tuş atama

![Button Box](docs/images/05-buttonbox.tr.svg)

- **Dokunma:** tuşa basar. **Basılı tutma:** bazı kritik kontrollerde onay için kullanılır. **Stepper** kontrolleri (örneğin TC −/+) kademeli ayarlar.
- **Yerleşimi düzenleme:** *Edit layout* ile tuşları gizleyebilir, yeniden adlandırabilir, yeni özel tuş ekleyebilir veya silebilirsiniz. Bu özellik telefon dahil her cihazda çalışır.
  - Yeniden adlandırma ve gizleme tercihi **her tarayıcıda ayrı** saklanır.
  - Eklenen veya silinen özel tuşlar **tüm bağlı cihazlara** senkronize edilir.
- **Tuş atama (yalnızca Masaüstü uygulaması):** tuşun üzerindeki tuş etiketine tıklayın ve klavyede yeni tuşa ya da kombinasyona basın (örn. `Ctrl+Shift+T`). Vazgeçmek için `Esc`. Atamalar backend klasöründeki `keybindings.json` dosyasına kalıcı yazılır. Varsayılan atamalar başlangıç değerleridir. Oyunun kendi klavye ayarlarıyla eşleştirmeniz gerekebilir.
- Medya tuşları (oynat/duraklat/sonraki/önceki) Windows'taki gerçek medya oturumunu (Spotify vb.) kontrol eder ve parça adı ile kapak resmini gösterir.

## 6. Sorun giderme

| Belirti | Çözüm |
| --- | --- |
| Pencere "bağlanıyor" ekranında kalıyor | 8181 portunu başka bir program kullanıyor olabilir. Gerekirse `netsh http add urlacl url=http://+:8181/ user=Everyone` komutunu Yönetici CMD'de çalıştırın. |
| Button Box tuşları oyunda çalışmıyor | Oyun Yönetici olarak çalışıyorsa Synx Telemetry'yi de Yönetici olarak başlatın (UIPI). |
| ETS2 verisi gelmiyor | `scs-telemetry.dll` dosyasının `plugins` klasöründe olduğunu kontrol edin, oyunu yeniden başlatın. |
| Telefon bağlanamıyor | PC ve telefonun aynı Wi-Fi'de olduğunu ve Windows güvenlik duvarının 8181 portuna izin verdiğini kontrol edin. |
| ETS2'de drift değerleri hep sıfır | Beklenen davranış: SCS SDK gerçek yanal kayma verisi vermez. |
| Telefonda tuş atanamıyor | Tasarım gereği: tuş atama yalnızca Masaüstü uygulamasında yapılır. |

## 7. Geliştiriciler için: kaynak koddan çalıştırma

```powershell
# Backend (geliştirme)
cd src\Synx.Telemetry.Backend
dotnet run -c Release

# Dağıtım için tek dosya Native AOT .exe
dotnet publish -c Release -r win-x64 --self-contained -p:PublishAot=true

# Masaüstü uygulaması
cd ..\Synx.Telemetry.Desktop
npm install
npm start          # geliştirme
npm run dist       # NSIS kurulum dosyası → dist\Synx Telemetry-Setup-<sürüm>.exe
```

`npm run dist` backend'i pakete **eklemez**. Önce yukarıdaki `dotnet publish` adımını çalıştırmış olmalısınız. Gösterge paneli HTML/JS/CSS'ini backend'siz denemek için `src\Synx.Telemetry.Dashboard` klasöründe `python -m http.server 5500` çalıştırıp `http://localhost:5500/?ws=ws://localhost:8181` adresini açın.

## 8. Depo yapısı

| Klasör | İçerik |
| --- | --- |
| `src/Synx.Telemetry.Backend/` | .NET 8 Native AOT konsol uygulaması: telemetri okuma, WebSocket sunucusu, Button Box → `SendInput`, gömülü dashboard |
| `src/Synx.Telemetry.Dashboard/` | Derleme gerektirmeyen saf HTML/JS/CSS gösterge paneli |
| `src/Synx.Telemetry.Desktop/` | Backend'i başlatıp dashboard'u masaüstü penceresinde açan Electron sarmalayıcı ve kurulum paketi |
| `src/Synx.Telemetry.OpenScene/` | Açılış animasyonu prototipi |
| `telemetry.md` | Ağ üzerinden giden verinin alan alan sözleşmesi |

## 9. Lisans

[MIT](LICENSE). ETS2 eklentisi `scs-telemetry.dll` üçüncü taraf bir projeye aittir ([RenCloud/scs-sdk-plugin](https://github.com/RenCloud/scs-sdk-plugin), MIT). Lisans metni [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) dosyasındadır.

---

# 🇬🇧 English

![Synx Telemetry](docs/images/banner.en.jpg)

Synx Telemetry reads **Assetto Corsa** and **Euro Truck Simulator 2** telemetry 60 times per second and streams it to a live dashboard in your browser. Over the same connection, **Button Box** taps from a phone or tablet are sent back and injected into the game as real keystrokes.

![How it works](docs/images/02-architecture.en.svg)

Everything runs on a single port (`8181`): the telemetry stream, Button Box commands and the dashboard itself. You don't need to set up a separate web server.

## 1. Requirements

- Windows 10/11 (64-bit)
- Assetto Corsa and/or Euro Truck Simulator 2
- For phone/tablet use, the **same Wi-Fi network** as the PC

## 2. Installation (recommended: the installer)

![Installation flow](docs/images/01-install-flow.en.svg)

1. Run `Synx Telemetry-Setup-1.1.2.exe`.
2. Windows **SmartScreen** may show an "Unknown publisher" warning. This is an early demo build that is not yet digitally signed. Choose **More info → Run anyway**.
3. Accept the administrator prompt (UAC). The app is installed for all users.
4. Pick an install folder and click **Next**.
5. During setup, the installer **automatically**:
   - adds a Windows URL reservation for port 8181 (`netsh http add urlacl`), so you don't have to run it by hand;
   - copies the `scs-telemetry.dll` plugin into ETS2's `plugins` folder if ETS2 is in a default Steam location.
6. **Assetto Corsa** needs no extra setup. The game publishes its own telemetry.

> **If ETS2 is in a non-default Steam library**, the plugin can't be installed automatically. Follow **Help → Kurulum Rehberi** (the setup guide, in Turkish) inside the app. For a manual install, copy `scs-telemetry.dll` into `...\Euro Truck Simulator 2\bin\win_x64\plugins\` and create the folder if it doesn't exist.

## 3. First run

1. Open **Synx Telemetry** from the Start menu. The backend starts automatically in the background and the window connects to the dashboard.
2. Start your game. The app checks once a second which game is running and switches to the matching view.
3. Tabs at the top:
   - **AC:** Drive, Drift, Button box
   - **ETS2:** Drive, Button box

![Dashboard](docs/images/03-dashboard.en.svg)

The Drive view shows speed, gear, RPM, a 6-second pedal history and, for Assetto Corsa, a car-status card (fuel, tyre temperature/pressure/wear, damage, TC/ABS/brake bias). The Drift tab shows slip angle and drift session summaries. 0–100, 100–200, 0–200 and quarter-mile times are measured automatically.

> **Important (Windows UIPI):** if you run the game **as administrator**, run Synx Telemetry as administrator too. Otherwise Button Box keystrokes silently never reach the game.

> **Security:** By default there is no password on the connection, so anyone on the same network can reach the Button Box and send keystrokes to your game. If you are on a network you don't trust, turn on the optional password described below.

## 4. Connecting a phone or tablet

![Connect your phone](docs/images/04-phone-connect.en.svg)

1. In the desktop app, click the **Telefonla Bağla** (connect phone) button at the bottom right. **Bağlantı → Telefon Bağla (QR)** in the menu opens the same window.
2. Scan the QR code with your phone's camera.
3. The dashboard and Button Box open on the phone. The QR window shows the number of connected devices live.

If you can't scan the code, type `http://<pc-ip>:8181` into the phone's browser.

### Seeing connected devices

The status line in the **Connect phone** window counts only **remote** devices ("1 remote device connected"). This PC's own connections (the app window, `localhost`, or a browser opened through this PC's own IP) are not counted. Click the line to open the device list: **name** (the device name if it can be resolved on your network, otherwise a guess such as "iPhone" or "Android (Pixel 8)"), **browser**, **IP**, the **MAC address** when it can be found, and when it connected. "This PC" is shown in its own group.

> The device type and browser are guessed from the browser's user-agent string. The name and MAC address can only be found for devices on the same local network, and only if the network allows it. Phones often use a random (private) MAC, so the real hardware address may not show.

### Optional password

In the desktop app, click the **🔒 button** at the bottom right of the window (you can also press `Alt` and choose **Bağlantı → Parola Ayarla...**, i.e. Connection → Set password) and set a 4–64 character password. While protection is on, the dot on the button is green. Only a salted hash (PBKDF2) is stored, on this PC.

- The window on this PC **never asks** for it. A phone or tablet asks once when connecting and remembers it in the browser.
- Setting the password disconnects any connected phones; they enter it when they reconnect.
- After too many wrong attempts, that device is blocked for a minute.
- While it is off (the default) nothing changes. Use **Korumayı kaldır** (Remove protection) in the same window to turn it off.

## 5. Button Box and key binding

![Button Box](docs/images/05-buttonbox.en.svg)

- **Tap** presses the key. **Hold** is used for confirmation on some critical controls. **Stepper** controls (e.g. TC −/+) adjust in steps.
- **Editing the layout:** use *Edit layout* to hide or rename tiles, and to add or delete custom ones. This works on every device, phones included.
  - Renames and hidden tiles are stored **per browser**.
  - Custom tiles you add or delete are **synced to every connected device**.
- **Key binding (Desktop app only):** click the key chip on a tile, then press the new key or combination on your keyboard (e.g. `Ctrl+Shift+T`). Press `Esc` to cancel. Bindings are saved to `keybindings.json` next to the backend. The defaults are starting values, so you may need to match them to the game's own key settings.
- Media tiles (play/pause/next/previous) control the real Windows media session (Spotify etc.) and show the track title and cover art.

## 6. Troubleshooting

| Symptom | Fix |
| --- | --- |
| Window stays on the "connecting" screen | Another program may be using port 8181. If needed, run `netsh http add urlacl url=http://+:8181/ user=Everyone` in an elevated CMD. |
| Button Box keys do nothing in the game | If the game runs as administrator, start Synx Telemetry as administrator too (UIPI). |
| No ETS2 data | Check that `scs-telemetry.dll` is in the `plugins` folder and restart the game. |
| Phone can't connect | Make sure the PC and phone are on the same Wi-Fi and that Windows Firewall allows port 8181. |
| Drift values are always zero in ETS2 | Expected: the SCS SDK doesn't expose real lateral slip data. |
| Can't rebind keys on the phone | By design: key binding is only available in the Desktop app. |

## 7. For developers: running from source

```powershell
# Backend (development)
cd src\Synx.Telemetry.Backend
dotnet run -c Release

# Single-file Native AOT .exe for distribution
dotnet publish -c Release -r win-x64 --self-contained -p:PublishAot=true

# Desktop app
cd ..\Synx.Telemetry.Desktop
npm install
npm start          # development
npm run dist       # NSIS installer → dist\Synx Telemetry-Setup-<version>.exe
```

`npm run dist` does **not** bundle the backend, so run the `dotnet publish` step above first. To iterate on the dashboard's HTML/JS/CSS without the backend, run `python -m http.server 5500` in `src\Synx.Telemetry.Dashboard` and open `http://localhost:5500/?ws=ws://localhost:8181`.

## 8. Repository layout

| Folder | Contents |
| --- | --- |
| `src/Synx.Telemetry.Backend/` | .NET 8 Native AOT console app: telemetry readers, WebSocket server, Button Box → `SendInput`, embedded dashboard |
| `src/Synx.Telemetry.Dashboard/` | Plain HTML/JS/CSS dashboard, no build step |
| `src/Synx.Telemetry.Desktop/` | Electron wrapper that starts the backend and shows the dashboard in a desktop window, plus the installer |
| `src/Synx.Telemetry.OpenScene/` | Intro animation prototype |
| `telemetry.md` | Field-by-field wire contract of the data sent over the network |

## 9. License

[MIT](LICENSE). The ETS2 plugin `scs-telemetry.dll` belongs to a third-party project ([RenCloud/scs-sdk-plugin](https://github.com/RenCloud/scs-sdk-plugin), MIT). Its license text is in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
