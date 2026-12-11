using System.Linq;
using System.Text.Json;
using Synx.Telemetry.Backend.Core;

namespace Synx.Telemetry.Backend.Input;

/// <summary>
/// Kullanicinin Button Box'ta KENDI olusturdugu ozel kontrolleri (ActionCatalog'daki
/// derleme-zamaninda SABIT katalogun aksine, calisma zamaninda eklenir/silinir) tutan
/// basit depo. ActionCatalog/KeybindingStore gibi customActions.json dosyasina
/// (.exe ile ayni klasorde) kalici yazilir - boylece backend yeniden baslatilsa da
/// kullanicinin ozel butonlari KAYBOLMAZ, ve ayni backend'e baglanan HER cihaz
/// (telefon/tablet) ayni ozel butonleri gorur. Varsayilan yoktur - bos baslar.
/// </summary>
public sealed class CustomActionStore
{
    private readonly string _filePath;
    private readonly Dictionary<string, CustomActionRecord> _actions;
    private readonly object _lock = new();

    public CustomActionStore(string? filePath = null)
    {
        _filePath = filePath ?? Path.Combine(AppContext.BaseDirectory, "customActions.json");
        _actions = LoadOrEmpty();
    }

    public bool TryGet(string actionId, out CustomActionRecord def)
    {
        lock (_lock)
        {
            return _actions.TryGetValue(actionId, out def!);
        }
    }

    /// <summary>Yeni bir ozel kontrol olusturur/uzerine yazar. Gecersiz alanlar icin false doner.</summary>
    public bool Set(string actionId, string sim, string band, string label, string keyCode, string? pair = null, List<string>? steps = null, int? holdMs = null)
    {
        if (!InputValidation.IsSafeId(actionId) || !InputValidation.IsSafeKeyCode(keyCode) || string.IsNullOrWhiteSpace(label))
        {
            return false;
        }

        label = InputValidation.ClampLabel(label);
        steps = InputValidation.SanitizeSteps(steps);
        if (sim != "ac" && sim != "ets2")
        {
            return false;
        }
        if (band != "momentary" && band != "latching" && band != "stepper" && band != "cycle")
        {
            return false;
        }
        if (band == "stepper" && pair != "-" && pair != "+")
        {
            return false;
        }
        if (band == "cycle" && (steps is null || steps.Count(s => !string.IsNullOrWhiteSpace(s)) < 2))
        {
            return false;
        }

        lock (_lock)
        {
            _actions[actionId] = new CustomActionRecord(
                sim, band, label, keyCode,
                band == "stepper" ? pair : null,
                band == "cycle" ? steps : null,
                band == "momentary" && holdMs is > 0 ? holdMs : null);
            Save();
        }

        return true;
    }

    /// <summary>Var olan bir ozel kontrolun sadece tus atamasini gunceller ("rebind" icin).</summary>
    public bool SetKeyCode(string actionId, string keyCode)
    {
        if (!InputValidation.IsSafeKeyCode(keyCode))
        {
            return false;
        }

        lock (_lock)
        {
            if (!_actions.TryGetValue(actionId, out var existing))
            {
                return false;
            }

            _actions[actionId] = existing with { KeyCode = keyCode };
            Save();
        }

        return true;
    }

    public bool Remove(string actionId)
    {
        lock (_lock)
        {
            if (!_actions.Remove(actionId))
            {
                return false;
            }

            Save();
        }

        return true;
    }

    /// <summary>Yayinlanabilir (JSON-serilestirilebilir) TAM kopya - thread-safe anlik goruntu.</summary>
    public Dictionary<string, CustomActionRecord> Snapshot()
    {
        lock (_lock)
        {
            return new Dictionary<string, CustomActionRecord>(_actions, StringComparer.Ordinal);
        }
    }

    private Dictionary<string, CustomActionRecord> LoadOrEmpty()
    {
        try
        {
            if (File.Exists(_filePath))
            {
                var json = File.ReadAllText(_filePath);
                var loaded = JsonSerializer.Deserialize(json, TelemetryJsonContext.Default.DictionaryStringCustomActionRecord);
                if (loaded is not null)
                {
                    return loaded;
                }
            }
        }
        catch
        {
            // Bozuk/okunamayan dosya - sessizce bos baslar, uygulama calismaya devam eder.
        }

        return new Dictionary<string, CustomActionRecord>(StringComparer.Ordinal);
    }

    private void Save()
    {
        try
        {
            var json = JsonSerializer.Serialize(_actions, TelemetryJsonContext.Default.DictionaryStringCustomActionRecord);
            File.WriteAllText(_filePath, json);
        }
        catch
        {
            // Diske yazilamadi (ör. salt-okunur klasor) - bu oturum icin bellekte kalir.
        }
    }
}
