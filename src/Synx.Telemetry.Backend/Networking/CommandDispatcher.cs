using System.Linq;
using System.Text.Json;
using Synx.Telemetry.Backend.Core;
using Synx.Telemetry.Backend.Input;
using Synx.Telemetry.Backend.Media;

namespace Synx.Telemetry.Backend.Networking;

/// <summary>
/// Istemciden (Button Box) gelen komut mesajlarini (bkz. ClientCommandMessage)
/// yorumlayip Input.InputSimulator / Input.KeybindingStore'a yonlendiren merkezi
/// dagitici. TelemetryWebSocketServer.OnMessageReceived tarafindan, bagli
/// istemcilerden gelen HER metin mesaji icin cagrilir (bkz. Program.cs wiring).
///
/// Aksiyonlar IKI kaynaktan gelebilir: ActionCatalog (derleme-zamaninda SABIT
/// katalog) veya CustomActionStore (kullanicinin calisma zamaninda olusturdugu
/// ozel butonlar) - bkz. TryResolveBand/TryResolveKeyCode, ikisini de seffafca
/// tek bir dispatch akisinda birlestirir.
/// </summary>
public sealed class CommandDispatcher
{
    private static readonly TimeSpan RepeatInitialDelay = TimeSpan.FromMilliseconds(380);
    private static readonly TimeSpan RepeatInterval = TimeSpan.FromMilliseconds(130);

    private readonly KeybindingStore _keybindings;
    private readonly CustomActionStore _customActions;
    private readonly BoxLayoutStore _boxLayout;
    private readonly BoxPageStore _boxPages;
    private readonly MediaSessionController _mediaSession;
    private readonly TelemetryWebSocketServer _server;

    // Stepper butonlari basili tutulurken tekrar-tap uretmek icin aksiyon basina
    // BIR iptal token'i - ayni aksiyon icin ayni anda sadece TEK tekrar dongusu calisir
    // (dokunmatik ekranda ayni butona ust uste "buttonDown" dusmesine karsi korumali).
    private readonly Dictionary<string, CancellationTokenSource> _repeatLoops = new();
    private readonly object _repeatLock = new();

    public CommandDispatcher(KeybindingStore keybindings, CustomActionStore customActions, BoxLayoutStore boxLayout, BoxPageStore boxPages, MediaSessionController mediaSession, TelemetryWebSocketServer server)
    {
        _keybindings = keybindings;
        _customActions = customActions;
        _boxLayout = boxLayout;
        _boxPages = boxPages;
        _mediaSession = mediaSession;
        _server = server;
    }

    /// <summary>TelemetryWebSocketServer.OnMessageReceived icin dogrudan atanabilir giris noktasi.</summary>
    public void Handle(string rawJson)
    {
        ClientCommandMessage? msg;
        try
        {
            msg = JsonSerializer.Deserialize(rawJson, TelemetryJsonContext.Default.ClientCommandMessage);
        }
        catch (JsonException)
        {
            return; // gecersiz/bozuk JSON - sessizce yoksay
        }

        if (msg is null || string.IsNullOrEmpty(msg.Type))
        {
            return;
        }

        // "saveBoxLayout" ve "savePages" istisna: frontend bu komutlar icin actionId
        // gondermez (bkz. ClientCommandMessage.ActionId) - onlarin disinda bos ActionId
        // reddedilir.
        if (msg.Type != "saveBoxLayout" && msg.Type != "savePages" && string.IsNullOrEmpty(msg.ActionId))
        {
            return;
        }

        switch (msg.Type)
        {
            case "rebind":
                HandleRebind(msg);
                break;
            case "tap":
                HandleTap(msg);
                break;
            case "buttonDown":
                HandleButtonDown(msg);
                break;
            case "buttonUp":
                HandleButtonUp(msg);
                break;
            case "saveCustomAction":
                HandleSaveCustomAction(msg);
                break;
            case "deleteCustomAction":
                HandleDeleteCustomAction(msg);
                break;
            case "setActionVisible":
                HandleSetActionVisible(msg);
                break;
            case "saveBoxLayout":
                HandleSaveBoxLayout(msg);
                break;
            case "savePages":
                HandleSavePages(msg);
                break;
            case "mediaPlay":
                _ = _mediaSession.PlayAsync();
                break;
            case "mediaPause":
                _ = _mediaSession.PauseAsync();
                break;
            case "mediaNext":
                _ = _mediaSession.NextAsync();
                break;
            case "mediaPrev":
                _ = _mediaSession.PreviousAsync();
                break;
        }
    }

    /// <summary>Yeni baglanan bir istemciye gonderilecek "hos geldin" tus-atama mesaji baytlari.</summary>
    public byte[] BuildWelcomePayload()
    {
        var message = new KeybindingSyncMessage { Bindings = _keybindings.Snapshot() };
        return JsonSerializer.SerializeToUtf8Bytes(message, TelemetryJsonContext.Default.KeybindingSyncMessage);
    }

    /// <summary>Yeni baglanan bir istemciye gonderilecek "hos geldin" ozel-buton mesaji baytlari.</summary>
    public byte[] BuildCustomActionsWelcomePayload()
    {
        var message = new CustomActionsSyncMessage { Actions = _customActions.Snapshot() };
        return JsonSerializer.SerializeToUtf8Bytes(message, TelemetryJsonContext.Default.CustomActionsSyncMessage);
    }

    /// <summary>Yeni baglanan bir istemciye gonderilecek "hos geldin" Button Box
    /// goruntuleme-tercihi (etiket/gizleme) mesaji baytlari.</summary>
    public byte[] BuildBoxLayoutWelcomePayload()
    {
        var snapshot = _boxLayout.Snapshot();
        var message = new BoxLayoutSyncMessage { Labels = snapshot.Labels, Hidden = snapshot.Hidden };
        return JsonSerializer.SerializeToUtf8Bytes(message, TelemetryJsonContext.Default.BoxLayoutSyncMessage);
    }

    /// <summary>Yeni baglanan bir istemciye gonderilecek "hos geldin" kullanici-Button-Box-sayfalari mesaji baytlari.</summary>
    public byte[] BuildBoxPagesWelcomePayload()
    {
        var message = new BoxPagesSyncMessage { Pages = _boxPages.Snapshot() };
        return JsonSerializer.SerializeToUtf8Bytes(message, TelemetryJsonContext.Default.BoxPagesSyncMessage);
    }

    private void HandleRebind(ClientCommandMessage msg)
    {
        if (string.IsNullOrEmpty(msg.KeyCode))
        {
            return;
        }

        if (_keybindings.Set(msg.ActionId, msg.KeyCode))
        {
            BroadcastKeybindings();
            return;
        }

        // ActionCatalog'da yok - kullanicinin ozel butonlerinden biri olabilir.
        if (_customActions.SetKeyCode(msg.ActionId, msg.KeyCode))
        {
            BroadcastCustomActions();
        }
    }

    private void HandleSaveCustomAction(ClientCommandMessage msg)
    {
        if (string.IsNullOrEmpty(msg.Sim) || string.IsNullOrEmpty(msg.Band) || string.IsNullOrEmpty(msg.KeyCode))
        {
            return;
        }

        // Ozel butonlar ActionCatalog'daki SABIT Id'lerle CAKISMASIN.
        if (ActionCatalog.TryGet(msg.ActionId, out _))
        {
            return;
        }

        // "saveCustomAction" hem YENI buton olusturma hem de var olan bir ozel
        // butonu yeniden adlandirma/tus degistirme icin kullanilir (upsert) -
        // bkz. CustomActionStore.Set (ayni Id'yi verirseniz uzerine yazar).
        if (_customActions.Set(msg.ActionId, msg.Sim, msg.Band, msg.Label ?? msg.ActionId, msg.KeyCode, msg.Pair, msg.Steps, msg.HoldMs))
        {
            BroadcastCustomActions();
        }
    }

    private void HandleDeleteCustomAction(ClientCommandMessage msg)
    {
        if (_customActions.Remove(msg.ActionId))
        {
            _boxLayout.Remove(msg.ActionId);
            BroadcastCustomActions();
            BroadcastBoxLayout();
        }
    }

    private void HandleSetActionVisible(ClientCommandMessage msg)
    {
        if (!msg.Visible.HasValue)
        {
            return;
        }

        _boxLayout.SetHidden(msg.ActionId, !msg.Visible.Value);
        BroadcastBoxLayout();
    }

    private void HandleSaveBoxLayout(ClientCommandMessage msg)
    {
        if (string.IsNullOrEmpty(msg.Sim))
        {
            return;
        }

        // Bu sim'e ait TUM aksiyonlarin (katalog + ozel) gizli/gorunur durumunu,
        // istemcinin o an bildigi TAM kumeye gore tek yazimda senkronize et.
        var simActionIds = ActionCatalog.All
            .Where(a => a.Sim == msg.Sim)
            .Select(a => a.Id)
            .Concat(_customActions.Snapshot().Where(kv => kv.Value.Sim == msg.Sim).Select(kv => kv.Key));
        _boxLayout.ApplySimHidden(simActionIds, new HashSet<string>(msg.Hidden ?? new List<string>(), StringComparer.Ordinal));

        if (msg.Labels is not null)
        {
            foreach (var (actionId, label) in msg.Labels)
            {
                _boxLayout.SetLabel(actionId, label);
            }
        }

        BroadcastBoxLayout();

        // Ozel butonlarin kendisi icin "saveCustomAction" ile zaten tek tek senkronize
        // edilmis olmasi gerekir - bu, o senkronizasyonun kacirilmasina karsi bir
        // yedekleme/dogrulama gecisidir (idempotent upsert).
        if (msg.Custom is { Count: > 0 })
        {
            var changed = false;
            foreach (var entry in msg.Custom)
            {
                if (string.IsNullOrEmpty(entry.Band) || string.IsNullOrEmpty(entry.KeyCode) || ActionCatalog.TryGet(entry.ActionId, out _))
                {
                    continue;
                }
                if (_customActions.Set(entry.ActionId, msg.Sim, entry.Band, entry.Label, entry.KeyCode, entry.Pair, entry.Steps, entry.HoldMs))
                {
                    changed = true;
                }
            }
            if (changed)
            {
                BroadcastCustomActions();
            }
        }
    }

    private void HandleSavePages(ClientCommandMessage msg)
    {
        if (string.IsNullOrEmpty(msg.Sim))
        {
            return;
        }

        _boxPages.ReplaceForSim(msg.Sim, msg.Pages ?? new List<BoxPageRecord>());
        BroadcastBoxPages();
    }

    private void HandleTap(ClientCommandMessage msg)
    {
        if (!TryResolveKeyCode(msg.ActionId, out var keyCode))
        {
            return;
        }

        if (!VirtualKeyCodes.TryGetVks(keyCode, out var vks))
        {
            return;
        }

        _ = InputSimulator.TapAsync(vks);
    }

    private void HandleButtonDown(ClientCommandMessage msg)
    {
        if (!TryResolveBand(msg.ActionId, out var band))
        {
            return;
        }

        if (!TryResolveKeyCode(msg.ActionId, out var keyCode))
        {
            return;
        }

        if (!VirtualKeyCodes.TryGetVks(keyCode, out var vks))
        {
            return;
        }

        if (band == ActionBand.Stepper)
        {
            StartRepeatLoop(msg.ActionId, vks);
        }
        else
        {
            // Momentary (alt bant): fiziksel tusu (veya kombinasyonu) basili tut, "buttonUp" gelmeden birakma.
            InputSimulator.KeyDown(vks);
        }
    }

    private void HandleButtonUp(ClientCommandMessage msg)
    {
        if (!TryResolveBand(msg.ActionId, out var band))
        {
            return;
        }

        if (band == ActionBand.Stepper)
        {
            StopRepeatLoop(msg.ActionId);
            return;
        }

        if (TryResolveKeyCode(msg.ActionId, out var keyCode) && VirtualKeyCodes.TryGetVks(keyCode, out var vks))
        {
            InputSimulator.KeyUp(vks);
        }
    }

    /// <summary>Once ActionCatalog'a, bulunamazsa kullanicinin ozel butonlarina bakar.</summary>
    private bool TryResolveBand(string actionId, out ActionBand band)
    {
        if (ActionCatalog.TryGet(actionId, out var def))
        {
            band = def.Band;
            return true;
        }

        if (_customActions.TryGet(actionId, out var custom))
        {
            band = custom.Band switch
            {
                "momentary" => ActionBand.Momentary,
                "stepper" => ActionBand.Stepper,
                "cycle" => ActionBand.Cycle,
                _ => ActionBand.Latching,
            };
            return true;
        }

        band = default;
        return false;
    }

    /// <summary>Once ActionCatalog+KeybindingStore'a, bulunamazsa ozel butonun kendi tusuna bakar.</summary>
    private bool TryResolveKeyCode(string actionId, out string keyCode)
    {
        if (ActionCatalog.TryGet(actionId, out _))
        {
            keyCode = _keybindings.Get(actionId);
            return true;
        }

        if (_customActions.TryGet(actionId, out var custom))
        {
            keyCode = custom.KeyCode;
            return true;
        }

        keyCode = string.Empty;
        return false;
    }

    private void StartRepeatLoop(string actionId, ushort[] vks)
    {
        lock (_repeatLock)
        {
            if (_repeatLoops.ContainsKey(actionId))
            {
                return; // zaten calisiyor
            }

            var cts = new CancellationTokenSource();
            _repeatLoops[actionId] = cts;
            _ = RepeatLoopAsync(vks, cts.Token);
        }
    }

    private void StopRepeatLoop(string actionId)
    {
        lock (_repeatLock)
        {
            if (_repeatLoops.Remove(actionId, out var cts))
            {
                cts.Cancel();
                cts.Dispose();
            }
        }
    }

    private static async Task RepeatLoopAsync(ushort[] vks, CancellationToken ct)
    {
        // Ilk basisi hemen gonder, sonra kisa bir baslangic gecikmesi + basili
        // tutuldukca duzenli araliklarla tekrar (klasik "basili tutunca hizlanan
        // stepper" davranisi).
        await InputSimulator.TapAsync(vks).ConfigureAwait(false);

        try
        {
            await Task.Delay(RepeatInitialDelay, ct).ConfigureAwait(false);
            while (!ct.IsCancellationRequested)
            {
                await InputSimulator.TapAsync(vks).ConfigureAwait(false);
                await Task.Delay(RepeatInterval, ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // "buttonUp" geldi (StopRepeatLoop iptal etti) - normal cikis.
        }
    }

    private void BroadcastKeybindings()
    {
        var message = new KeybindingSyncMessage { Bindings = _keybindings.Snapshot() };
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(message, TelemetryJsonContext.Default.KeybindingSyncMessage);
        _ = _server.BroadcastAsync(json, CancellationToken.None);
    }

    private void BroadcastCustomActions()
    {
        var message = new CustomActionsSyncMessage { Actions = _customActions.Snapshot() };
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(message, TelemetryJsonContext.Default.CustomActionsSyncMessage);
        _ = _server.BroadcastAsync(json, CancellationToken.None);
    }

    private void BroadcastBoxPages()
    {
        var message = new BoxPagesSyncMessage { Pages = _boxPages.Snapshot() };
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(message, TelemetryJsonContext.Default.BoxPagesSyncMessage);
        _ = _server.BroadcastAsync(json, CancellationToken.None);
    }

    private void BroadcastBoxLayout()
    {
        var snapshot = _boxLayout.Snapshot();
        var message = new BoxLayoutSyncMessage { Labels = snapshot.Labels, Hidden = snapshot.Hidden };
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(message, TelemetryJsonContext.Default.BoxLayoutSyncMessage);
        _ = _server.BroadcastAsync(json, CancellationToken.None);
    }
}
