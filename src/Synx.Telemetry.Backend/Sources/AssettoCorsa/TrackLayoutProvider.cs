namespace Synx.Telemetry.Backend.Sources.AssettoCorsa;

/// <summary>Bir pistin bir duzeninin (full/junior/road gibi) harita verisini tasir - IKI
/// KAYNAK da OPSIYONEL ve BIRBIRINDEN BAGIMSIZDIR:
///   - FastLanePoints: ai/fast_lane.ai'den cikarilmis GERCEK merkez cizgisi (varsa TERCIH
///     EDILEN kaynak - vektorel, her zoom seviyesinde keskin, bkz. app.js applyMapRoute).
///   - PngBytes/...: data/map.ini + map.png (fast_lane.ai OLMAYAN mod pistler icin fallback
///     - ör. Shuto Revival Project gibi touge/highway mod'lari genelde AI cizgisi
///     ICERMEZ ama map.png HER ZAMAN saglar, bkz. app.js applyTrackMap).
/// Bir aday, EN AZ birini saglamasi kosuluyla listeye girer - ikisi de varsa fast_lane.ai
/// kazanir (Engine.TelemetryEngine'de secilir).</summary>
/// <param name="LayoutId">Duzen alt klasorunun adi (ör. "full", "junior", "road") - dosyalar
/// pistin KOK klasorunde ise bos string. AC'nin Documents/Assetto Corsa/cfg/race.ini
/// dosyasindaki CONFIG_TRACK degeriyle BIREBIR ayni adlandirmayi kullanir (bkz.
/// Engine.TelemetryEngine.TryReadActiveConfigTrack).</param>
internal sealed record TrackLayoutCandidate(
    string LayoutId,
    AiSplinePoint[]? FastLanePoints,
    byte[]? PngBytes, int PngWidth, int PngHeight, float PngScaleFactor, float PngXOffset, float PngZOffset);

/// <summary>
/// AC'nin her pist icin tasidigi harita dosyalarini (ai/fast_lane.ai VE/VEYA
/// data/map.ini + map.png) bulur/okur. AC'nin resmi Shared Memory arayuzu o an secili
/// olan PIST DUZENI'ni bildirmez, sadece ana pist klasoru adini verir - bir pistin KOK
/// klasorunde bu dosyalar yoksa (sadece duzen alt klasorlerinde bulunuyorsa), TUM duzen
/// adaylari yuklenir (bkz. TryGetCandidates) ve GERCEK secim Engine.TelemetryEngine
/// tarafinda yapilir (bkz. o dosyadaki TryMatchConfigTrack/SelectBestTrackLayoutCandidate).
/// </summary>
internal static class TrackLayoutProvider
{
    private static readonly Dictionary<string, IReadOnlyList<TrackLayoutCandidate>?> Cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Bir pist icin TUM olasi duzen (layout) adaylarini dondurur (genelde 1 tane,
    /// dosyalar duzen alt klasorlerine bolunmusse birden fazla) - hicbiri bulunamazsa null.</summary>
    public static IReadOnlyList<TrackLayoutCandidate>? TryGetCandidates(string tracksFolder, string trackId)
    {
        if (string.IsNullOrWhiteSpace(trackId))
        {
            return null;
        }

        if (Cache.TryGetValue(trackId, out var cached))
        {
            return cached;
        }

        var candidates = LoadCandidatesFromDisk(tracksFolder, trackId);
        Cache[trackId] = candidates;
        return candidates;
    }

    private static IReadOnlyList<TrackLayoutCandidate>? LoadCandidatesFromDisk(string tracksFolder, string trackId)
    {
        var trackFolder = Path.Combine(tracksFolder, trackId);
        if (!Directory.Exists(trackFolder))
        {
            return null;
        }

        var layoutFolders = FindLayoutFolders(trackFolder);
        if (layoutFolders.Count == 0)
        {
            return null;
        }

        var result = new List<TrackLayoutCandidate>(layoutFolders.Count);
        foreach (var layoutFolder in layoutFolders)
        {
            var layoutId = layoutFolder == trackFolder ? string.Empty : Path.GetFileName(layoutFolder);

            AiSplinePoint[]? fastLanePoints = null;
            if (AiSplineProvider.TryLoad(layoutFolder, "fast_lane.ai", out var points, out _) && points.Length > 0)
            {
                fastLanePoints = points;
            }

            var png = TryLoadPngMap(layoutFolder);

            if (fastLanePoints is null && png is null)
            {
                continue;
            }

            result.Add(new TrackLayoutCandidate(
                layoutId,
                fastLanePoints,
                png?.PngBytes, png?.Width ?? 0, png?.Height ?? 0, png?.ScaleFactor ?? 1f, png?.XOffset ?? 0f, png?.ZOffset ?? 0f));
        }

        return result.Count > 0 ? result : null;
    }

    /// <summary>Once pistin kendi kok klasorunu dener; yoksa ai/fast_lane.ai VE/VEYA
    /// data/map.ini+map.png iceren TUM alt duzen klasorlerini toplar.</summary>
    private static List<string> FindLayoutFolders(string trackFolder)
    {
        if (HasFastLane(trackFolder) || HasPngMap(trackFolder))
        {
            return new List<string> { trackFolder };
        }

        var result = new List<string>();
        try
        {
            foreach (var sub in Directory.EnumerateDirectories(trackFolder))
            {
                if (HasFastLane(sub) || HasPngMap(sub))
                {
                    result.Add(sub);
                }
            }
        }
        catch
        {
            // yoksay
        }

        return result;
    }

    private static bool HasFastLane(string layoutFolder)
        => File.Exists(Path.Combine(layoutFolder, "ai", "fast_lane.ai"));

    private static bool HasPngMap(string layoutFolder)
        => File.Exists(Path.Combine(layoutFolder, "data", "map.ini")) && File.Exists(Path.Combine(layoutFolder, "map.png"));

    private readonly record struct PngMapInfo(byte[] PngBytes, int Width, int Height, float ScaleFactor, float XOffset, float ZOffset);

    /// <summary>map.ini + map.png okur - fast_lane.ai'siz mod pistlerde (ör. Shuto Revival
    /// Project) TEK harita kaynagi budur. Dogru donusum piksel = (worldX + offsetX) / scaleFactor'dir
    /// (bkz. app.js applyTrackMap - eskiden MapCoordinateTransform.cs'de dogrulanmisti,
    /// simdi istemci tarafinda ayni formul kullanilir).</summary>
    private static PngMapInfo? TryLoadPngMap(string layoutFolder)
    {
        var iniPath = Path.Combine(layoutFolder, "data", "map.ini");
        var pngPath = Path.Combine(layoutFolder, "map.png");
        if (!File.Exists(iniPath) || !File.Exists(pngPath))
        {
            return null;
        }

        try
        {
            var ini = ParseIniParameters(File.ReadAllText(iniPath));
            var pngBytes = File.ReadAllBytes(pngPath);

            var iniWidth = GetFloat(ini, "WIDTH", 1024);
            var iniHeight = GetFloat(ini, "HEIGHT", 1024);
            var offsetX = GetFloat(ini, "X_OFFSET", 0f);
            var offsetZ = GetFloat(ini, "Z_OFFSET", 0f);
            var scaleFactor = GetFloat(ini, "SCALE_FACTOR", 1f);
            if (scaleFactor == 0f)
            {
                scaleFactor = 1f; // bozuk/eksik map.ini - anlamsiz sifir olcekten kacin
            }

            // Bircok mod pistte map.png, map.ini yazildiktan SONRA (ornegin Content
            // Manager'in otomatik harita araciyla) kenarlara simetrik bir pay/margin
            // eklenerek yeniden olusturulmus oluyor - ini'deki WIDTH/HEIGHT bu payi
            // yansitmiyor. Duzeltme: gercek PNG piksel boyutunu okuyup, farkin yarisini
            // (piksel biriminden dunya/metre birimine scaleFactor ile cevirerek) offsete
            // ekleyerek hizalamayi gercek goruntude ortalanmis hale getiriyoruz.
            if (TryReadPngSize(pngBytes, out var realWidth, out var realHeight))
            {
                offsetX += (realWidth - iniWidth) / 2f * scaleFactor;
                offsetZ += (realHeight - iniHeight) / 2f * scaleFactor;
                iniWidth = realWidth;
                iniHeight = realHeight;
            }

            return new PngMapInfo(pngBytes, (int)iniWidth, (int)iniHeight, scaleFactor, offsetX, offsetZ);
        }
        catch
        {
            // Bozuk/okunamayan dosya - bu kaynagi atla, fast_lane.ai varsa yine de kullanilabilir.
            return null;
        }
    }

    /// <summary>PNG IHDR chunk'indan gercek piksel boyutunu okur (imza(8)+length(4)+"IHDR"(4) sonrasi width(4)+height(4), big-endian).</summary>
    private static bool TryReadPngSize(byte[] png, out int width, out int height)
    {
        width = height = 0;
        if (png.Length < 24 || png[0] != 0x89 || png[1] != 0x50 || png[2] != 0x4E || png[3] != 0x47)
        {
            return false;
        }

        width = (png[16] << 24) | (png[17] << 16) | (png[18] << 8) | png[19];
        height = (png[20] << 24) | (png[21] << 16) | (png[22] << 8) | png[23];
        return width > 0 && height > 0;
    }

    private static Dictionary<string, string> ParseIniParameters(string content)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rawLine in content.Split('\n'))
        {
            var line = rawLine.Trim().TrimEnd('\r');
            if (line.Length == 0 || line.StartsWith(';') || line.StartsWith('[')) continue;

            var eq = line.IndexOf('=');
            if (eq <= 0) continue;

            var key = line[..eq].Trim();
            var value = line[(eq + 1)..].Trim();
            result[key] = value;
        }
        return result;
    }

    private static float GetFloat(Dictionary<string, string> ini, string key, float fallback)
        => ini.TryGetValue(key, out var raw) && float.TryParse(raw, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : fallback;
}
