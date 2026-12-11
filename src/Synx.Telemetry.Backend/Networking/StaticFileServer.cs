using System.Net;
using System.Reflection;

namespace Synx.Telemetry.Backend.Networking;

/// <summary>
/// Dashboard'un statik dosyalarini (index.html/app.js/style.css)
/// AYNI HttpListener/port uzerinden servis eder - boylece kullanici WebSocket VE
/// dashboard icin TEK adres/port kullanir (ör. http://192.168.1.38:5220). Dosyalar
/// derleme zamaninda .exe'nin ICINE gomulmustur (bkz. csproj EmbeddedResource) -
/// ayri bir Dashboard klasoru TASINMASINA gerek yoktur.
/// </summary>
public static class StaticFileServer
{
    private static readonly Assembly ResourceAssembly = typeof(StaticFileServer).Assembly;

    private static readonly Dictionary<string, string> ContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".html"] = "text/html; charset=utf-8",
        [".js"] = "text/javascript; charset=utf-8",
        [".css"] = "text/css; charset=utf-8",
        [".svg"] = "image/svg+xml",
        [".ico"] = "image/x-icon",
    };

    public static async Task ServeAsync(HttpListenerContext context, CancellationToken ct)
    {
        var path = context.Request.Url?.AbsolutePath ?? "/";
        if (path == "/")
        {
            path = "/index.html";
        }

        // Yol gecisi (path traversal) girisimlerine karsi: sadece derleme-zamaninda
        // gomulmus, bilinen kaynak adlariyla eslesen istekler bir sey doner - burada
        // diskten okuma YOKTUR, bu yuzden "assets/..." gibi ic ice yollar da guvenlidir.
        // Kaynak adlari klasor ayiracini nokta ile temsil eder (bkz. csproj LogicalName),
        // "/" -> "." donusumu bunu istek yoluyla eslestirir.
        var fileName = path.TrimStart('/');
        var resourceName = "wwwroot." + fileName.Replace('/', '.');

        await using var stream = ResourceAssembly.GetManifestResourceStream(resourceName);
        if (stream is null)
        {
            context.Response.StatusCode = (int)HttpStatusCode.NotFound;
            context.Response.Close();
            return;
        }

        var ext = Path.GetExtension(fileName);
        context.Response.ContentType = ContentTypes.TryGetValue(ext, out var contentType) ? contentType : "application/octet-stream";
        // Tarayicilar bu dosyalari (ETag/Last-Modified verilmedigi icin) HEURISTIC
        // olarak onbellekleyebiliyor - gelistirme sirasinda backend her yeniden
        // baslatildiginda dashboard'un GUNCEL app.js/style.css'i degil, eski onbellekten
        // sunulmus surumu gormek gibi sasirtici bir davranisa yol aciyordu (sert
        // yenileme/onbellek temizleme YAPMADAN degisiklikler "calismiyor" gibi
        // gorunuyordu). Kucuk, LAN-ici bir dashboard oldugu icin no-cache'in performans
        // maliyeti onemsizdir.
        context.Response.Headers["Cache-Control"] = "no-cache, no-store, must-revalidate";
        context.Response.StatusCode = (int)HttpStatusCode.OK;
        try
        {
            await stream.CopyToAsync(context.Response.OutputStream, ct).ConfigureAwait(false);
        }
        catch
        {
            // Istemci baglantiyi kapattirdi (ör. sayfadan ayrildi) - sessizce yoksay.
        }
        finally
        {
            context.Response.Close();
        }
    }
}
