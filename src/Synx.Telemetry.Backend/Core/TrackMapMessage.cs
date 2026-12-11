namespace Synx.Telemetry.Backend.Core;

/// <summary>
/// AC pistinin map.png/map.ini'den turetilmis raster harita FALLBACK'i - istemciye BIR KEZ
/// gonderilir. SADECE o pist/duzende fast_lane.ai (bkz. MapRouteMessage) BULUNAMADIGINDA
/// kullanilir - ör. Shuto Revival Project gibi touge/highway mod'lari genelde AI spline
/// icermez ama map.png HER ZAMAN saglar (bkz. TrackLayoutProvider dosya-ustu yorumu).
/// map.png potansiyel olarak buyuk (yuzlerce KB) oldugu icin sadece pist degistiginde
/// (bkz. TelemetryEngine) yayinlanir; istemci "type" alanindan bu mesaji normal
/// telemetriden ayirt eder ve gelen degeri pist degisene kadar onbellekte tutar.
/// </summary>
public sealed class TrackMapMessage
{
    public string Type { get; set; } = "trackMap";
    public string Track { get; set; } = string.Empty;

    /// <summary>map.png dosyasinin ham baytlari, base64 (data URL degil - sadece govde).</summary>
    public string PngBase64 { get; set; } = string.Empty;

    public int Width { get; set; }
    public int Height { get; set; }

    /// <summary>map.ini [PARAMETERS] SCALE_FACTOR - dunya metresini harita pikseline cevirir:
    /// piksel_x = (worldX + OffsetX) / Scale (Z icin de ayni) - bkz. app.js applyTrackMap.</summary>
    public float Scale { get; set; }
    /// <summary>map.ini [PARAMETERS] X_OFFSET / Z_OFFSET - bkz. Scale.</summary>
    public float OffsetX { get; set; }
    public float OffsetZ { get; set; }
}
