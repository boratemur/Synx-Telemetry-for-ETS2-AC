using System;

namespace Synx.Telemetry.Backend.Media;

/// <summary>
/// GSMTC'nin SourceAppUserModelId'si genelde kucuk bir konteynira sigmayacak kadar
/// uzun/kriptik bir kimlik dizesidir (paketlenmis uygulamalar icin ör.
/// "SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify" gibi). Bu, o kimligi KISA,
/// okunabilir bir "kaynak" etiketine (ör. "Spotify", "Youtube", "Netflix") cevirmeye
/// calisan, EN IYI-CABA (best-effort) bir sezgisel katmandir - Windows/GSMTC "su an
/// hangi web sitesi acik" bilgisini DOGRUDAN vermez, bu yuzden bir tarayici oturumu
/// tespit edilirse parca basligi/sanatci metnindeki yaygin platform adlarina bakilir
/// (ör. YouTube sekme basliklari "... - YouTube" ile biter). Hicbir sey eslesmezse
/// ham kimlik sadelestirilerek dondurulur - asla bos/cokme durumu olusturmaz.
/// </summary>
internal static class MediaAppNameResolver
{
    // Bir PWA olarak kurulmus olabilecek veya AUMID'inde dogrudan adi gecen platformlar -
    // hem AUMID hem de (tarayici tespit edilirse) baslik/sanatci metninde aranir.
    private static readonly (string Needle, string Label)[] KnownPlatforms =
    {
        ("spotify", "Spotify"),
        ("youtube music", "YouTube Music"),
        ("youtube", "YouTube"),
        ("netflix", "Netflix"),
        ("applemusic", "Apple Music"),
        ("apple music", "Apple Music"),
        ("groove", "Groove Music"),
        ("wmplayer", "Windows Media Player"),
        ("vlc", "VLC"),
    };

    private static readonly (string Needle, string Label)[] Browsers =
    {
        ("msedge", "Edge"),
        ("edge", "Edge"),
        ("chrome", "Chrome"),
        ("firefox", "Firefox"),
        ("opera", "Opera"),
        ("brave", "Brave"),
    };

    public static string Resolve(string sourceAppUserModelId, string title, string artist)
    {
        if (string.IsNullOrWhiteSpace(sourceAppUserModelId))
        {
            return string.Empty;
        }

        foreach (var (needle, label) in KnownPlatforms)
        {
            if (sourceAppUserModelId.Contains(needle, StringComparison.OrdinalIgnoreCase))
            {
                return label;
            }
        }

        var isBrowser = false;
        foreach (var (needle, _) in Browsers)
        {
            if (sourceAppUserModelId.Contains(needle, StringComparison.OrdinalIgnoreCase))
            {
                isBrowser = true;
                break;
            }
        }

        if (isBrowser)
        {
            // Chrome/Edge/Firefox gibi bir tarayici tespit edildi - GSMTC hangi SEKMENIN
            // acik oldugunu soylemez, ama site genelde parca basligina/sanatcisina kendi
            // adini yazar (ör. "Video Adi - YouTube") - o yuzden platform adi icin oncelik
            // TARAYICI adindan degil bu metinden gelir.
            var platform = GuessPlatformFromText(title) ?? GuessPlatformFromText(artist);
            if (platform is not null)
            {
                return platform;
            }

            foreach (var (needle, label) in Browsers)
            {
                if (sourceAppUserModelId.Contains(needle, StringComparison.OrdinalIgnoreCase))
                {
                    return label;
                }
            }
        }

        return Prettify(sourceAppUserModelId);
    }

    private static string? GuessPlatformFromText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        foreach (var (needle, label) in KnownPlatforms)
        {
            if (text.Contains(needle, StringComparison.OrdinalIgnoreCase))
            {
                return label;
            }
        }

        return null;
    }

    /// <summary>Eslesme yoksa son care: "Yayinci.Uygulama_hash!UygulamaId" -> "UygulamaId",
    /// yoksa "Yayinci.Uygulama_hash" -> "Uygulama", yoksa ham dizeyi ".exe" uzantisi
    /// kirpilmis haliyle doner - hicbir zaman bos dondurmez.</summary>
    private static string Prettify(string aumid)
    {
        var s = aumid;
        var bang = s.IndexOf('!');
        if (bang >= 0 && bang < s.Length - 1)
        {
            s = s[(bang + 1)..];
        }
        else
        {
            var underscore = s.IndexOf('_');
            if (underscore > 0) s = s[..underscore];
            var lastDot = s.LastIndexOf('.');
            if (lastDot >= 0 && lastDot < s.Length - 1) s = s[(lastDot + 1)..];
        }

        s = s.Replace(".exe", string.Empty, StringComparison.OrdinalIgnoreCase).Trim();
        return string.IsNullOrEmpty(s) ? aumid : s;
    }
}
