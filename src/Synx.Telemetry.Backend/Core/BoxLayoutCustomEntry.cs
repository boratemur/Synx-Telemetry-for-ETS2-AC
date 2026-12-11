namespace Synx.Telemetry.Backend.Core;

/// <summary>
/// "saveBoxLayout" icindeki "custom" dizisinin TEK bir elemani - o an istemcinin
/// bildigi bir ozel Button Box kontrolunun tam tanimi. Bkz. ClientCommandMessage.Custom.
/// </summary>
public sealed class BoxLayoutCustomEntry
{
    public string ActionId { get; set; } = string.Empty;
    public string Band { get; set; } = string.Empty;
    public string? Pair { get; set; }
    public string Label { get; set; } = string.Empty;
    public string KeyCode { get; set; } = string.Empty;
    public List<string>? Steps { get; set; }
    public int? HoldMs { get; set; }
}
