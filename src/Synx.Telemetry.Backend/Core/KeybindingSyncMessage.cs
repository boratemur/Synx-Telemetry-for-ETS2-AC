namespace Synx.Telemetry.Backend.Core;

/// <summary>
/// Sunucudan istemcilere (mobil/tablet) giden, o an gecerli TUM tus atamalarini
/// iceren mesaj. Yeni bir istemci baglandiginda (bkz.
/// TelemetryWebSocketServer.RegisterWelcomePayloadProvider) VE her basarili
/// "rebind" sonrasi (bkz. Input.CommandDispatcher) TUM bagli istemcilere yeniden
/// yayinlanir - boylece birden fazla tablet ayni Button Box'i ayni tus
/// haritasiyla gorur. Duzenli 60Hz TelemetryData paketinin BIR PARCASI DEGILDIR;
/// istemci "type" alanindan bu mesaji normal telemetriden ayirt eder.
/// </summary>
public sealed class KeybindingSyncMessage
{
    public string Type { get; set; } = "keybindings";

    /// <summary>actionId -> KeyboardEvent.code (ör. "KeyW", "Digit3", "Space").</summary>
    public Dictionary<string, string> Bindings { get; set; } = new();
}
