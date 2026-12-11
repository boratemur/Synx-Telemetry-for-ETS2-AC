namespace Synx.Telemetry.Backend.Input;

/// <summary>
/// Tarayicinin KeyboardEvent.code degerlerini (ör. "KeyW", "Digit3", "ArrowUp")
/// Windows sanal tus kodlarina (Virtual-Key Codes, winuser.h) cevirir.
///
/// Frontend fiziksel tusu HER ZAMAN "code" ile gonderir/kaydeder - "key" degil.
/// "code" klavye DUZENINDEN/DILINDEN bagimsiz, tusun FIZIKSEL KONUMUNU temsil
/// eder (ör. TR-Q klavyede de "KeyW" hep aynı fiziksel tustur); Kisayol Atama
/// ekraninda (buttonbox.js) kullanicidan alinan deger de bu yuzden dogrudan
/// buradaki anahtarlarla eslesir.
/// </summary>
public static class VirtualKeyCodes
{
    public static readonly IReadOnlyDictionary<string, ushort> CodeToVk = BuildMap();

    public static bool TryGetVk(string? code, out ushort vk)
    {
        vk = 0;
        return !string.IsNullOrEmpty(code) && CodeToVk.TryGetValue(code, out vk);
    }

    /// <summary>
    /// "code" veya "code+code+..." (kombinasyon, ör. "ControlLeft+KeyT") formatindaki
    /// bir tus atamasini sanal tus kodlari dizisine cevirir; dizideki sira BASMA
    /// sirasidir (ör. once modifier'lar, sonra ana tus). Herhangi bir parca eslesmezse
    /// false doner - kismi/gecersiz bir kombinasyon SendInput'a asla gonderilmez.
    /// </summary>
    public static bool TryGetVks(string? code, out ushort[] vks)
    {
        vks = Array.Empty<ushort>();
        if (string.IsNullOrEmpty(code))
        {
            return false;
        }

        var parts = code.Split('+', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
        {
            return false;
        }

        var result = new ushort[parts.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            if (!TryGetVk(parts[i], out result[i]))
            {
                return false;
            }
        }

        vks = result;
        return true;
    }

    private static Dictionary<string, ushort> BuildMap()
    {
        var map = new Dictionary<string, ushort>(StringComparer.Ordinal);

        // Harfler: VK_A(0x41)..VK_Z(0x5A) - ASCII 'A'..'Z' ile birebir ayni deger.
        for (char c = 'A'; c <= 'Z'; c++)
        {
            map[$"Key{c}"] = c;
        }

        // Ust sira rakamlari: VK_0(0x30)..VK_9(0x39) - ASCII '0'..'9' ile birebir ayni.
        for (char c = '0'; c <= '9'; c++)
        {
            map[$"Digit{c}"] = c;
        }

        // Numpad rakamlari: VK_NUMPAD0 = 0x60 .. VK_NUMPAD9 = 0x69
        for (int i = 0; i <= 9; i++)
        {
            map[$"Numpad{i}"] = (ushort)(0x60 + i);
        }

        // Fonksiyon tuslari: VK_F1 = 0x70 .. VK_F12 = 0x7B
        for (int i = 1; i <= 12; i++)
        {
            map[$"F{i}"] = (ushort)(0x6F + i);
        }

        map["Space"] = 0x20;          // VK_SPACE
        map["Enter"] = 0x0D;          // VK_RETURN
        map["NumpadEnter"] = 0x0D;
        map["Escape"] = 0x1B;         // VK_ESCAPE
        map["Tab"] = 0x09;            // VK_TAB
        map["Backspace"] = 0x08;      // VK_BACK
        map["CapsLock"] = 0x14;       // VK_CAPITAL
        map["Delete"] = 0x2E;         // VK_DELETE
        map["Insert"] = 0x2D;         // VK_INSERT
        map["Home"] = 0x24;           // VK_HOME
        map["End"] = 0x23;            // VK_END
        map["PageUp"] = 0x21;         // VK_PRIOR
        map["PageDown"] = 0x22;       // VK_NEXT

        map["ArrowUp"] = 0x26;        // VK_UP
        map["ArrowDown"] = 0x28;      // VK_DOWN
        map["ArrowLeft"] = 0x25;      // VK_LEFT
        map["ArrowRight"] = 0x27;     // VK_RIGHT

        map["ShiftLeft"] = 0xA0;      // VK_LSHIFT
        map["ShiftRight"] = 0xA1;     // VK_RSHIFT
        map["ControlLeft"] = 0xA2;    // VK_LCONTROL
        map["ControlRight"] = 0xA3;   // VK_RCONTROL
        map["AltLeft"] = 0xA4;        // VK_LMENU
        map["AltRight"] = 0xA5;       // VK_RMENU

        map["Minus"] = 0xBD;          // VK_OEM_MINUS
        map["Equal"] = 0xBB;          // VK_OEM_PLUS
        map["BracketLeft"] = 0xDB;    // VK_OEM_4
        map["BracketRight"] = 0xDD;   // VK_OEM_6
        map["Backslash"] = 0xDC;      // VK_OEM_5
        map["Semicolon"] = 0xBA;      // VK_OEM_1
        map["Quote"] = 0xDE;          // VK_OEM_7
        map["Backquote"] = 0xC0;      // VK_OEM_3
        map["Comma"] = 0xBC;          // VK_OEM_COMMA
        map["Period"] = 0xBE;         // VK_OEM_PERIOD
        map["Slash"] = 0xBF;          // VK_OEM_2

        map["NumpadAdd"] = 0x6B;      // VK_ADD
        map["NumpadSubtract"] = 0x6D; // VK_SUBTRACT
        map["NumpadMultiply"] = 0x6A; // VK_MULTIPLY
        map["NumpadDivide"] = 0x6F;   // VK_DIVIDE
        map["NumpadDecimal"] = 0x6E;  // VK_DECIMAL

        return map;
    }
}
