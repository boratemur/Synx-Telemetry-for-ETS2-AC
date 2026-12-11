namespace Synx.Telemetry.Backend.Core;

/// <summary>
/// Input.BoxLayoutStore'un boxLayout.json'a yazdigi/okudugu kalici bicim - Button
/// Box'ta yeniden adlandirilan (Labels) ve gizlenen (Hidden) aksiyonlarin actionId'leri.
/// Ozel butonlarin kendisi (Input.CustomActionStore/customActions.json) ayrica saklanir;
/// bu dosya sadece etiket/gizleme TERCIHLERINI tutar.
/// </summary>
public sealed class BoxLayoutFile
{
    public Dictionary<string, string> Labels { get; set; } = new();
    public List<string> Hidden { get; set; } = new();
}
