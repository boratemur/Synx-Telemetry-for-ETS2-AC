# Synx.Telemetry.Dashboard — Instrument Cluster

Statik dashboard: `index.html` + `app.js` + `style.css`. Sıfır bağımlılık, build step yok — `Synx.Telemetry.Backend.csproj` bu üç dosyayı embedded resource olarak gömer ve `StaticFileServer` WebSocket ile aynı porttan servis eder.

## WebSocket

Varsayılan adres, sayfanın yüklendiği origin üzerinden `/ws`. Sıralama:

1. `?ws=ws://host:port/path` query parametresi
2. `window.SYNX_WS_URL` (index.html içine bir `<script>` ile enjekte edilebilir)
3. `ws(s)://<location.host>/ws`

Backend'de yol farklıysa `app.js` içindeki `CFG.path` değerini değiştirin.

Bağlantı yönetimi: otomatik yeniden bağlanma (400ms → 6s üstel geri çekilme), `staleMs: 700` — soket açık kalsa bile 700ms paket gelmezse arayüz Offline'a düşer. Durum rozetine tıklamak anında yeniden bağlanmayı tetikler.

## Payload

Tüm alanlar opsiyoneldir; gelmeyen alan son bilinen değerini korur. PascalCase (System.Text.Json varsayılanı) ve camelCase birlikte kabul edilir.

```jsonc
{
  "Speed": 128.4,        // km/h
  "RPM": 5240,
  "MaxRPM": 8200,        // gauge yay tavanı
  "Redline": 7200,       // shift-light eşikleri ve kırmızı bant buradan türetilir
  "Gear": 4,             // -1=R, 0=N, 1..6  |  "R"/"N"/"3" da olur
  "Fuel": 0.62,          // 0..1 veya 0..100
  "CoolantTemp": 92,     // °C
  "OilTemp": 104,        // °C
  "OilPressure": 3.4,    // bar
  "Boost": 1.24,         // bar
  "SlipAngle": -18.6,    // derece, sol negatif
  "Throttle": 0.85,      // 0..1 veya 0..100
  "Handbrake": true,     // bool veya 0..1
  "Odometer": 48211.4,   // km
  "AmbientTemp": 18
}
```

`{ "Data": { ... } }` veya `{ "data": { ... } }` sarmalayıcısı ve tek elemanlı dizi de desteklenir (dizide son eleman okunur). JSON olmayan mesajlar (ping/pong metinleri) sessizce yok sayılır.

`Redline` gelmezse `MaxRPM * 0.9` varsayılır.

## Veri bağlama

| Bileşen | Bağlanan alan |
| --- | --- |
| Gauge ibresi + hız rakamı | `Speed` |
| RPM yayı, kırmızı bant | `RPM`, `MaxRPM`, `Redline` |
| Shift-light 8 LED | eşikler `Redline * 0.62 → Redline` aralığına bölünür; `RPM > Redline` iken tüm bar yanıp söner |
| H-şanzıman topuzu | `Gear` (220 ms `cubic-bezier(.4,0,.2,1)` geçiş) |
| Drift hero yayı + araç açısı + iz grafiği | `SlipAngle` (iz 30 Hz, 180 örnek ring buffer) |
| Drift el freni / tutunma | `Handbrake`, `SlipAngle` |
| Drag 0-100 kronometre + split'ler | `Speed` geçişleri; 1.5 km/h'de başlar, 100'de kilitlenir, 1 km/h altında yeniden kurulur |
| Drag boost bar + christmas tree | `Boost`, `Speed` |
| Yakıt / hararet / yağ | `Fuel`, `CoolantTemp`, `OilTemp`, `OilPressure` |
| Odometre, dış sıcaklık | `Odometer`, `AmbientTemp` |

### Düşük gecikme
Tek bir `requestAnimationFrame` döngüsü var; WebSocket mesajı yalnızca hedef değerleri yazar, çizim yapmaz. Hedefe yaklaşma `1 - exp(-rate * dt)` ile kare hızından bağımsız yapılır (ibre/RPM hızlı, hararet/yakıt yavaş), böylece 60 Hz backend ile de daha düşük hızlı bir kaynakla da akıcı kalır. Her DOM/SVG yazımı son değere karşı kontrol edilir — değişmeyen attribute'a dokunulmaz. Yalnızca aktif modun paneli güncellenir.

## Offline / manuel mod

Telemetri yoksa üstteki rozet **Offline — manual** olur ve alt kontrol çubuğu açılır: hız slider'ı (0-320), R/N/1-6 vites butonları ve `Auto drive` simülasyonu. Bağlantı kurulduğunda kontroller kilitlenir (`.controls.locked`) ve rozet Hz değeriyle birlikte **Live telemetry** olur.

Konsoldan tek kare beslemek için: `SynxDashboard.push({ Speed: 142, RPM: 6100, Gear: 4 })`.

## Modlar

Street · Drift · Drag · Cruise · Map — her birinin kendi düzeni var, aksan rengi `--ac` değişkeni üzerinden tüm arayüze yayılır. `SynxDashboard.setMode('drift')` ile programatik geçiş yapılabilir.

## Notlar

- Fontlar sistemden gelir (Inter → Segoe UI Variable → system-ui); exe offline çalıştığı için harici font isteği yoktur.
- `style.css` içindeki `:root` değişkenleri tek renk/ölçü kaynağıdır.
- Tasarımın orijinal referansı proje kökündeki `Instrument Cluster.dc.html`, `Gauge.dc.html`, `Shifter.dc.html` dosyalarıdır.
