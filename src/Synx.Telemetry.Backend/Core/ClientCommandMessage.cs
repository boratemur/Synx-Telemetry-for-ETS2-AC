namespace Synx.Telemetry.Backend.Core;

/// <summary>
/// Istemciden (mobil/tablet Button Box) sunucuya gelen TEK mesaj sozlesmesi.
/// "Type" alanina gore yorumlanir (bkz. Input.CommandDispatcher) - AOT'de
/// polimorfik/reflection tabanli JSON deserializasyonu olmadigi icin, olasi
/// TUM alanlari tasiyan tek, duz (flat) bir sinif kullaniyoruz.
/// </summary>
public sealed class ClientCommandMessage
{
    /// <summary>"buttonDown" | "buttonUp" | "tap" | "rebind" | "saveCustomAction" | "deleteCustomAction" |
    /// "setActionVisible" | "saveBoxLayout" | "savePages" | "mediaPlay" | "mediaPause" | "mediaNext" | "mediaPrev"</summary>
    public string Type { get; set; } = string.Empty;

    /// <summary>Hedeflenen aksiyonun kimligi - ya ActionCatalog'daki sabit bir Id (ör.
    /// "AC_PIT_LIMITER") ya da kullanicinin "saveCustomAction" ile olusturdugu ozel bir
    /// Id (frontend'de uretilir, ör. "CUSTOM_AC_ABC123"). "media*" komutlari icin bir
    /// eylem kimligine ihtiyac YOKTUR ama alan zorunlu oldugu icin sabit bir yer tutucu
    /// (ör. "MEDIA") gonderilir. "saveBoxLayout" ise bu alani HIC gondermez (bkz.
    /// CommandDispatcher.Handle - bu tek istisna icin bos ActionId'ye izin verilir).</summary>
    public string ActionId { get; set; } = string.Empty;

    /// <summary>"rebind" ve "saveCustomAction" icin: fiziksel tus - tarayicinin KeyboardEvent.code
    /// degeri (ör. "KeyP", "F9", "Digit0", kombinasyon icin "ControlLeft+KeyT"). Klavye
    /// duzeninden bagimsiz, fiziksel konum bazlidir; bu yuzden hem frontend hem backend
    /// hep bu degeri kullanir.</summary>
    public string? KeyCode { get; set; }

    /// <summary>SADECE "saveCustomAction" ve "saveBoxLayout" icin: hedef sim ("ac" | "ets2").</summary>
    public string? Sim { get; set; }

    /// <summary>SADECE "saveCustomAction" icin: davranis bicimi ("momentary" | "latching" | "stepper" | "cycle").</summary>
    public string? Band { get; set; }

    /// <summary>SADECE "saveCustomAction" icin, Band="stepper" ise zorunlu: "-" | "+".</summary>
    public string? Pair { get; set; }

    /// <summary>SADECE "saveCustomAction" icin: kullanicinin butona verdigi ekran adi.</summary>
    public string? Label { get; set; }

    /// <summary>SADECE "saveCustomAction" icin, Band="cycle" ise zorunlu: en az 2 kademe
    /// etiketi (ör. ["OFF","LOW","HIGH"]) - dokunuldukca sirayla ilerler.</summary>
    public List<string>? Steps { get; set; }

    /// <summary>SADECE "saveCustomAction" icin, Band="momentary" ise gecerli ve istege
    /// bagli: dolu ise, tus basimi tetiklenmeden once butonun bu kadar ms basili
    /// tutulmasi gereken "basili tutarak onayla" davranisi (bkz. ActionCatalog.HoldConfirmMs).</summary>
    public int? HoldMs { get; set; }

    /// <summary>SADECE "setActionVisible" icin: aksiyon Button Box'ta gorunsun mu.</summary>
    public bool? Visible { get; set; }

    /// <summary>SADECE "saveBoxLayout" icin: actionId -> ozel etiket (yeniden adlandirilanlar).</summary>
    public Dictionary<string, string>? Labels { get; set; }

    /// <summary>SADECE "saveBoxLayout" icin: gizlenen aksiyonlarin actionId listesi.</summary>
    public List<string>? Hidden { get; set; }

    /// <summary>SADECE "saveBoxLayout" icin: o an bu sim'e ait TUM ozel butonlarin
    /// tam listesi - "saveCustomAction" ile tek tek zaten senkronize edilmis olan
    /// durumun, oturum kapanirken gonderilen yedekleyici/dogrulayici kopyasi.</summary>
    public List<BoxLayoutCustomEntry>? Custom { get; set; }

    /// <summary>SADECE "savePages" icin: bu mesajin Sim alaninda belirtilen sim'e
    /// ait TUM kullanici sayfalarinin TAM (guncel) listesi - istemci her
    /// olusturma/silme/yeniden adlandirma/tus secimi degisikliginde tamamini
    /// yeniden gonderir (bkz. Input.BoxPageStore.ReplaceForSim).</summary>
    public List<BoxPageRecord>? Pages { get; set; }
}
