using System.Net;
using Synx.Telemetry.Backend.Engine;
using Synx.Telemetry.Backend.Input;
using Synx.Telemetry.Backend.Logging;
using Synx.Telemetry.Backend.Media;
using Synx.Telemetry.Backend.Networking;
using Synx.Telemetry.Backend.Security;
using Synx.Telemetry.Backend.Sources;
using Synx.Telemetry.Backend.Sources.AssettoCorsa;
using Synx.Telemetry.Backend.Sources.Ets2;

// Bu servis sadece Windows'ta calisir (MemoryMappedFile ile AC/ETS2 paylasimli
// bellegine erisim, user32.dll SendInput ile sanal tus enjeksiyonu, VE Windows.Media.Control/
// GSMTC ile gercek medya oturumu kontrolu). Surum "10.0.19041.0" olarak belirtildi (TFM'deki
// windows10.x etiketiyle ayni) - GSMTC API'lerinin bazilari min. 10.0.17763.0 gerektirir; bu
// olmadan derleyici her cagriyi CA1416 ile isaretler.
[assembly: System.Runtime.Versioning.SupportedOSPlatform("windows10.0.19041.0")]

// Program.cs'in EN basinda kurulur - asagidaki hicbir satir (ThreadPool ayari, server
// kurulumu, engine dongusu...) calismadan once AppDomain/TaskScheduler seviyesindeki
// "gercekten yakalanmamis" exception hook'lari devrede olsun. Bkz. Logging/CrashLogger.cs.
CrashLogger.Init();

// TEK port: hem dashboard'un statik dosyalarini (bkz. Networking/StaticFileServer)
// hem de WebSocket telemetri/Button Box hattini ayni adresten servis eder - boylece
// kullanicinin ayrica "python -m http.server" gibi ikinci bir sunucu calistirmasina
// GEREK KALMAZ, tek bir adresi ezberlemesi/paylasmasi yeterlidir.
const int Port = 8181;

// Oyun (AC/ETS2) CPU'yu yogun kullanmaya basladiginda, .NET'in thread pool'u
// ani talep artisina ANINDA degil, kademeli (saniyede ~1 yeni thread) tepki
// verir - bu da LAN uzerinden gelen YENI/yeniden baglanan WebSocket el
// sikismalarinin (yerel/loopback baglantilara gore cok daha gecikmeli)
// zaman asimina ugramasina yol acabilir. Baslangicta havuzu on-isitip surecin
// Windows zamanlayicisinda oyunla rekabette geride kalmamasini saglayarak bu
// riski azaltiyoruz.
System.Threading.ThreadPool.SetMinThreads(Math.Max(16, Environment.ProcessorCount * 4), Math.Max(16, Environment.ProcessorCount * 4));
try
{
    System.Diagnostics.Process.GetCurrentProcess().PriorityClass = System.Diagnostics.ProcessPriorityClass.AboveNormal;
}
catch
{
    // Yetersiz izin vb. - sessizce varsayilan oncelikte devam eder.
}

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cts.Cancel();
};

var server = new TelemetryWebSocketServer(Port);

// Istege bagli parola korumasi: parola ayarlanmamissa hicbir sey degismez. Parola
// Desktop uygulamasindaki "Baglanti > Parola Ayarla" menusunden verilir.
var access = new AccessControl();
server.Access = access;
Console.WriteLine($"[Auth] Parola korumasi: {(access.IsPasswordSet ? "ACIK" : "kapali")}");

// ---- Button Box & Kisayol Atama (Sektor 5) ----
// KeybindingStore: ActionCatalog'daki her aksiyon icin GUNCEL fiziksel tus atamasini
// diskte (keybindings.json) kalici tutar. CommandDispatcher, istemciden gelen
// buttonDown/buttonUp/tap/rebind komutlarini InputSimulator'a (SendInput) yonlendirir.
// Sunucuya HEM gelen mesaj isleyicisi HEM DE "yeni baglanan istemciye guncel tus
// haritasini gonder" saglayicisi olarak kaydedilir - bu kablolama server.Start()'tan
// ONCE yapilir ki ilk istemci baglaninca hicbir seyi kacirmasin.
var keybindings = new KeybindingStore();
var customActions = new CustomActionStore();
var boxLayout = new BoxLayoutStore();
var boxPages = new BoxPageStore();

// ---- Gercek Windows medya oturumu kontrolu (Sektor 6) ----
// GSMTC (Global System Media Transport Controls): Windows'ta o an medya calan
// HERHANGI bir uygulamayla (Spotify masaustu, tarayici, vb.) OAuth/API anahtari
// GEREKMEDEN calisir - bkz. Media/MediaSessionController. Baglanti kurulamazsa
// (ör. cok eski bir Windows derlemesi) kontrolcu sessizce devre disi kalir,
// uygulama COKMEZ.
var mediaSession = await MediaSessionController.CreateAsync(server);

var dispatcher = new CommandDispatcher(keybindings, customActions, boxLayout, boxPages, mediaSession, server);
server.OnMessageReceived = dispatcher.Handle;
server.RegisterWelcomePayloadProvider(dispatcher.BuildWelcomePayload);
server.RegisterWelcomePayloadProvider(dispatcher.BuildCustomActionsWelcomePayload);
server.RegisterWelcomePayloadProvider(dispatcher.BuildBoxLayoutWelcomePayload);
server.RegisterWelcomePayloadProvider(dispatcher.BuildBoxPagesWelcomePayload);
server.RegisterWelcomePayloadProvider(mediaSession.BuildWelcomePayload);

try
{
    server.Start();
}
catch (HttpListenerException ex)
{
    // En sik neden: ayni portta ZATEN calisan baska bir Synx Telemetry ornegi
    // (ör. arka planda unutulmus bir pencere) - bu durumda .NET'in ham
    // HttpListenerException'i yakalanmadan disari sizmasi, Native AOT'ta
    // kullaniciya kafa karistirici/korkutucu bir Windows sistem hatasi
    // ("yigin tabanli arabellek tasmasi") olarak gorunebiliyor. Bunun yerine
    // net, Turkce bir mesaj gosterip duzgunce cikiyoruz.
    Console.WriteLine("=================================================");
    Console.WriteLine($" HATA: {Port} portu acilamadi (Win32 hata kodu: {ex.ErrorCode}).");
    Console.WriteLine(" Muhtemel neden: Synx Telemetry'nin baska bir kopyasi zaten calisiyor.");
    Console.WriteLine(" Gorev Yoneticisi'nden 'Synx.Telemetry.Backend.exe' surecini kapatip tekrar dene.");
    Console.WriteLine("=================================================");
    Console.WriteLine("Devam etmek icin bir tusa bas...");
    Console.ReadKey();
    return;
}
PrintConnectBanner(Port);

ITelemetrySource[] sources =
[
    new AssettoCorsaTelemetrySource(),
    new Ets2TelemetrySource(),
];

await using var engine = new TelemetryEngine(server, sources);

try
{
    await engine.RunAsync(cts.Token);
}
catch (OperationCanceledException)
{
    // Ctrl+C ile normal kapanis.
}
catch (Exception ex)
{
    // TelemetryEngine.RunAsync artik kendi Tick()/serilestirme hatalarini yutup
    // devam ediyor (bkz. TelemetryEngine.cs) - buraya kadar gelen bir exception
    // GERCEKTEN beklenmedik demektir (ör. WebSocket sunucusunun kendisinde bir
    // hata). Ham stack trace'in konsola korkutucu bir sekilde dokulup surecin
    // sessizce olmesi yerine, diske yazip kullaniciya nereye bakacagini soyluyoruz.
    CrashLogger.LogException("Program.EngineLoop", ex);
    Console.WriteLine("=================================================");
    Console.WriteLine(" Beklenmeyen bir hata olustu, uygulama kapatiliyor.");
    Console.WriteLine($" Hata detaylari kaydedildi: {CrashLogger.LogFilePath}");
    Console.WriteLine("=================================================");
}

Console.WriteLine("Kapatiliyor...");

// Kullaniciya "hangi adrese gitmem lazim" sorusunu bir daha SORDURTMAYAN, tek
// bakista PC/telefon adreslerini gosteren baslangic banner'i. LAN IP'si
// bulunamazsa (ör. ag adaptoru yok) sadece localhost satiri gosterilir.
static void PrintConnectBanner(int port)
{
    var lanIp = GetLanIPv4();

    Console.WriteLine("=================================================");
    Console.WriteLine(" Synx Telemetry calisiyor.");
    Console.WriteLine($" Bu PC'de ac : http://localhost:{port}");
    if (lanIp is not null)
    {
        Console.WriteLine($" Telefondan  : http://{lanIp}:{port}");
    }
    Console.WriteLine($" Hata log dosyasi : {CrashLogger.LogFilePath}");
    Console.WriteLine("=================================================");
}

static string? GetLanIPv4()
{
    try
    {
        foreach (var nic in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up) continue;
            if (nic.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Loopback) continue;

            foreach (var addr in nic.GetIPProperties().UnicastAddresses)
            {
                if (addr.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                {
                    return addr.Address.ToString();
                }
            }
        }
    }
    catch
    {
        // Ag arayuzleri okunamadi - sessizce yoksay, banner sadece localhost gosterir.
    }

    return null;
}
