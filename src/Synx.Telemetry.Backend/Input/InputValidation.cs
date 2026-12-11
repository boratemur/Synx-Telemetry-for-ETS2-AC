namespace Synx.Telemetry.Backend.Input;

/// <summary>
/// Istemciden (WebSocket) gelen, kalici olarak saklanip TUM cihazlara yayinlanan
/// degerler icin ortak dogrulama. Dashboard bu degerleri HTML icine yazdigindan,
/// beklenmedik karakterler (ör. tirnak, '&lt;') depolanmis XSS'e yol acabilirdi.
/// Gecerli kimlikler (yerlesik ve dashboard'un urettigi CUSTOM_/PAGE_ kimlikleri)
/// ve KeyboardEvent.code degerleri zaten bu kisitlara uyar, yani normal kullanimi
/// etkilemez.
/// </summary>
public static class InputValidation
{
    public const int MaxIdLength = 64;
    public const int MaxLabelLength = 64;
    public const int MaxKeyCodeLength = 128;
    public const int MaxSteps = 16;
    public const int MaxStepLength = 32;
    public const int MaxPagesPerSim = 50;
    public const int MaxTilesPerPage = 200;

    /// <summary>Yalnizca harf, rakam, '_' ve '-' (1-64 karakter).</summary>
    public static bool IsSafeId(string? id)
    {
        if (string.IsNullOrEmpty(id) || id.Length > MaxIdLength)
        {
            return false;
        }

        foreach (var c in id)
        {
            if (!(c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '_' or '-'))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// KeyboardEvent.code ya da '+' ile birlestirilmis kombinasyon
    /// ("ControlLeft+ShiftLeft+KeyT"): yalnizca harf, rakam ve '+'.
    /// </summary>
    public static bool IsSafeKeyCode(string? keyCode)
    {
        if (string.IsNullOrWhiteSpace(keyCode) || keyCode.Length > MaxKeyCodeLength)
        {
            return false;
        }

        foreach (var c in keyCode)
        {
            if (!(c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '+'))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Etiketi kirpar ve 64 karakterle sinirlar (reddetmez, boylece UX degismez).</summary>
    public static string ClampLabel(string? label)
    {
        var t = (label ?? string.Empty).Trim();
        return t.Length > MaxLabelLength ? t[..MaxLabelLength] : t;
    }

    /// <summary>Cycle adimlarini kirpar: en fazla 16 adim, her biri en fazla 32 karakter.</summary>
    public static List<string>? SanitizeSteps(List<string>? steps)
    {
        if (steps is null)
        {
            return null;
        }

        var result = new List<string>(Math.Min(steps.Count, MaxSteps));
        foreach (var s in steps)
        {
            if (result.Count >= MaxSteps)
            {
                break;
            }

            var t = (s ?? string.Empty).Trim();
            result.Add(t.Length > MaxStepLength ? t[..MaxStepLength] : t);
        }

        return result;
    }
}
