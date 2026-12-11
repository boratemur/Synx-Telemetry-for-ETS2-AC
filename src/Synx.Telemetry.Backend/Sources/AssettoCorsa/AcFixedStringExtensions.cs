namespace Synx.Telemetry.Backend.Sources.AssettoCorsa;

/// <summary>
/// AC struct'larindaki `fixed char[]` alanlarini reflection'a ihtiyac duymadan
/// (dolayisiyla Native AOT ile tam uyumlu) yonetilen (managed) string'e cevirir.
/// </summary>
internal static unsafe class AcFixedStringExtensions
{
    public static string ReadFixedString(char* buffer, int maxLength)
    {
        int len = 0;
        while (len < maxLength && buffer[len] != '\0')
        {
            len++;
        }

        return len == 0 ? string.Empty : new string(buffer, 0, len);
    }
}
