namespace Synx.Telemetry.Backend.Core;

/// <summary>
/// Sunucudan istemcilere (mobil/tablet) giden, o an var olan TUM kullanici-uretimi
/// Button Box sayfalarini iceren mesaj. Yeni bir istemci baglandiginda VE her
/// "savePages" sonrasi TUM bagli istemcilere yeniden yayinlanir - boylece bir
/// cihazda olusturulan/silinen/duzenlenen bir sayfa, diger TUM cihazlarda da ayni
/// gorunur (bkz. KeybindingSyncMessage/CustomActionsSyncMessage/BoxLayoutSyncMessage
/// - ayni felsefe).
/// </summary>
public sealed class BoxPagesSyncMessage
{
    public string Type { get; set; } = "boxPages";

    public List<BoxPageRecord> Pages { get; set; } = new();
}
