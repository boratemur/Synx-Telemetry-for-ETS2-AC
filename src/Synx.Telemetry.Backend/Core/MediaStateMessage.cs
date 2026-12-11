namespace Synx.Telemetry.Backend.Core;

/// <summary>
/// Windows Global System Media Transport Controls (GSMTC) uzerinden okunan,
/// su an calan medyanin (Spotify masaustu, tarayici, veya herhangi bir uygulama)
/// GERCEK durumunu istemciye yayinlayan mesaj (bkz. Media/MediaSessionController).
/// Telemetriden BAGIMSIZDIR - 60Hz donguye dahil degildir, sadece parca/oturum/
/// oynatma durumu degistiginde olay-tabanli yayinlanir.
/// </summary>
public sealed class MediaStateMessage
{
    public string Type { get; set; } = "mediaState";

    /// <summary>Su an aktif bir medya oturumu var mi (ör. hicbir uygulama medya calmiyorsa false).</summary>
    public bool HasSession { get; set; }

    public bool IsPlaying { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Artist { get; set; } = string.Empty;
    public string Album { get; set; } = string.Empty;

    /// <summary>Medyayi oynatan uygulamanin KISA, okunabilir kaynak etiketi (ör. "Spotify",
    /// "Youtube", "Netflix", "Chrome") - bkz. Media.MediaAppNameResolver. Ham GSMTC
    /// SourceAppUserModelId kucuk bir konteynira sigmayacak kadar uzun/kriptik oldugu
    /// icin dogrudan degil, sadelestirilmis haliyle gonderilir.</summary>
    public string SourceApp { get; set; } = string.Empty;

    /// <summary>Kapak resmi/albüm sanatı, varsa "data:&lt;mime&gt;;base64,..." biciminde -
    /// dogrudan bir &lt;img src&gt;'e atanabilir. Yoksa/okunamazsa null.</summary>
    public string? ThumbnailDataUrl { get; set; }

    public long PositionMs { get; set; }
    public long DurationMs { get; set; }
}
