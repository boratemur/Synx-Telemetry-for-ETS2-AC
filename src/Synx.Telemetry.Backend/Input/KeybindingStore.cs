using System.Text.Json;
using Synx.Telemetry.Backend.Core;

namespace Synx.Telemetry.Backend.Input;

/// <summary>
/// ActionCatalog'daki her aksiyon icin GUNCEL fiziksel tus atamasini tutan,
/// diske (keybindings.json, .exe ile ayni klasorde) kalici olarak yazilan basit
/// depo. Ilk calistirmada ActionCatalog'daki varsayilanlarla doldurulur;
/// sonraki calistirmalarda diskteki dosya varsayilanlarin ustune yazilir -
/// kullanicinin Kisayol Atama ekraninda ("rebind" komutu) yaptigi degisiklikler
/// boylece uygulama kapatilip acilsa da kalici olur.
/// </summary>
public sealed class KeybindingStore
{
    private readonly string _filePath;
    private readonly Dictionary<string, string> _bindings;
    private readonly object _lock = new();

    public KeybindingStore(string? filePath = null)
    {
        _filePath = filePath ?? Path.Combine(AppContext.BaseDirectory, "keybindings.json");
        _bindings = LoadOrCreateDefaults();
    }

    /// <summary>Bir aksiyon icin o an gecerli KeyboardEvent.code degerini dondurur.</summary>
    public string Get(string actionId)
    {
        lock (_lock)
        {
            if (_bindings.TryGetValue(actionId, out var code))
            {
                return code;
            }
        }

        return ActionCatalog.TryGet(actionId, out var def) ? def.DefaultKeyCode : string.Empty;
    }

    /// <summary>Yeni bir tus atar ve diske kaydeder. Gecersiz actionId/keyCode icin false doner.</summary>
    public bool Set(string actionId, string keyCode)
    {
        if (!ActionCatalog.TryGet(actionId, out _) || !InputValidation.IsSafeKeyCode(keyCode))
        {
            return false;
        }

        lock (_lock)
        {
            _bindings[actionId] = keyCode;
            Save();
        }

        return true;
    }

    /// <summary>Yayinlanabilir (JSON-serilestirilebilir) TAM kopya - thread-safe anlik goruntu.</summary>
    public Dictionary<string, string> Snapshot()
    {
        lock (_lock)
        {
            return new Dictionary<string, string>(_bindings, StringComparer.Ordinal);
        }
    }

    private Dictionary<string, string> LoadOrCreateDefaults()
    {
        var defaults = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var def in ActionCatalog.All)
        {
            defaults[def.Id] = def.DefaultKeyCode;
        }

        try
        {
            if (File.Exists(_filePath))
            {
                var json = File.ReadAllText(_filePath);
                var saved = JsonSerializer.Deserialize(json, TelemetryJsonContext.Default.DictionaryStringString);
                if (saved is not null)
                {
                    // Sadece HALA KATALOGDA olan aksiyonlari kabul et - katalog ileride
                    // degisirse (aksiyon kaldirilirsa) eski dosyadaki artik Id'ler
                    // sessizce yok sayilir, dosya bozulmaz.
                    foreach (var (actionId, keyCode) in saved)
                    {
                        if (defaults.ContainsKey(actionId) && !string.IsNullOrWhiteSpace(keyCode))
                        {
                            defaults[actionId] = keyCode;
                        }
                    }
                }
            }
        }
        catch
        {
            // Bozuk/okunamayan dosya - sessizce varsayilanlara don, uygulama calismaya devam etsin.
        }

        return defaults;
    }

    private void Save()
    {
        try
        {
            var json = JsonSerializer.Serialize(_bindings, TelemetryJsonContext.Default.DictionaryStringString);
            File.WriteAllText(_filePath, json);
        }
        catch
        {
            // Diske yazilamadi (ör. salt-okunur klasor) - bu oturum icin bellekte
            // kalmaya devam eder, uygulama calismaya devam eder.
        }
    }
}
