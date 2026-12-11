using System.Runtime.InteropServices;

namespace Synx.Telemetry.Backend.Input;

/// <summary>
/// user32.dll SendInput uzerinden sanal klavye tusu enjeksiyonu - Button Box'tan
/// (mobil/tablet) gelen komutlarin oyuna fiziksel bir tus basimi gibi ulasmasini
/// saglar.
///
/// BILINCLI SECIM (SendInput vs keybd_event): kullanicinin bahsettigi iki API'den
/// SendInput tercih edildi. keybd_event, Microsoft dokumantasyonunda ACIKCA
/// "kullanimdan kaldirilmistir, SendInput kullanin" notuyla isaretlidir; ayrica
/// genisletilmis (extended) tuslar, coklu-DPI/coklu-monitor senaryolari ve
/// donanim seviyesinde dogru "scan code" uretimi konusunda SendInput daha
/// guvenilirdir. AOT uyumluluk icin klasik [DllImport] yerine kaynak-uretimli
/// (reflection-free) [LibraryImport] kullanilir.
///
/// ONEMLI (Windows guvenlik notu): SendInput, hedef pencere (oyun) ile bu
/// surecin BUTUNLUK DUZEYI (integrity level) farkliysa calismaz. Oyun "yonetici
/// olarak calistir" ile acildiysa, bu backend de yonetici olarak calistirilmalidir
/// - aksi halde Windows UIPI (User Interface Privilege Isolation) girisi sessizce
/// yutar. Bkz. README.md.
/// </summary>
public static partial class InputSimulator
{
    private const uint INPUT_KEYBOARD = 1;
    private const uint KEYEVENTF_KEYUP = 0x0002;

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public nint dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public nint dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HARDWAREINPUT
    {
        public uint uMsg;
        public ushort wParamL;
        public ushort wParamH;
    }

    // Win32 INPUT yapisi, type alanina gore MOUSEINPUT/KEYBDINPUT/HARDWAREINPUT'tan
    // BIRINI tasiyan bir union icerir. Biz sadece klavye girisi gonderdigimiz icin
    // pratikte yalnizca "ki" alanini kullaniyoruz; union'un ayni bellek adresini
    // (FieldOffset(0)) paylasmasi, native ABI'nin bekledigi yapi boyutunu (x64'te
    // toplam 40 bayt: 4 tip + 4 dolgu + 32 union) otomatik olarak dogru uretir.
    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
        [FieldOffset(0)] public HARDWAREINPUT hi;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public uint type;
        public InputUnion u;
    }

    [LibraryImport("user32.dll", SetLastError = true)]
    private static partial uint SendInput(uint nInputs, in INPUT pInputs, int cbSize);

    // Su an "buttonDown" ile basili tutulan (henuz "buttonUp" gelmemis) sanal
    // tuslar. Ayni tusun art arda iki kere "down" gonderilmesini (ör. dokunmatik
    // ekranda hizli/coklu dokunma) engellemek icindir.
    private static readonly HashSet<ushort> _heldKeys = new();
    private static readonly object _lock = new();

    /// <summary>Tusu basili tutar (buttonUp gelene kadar). Momentary (alt bant) butonlar icin.</summary>
    public static void KeyDown(ushort vk)
    {
        lock (_lock)
        {
            if (!_heldKeys.Add(vk))
            {
                return; // zaten basili - tekrar gonderme
            }
        }
        SendKeyEvent(vk, isKeyUp: false);
    }

    /// <summary>Daha once KeyDown ile basilan tusu birakir.</summary>
    public static void KeyUp(ushort vk)
    {
        lock (_lock)
        {
            _heldKeys.Remove(vk);
        }
        SendKeyEvent(vk, isKeyUp: true);
    }

    /// <summary>Kisa bir "bas-birak" (tap) - stepper (+/-), latching ve cycle butonlar icin.</summary>
    public static async Task TapAsync(ushort vk, int holdMs = 45)
    {
        SendKeyEvent(vk, isKeyUp: false);
        try
        {
            await Task.Delay(holdMs).ConfigureAwait(false);
        }
        finally
        {
            SendKeyEvent(vk, isKeyUp: true);
        }
    }

    /// <summary>Birden fazla tusu (kombinasyon, ör. Ctrl+T) AYNI ANDA basili tutar - momentary butonlar icin.</summary>
    public static void KeyDown(ushort[] vks)
    {
        foreach (var vk in vks)
        {
            KeyDown(vk);
        }
    }

    /// <summary>KeyDown(ushort[]) ile basilan kombinasyonu TERS sirayla birakir (ana tus once, modifier'lar en son).</summary>
    public static void KeyUp(ushort[] vks)
    {
        for (int i = vks.Length - 1; i >= 0; i--)
        {
            KeyUp(vks[i]);
        }
    }

    /// <summary>Kisa bir kombinasyon bas-birak (ör. Ctrl+T) - stepper, latching ve cycle butonlar icin.</summary>
    public static async Task TapAsync(ushort[] vks, int holdMs = 45)
    {
        foreach (var vk in vks)
        {
            SendKeyEvent(vk, isKeyUp: false);
        }
        try
        {
            await Task.Delay(holdMs).ConfigureAwait(false);
        }
        finally
        {
            for (int i = vks.Length - 1; i >= 0; i--)
            {
                SendKeyEvent(vks[i], isKeyUp: true);
            }
        }
    }

    private static void SendKeyEvent(ushort vk, bool isKeyUp)
    {
        var input = new INPUT
        {
            type = INPUT_KEYBOARD,
            u = new InputUnion
            {
                ki = new KEYBDINPUT
                {
                    wVk = vk,
                    wScan = 0,
                    dwFlags = isKeyUp ? KEYEVENTF_KEYUP : 0,
                    time = 0,
                    dwExtraInfo = 0,
                },
            },
        };

        uint sent = SendInput(1, in input, Marshal.SizeOf<INPUT>());
        if (sent == 0)
        {
            int error = Marshal.GetLastWin32Error();
            Console.WriteLine($"[Input] SendInput basarisiz (VK=0x{vk:X2}, Win32Error={error}). Backend yonetici olarak mi calistiriliyor?");
        }
    }
}
