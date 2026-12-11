using System.Runtime.InteropServices;
using System.Text;

namespace Synx.Telemetry.Backend.Sources.AssettoCorsa;

/// <summary>
/// Kullanicinin Assetto Corsa kurulum klasorunu (icinde "content\tracks" bulunan
/// klasor) bulmaya calisir - canli harita ozelligi icin pist map.png/map.ini
/// dosyalarina erismek adina gerekli. Sifir NuGet bagimliligi kuralina uymak icin
/// Windows Registry'ye "Microsoft.Win32.Registry" NuGet paketi yerine dogrudan
/// advapi32.dll P/Invoke (LibraryImport, AOT-uyumlu kaynak-uretimli marshaling)
/// ile erisilir.
///
/// Arama sirasi:
///   1. SYNX_AC_INSTALL_PATH ortam degiskeni (kullanici override'i - otomatik
///      bulma yanlissa veya kurulum standart disi bir yerdeyse kullanilir).
///   2. Bilinen sabit Steam kurulum yollari (hizli, en yaygin durum).
///   3. Registry'den Steam'in ana kurulum yolu + steamapps/libraryfolders.vdf
///      icindeki TUM kutuphane klasorleri taranir.
/// </summary>
internal static partial class AcInstallLocator
{
    private const string EnvOverrideVar = "SYNX_AC_INSTALL_PATH";
    private const string AcFolderName = "assettocorsa";

    private static string? _cachedRoot;
    private static bool _searched;

    /// <summary>AC kurulum kok klasorunu dondurur (icinde "content" klasoru olan yer), bulunamazsa null.</summary>
    public static string? TryFindAcRoot()
    {
        if (_searched)
        {
            return _cachedRoot;
        }

        _searched = true;
        _cachedRoot = FindAcRootCore();
        return _cachedRoot;
    }

    /// <summary>AC kurulumu bulunduysa "content\tracks" klasorunun tam yolunu dondurur.</summary>
    public static string? TryFindTracksFolder()
    {
        var root = TryFindAcRoot();
        if (root is null)
        {
            return null;
        }

        var tracksPath = Path.Combine(root, "content", "tracks");
        return Directory.Exists(tracksPath) ? tracksPath : null;
    }

    private static string? FindAcRootCore()
    {
        var overridePath = Environment.GetEnvironmentVariable(EnvOverrideVar);
        if (!string.IsNullOrWhiteSpace(overridePath) && LooksLikeAcRoot(overridePath))
        {
            return overridePath;
        }

        foreach (var candidate in EnumerateCommonPaths())
        {
            if (LooksLikeAcRoot(candidate))
            {
                return candidate;
            }
        }

        foreach (var libraryRoot in EnumerateSteamLibraryRoots())
        {
            var candidate = Path.Combine(libraryRoot, "steamapps", "common", "assettocorsa");
            if (LooksLikeAcRoot(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    private static bool LooksLikeAcRoot(string path)
    {
        try
        {
            return Directory.Exists(Path.Combine(path, "content", "tracks"));
        }
        catch
        {
            return false;
        }
    }

    private static IEnumerable<string> EnumerateCommonPaths()
    {
        foreach (var drive in new[] { "C", "D", "E", "F" })
        {
            yield return $@"{drive}:\Program Files (x86)\Steam\steamapps\common\assettocorsa";
            yield return $@"{drive}:\SteamLibrary\steamapps\common\assettocorsa";
            yield return $@"{drive}:\Steam\steamapps\common\assettocorsa";
            yield return $@"{drive}:\Games\Steam\steamapps\common\assettocorsa";
        }
    }

    /// <summary>Registry'den Steam ana kurulum yolunu okuyup steamapps/libraryfolders.vdf'i tarar.</summary>
    private static IEnumerable<string> EnumerateSteamLibraryRoots()
    {
        var steamPath = TryReadSteamInstallPath();
        if (steamPath is null || !Directory.Exists(steamPath))
        {
            yield break;
        }

        yield return steamPath;

        var vdfPath = Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
        if (!File.Exists(vdfPath))
        {
            yield break;
        }

        string content;
        try
        {
            content = File.ReadAllText(vdfPath);
        }
        catch
        {
            yield break;
        }

        // libraryfolders.vdf, Valve'in basit anahtar-deger ("KDF") formatindadir; her
        // kutuphane girdisi bir "path" satiri icerir - tam bir parser'a gerek yok,
        // tek satirlik bir regex yeterli ve saglamdir.
        foreach (System.Text.RegularExpressions.Match m in PathLineRegex().Matches(content))
        {
            var raw = m.Groups[1].Value.Replace("\\\\", "\\");
            if (Directory.Exists(raw))
            {
                yield return raw;
            }
        }
    }

    private static string? TryReadSteamInstallPath()
    {
        // 64-bit Windows'ta Steam, 32-bit bir uygulama olarak HKLM\SOFTWARE\WOW6432Node
        // altina, HKCU altinda ise dogrudan Software\Valve\Steam altina yazar.
        return ReadRegistryString(RegistryHive.CurrentUser, @"Software\Valve\Steam", "SteamPath")
            ?? ReadRegistryString(RegistryHive.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath")
            ?? ReadRegistryString(RegistryHive.LocalMachine, @"SOFTWARE\Valve\Steam", "InstallPath");
    }

    [System.Text.RegularExpressions.GeneratedRegex("\"path\"\\s*\"([^\"]+)\"")]
    private static partial System.Text.RegularExpressions.Regex PathLineRegex();

    // ---- Registry P/Invoke (advapi32.dll) - Microsoft.Win32.Registry NuGet paketi YOK ----

    private enum RegistryHive : uint
    {
        CurrentUser = 0x80000001,
        LocalMachine = 0x80000002,
    }

    private const int ErrorSuccess = 0;
    private const uint KeyRead = 0x20019;
    private const uint RegSz = 1;

    [LibraryImport("advapi32.dll", EntryPoint = "RegOpenKeyExW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int RegOpenKeyEx(nint hKey, string lpSubKey, uint ulOptions, uint samDesired, out nint phkResult);

    [LibraryImport("advapi32.dll", EntryPoint = "RegQueryValueExW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int RegQueryValueEx(nint hKey, string lpValueName, nint lpReserved, out uint lpType, byte[]? lpData, ref uint lpcbData);

    [LibraryImport("advapi32.dll", EntryPoint = "RegCloseKey")]
    private static partial int RegCloseKey(nint hKey);

    private static string? ReadRegistryString(RegistryHive hive, string subKey, string valueName)
    {
        if (RegOpenKeyEx((nint)hive, subKey, 0, KeyRead, out var hKey) != ErrorSuccess)
        {
            return null;
        }

        try
        {
            uint size = 0;
            if (RegQueryValueEx(hKey, valueName, 0, out var type, null, ref size) != ErrorSuccess || type != RegSz || size == 0)
            {
                return null;
            }

            var buffer = new byte[size];
            if (RegQueryValueEx(hKey, valueName, 0, out type, buffer, ref size) != ErrorSuccess)
            {
                return null;
            }

            var text = Encoding.Unicode.GetString(buffer);
            return text.TrimEnd('\0');
        }
        finally
        {
            RegCloseKey(hKey);
        }
    }
}
