using System.Text;

namespace Synx.Telemetry.Backend.Sources.Ets2;

/// <summary>
/// ETS2 struct'larindaki `fixed byte[]` (ham ASCII/UTF8 C-string) alanlarini,
/// reflection'a ihtiyac duymadan (Native AOT uyumlu) yonetilen string'e cevirir.
/// AC'nin aksine burada `char` DEGIL `byte` kullanildigina dikkat: C++ tarafi 1 byte'lik
/// duz `char` kullanir, C#'in 2 byte'lik UTF-16 `char`'i ile KARISTIRILMAMALIDIR.
/// </summary>
internal static unsafe class Ets2FixedStringExtensions
{
    public static string ReadFixedString(byte* buffer, int maxLength)
    {
        int len = 0;
        while (len < maxLength && buffer[len] != 0)
        {
            len++;
        }

        return len == 0 ? string.Empty : Encoding.UTF8.GetString(buffer, len);
    }
}
