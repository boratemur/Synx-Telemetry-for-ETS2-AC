using Synx.Telemetry.Backend.Logging;
using Synx.Telemetry.Backend.Sources;

namespace Synx.Telemetry.Backend.Engine;

/// <summary>
/// Hangi oyunun (AC/ETS2) su an aktif oldugunu DUSUK frekansta (varsayilan 1 Hz) izler.
/// TryConnect() pahali/exception-firlatabilen bir islem oldugu icin bu, 60Hz yayin
/// dongusunden BILINCLI OLARAK ayri tutulmustur - aksi halde oyun kapaliyken saniyede
/// 60 kez basarisiz MemoryMappedFile.OpenExisting denemesi yapilir, bu da gereksiz
/// CPU/GC baskisi yaratir.
/// </summary>
public sealed class GameSourceManager : IDisposable
{
    private readonly ITelemetrySource[] _sources;
    private readonly TimeSpan _probeInterval;
    private DateTime _lastProbeUtc = DateTime.MinValue;

    public ITelemetrySource? Active { get; private set; }

    public GameSourceManager(IEnumerable<ITelemetrySource> sources, TimeSpan probeInterval)
    {
        _sources = sources.ToArray();
        _probeInterval = probeInterval;
    }

    /// <summary>Her 60Hz tick'inde cagrilir; ama gercek baglanti denemesi sadece probeInterval dolduysa yapilir.</summary>
    public void ProbeIfDue(DateTime nowUtc)
    {
        if (Active is { IsConnected: true })
        {
            return;
        }

        Active = null;

        if (nowUtc - _lastProbeUtc < _probeInterval)
        {
            return;
        }

        _lastProbeUtc = nowUtc;

        foreach (var source in _sources)
        {
            bool connected;
            try
            {
                connected = source.TryConnect();
            }
            catch (Exception ex)
            {
                // Oyun tam bu anda kapaniyor/aciliyor olabilir - MemoryMappedFile.OpenExisting
                // vb. bu gecis anlarinda exception firlatabilir. Bunu bir sonraki source'u
                // denemeden vazgecirecek/tum 60Hz dongusunu cokertecek bir hataya
                // donusturmek yerine loglayip diger kaynaklari/bir sonraki probe'u denemeye
                // devam ediyoruz - bkz. "oyun acildiktan bir sure sonra coker" hata raporu.
                CrashLogger.LogException($"GameSourceManager.TryConnect({source.Source})", ex);
                connected = false;
            }

            if (connected)
            {
                Active = source;
                Console.WriteLine($"[Engine] Bagli: {source.Source}");
                return;
            }
        }
    }

    /// <summary>60Hz dongude bir okuma basarisiz olursa (oyun kapandi) hemen cagrilir; bir sonraki probe'u beklemeden aktif kaynagi dusurur.</summary>
    public void NotifyReadFailed()
    {
        if (Active is not null)
        {
            Console.WriteLine($"[Engine] Baglanti koptu: {Active.Source}");
        }

        Active?.Disconnect();
        Active = null;
    }

    public void Dispose()
    {
        foreach (var source in _sources)
        {
            source.Dispose();
        }
    }
}
