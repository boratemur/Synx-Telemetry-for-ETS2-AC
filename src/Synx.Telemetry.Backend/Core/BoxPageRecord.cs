namespace Synx.Telemetry.Backend.Core;

/// <summary>
/// Kullanicinin kendi olusturdugu bir Button Box SAYFASI - var olan (ActionCatalog
/// veya CustomActionStore) aksiyonlardan secilmis, sirali bir alt kume. Sayfa YENI
/// bir aksiyon TANIMLAMAZ; sadece "hangi tuslar hangi sirada bu sayfada gorunsun"
/// bilgisini tasir - tus atama/tap/hold/stepper davranisi tamamen degismeden
/// ActionCatalog/CustomActionStore/KeybindingStore uzerinden yurur.
/// </summary>
public sealed class BoxPageRecord
{
    public string Id { get; set; } = string.Empty;

    /// <summary>"ac" | "ets2" - bir sayfa TEK bir sim'e aittir.</summary>
    public string Sim { get; set; } = string.Empty;

    public string Label { get; set; } = string.Empty;

    /// <summary>Bu sayfada gorunecek actionId'ler, sirali.</summary>
    public List<string> Tiles { get; set; } = new();
}
