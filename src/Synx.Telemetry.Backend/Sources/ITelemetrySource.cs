using Synx.Telemetry.Backend.Core;

namespace Synx.Telemetry.Backend.Sources;

/// <summary>
/// Bir oyundan (AC / ETS2) canli telemetri okuyan kaynagin sozlesmesi.
/// Yasam dongusu iki hizda calisir:
///   - TryConnect(): DUSUK frekans (ör. 1 Hz). Oyunun paylasimli bellegi
///     var mi diye kontrol eder; pahali/exception-firlatan bir islem
///     oldugu icin her 60Hz tick'inde DEGIL, ayri bir "presence" zamanlayicisinda cagrilir.
///   - TryReadFrame(): YUKSEK frekans (60 Hz). Baglanti kurulduysa, o anki
///     bellek goruntusunu okuyup normalize edilmis bir VehicleFrame'e cevirir.
///     Bellek erisimi basarisiz olursa (ör. oyun kapandi) false doner ve
///     cagiran taraf Disconnect() + tekrar TryConnect() dongusune doner.
/// </summary>
public interface ITelemetrySource : IDisposable
{
    GameSource Source { get; }

    /// <summary>Su an aktif/bagli bir paylasimli bellek el sikismasi var mi.</summary>
    bool IsConnected { get; }

    /// <summary>
    /// Oyunun paylasimli bellek/telemetri arayuzune baglanmayi dener.
    /// Basarisiz olursa false doner, exception firlatmaz.
    /// </summary>
    bool TryConnect();

    /// <summary>Mevcut baglantiyi serbest birakir (oyun kapandiginda cagrilir).</summary>
    void Disconnect();

    /// <summary>
    /// Baglanti varsa guncel kareyi okur. Oyun menudeyse/pas geçildiyse
    /// (ör. AC'de status != LIVE) IsValid=false donebilir; bu durumda
    /// cagiran taraf onceki degerleri korur.
    /// </summary>
    bool TryReadFrame(out VehicleFrame frame);
}
