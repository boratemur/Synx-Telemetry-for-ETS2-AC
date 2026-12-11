using System.Text;

namespace Synx.Telemetry.Backend.Logging;

/// <summary>
/// Dosyaya yazan minimal hata/kapanis logu. Konsol penceresi kapatildiginda ya da
/// uygulama arka planda (ör. Electron'un spawn ettigi bir surec olarak) calisirken
/// Console.WriteLine ciktisi kaybolur - "WebSocket bir sure sonra coker ama neden
/// bilinmiyor" turu hatalari teshis edebilmek icin, HER beklenmedik exception'i
/// (hem AppDomain/TaskScheduler seviyesindeki gercekten yakalanmamis olanlari HEM DE
/// Program.cs/TelemetryEngine'in kendi try/catch'lerinin ic gorduklerini) kalici
/// olarak diske yazar.
/// </summary>
public static class CrashLogger
{
    private static readonly object Gate = new();
    private static string? _logFilePath;

    public static string LogFilePath => _logFilePath ??= ResolveLogFilePath();

    /// <summary>Program.cs'in en basinda BIR KEZ cagrilir - AppDomain/TaskScheduler
    /// seviyesinde, hicbir try/catch'in yakalayamadigi (gercekten "unhandled") hatalari
    /// da yakalayip diske yazar; bu ikisi olmadan boyle bir hata sadece Windows'un
    /// olay gunlugune ham bir "uygulama coktu" girisi olarak duser, sebep hiç gorunmez.</summary>
    public static void Init()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            LogException("AppDomain.UnhandledException", e.ExceptionObject as Exception
                ?? new Exception(e.ExceptionObject?.ToString() ?? "bilinmeyen hata"));

        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            LogException("TaskScheduler.UnobservedTaskException", e.Exception);
            e.SetObserved();
        };

        Log("==== Synx Telemetry Backend baslatildi ====");
    }

    public static void Log(string message)
    {
        WriteLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {message}");
    }

    public static void LogException(string context, Exception ex)
    {
        WriteLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] [{context}] {ex}");
    }

    private static void WriteLine(string line)
    {
        // Konsola da yaz (canli terminalde izleniyorsa aninda gorunsun) - ama asıl
        // kalici kayit dosyaya, bu yuzden dosya yazimi asla atlanmaz.
        try
        {
            Console.WriteLine(line);
        }
        catch
        {
            // Konsol yoksa (ör. pencere kapatildi) yoksay - dosya yazimi asıl amac.
        }

        lock (Gate)
        {
            try
            {
                File.AppendAllText(LogFilePath, line + Environment.NewLine, Encoding.UTF8);
            }
            catch
            {
                // Diske de yazamiyorsak yapacak bir sey yok - sessizce yoksay,
                // logcunun kendisi asla uygulamayi cokertmemeli.
            }
        }
    }

    private static string ResolveLogFilePath()
    {
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SynxTelemetry", "logs");

        try
        {
            Directory.CreateDirectory(dir);
        }
        catch
        {
            // Olusturulamadiysa asagidaki AppendAllText yine de deneyip sessizce
            // basarisiz olacak - Init/Log/LogException hicbir zaman exception firlatmaz.
        }

        var path = Path.Combine(dir, "backend.log");

        // Sinirsiz buyumesin: 5MB'i gecince eski dosyayi .old olarak bir kenara at,
        // yeni kayitlar bos bir dosyadan baslasin.
        try
        {
            if (File.Exists(path) && new FileInfo(path).Length > 5 * 1024 * 1024)
            {
                var oldPath = Path.Combine(dir, "backend.old.log");
                if (File.Exists(oldPath))
                {
                    File.Delete(oldPath);
                }
                File.Move(path, oldPath);
            }
        }
        catch
        {
            // Rotasyon basarisiz olsa da normal yazima devam - dosya sadece biraz
            // daha buyuk kalir, kritik degil.
        }

        return path;
    }
}
