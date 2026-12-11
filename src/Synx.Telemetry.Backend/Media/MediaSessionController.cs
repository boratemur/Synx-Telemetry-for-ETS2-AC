using System.Text.Json;
using Synx.Telemetry.Backend.Core;
using Synx.Telemetry.Backend.Networking;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace Synx.Telemetry.Backend.Media;

/// <summary>
/// Windows Global System Media Transport Controls (GSMTC) uzerinden GERCEK medya
/// oturumu kontrolu (play/pause/next/prev) ve GERCEK parca bilgisi (baslik/sanatci/
/// oynatma durumu). Spotify masaustu uygulamasi dahil, o an Windows'ta medya calan
/// HERHANGI bir uygulamayla calisir - OAuth/API anahtari/kimlik dogrulama GEREKMEZ,
/// cunku bu isletim sisteminin kendi "su an ne calıyor" sistemidir (ayni mekanizma,
/// Windows'un ses/medya flyout'unda gordugunuz play/pause/next kontrollerini besler).
///
/// TargetFramework net8.0-windows10.0.19041.0'a yukseltilerek elde edilir - bu bir
/// NuGet paketi DEGIL, .NET SDK'nin kendi Windows projeksiyonu (bkz. csproj yorumu).
/// Native AOT uyumlulugu bu makinede ayri bir sinama (spike) projesiyle DOGRULANDI
/// (dotnet publish -p:PublishAot=true basariyla, ek uyari olmadan tamamlandi).
///
/// GSMTC'nin kendisi VEYA belirli bir oturum her an gecersiz/erisilemez hale
/// gelebilir (uygulama kapandi, oturum degisti, vb.) - bu yuzden HER cagri try/catch
/// ile korunur; hata durumunda ozellik sessizce devre disi kalir, ana uygulama COKMEZ.
/// </summary>
public sealed class MediaSessionController
{
    // Kapak resmi icin ust sinir - GSMTC kucuk resimleri (tipik ~50-300 KB) zaten
    // beklenir, ama garip/bozuk bir saglayiciya karsi yayin kanalini tikamamak icin
    // guvenlik siniri.
    private const int MaxThumbnailBytes = 2 * 1024 * 1024;

    private readonly TelemetryWebSocketServer _server;
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _session;
    private MediaStateMessage _lastState = new();

    private MediaSessionController(TelemetryWebSocketServer server)
    {
        _server = server;
    }

    /// <summary>
    /// GSMTC oturum yoneticisine baglanmayi dener. Bu Windows surumunde/derlemesinde
    /// (ör. cok eski bir Windows 10 derlemesi) kullanilamiyorsa, devre-disi (ama
    /// COKMEYEN) bir kontrolcu doner - dispatcher/welcome-payload cagrilari sessizce
    /// no-op olur.
    /// </summary>
    public static async Task<MediaSessionController> CreateAsync(TelemetryWebSocketServer server)
    {
        var controller = new MediaSessionController(server);
        try
        {
            controller._manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            controller._manager.CurrentSessionChanged += (_, _) => controller.OnCurrentSessionChanged();
            controller.OnCurrentSessionChanged();
        }
        catch
        {
            controller._manager = null;
        }

        return controller;
    }

    private void OnCurrentSessionChanged()
    {
        DetachSessionEvents();

        try
        {
            _session = _manager?.GetCurrentSession();
        }
        catch
        {
            _session = null;
        }

        if (_session is not null)
        {
            _session.MediaPropertiesChanged += OnMediaPropertiesChanged;
            _session.PlaybackInfoChanged += OnPlaybackInfoChanged;
            _session.TimelinePropertiesChanged += OnTimelinePropertiesChanged;
        }

        _ = RefreshAndBroadcastAsync();
    }

    private void DetachSessionEvents()
    {
        if (_session is null)
        {
            return;
        }

        _session.MediaPropertiesChanged -= OnMediaPropertiesChanged;
        _session.PlaybackInfoChanged -= OnPlaybackInfoChanged;
        _session.TimelinePropertiesChanged -= OnTimelinePropertiesChanged;
    }

    private void OnMediaPropertiesChanged(GlobalSystemMediaTransportControlsSession sender, MediaPropertiesChangedEventArgs args)
        => _ = RefreshAndBroadcastAsync();

    private void OnPlaybackInfoChanged(GlobalSystemMediaTransportControlsSession sender, PlaybackInfoChangedEventArgs args)
        => _ = RefreshAndBroadcastAsync();

    private void OnTimelinePropertiesChanged(GlobalSystemMediaTransportControlsSession sender, TimelinePropertiesChangedEventArgs args)
        => _ = RefreshAndBroadcastAsync();

    private async Task RefreshAndBroadcastAsync()
    {
        var state = new MediaStateMessage();
        var session = _session;

        if (session is not null)
        {
            try
            {
                var props = await session.TryGetMediaPropertiesAsync();
                var playback = session.GetPlaybackInfo();
                var timeline = session.GetTimelineProperties();

                state.HasSession = true;
                state.IsPlaying = playback?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                state.Title = props?.Title ?? string.Empty;
                state.Artist = props?.Artist ?? string.Empty;
                state.Album = props?.AlbumTitle ?? string.Empty;
                state.SourceApp = MediaAppNameResolver.Resolve(session.SourceAppUserModelId ?? string.Empty, state.Title, state.Artist);
                state.PositionMs = (long)timeline.Position.TotalMilliseconds;
                state.DurationMs = (long)timeline.EndTime.TotalMilliseconds;
                state.ThumbnailDataUrl = await TryReadThumbnailAsync(props?.Thumbnail).ConfigureAwait(false);
            }
            catch
            {
                // Oturum bu arada ayrilmis/gecersiz hale gelmis olabilir - bos state ile devam.
            }
        }

        _lastState = state;

        byte[] json = JsonSerializer.SerializeToUtf8Bytes(state, TelemetryJsonContext.Default.MediaStateMessage);
        await _server.BroadcastAsync(json, CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>Kapak resmini (varsa) "data:&lt;mime&gt;;base64,..." biciminde okur.
    /// Saglayici resim vermiyorsa, akis bozuksa veya boyut siniri asilirsa null doner -
    /// medya bilgisi (baslik/sanatci/kontroller) resim olmadan da gonderilmeye devam eder.</summary>
    private static async Task<string?> TryReadThumbnailAsync(IRandomAccessStreamReference? thumbnailRef)
    {
        if (thumbnailRef is null)
        {
            return null;
        }

        try
        {
            using var stream = await thumbnailRef.OpenReadAsync();
            if (stream.Size == 0 || stream.Size > MaxThumbnailBytes)
            {
                return null;
            }

            var bytes = new byte[stream.Size];
            using var reader = new DataReader(stream);
            await reader.LoadAsync((uint)stream.Size);
            reader.ReadBytes(bytes);

            var mime = string.IsNullOrEmpty(stream.ContentType) ? "image/jpeg" : stream.ContentType;
            return $"data:{mime};base64,{Convert.ToBase64String(bytes)}";
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Yeni baglanan bir istemciye gonderilecek "hos geldin" medya-durumu mesaji baytlari.</summary>
    public byte[]? BuildWelcomePayload()
    {
        if (_manager is null)
        {
            return null;
        }

        return JsonSerializer.SerializeToUtf8Bytes(_lastState, TelemetryJsonContext.Default.MediaStateMessage);
    }

    public Task PlayAsync() => TryInvokeAsync(static s => s.TryPlayAsync().AsTask());
    public Task PauseAsync() => TryInvokeAsync(static s => s.TryPauseAsync().AsTask());
    public Task NextAsync() => TryInvokeAsync(static s => s.TrySkipNextAsync().AsTask());
    public Task PreviousAsync() => TryInvokeAsync(static s => s.TrySkipPreviousAsync().AsTask());

    private async Task TryInvokeAsync(Func<GlobalSystemMediaTransportControlsSession, Task> action)
    {
        var session = _session;
        if (session is null)
        {
            return;
        }

        try
        {
            await action(session).ConfigureAwait(false);
        }
        catch
        {
            // Oturum artik gecerli olmayabilir (uygulama kapandi vb.) - sessizce yoksay.
        }
    }
}
