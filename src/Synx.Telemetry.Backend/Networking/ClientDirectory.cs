using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Synx.Telemetry.Backend.Networking;

/// <summary>Bir WebSocket istemcisinin baglanti anindaki bilgileri.</summary>
public sealed record ClientInfo(Guid Id, IPAddress Address, string UserAgent, DateTime ConnectedAtUtc);

/// <summary>
/// Bagli cihazlari "bu bilgisayar" ve "uzak cihaz" olarak ayirmak ve her cihaz icin
/// okunabilir bir ad / IP / (varsa) MAC adresi uretmek icin yardimcilar. Hostname ve MAC
/// "en iyi cabayla" cozulur: telefonlar cogu agda bir ad yayinlamaz ve MAC yalnizca ayni
/// yerel agdaki IPv4 adresleri icin ARP ile ogrenilebilir (rastgele/ozel MAC kullanan
/// telefonlarda gercek donanim adresi degil, o aga ozel adres gorunur).
/// </summary>
public static partial class ClientDirectory
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan FailedCacheTtl = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan LookupTimeout = TimeSpan.FromMilliseconds(1500);
    private static readonly ConcurrentDictionary<string, (string? Host, string? Mac, DateTime At)> Cache = new();

    [LibraryImport("iphlpapi.dll", EntryPoint = "SendARP")]
    private static partial uint SendArp(uint destIp, uint srcIp, ref ulong macAddr, ref uint phyAddrLen);

    /// <summary>Loopback ya da bu makinenin kendi arayuz adreslerinden biri mi?</summary>
    public static bool IsThisPc(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address))
        {
            return true;
        }

        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                foreach (var ua in nic.GetIPProperties().UnicastAddresses)
                {
                    if (ua.Address.Equals(address))
                    {
                        return true;
                    }
                }
            }
        }
        catch
        {
            // Arayuz bilgisi okunamadiysa "uzak" varsay (guvenli taraf: gorunur kalir).
        }

        return false;
    }

    /// <summary>Tek cumlelik cihaz/tarayici ozeti; User-Agent'tan, tahmini.</summary>
    public static (string Device, string Browser) DescribeUserAgent(string? ua)
    {
        if (string.IsNullOrWhiteSpace(ua))
        {
            return ("Bilinmeyen cihaz", string.Empty);
        }

        string device;
        if (ua.Contains("iPhone", StringComparison.Ordinal)) device = "iPhone";
        else if (ua.Contains("iPad", StringComparison.Ordinal)) device = "iPad";
        else if (ua.Contains("Android", StringComparison.Ordinal))
        {
            var m = AndroidModel().Match(ua);
            var model = m.Success ? m.Groups[1].Value.Trim() : string.Empty;
            device = model.Length > 1 && model != "K" ? "Android (" + model + ")" : "Android";
        }
        else if (ua.Contains("Windows", StringComparison.Ordinal)) device = "Windows";
        else if (ua.Contains("Macintosh", StringComparison.Ordinal)) device = "Mac";
        else if (ua.Contains("CrOS", StringComparison.Ordinal)) device = "ChromeOS";
        else if (ua.Contains("Linux", StringComparison.Ordinal)) device = "Linux";
        else device = "Bilinmeyen cihaz";

        string browser;
        if (ua.Contains("Edg/", StringComparison.Ordinal) || ua.Contains("EdgA/", StringComparison.Ordinal) || ua.Contains("EdgiOS/", StringComparison.Ordinal)) browser = "Edge";
        else if (ua.Contains("OPR/", StringComparison.Ordinal)) browser = "Opera";
        else if (ua.Contains("SamsungBrowser/", StringComparison.Ordinal)) browser = "Samsung Internet";
        else if (ua.Contains("Firefox/", StringComparison.Ordinal) || ua.Contains("FxiOS/", StringComparison.Ordinal)) browser = "Firefox";
        else if (ua.Contains("CriOS/", StringComparison.Ordinal) || ua.Contains("Chrome/", StringComparison.Ordinal)) browser = "Chrome";
        else if (ua.Contains("Safari/", StringComparison.Ordinal)) browser = "Safari";
        else browser = string.Empty;

        return (device, browser);
    }

    [GeneratedRegex(@"Android [\d.]+; ([^)]+)\)")]
    private static partial Regex AndroidModel();

    /// <summary>
    /// Bagli istemcileri JSON dizisi olarak yazar. Hostname (ters DNS) ve MAC (ARP) uzak
    /// adresler icin paralel ve zaman sinirli cozulur; sonuclar 5 dakika onbelleklenir.
    /// </summary>
    public static async Task<byte[]> BuildJsonAsync(IReadOnlyCollection<ClientInfo> clients, CancellationToken ct)
    {
        var resolved = await Task.WhenAll(clients.Select(async c =>
        {
            var thisPc = IsThisPc(c.Address);
            (string? Host, string? Mac) r = thisPc
                ? (Environment.MachineName, (string?)null)
                : await LookupAsync(c.Address, ct).ConfigureAwait(false);
            return (Client: c, ThisPc: thisPc, Host: r.Host, Mac: r.Mac);
        })).ConfigureAwait(false);

        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartArray();
            foreach (var (c, thisPc, host, mac) in resolved.OrderBy(r => r.ThisPc).ThenBy(r => r.Client.ConnectedAtUtc))
            {
                var (device, browser) = DescribeUserAgent(c.UserAgent);
                var shortHost = string.IsNullOrEmpty(host) ? null : host.Split('.')[0];
                var address = c.Address.IsIPv4MappedToIPv6 ? c.Address.MapToIPv4() : c.Address;
                w.WriteStartObject();
                w.WriteString("id", c.Id.ToString());
                w.WriteBoolean("isThisPc", thisPc);
                w.WriteString("name", thisPc ? Environment.MachineName : (shortHost ?? device));
                w.WriteString("device", device);
                w.WriteString("browser", browser);
                w.WriteString("ip", IPAddress.IsLoopback(address) ? "localhost" : address.ToString());
                if (mac is null) w.WriteNull("mac"); else w.WriteString("mac", mac);
                w.WriteString("connectedAt", c.ConnectedAtUtc.ToString("O"));
                w.WriteEndObject();
            }

            w.WriteEndArray();
        }

        return ms.ToArray();
    }

    private static async Task<(string? Host, string? Mac)> LookupAsync(IPAddress address, CancellationToken ct)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        var key = address.ToString();
        if (Cache.TryGetValue(key, out var cached)
            && DateTime.UtcNow - cached.At < (cached.Host is null && cached.Mac is null ? FailedCacheTtl : CacheTtl))
        {
            return (cached.Host, cached.Mac);
        }

        // SendARP engelleyicidir (ulasilamayan adreste saniyelerce bekler): ayri is parcaciginda
        // ve zaman sinirli, hostname aramasiyla paralel calistirilir.
        var hostTask = ResolveHostAsync(address, ct);
        var macTask = Task.Run(() => ResolveMac(address), ct);
        var macWinner = await Task.WhenAny(macTask, Task.Delay(LookupTimeout, ct)).ConfigureAwait(false);
        var mac = macWinner == macTask ? await macTask.ConfigureAwait(false) : null;
        var host = await hostTask.ConfigureAwait(false);
        Cache[key] = (host, mac, DateTime.UtcNow);
        return (host, mac);
    }

    private static async Task<string?> ResolveHostAsync(IPAddress address, CancellationToken ct)
    {
        try
        {
            var lookup = Dns.GetHostEntryAsync(address);
            var winner = await Task.WhenAny(lookup, Task.Delay(LookupTimeout, ct)).ConfigureAwait(false);
            if (winner != lookup)
            {
                return null;
            }

            var name = (await lookup.ConfigureAwait(false)).HostName;
            // Cozulemezse bazi sistemler IP'nin kendisini ad olarak dondurur.
            return string.IsNullOrWhiteSpace(name) || IPAddress.TryParse(name, out _) ? null : name;
        }
        catch
        {
            return null;
        }
    }

    private static string? ResolveMac(IPAddress address)
    {
        if (address.AddressFamily != AddressFamily.InterNetwork)
        {
            return null;
        }

        try
        {
            var dest = BitConverter.ToUInt32(address.GetAddressBytes(), 0);
            ulong mac = 0;
            uint len = 6;
            if (SendArp(dest, 0, ref mac, ref len) != 0 || len != 6)
            {
                return null;
            }

            var b = BitConverter.GetBytes(mac);
            var sb = new StringBuilder(17);
            for (var i = 0; i < 6; i++)
            {
                if (i > 0) sb.Append(':');
                sb.Append(b[i].ToString("X2"));
            }

            return sb.ToString();
        }
        catch
        {
            return null;
        }
    }
}
