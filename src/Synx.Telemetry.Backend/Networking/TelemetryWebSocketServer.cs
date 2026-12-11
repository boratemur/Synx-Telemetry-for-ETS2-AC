using System.Collections.Concurrent;
using System.Net;
using System.Net.WebSockets;
using System.Text;

namespace Synx.Telemetry.Backend.Networking;

/// <summary>
/// Sifir bagimlilikli (Fleck vb. kutuphane gerektirmeyen), System.Net.HttpListener
/// uzerine kurulu, saf BCL WebSocket sunucusu. AC/ETS2'den okunan telemetri her
/// 16.6ms'de bir buraya JSON olarak birakilir; sunucu bunu TUM bagli istemcilere
/// (telefon/tablet) es zamanli olarak yayinlar.
///
/// CIFT YONLU HAT: sunucu artik SADECE yayin yapmiyor, ayni zamanda istemcilerden
/// (Button Box dokunmatik komutlari, Kisayol Atama rebind istekleri) gelen metin
/// mesajlarini da dinler - bkz. <see cref="OnMessageReceived"/> ve Program.cs'teki
/// Input.CommandDispatcher kablolamasi.
///
/// NOT (Windows): HttpListener joker (0.0.0.0/+) host uzerinde dinlemek icin normalde
/// yonetici (Administrator) hakki VEYA onceden "netsh http add urlacl" ile ayrilmis bir
/// URL rezervasyonu ister. En basit cozum: uygulamayi yonetici olarak calistirmak.
/// Ornek (tek seferlik, admin CMD'de):
///   netsh http add urlacl url=http://+:8181/ user=Everyone
/// </summary>
public sealed class TelemetryWebSocketServer : IAsyncDisposable
{
    private readonly HttpListener _listener = new();
    private readonly ConcurrentDictionary<Guid, WebSocket> _clients = new();
    private readonly List<Func<byte[]?>> _welcomeProviders = new();
    private readonly int _port;
    private CancellationTokenSource? _cts;
    private Task? _acceptLoopTask;

    public TelemetryWebSocketServer(int port)
    {
        _port = port;
    }

    public int ConnectedClientCount => _clients.Count;

    /// <summary>
    /// Bagli istemcilerden (Button Box, Kisayol Atama ekrani) gelen HER metin
    /// mesajinin HAM JSON govdesi bu delegeye iletilir. Sunucu mesaji KENDISI
    /// yorumlamaz - Program.cs bunu tek bir dagiticiya (Input.CommandDispatcher)
    /// baglar.
    /// </summary>
    public Action<string>? OnMessageReceived { get; set; }

    /// <summary>
    /// Yeni bir istemci baglandiginda (sayfa yenileme, telefon yeniden baglanmasi vb.)
    /// SADECE O istemciye gonderilecek "hos geldin" mesajlarini uretecek bir saglayici
    /// kaydeder (ör. en son yuklenen AC pist haritasi, GUNCEL Button Box tus atama
    /// haritasi). Birden fazla bagimsiz alt sistem (TelemetryEngine, CommandDispatcher)
    /// kendi saglayicisini BAGIMSIZ olarak kaydedebilir - liste additive'dir, bir
    /// onceki kaydi EZMEZ (eski, tek-delege'lik WelcomePayloadProvider'in yerini alir).
    /// Saglayici null donerse o mesaj gonderilmez.
    /// </summary>
    public void RegisterWelcomePayloadProvider(Func<byte[]?> provider)
    {
        _welcomeProviders.Add(provider);
    }

    public void Start()
    {
        _cts = new CancellationTokenSource();
        _listener.Prefixes.Add($"http://+:{_port}/");
        _listener.Start();
        _acceptLoopTask = AcceptLoopAsync(_cts.Token);
        Console.WriteLine($"[WS] Dinleniyor: ws://0.0.0.0:{_port}/ (cift yonlu)");
    }

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            HttpListenerContext httpContext;
            try
            {
                httpContext = await _listener.GetContextAsync().WaitAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (HttpListenerException)
            {
                break; // Listener durduruldu.
            }

            _ = HandleClientAsync(httpContext, ct);
        }
    }

    /// <summary>Tek bir istemci mesajinin ust siniri; en buyuk gercek mesaj (sayfa/yerlesim kaydi) bunun cok altindadir.</summary>
    private const int MaxMessageBytes = 256 * 1024;

    /// <summary>
    /// Tarayici kaynakli WebSocket el sikismasini dogrular: (1) Host basligi bir IP, "localhost",
    /// tek etiketli bir ag adi ya da ".local" olmali (DNS rebinding'e karsi); (2) varsa Origin'in
    /// host'u istekteki host ile ayni ya da loopback olmali. Origin gondermeyen (tarayici olmayan)
    /// istemciler gecer.
    /// </summary>
    private static bool IsHandshakeAllowed(HttpListenerRequest request)
    {
        var host = StripBrackets(request.Url?.Host ?? string.Empty);
        if (!IsAcceptableHost(host))
        {
            return false;
        }

        var origin = request.Headers["Origin"];
        if (string.IsNullOrEmpty(origin))
        {
            return true;
        }

        if (!Uri.TryCreate(origin, UriKind.Absolute, out var originUri))
        {
            return false; // "null" (ör. file://) dahil
        }

        var originHost = StripBrackets(originUri.Host);
        return string.Equals(originHost, host, StringComparison.OrdinalIgnoreCase) || IsLoopbackHost(originHost);
    }

    private static string StripBrackets(string host) => host.Trim('[', ']');

    private static bool IsLoopbackHost(string host) =>
        host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
        || (IPAddress.TryParse(host, out var ip) && IPAddress.IsLoopback(ip));

    private static bool IsAcceptableHost(string host)
    {
        if (host.Length == 0)
        {
            return false;
        }

        return IPAddress.TryParse(host, out _)
            || !host.Contains('.')
            || host.EndsWith(".local", StringComparison.OrdinalIgnoreCase);
    }

    private async Task HandleClientAsync(HttpListenerContext httpContext, CancellationToken ct)
    {
        if (!httpContext.Request.IsWebSocketRequest)
        {
            // Desktop sarmalayicinin "telefon bagli mi" durum cubugu icin - bagli
            // istemci sayisini JSON olarak donen tek satirlik bir uc nokta.
            if (httpContext.Request.Url?.AbsolutePath == "/api/status")
            {
                await WriteStatusAsync(httpContext, ct).ConfigureAwait(false);
                return;
            }

            // WebSocket yukseltmesi olmayan HER diger istek (ör. tarayicinin sayfayi
            // ilk yuklemesi) dashboard'un statik dosyalarina yonlendirilir - boylece
            // kullanici WebSocket VE dashboard icin TEK port kullanir.
            await StaticFileServer.ServeAsync(httpContext, ct).ConfigureAwait(false);
            return;
        }

        // Baska bir web sitesinin (cross-site WebSocket hijacking) ya da DNS rebinding
        // ile kandirilmis bir tarayici sayfasinin bu soketten tus gondermesini engeller.
        // Dashboard'u bu sunucudan acan her cihaz (telefon, masaustu penceresi) ayni
        // host'tan baglandigi icin etkilenmez.
        if (!IsHandshakeAllowed(httpContext.Request))
        {
            httpContext.Response.StatusCode = (int)HttpStatusCode.Forbidden;
            httpContext.Response.Close();
            return;
        }

        WebSocket socket;
        try
        {
            // NOT: Burada BILEREK keepAliveInterval VERMIYORUZ. Telemetri zaten HER
            // tick'te (16.6ms'de bir, oyun kapali olsa dahi sifirlanmis veriyle) surekli
            // yayinlaniyor - yani soket hicbir zaman gercekten "bosta" kalmiyor, bu yuzden
            // NAT/router idle-timeout teorisi gecersiz. keepAliveInterval verilince .NET
            // (net7+) protokol-seviyesinde GERCEK pong dogrulamasi yapiyor: pong zamaninda
            // gelmezse baglantiyi TEMIZ bir kapanma cercevesi GONDERMEDEN aninda kesiyor -
            // telefonlarda WiFi jitter'i pong'un zamaninda gelmesini engelleyip tam olarak
            // bunun sebep oldugu ani "code 1006" kopmalarina yol acti. Bu yuzden geri alindi.
            var wsContext = await httpContext.AcceptWebSocketAsync(subProtocol: null).ConfigureAwait(false);
            socket = wsContext.WebSocket;
        }
        catch
        {
            httpContext.Response.StatusCode = (int)HttpStatusCode.InternalServerError;
            httpContext.Response.Close();
            return;
        }

        var clientId = Guid.NewGuid();
        _clients[clientId] = socket;
        Console.WriteLine($"[WS] Istemci baglandi ({clientId}). Toplam: {_clients.Count}");

        foreach (var provider in _welcomeProviders)
        {
            byte[]? payload;
            try
            {
                payload = provider();
            }
            catch
            {
                payload = null; // bir saglayicinin hatasi diger saglayicilari/baglantiyi etkilemesin
            }

            if (payload is { Length: > 0 })
            {
                await SendSafeAsync(clientId, socket, payload, ct).ConfigureAwait(false);
            }
        }

        var receiveBuffer = new byte[4096];
        try
        {
            while (socket.State == WebSocketState.Open && !ct.IsCancellationRequested)
            {
                // Tek bir mantiksal WebSocket mesaji birden fazla parcaya (frame)
                // bolunmus olabilir (ör. buyukce bir JSON) - EndOfMessage gelene
                // kadar biriktiriyoruz.
                using var messageStream = new MemoryStream();
                WebSocketReceiveResult result;
                var tooLarge = false;
                do
                {
                    result = await socket.ReceiveAsync(receiveBuffer, ct).ConfigureAwait(false);
                    if (result.MessageType == WebSocketMessageType.Close)
                    {
                        break;
                    }
                    messageStream.Write(receiveBuffer, 0, result.Count);
                    if (messageStream.Length > MaxMessageBytes)
                    {
                        tooLarge = true;
                        break;
                    }
                } while (!result.EndOfMessage);

                if (tooLarge)
                {
                    try
                    {
                        // Bitmeyen mesaji biriktirmeyi birak; kapanis el sikismasini beklemeden kapat.
                        await socket.CloseOutputAsync(WebSocketCloseStatus.MessageTooBig, "message too large", CancellationToken.None).ConfigureAwait(false);
                    }
                    catch
                    {
                        // Soket zaten kopmus olabilir.
                    }
                    break;
                }

                if (result.MessageType == WebSocketMessageType.Close)
                {
                    break;
                }

                if (result.MessageType == WebSocketMessageType.Text && messageStream.Length > 0)
                {
                    string text = Encoding.UTF8.GetString(messageStream.GetBuffer(), 0, (int)messageStream.Length);
                    try
                    {
                        OnMessageReceived?.Invoke(text);
                    }
                    catch
                    {
                        // Tek bir bozuk/beklenmedik komutun tum baglantiyi kopartmasini engelle.
                    }
                }
            }
        }
        catch
        {
            // Baglanti beklenmedik sekilde koptu - sessizce temizle.
        }
        finally
        {
            _clients.TryRemove(clientId, out _);
            socket.Dispose();
            Console.WriteLine($"[WS] Istemci ayrildi ({clientId}). Toplam: {_clients.Count}");
        }
    }

    private async Task WriteStatusAsync(HttpListenerContext httpContext, CancellationToken ct)
    {
        var json = "{\"connectedClients\":" + ConnectedClientCount + "}";
        httpContext.Response.ContentType = "application/json; charset=utf-8";
        httpContext.Response.StatusCode = (int)HttpStatusCode.OK;
        var bytes = Encoding.UTF8.GetBytes(json);
        try
        {
            await httpContext.Response.OutputStream.WriteAsync(bytes, ct).ConfigureAwait(false);
        }
        catch
        {
            // Istemci baglantiyi kapattirdi - sessizce yoksay.
        }
        finally
        {
            httpContext.Response.Close();
        }
    }

    /// <summary>
    /// Verilen UTF-8 JSON baytlarini TUM bagli istemcilere paralel olarak gonderir.
    /// Kopan/hatali istemciler otomatik olarak listeden cikarilir.
    /// </summary>
    public async Task BroadcastAsync(ReadOnlyMemory<byte> utf8Json, CancellationToken ct)
    {
        if (_clients.IsEmpty)
        {
            return;
        }

        List<Task>? sendTasks = null;

        foreach (var (id, socket) in _clients)
        {
            if (socket.State != WebSocketState.Open)
            {
                _clients.TryRemove(id, out _);
                continue;
            }

            sendTasks ??= new List<Task>(_clients.Count);
            sendTasks.Add(SendSafeAsync(id, socket, utf8Json, ct));
        }

        if (sendTasks is not null)
        {
            await Task.WhenAll(sendTasks).ConfigureAwait(false);
        }
    }

    private async Task SendSafeAsync(Guid id, WebSocket socket, ReadOnlyMemory<byte> payload, CancellationToken ct)
    {
        try
        {
            await socket.SendAsync(payload, WebSocketMessageType.Text, endOfMessage: true, ct).ConfigureAwait(false);
        }
        catch
        {
            _clients.TryRemove(id, out _);
            socket.Dispose();
        }
    }

    public async ValueTask DisposeAsync()
    {
        _cts?.Cancel();

        foreach (var (_, socket) in _clients)
        {
            try
            {
                await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "server-shutdown", CancellationToken.None).ConfigureAwait(false);
            }
            catch
            {
                // yoksay
            }
        }

        _clients.Clear();
        _listener.Stop();
        _listener.Close();

        if (_acceptLoopTask is not null)
        {
            try { await _acceptLoopTask.ConfigureAwait(false); } catch { /* yoksay */ }
        }
    }
}
