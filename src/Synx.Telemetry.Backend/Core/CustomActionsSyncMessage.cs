namespace Synx.Telemetry.Backend.Core;

/// <summary>
/// Sunucudan istemcilere (mobil/tablet) giden, o an var olan TUM kullanici-uretimi
/// ozel Button Box kontrollerini iceren mesaj. Yeni bir istemci baglandiginda VE
/// her basarili "createCustom"/"deleteCustom"/ozel-buton "rebind" sonrasi TUM bagli
/// istemcilere yeniden yayinlanir - boylece birden fazla tablet ayni ozel butonleri
/// gorur (bkz. KeybindingSyncMessage - ayni felsefe, sadece kullanici-uretimi
/// kontroller icin).
/// </summary>
public sealed class CustomActionsSyncMessage
{
    public string Type { get; set; } = "customActions";

    /// <summary>actionId -> ozel kontrol tanimi.</summary>
    public Dictionary<string, CustomActionRecord> Actions { get; set; } = new();
}
