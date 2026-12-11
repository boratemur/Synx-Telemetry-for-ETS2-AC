namespace Synx.Telemetry.Backend.Core;

/// <summary>
/// AC'nin fast_lane.ai dosyasindan cikarilan GERCEK vektorel merkez cizgisini (AI spline)
/// istemciye BIR KEZ (pist/duzen degisiminde) gonderen mesaj - istemcideki CANLI HARITA
/// artik dogrudan bu noktalardan cizilir (map.png/map.ini YOK - bkz. app.js applyMapRoute:
/// olcekleme/merkezleme bu nokta bulutunun kendi sinir kutusundan istemci tarafinda
/// hesaplanir). X/Z, canli TelemetryData.WorldX/WorldZ ile AYNI dunya koordinat
/// sistemindedir (AC'nin graphics.carCoordinates'iyla birebir ayni eksen/birim) - yani
/// dogrudan karsilastirilabilir/eslestirilebilir.
///
/// Bir pist icin fast_lane.ai bulunamazsa/parse edilemezse bu mesaj HIC gonderilmez -
/// bu durumda o pist icin canli harita/merkez cizgi/mesafe-sektor ozelligi kullanilamaz olur.
///
/// Alanlar dizi-of-obje yerine BILINCLI OLARAK paralel dizi (structure-of-arrays) olarak
/// tutulur: hem JSON govdesi kucuk kalir (binlerce nokta icin tekrar eden {"x":..,"y":..}
/// anahtar adlari yerine 4 duz sayi dizisi), hem de istemci tarafinda tipik kullanim zaten
/// paralel dizi seklindedir (ör. dogrudan bir Float32Array'e yuklemek).
/// </summary>
public sealed class MapRouteMessage
{
    public string Type { get; set; } = "mapRoute";
    public string Track { get; set; } = string.Empty;

    public float[] X { get; set; } = Array.Empty<float>();
    public float[] Y { get; set; } = Array.Empty<float>();
    public float[] Z { get; set; } = Array.Empty<float>();

    /// <summary>Spline basindan o noktaya kadar kumulatif mesafe, metre - sektor/mesafe
    /// analitigi ve ideal-cizgi hesaplamalari bunun uzerine kurulur.</summary>
    public float[] LengthM { get; set; } = Array.Empty<float>();
}
