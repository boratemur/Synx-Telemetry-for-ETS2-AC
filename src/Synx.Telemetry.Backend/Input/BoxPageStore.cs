using System.Linq;
using System.Text.Json;
using Synx.Telemetry.Backend.Core;

namespace Synx.Telemetry.Backend.Input;

/// <summary>
/// Kullanicinin olusturdugu Button Box sayfalarini (bkz. Core.BoxPageRecord)
/// boxPages.json'a (.exe ile ayni klasorde) kalici olarak yazan basit depo.
/// Istemci bir sim'e ait TUM sayfalarini her degisiklikte (olusturma/silme/
/// yeniden adlandirma/tus secimi) tek bir "savePages" mesajiyla TAM kume olarak
/// gonderir (bkz. Input.BoxLayoutStore.ApplySimHidden ile ayni felsefe) - bu
/// depo o sim'e ait onceki sayfalari bu yeni kumeyle degistirir, diger sim'in
/// sayfalarina dokunmaz.
/// </summary>
public sealed class BoxPageStore
{
    private readonly string _filePath;
    private readonly List<BoxPageRecord> _pages;
    private readonly object _lock = new();

    public BoxPageStore(string? filePath = null)
    {
        _filePath = filePath ?? Path.Combine(AppContext.BaseDirectory, "boxPages.json");
        _pages = LoadOrEmpty();
    }

    public List<BoxPageRecord> Snapshot()
    {
        lock (_lock)
        {
            return _pages.Select(p => new BoxPageRecord { Id = p.Id, Sim = p.Sim, Label = p.Label, Tiles = new List<string>(p.Tiles) }).ToList();
        }
    }

    public void ReplaceForSim(string sim, List<BoxPageRecord> pages)
    {
        if (sim != "ac" && sim != "ets2")
        {
            return;
        }

        lock (_lock)
        {
            _pages.RemoveAll(p => p.Sim == sim);
            foreach (var p in pages.Take(InputValidation.MaxPagesPerSim))
            {
                if (!InputValidation.IsSafeId(p.Id) || string.IsNullOrWhiteSpace(p.Label))
                {
                    continue;
                }
                var tiles = (p.Tiles ?? new List<string>())
                    .Where(InputValidation.IsSafeId)
                    .Take(InputValidation.MaxTilesPerPage)
                    .ToList();
                _pages.Add(new BoxPageRecord { Id = p.Id, Sim = sim, Label = InputValidation.ClampLabel(p.Label), Tiles = tiles });
            }
            Save();
        }
    }

    private List<BoxPageRecord> LoadOrEmpty()
    {
        try
        {
            if (File.Exists(_filePath))
            {
                var json = File.ReadAllText(_filePath);
                var file = JsonSerializer.Deserialize(json, TelemetryJsonContext.Default.BoxPagesFile);
                if (file?.Pages is not null)
                {
                    return file.Pages;
                }
            }
        }
        catch
        {
            // Bozuk/okunamayan dosya - sessizce bos baslar, uygulama calismaya devam eder.
        }

        return new List<BoxPageRecord>();
    }

    private void Save()
    {
        try
        {
            var file = new BoxPagesFile { Pages = _pages };
            var json = JsonSerializer.Serialize(file, TelemetryJsonContext.Default.BoxPagesFile);
            File.WriteAllText(_filePath, json);
        }
        catch
        {
            // Diske yazilamadi (ör. salt-okunur klasor) - bu oturum icin bellekte kalir.
        }
    }
}
