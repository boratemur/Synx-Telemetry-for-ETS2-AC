using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Synx.Telemetry.Backend.Security;

public enum SetPasswordResult
{
    Ok,
    Invalid,
    SaveFailed,
}

/// <summary>
/// ISTEGE BAGLI parola korumasi. Parola ayarlanmamissa hicbir sey degismez (eski
/// davranis). Ayarlanmissa bu PC'nin kendisi (loopback) dahil olmayan istemciler
/// baglanirken parolayi gostermelidir. Parola diske DUZ METIN yazilmaz: rastgele
/// tuzlu PBKDF2-SHA256 ozeti, kullanicinin yazilabilir AppData klasorunde saklanir.
/// </summary>
public sealed class AccessControl
{
    public const int MinPasswordLength = 4;
    public const int MaxPasswordLength = 64;

    private const int Iterations = 100_000;
    private const int HashBytes = 32;
    private const int MaxFailures = 10;
    private static readonly TimeSpan FailureWindow = TimeSpan.FromMinutes(1);

    private readonly string _path;
    private readonly object _lock = new();
    private readonly ConcurrentDictionary<string, (int Count, DateTime Start)> _failures = new();
    private byte[]? _salt;
    private byte[]? _hash;

    public AccessControl(string? filePath = null)
    {
        // SYNX_ACCESS_FILE: parola dosyasinin yolunu degistirir (test / tasinabilir kurulum icin).
        _path = filePath ?? Environment.GetEnvironmentVariable("SYNX_ACCESS_FILE") ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Synx Telemetry",
            "access.json");
        Load();
    }

    public bool IsPasswordSet
    {
        get
        {
            lock (_lock)
            {
                return _hash is not null;
            }
        }
    }

    /// <summary>Bos/null parola korumayi kaldirir; aksi halde parolayi (4-64 karakter) ayarlar.</summary>
    public SetPasswordResult SetPassword(string? password)
    {
        lock (_lock)
        {
            if (string.IsNullOrEmpty(password))
            {
                _salt = null;
                _hash = null;
                _failures.Clear();
                try
                {
                    if (File.Exists(_path))
                    {
                        File.Delete(_path);
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[Auth] Parola dosyasi silinemedi: {ex.Message}");
                    return SetPasswordResult.SaveFailed;
                }

                return SetPasswordResult.Ok;
            }

            if (password.Length < MinPasswordLength || password.Length > MaxPasswordLength)
            {
                return SetPasswordResult.Invalid;
            }

            var salt = RandomNumberGenerator.GetBytes(16);
            var hash = Derive(password, salt);
            try
            {
                var dir = Path.GetDirectoryName(_path);
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                var json = "{\"salt\":\"" + Convert.ToBase64String(salt) + "\",\"hash\":\"" + Convert.ToBase64String(hash) + "\"}";
                var tmp = _path + ".tmp";
                File.WriteAllText(tmp, json);
                File.Move(tmp, _path, overwrite: true);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[Auth] Parola kaydedilemedi: {ex.Message}");
                return SetPasswordResult.SaveFailed;
            }

            _salt = salt;
            _hash = hash;
            _failures.Clear();
            return SetPasswordResult.Ok;
        }
    }

    /// <summary>Parola ayarli degilse her zaman true. Aksi halde sabit-zamanli karsilastirma.</summary>
    public bool Verify(string? candidate)
    {
        byte[] salt;
        byte[] hash;
        lock (_lock)
        {
            if (_hash is null || _salt is null)
            {
                return true;
            }

            salt = _salt;
            hash = _hash;
        }

        if (string.IsNullOrEmpty(candidate) || candidate.Length > MaxPasswordLength)
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(Derive(candidate, salt), hash);
    }

    /// <summary>Son dakikada cok fazla yanlis deneme yapan adres gecici olarak engellenir.</summary>
    public bool IsBlocked(string clientKey)
    {
        if (!_failures.TryGetValue(clientKey, out var f))
        {
            return false;
        }

        if (DateTime.UtcNow - f.Start > FailureWindow)
        {
            _failures.TryRemove(clientKey, out _);
            return false;
        }

        return f.Count >= MaxFailures;
    }

    public void RegisterFailure(string clientKey)
    {
        var now = DateTime.UtcNow;
        _failures.AddOrUpdate(
            clientKey,
            _ => (1, now),
            (_, old) => now - old.Start > FailureWindow ? (1, now) : (old.Count + 1, old.Start));
    }

    public void ClearFailures(string clientKey) => _failures.TryRemove(clientKey, out _);

    private static byte[] Derive(string password, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, Iterations, HashAlgorithmName.SHA256, HashBytes);

    private void Load()
    {
        try
        {
            if (!File.Exists(_path))
            {
                return;
            }

            using var doc = JsonDocument.Parse(File.ReadAllText(_path));
            _salt = Convert.FromBase64String(doc.RootElement.GetProperty("salt").GetString() ?? string.Empty);
            _hash = Convert.FromBase64String(doc.RootElement.GetProperty("hash").GetString() ?? string.Empty);
            if (_salt.Length == 0 || _hash.Length != HashBytes)
            {
                throw new InvalidDataException("bos veya gecersiz alanlar");
            }
        }
        catch (Exception ex)
        {
            // Bozuk dosyada korumayi SESSIZCE kapatmak yerine kimsenin bilemeyecegi bir
            // parolayla kilitli tutariz; bu PC'den menu ile yeniden ayarlanabilir.
            Console.WriteLine($"[Auth] Parola dosyasi okunamadi ({ex.Message}); uzak baglantilar kilitli tutuluyor.");
            _salt = RandomNumberGenerator.GetBytes(16);
            _hash = RandomNumberGenerator.GetBytes(HashBytes);
        }
    }
}
