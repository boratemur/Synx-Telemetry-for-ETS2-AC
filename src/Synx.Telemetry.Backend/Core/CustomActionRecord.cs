namespace Synx.Telemetry.Backend.Core;

/// <summary>
/// Kullanicinin Button Box'ta KENDI olusturdugu ozel bir kontrolun kalici verisi
/// (bkz. Input.CustomActionStore). ActionCatalog.ActionDef'ten farkli olarak
/// derleme-zamaninda SABIT degildir - calisma zamaninda eklenir/silinir ve
/// customActions.json'a yazilir.
/// </summary>
public sealed record CustomActionRecord(
    string Sim,       // "ac" | "ets2"
    string Band,      // "momentary" | "latching" | "stepper" | "cycle"
    string Label,
    string KeyCode,   // KeyboardEvent.code (kombinasyon icin "+" ile ayrilmis)
    string? Pair = null,  // SADECE Band="stepper" icin: "-" | "+" - iki ayri actionId
                           // (frontend'de "_M"/"_P" sonekli) ayni etiket altinda eslenir
    List<string>? Steps = null, // SADECE Band="cycle" icin, en az 2 kademe etiketi zorunlu
                                 // (ör. ["OFF","LOW","HIGH"]) - dokunuldukca sirayla ilerler
    int? HoldMs = null // SADECE Band="momentary" icin, isteğe bağlı: ActionCatalog'daki
                        // RESET CAR gibi "yanlışlıkla basılmayı önlemek için N ms basılı
                        // tutulması gereken" onay davranışının kullanıcı tanımlı karşılığı
);
