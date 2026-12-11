using System.Runtime.InteropServices;

namespace Synx.Telemetry.Backend.Sources.AssettoCorsa;

// =====================================================================================
// AC'nin content/tracks/<track>/[duzen]/ai/fast_lane.ai dosyasi, oyunun AI'sinin takip
// ettigi merkez cizgiyi (spline) binary olarak tasir. Bu format Kunos tarafindan RESMI
// OLARAK dokumante EDILMEMISTIR - asagidaki layout ILK yazimda YANLIS tahmin edilmisti
// ([X,Y,Z,Length,int Id] sirasi) ve gercek dosyalarla (ks_monza66/full: 6478 nokta,
// imola: 3166 nokta) EMPIRIK olarak dogrulanip DUZELTILDI:
//
//   [Header]              int32 Version, int32 PointCount                    (8 bayt)
//   [Point x PointCount]  float LengthM, float Reserved0, float X, Y, Z      (20 bayt/nokta)
//
// Dogrulama yontemi (varsayima degil olcume dayanir): her nokta ciftinde ardisik
// LengthM farki ile (X,Y,Z) uclu farkinin Oklid uzunlugu (kiris uzunlugu) KARSILASTIRILDI
// - dogru alan sirasiyla iki deger neredeyse birebir esitken (ort. hata ~0.01-0.02 m,
// nokta araligi ~1.5 m iken), YANLIS alan sirasiyla (ör. int Id'yi float sanmak) anlamsiz
// buyuk hatalar / imkansiz "id" degerleri (milyonluk sayilar) cikiyordu. Ayrica her iki
// dosyada da toplam LengthM (10016 m / 4861 m), Monza-66 full (yaklasik 10 km, tarihi
// banking dahil) ve Imola'nin (resmi 4909 m) GERCEK tur uzunluklarina cok yakin cikti.
// "Reserved0" alani denenen HER IKI dosyada da daima ~0 - amaci COZULEMEDI, sadece bayt
// hizasini korumak icin struct'ta tutuluyor, KULLANILMAMALI.
//
// Canli harita ARTIK map.png/map.ini kullanmiyor - bu noktalarin kendi sinir kutusu
// (bounding box) haritanin dogrudan kaynagi (bkz. TrackLayoutProvider, MapRouteMessage,
// app.js applyMapRoute). Bu sinir kutusu, gercek map.png ile karsilastirmali GORSEL
// dogrulamada (fast_lane.ai noktalari map.png uzerine piksel piksel bindirilerek) HER
// pistte birebir ortustugu icin tercih edildi - map.ini'nin kendi WIDTH/HEIGHT/
// SCALE_FACTOR degerlerine artik hic ihtiyac yok.
//
// GARANTI DEGIL: resmi dokumantasyon olmadigindan bazi AC surumlerinde/mod pistlerde
// (ozellikle Reserved0'in her zaman 0 olmadigi bir surum) farkli davranis teorik olarak
// mumkun. TryLoad bu yuzden savunmaci davranir (PointCount'u ve dosya boyutunun bu
// PointCount ile tutarliligini once dogrular, tutmuyorsa acik bir hata mesajiyla
// basarisiz olur, GARBAGE veri UYDURMAZ).
// =====================================================================================

[StructLayout(LayoutKind.Sequential, Pack = 4)]
internal struct AiSplineHeader
{
    public int Version;
    public int PointCount;
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct AiSplinePoint
{
    /// <summary>Spline basindan bu noktaya kadar kumulatif mesafe, metre.</summary>
    public float LengthM;

    /// <summary>Amaci COZULEMEDI - denenen iki dosyada da (ks_monza66/full, imola) daima
    /// ~0. Struct'in bayt hizasini korumak icin tutuluyor, KULLANILMAMALI.</summary>
    public float Reserved0;

    /// <summary>Dunya konumu (metre) - AC'nin graphics.carCoordinates'iyla (canli telemetri)
    /// AYNI eksen/birim sistemindedir: X, Y (yukseklik), Z. Kiris-uzunlugu testiyle
    /// dogrulandi (bkz. dosya-ustu yorum).</summary>
    public float X;
    public float Y;
    public float Z;
}

/// <summary>
/// fast_lane.ai dosyasini AOT-safe (Marshal/reflection yok), zero-allocation'a yakin
/// (tek hedef dizi ayirmasi disinda kopya yok) sekilde ayristirir.
/// </summary>
internal static class AiSplineProvider
{
    private const int HeaderSize = 8;
    private const int PointStride = 20;

    // Bozuk/farkli-formatli bir dosyayi (rastgele bayt -> devasa "PointCount") erkenden
    // elemek icin ust sinir - gercek AC pistlerinde en detayli spline bile birkac bin
    // noktayi gecmez.
    private const int MaxSanePointCount = 200_000;

    /// <summary>Bir duzen (layout) klasorunun "ai/&lt;fileName&gt;" dosyasini (ör.
    /// "fast_lane.ai" - pistin yaris/merkez cizgisi, ya da "pit_lane.ai" - pit seridinin
    /// kendi cizgisi; ikisi de AYNI binary formati paylasir) okuyup cikarir. Dosya
    /// yoksa/bozuksa/beklenen formata uymuyorsa false doner - arayan taraf bu durumda
    /// sadece o cizgiyi atlar, digerini (diger lane) HIC ETKILEMEZ.</summary>
    public static bool TryLoad(string layoutFolder, string fileName, out AiSplinePoint[] points, out string? error)
    {
        points = Array.Empty<AiSplinePoint>();
        error = null;

        var path = Path.Combine(layoutFolder, "ai", fileName);
        if (!File.Exists(path))
        {
            error = $"{fileName} bulunamadi.";
            return false;
        }

        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(path);
        }
        catch (Exception ex)
        {
            error = $"{fileName} okunamadi: {ex.Message}";
            return false;
        }

        if (bytes.Length < HeaderSize)
        {
            error = $"Dosya header icin cok kucuk ({bytes.Length} bayt).";
            return false;
        }

        // MemoryMarshal.Read<T>: Marshal.PtrToStructure/reflection YOK, dahili olarak
        // Unsafe.ReadUnaligned<T> kullanan kaynak-uretimli/AOT-safe bir BCL intrinsigi -
        // AcNativeStructs.cs'deki MemoryMappedViewAccessor.Read<T>() ile ayni felsefe.
        var header = MemoryMarshal.Read<AiSplineHeader>(bytes);
        if (header.PointCount <= 0 || header.PointCount > MaxSanePointCount)
        {
            error = $"Supheli PointCount ({header.PointCount}) - dosya formati beklenenden farkli olabilir.";
            return false;
        }

        int requiredBytes = HeaderSize + header.PointCount * PointStride;
        if (bytes.Length < requiredBytes)
        {
            error = $"Dosya cok kisa: {bytes.Length} bayt var, en az {requiredBytes} bekleniyordu " +
                     $"({header.PointCount} nokta x {PointStride} bayt).";
            return false;
        }

        // Point dizisinden SONRAKI bayt(lar) (varsa - bkz. dosya-ustu yorum) bilincli
        // olarak dahil edilmez; sadece tam olarak PointCount*PointStride bayt cast edilir.
        var pointsSpan = MemoryMarshal.Cast<byte, AiSplinePoint>(
            bytes.AsSpan(HeaderSize, header.PointCount * PointStride));
        points = pointsSpan.ToArray();
        return true;
    }
}
