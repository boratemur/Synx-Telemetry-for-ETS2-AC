namespace Synx.Telemetry.Backend.Input;

/// <summary>
/// Bir Button Box kontrolunun davranis bicimi (bkz. design doc "Sektor 5 - Button
/// box" - 3 bantli dokunmatik duzen: Ust/Orta/Alt).
/// </summary>
public enum ActionBand
{
    /// <summary>Ust bant: artir/azalt (+/-) ciftleri. Basili tutuldukca tekrar eder (bkz. CommandDispatcher).</summary>
    Stepper,

    /// <summary>Orta bant: tek dokunusla acik/kapali (on/off) durumu degisen mandalli (latching) anahtarlar.</summary>
    Latching,

    /// <summary>Alt bant: basili tutuldugu surece aktif kalan, birakinca biten anlik (momentary) komutlar.</summary>
    Momentary,

    /// <summary>AC WIPERS gibi tek dokunusla bir sonraki kademeye gecen (0..N-1, sonda basa sarar) kontroller.</summary>
    Cycle,
}

/// <summary>Tek bir Button Box aksiyonunun sabit (degismez) meta verisi.</summary>
public sealed record ActionDef(
    string Id,
    string Sim,              // "ac" | "ets2"
    ActionBand Band,
    string Label,
    string DefaultKeyCode,   // KeyboardEvent.code - frontend ile ortak sozlesme (bkz. VirtualKeyCodes)
    int CycleSteps = 0,      // SADECE Band=Cycle icin (ör. wipers OFF/INT/LOW/HIGH -> 4 adim)
    int HoldConfirmMs = 0    // SADECE Band=Momentary icin - "RESET CAR" gibi yanlislikla basilmayi
                             // onlemek icin frontend'in butonu once N ms basili tutulmasini bekledigi
                             // kontroller (bkz. design doc "HOLD 2s" kesikli kenarlik notasyonu)
);

/// <summary>
/// TUM Button Box aksiyonlarinin TEK, data-driven kaynagi. Hem backend (varsayilan
/// tus atamalari + CommandDispatcher dogrulamasi) hem de frontend (buttonbox.js -
/// ayni Id/Label/Band/Sim degerleriyle elle senkronize edilir) bu katalogdan
/// turetilir; ~19 neredeyse birbirinin ayni kod blogu elle yazmak yerine TEK
/// noktadan yonetilir.
///
/// NOT: Asagidaki varsayilan tus atamalari ORNEK/BASLANGIC degerleridir - gercek
/// oyun ici kontrol semanizla birebir eslesmeyebilir. Kisayol Atama ekranindan
/// (buttonbox.js -> "rebind" komutu) kendi AC/ETS2 klavye ayarlariniza gore
/// yeniden atayin; KeybindingStore bu degisiklikleri kalici olarak saklar.
/// </summary>
public static class ActionCatalog
{
    public static readonly IReadOnlyList<ActionDef> All = new List<ActionDef>
    {
        // ==================== ASSETTO CORSA ====================
        // ---- Ust bant: stepper (artir/azalt) ----
        new("AC_TC_MINUS", "ac", ActionBand.Stepper, "TRACTION -", "F9"),
        new("AC_TC_PLUS", "ac", ActionBand.Stepper, "TRACTION +", "F10"),
        new("AC_ABS_MINUS", "ac", ActionBand.Stepper, "ABS -", "F7"),
        new("AC_ABS_PLUS", "ac", ActionBand.Stepper, "ABS +", "F8"),
        new("AC_BRAKE_BIAS_MINUS", "ac", ActionBand.Stepper, "BRAKE BIAS -", "F5"),
        new("AC_BRAKE_BIAS_PLUS", "ac", ActionBand.Stepper, "BRAKE BIAS +", "F6"),
        new("AC_ENGINE_MAP_MINUS", "ac", ActionBand.Stepper, "ENGINE MAP -", "F3"),
        new("AC_ENGINE_MAP_PLUS", "ac", ActionBand.Stepper, "ENGINE MAP +", "F4"),

        // ---- Orta bant: latching / cycle ----
        new("AC_PIT_LIMITER", "ac", ActionBand.Latching, "PIT LIMITER", "KeyN"),
        new("AC_HEADLIGHTS", "ac", ActionBand.Latching, "HEADLIGHTS", "KeyL"),
        new("AC_WIPERS", "ac", ActionBand.Cycle, "WIPERS", "KeyJ", CycleSteps: 4),
        new("AC_DRS", "ac", ActionBand.Latching, "DRS", "KeyR"),
        new("AC_AUTO_CLUTCH", "ac", ActionBand.Latching, "AUTO CLUTCH", "KeyC"),

        // ---- Alt bant: momentary ----
        new("AC_FLASH", "ac", ActionBand.Momentary, "FLASH", "KeyF"),
        new("AC_HORN", "ac", ActionBand.Momentary, "HORN", "KeyG"),
        new("AC_NEUTRAL", "ac", ActionBand.Momentary, "NEUTRAL", "Digit0"),
        new("AC_RADIO_HOLD", "ac", ActionBand.Momentary, "RADIO HOLD", "KeyT"),
        new("AC_RESET_CAR", "ac", ActionBand.Momentary, "RESET CAR", "Backspace", HoldConfirmMs: 2000),
        new("AC_CAMERA_CYCLE", "ac", ActionBand.Momentary, "CAMERA", "F1"),

        // ==================== EURO TRUCK SIMULATOR 2 ====================
        // ---- Ust bant: stepper (artir/azalt) ----
        new("ETS2_RETARDER_MINUS", "ets2", ActionBand.Stepper, "RETARDER -", "PageDown"),
        new("ETS2_RETARDER_PLUS", "ets2", ActionBand.Stepper, "RETARDER +", "PageUp"),
        new("ETS2_CRUISE_MINUS", "ets2", ActionBand.Stepper, "CRUISE -", "NumpadSubtract"),
        new("ETS2_CRUISE_PLUS", "ets2", ActionBand.Stepper, "CRUISE +", "NumpadAdd"),
        new("ETS2_WIPERS_MINUS", "ets2", ActionBand.Stepper, "WIPERS -", "Comma"),
        new("ETS2_WIPERS_PLUS", "ets2", ActionBand.Stepper, "WIPERS +", "Period"),
        new("ETS2_CABIN_LIGHT_MINUS", "ets2", ActionBand.Stepper, "CABIN LIGHT -", "BracketLeft"),
        new("ETS2_CABIN_LIGHT_PLUS", "ets2", ActionBand.Stepper, "CABIN LIGHT +", "BracketRight"),

        // ---- Orta bant: latching ----
        new("ETS2_PARK_BRAKE", "ets2", ActionBand.Latching, "PARK BRAKE", "KeyP"),
        new("ETS2_LOW_BEAM", "ets2", ActionBand.Latching, "LOW BEAM LIGHTS", "KeyL"),
        new("ETS2_HIGH_BEAM", "ets2", ActionBand.Latching, "HIGH BEAM", "KeyK"),
        new("ETS2_BEACON", "ets2", ActionBand.Latching, "BEACON", "KeyO"),
        new("ETS2_DIFF_LOCK", "ets2", ActionBand.Latching, "DIFF LOCK", "KeyX"),

        // ---- Alt bant: momentary ----
        new("ETS2_ENGINE", "ets2", ActionBand.Momentary, "ENGINE", "KeyE"),
        new("ETS2_AIR_HORN", "ets2", ActionBand.Momentary, "AIR HORN", "KeyH"),
        new("ETS2_HAZARD", "ets2", ActionBand.Momentary, "HAZARD", "KeyZ"),
        new("ETS2_TRAILER_ATTACHED", "ets2", ActionBand.Momentary, "TRAILER ATTACHED", "KeyY"),
        new("ETS2_GPS_ROUTE_RECALC", "ets2", ActionBand.Momentary, "GPS ROUTE RECALC", "KeyU"),
        new("ETS2_CAMERA_CYCLE", "ets2", ActionBand.Momentary, "CAMERA", "KeyC"),
    };

    private static readonly Dictionary<string, ActionDef> ById =
        All.ToDictionary(a => a.Id, StringComparer.Ordinal);

    public static bool TryGet(string actionId, out ActionDef def) => ById.TryGetValue(actionId, out def!);
}
