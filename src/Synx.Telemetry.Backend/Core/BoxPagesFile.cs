namespace Synx.Telemetry.Backend.Core;

/// <summary>
/// Input.BoxPageStore'un boxPages.json'a yazdigi/okudugu kalici bicim -
/// kullanicinin olusturdugu TUM Button Box sayfalari (her iki sim dahil).
/// </summary>
public sealed class BoxPagesFile
{
    public List<BoxPageRecord> Pages { get; set; } = new();
}
