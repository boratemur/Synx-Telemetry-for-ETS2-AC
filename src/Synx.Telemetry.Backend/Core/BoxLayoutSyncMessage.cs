namespace Synx.Telemetry.Backend.Core;

/// <summary>
/// Sunucudan istemcilere (mobil/tablet) giden, o an gecerli TUM Button Box
/// goruntuleme tercihlerini (yeniden adlandirilan etiketler + gizlenen/silinen
/// aksiyonlarin actionId'leri) iceren mesaj. Yeni bir istemci baglandiginda VE
/// her "setActionVisible"/"saveBoxLayout"/ozel-buton silme sonrasi TUM bagli
/// istemcilere yeniden yayinlanir - boylece bir cihazda gizlenen (silinen) veya
/// yeniden adlandirilan bir tus, diger TUM cihazlarda da ayni gorunur (bkz.
/// KeybindingSyncMessage/CustomActionsSyncMessage - ayni felsefe, Input.BoxLayoutStore
/// icin).
/// </summary>
public sealed class BoxLayoutSyncMessage
{
    public string Type { get; set; } = "boxLayout";

    /// <summary>actionId -> kullanicinin verdigi ozel etiket.</summary>
    public Dictionary<string, string> Labels { get; set; } = new();

    /// <summary>Gizlenen (built-in icin: kalici silinmis sayilan) actionId'ler.</summary>
    public List<string> Hidden { get; set; } = new();
}
