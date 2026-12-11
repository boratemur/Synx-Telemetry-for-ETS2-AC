using System.Text.Json;
using System.Text.Json.Serialization;
using Synx.Telemetry.Backend.Processing;

namespace Synx.Telemetry.Backend.Core;

/// <summary>
/// Native AOT altinda System.Text.Json REFLECTION KULLANAMAZ. Bu yuzden
/// serilestirilecek her tipi burada kaynak-uretimli (source-generated) bir
/// context olarak tanimliyoruz. Program baslangicinda
/// JsonSerializer.Serialize(data, TelemetryJsonContext.Default.TelemetryData)
/// seklinde kullanilir; bu cagri derleme zamaninda uretilen, reflection-free
/// bir serilestiriciye gider (60Hz'de kritik performans kazanci).
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = false,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(TelemetryData))]
[JsonSerializable(typeof(PerformanceResult))]
[JsonSerializable(typeof(DriftSessionSummary))]
[JsonSerializable(typeof(TrackMapMessage))]
[JsonSerializable(typeof(MapRouteMessage))]
[JsonSerializable(typeof(MediaStateMessage))]
// ---- Button Box / Kisayol Atama (cift yonlu WebSocket komutlari) ----
[JsonSerializable(typeof(ClientCommandMessage))]
[JsonSerializable(typeof(KeybindingSyncMessage))]
[JsonSerializable(typeof(Dictionary<string, string>))]
[JsonSerializable(typeof(CustomActionRecord))]
[JsonSerializable(typeof(CustomActionsSyncMessage))]
[JsonSerializable(typeof(Dictionary<string, CustomActionRecord>))]
[JsonSerializable(typeof(BoxLayoutCustomEntry))]
[JsonSerializable(typeof(List<BoxLayoutCustomEntry>))]
[JsonSerializable(typeof(List<string>))]
[JsonSerializable(typeof(BoxLayoutFile))]
[JsonSerializable(typeof(BoxLayoutSyncMessage))]
[JsonSerializable(typeof(BoxPageRecord))]
[JsonSerializable(typeof(List<BoxPageRecord>))]
[JsonSerializable(typeof(BoxPagesFile))]
[JsonSerializable(typeof(BoxPagesSyncMessage))]
internal partial class TelemetryJsonContext : JsonSerializerContext
{
}
