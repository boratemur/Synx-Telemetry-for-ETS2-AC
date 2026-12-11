using System.Text.Json;
using Synx.Telemetry.Backend.Core;
using System.Linq;

namespace Synx.Telemetry.Backend.Input;

/// <summary>
/// Button Box'ta kullanicinin yeniden adlandirdigi (Labels) veya gizledigi (Hidden)
/// aksiyonlarin actionId'lerini boxLayout.json'a (.exe ile ayni klasorde) kalici
/// olarak yazan basit depo - hem ActionCatalog'daki sabit aksiyonlar hem de
/// Input.CustomActionStore'daki ozel butonlar icin gecerlidir (actionId ortak
/// anahtar uzayidir). Ozel butonun kendisi (sim/band/tus) burada DEGIL,
/// CustomActionStore'da tutulur; bu depo sadece goruntuleme tercihidir.
/// </summary>
public sealed class BoxLayoutStore
{
    private readonly string _filePath;
    private readonly Dictionary<string, string> _labels;
    private readonly HashSet<string> _hidden;
    private readonly object _lock = new();

    public BoxLayoutStore(string? filePath = null)
    {
        _filePath = filePath ?? Path.Combine(AppContext.BaseDirectory, "boxLayout.json");
        var loaded = LoadOrEmpty();
        _labels = loaded.Labels;
        _hidden = new HashSet<string>(loaded.Hidden, StringComparer.Ordinal);
    }

    public void SetLabel(string actionId, string label)
    {
        if (!InputValidation.IsSafeId(actionId))
        {
            return;
        }

        label = InputValidation.ClampLabel(label);
        lock (_lock)
        {
            _labels[actionId] = label;
            Save();
        }
    }

    public void SetHidden(string actionId, bool hidden)
    {
        if (!InputValidation.IsSafeId(actionId))
        {
            return;
        }

        lock (_lock)
        {
            if (hidden) _hidden.Add(actionId); else _hidden.Remove(actionId);
            Save();
        }
    }

    /// <summary>"saveBoxLayout" icin: bir sim'e ait TUM actionId'lerin gizli/gorunur
    /// durumunu TEK yazimla, verilen kumeye gore es zamanli olarak gunceller.</summary>
    public void ApplySimHidden(IEnumerable<string> simActionIds, ISet<string> hiddenIds)
    {
        lock (_lock)
        {
            foreach (var id in simActionIds)
            {
                if (hiddenIds.Contains(id)) _hidden.Add(id); else _hidden.Remove(id);
            }
            Save();
        }
    }

    /// <summary>O anki TUM etiket/gizleme tercihlerinin (ic listeleri paylasmayan)
    /// bagimsiz bir kopyasi - istemcilere yayinlanacak/yeni baglanan bir istemciye
    /// "hos geldin" olarak gonderilecek anlik goruntu icin (bkz. CommandDispatcher).</summary>
    public (Dictionary<string, string> Labels, List<string> Hidden) Snapshot()
    {
        lock (_lock)
        {
            return (new Dictionary<string, string>(_labels, StringComparer.Ordinal), _hidden.ToList());
        }
    }

    /// <summary>Bir ozel buton silindiginde etiket/gizleme tercihi de artik anlamsizdir.</summary>
    public void Remove(string actionId)
    {
        lock (_lock)
        {
            _labels.Remove(actionId);
            _hidden.Remove(actionId);
            Save();
        }
    }

    private (Dictionary<string, string> Labels, List<string> Hidden) LoadOrEmpty()
    {
        try
        {
            if (File.Exists(_filePath))
            {
                var json = File.ReadAllText(_filePath);
                var file = JsonSerializer.Deserialize(json, TelemetryJsonContext.Default.BoxLayoutFile);
                if (file is not null)
                {
                    return (file.Labels ?? new Dictionary<string, string>(StringComparer.Ordinal), file.Hidden ?? new List<string>());
                }
            }
        }
        catch
        {
            // Bozuk/okunamayan dosya - sessizce bos baslar, uygulama calismaya devam eder.
        }

        return (new Dictionary<string, string>(StringComparer.Ordinal), new List<string>());
    }

    private void Save()
    {
        try
        {
            var file = new BoxLayoutFile { Labels = _labels, Hidden = _hidden.ToList() };
            var json = JsonSerializer.Serialize(file, TelemetryJsonContext.Default.BoxLayoutFile);
            File.WriteAllText(_filePath, json);
        }
        catch
        {
            // Diske yazilamadi (ör. salt-okunur klasor) - bu oturum icin bellekte kalir.
        }
    }
}
