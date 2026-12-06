using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Golether.Core.Data.Enums;
using Golether.Core.Identity;
using Golether.Localization;
using Golether.Media.Conference.GStreamer.Native;
using Golether.Media.Conference.GStreamer.Pipelines;

namespace Golether.Media.Conference.GStreamer;

/// <summary>
/// <see cref="IConferenceMedia"/> with GStreamer WebRTC.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Video capture: camera → 640×360@15 → preview (BGRA) and one VP8 encoder shared by all peers; a second,
/// economy encoder (320×180@10) runs only while a participant with a weak connection needs it.</item>
/// <item>Audio capture: microphone → echo cancellation and noise suppression (<c>webrtcdsp</c>) → one Opus encoder.</item>
/// <item>One pipeline with <c>webrtcbin</c> per remote participant (at most four).</item>
/// <item>Echo reference: what the loudspeakers play, the film included, is captured back from the output and passes
/// <c>webrtcechoprobe</c>, the reference of the echo canceller.</item>
/// <item>Playback: the voices of all peers are mixed before reaching the speakers; where the output cannot be
/// captured, they pass the probe themselves.</item>
/// </list>
/// </remarks>
public sealed class GStreamerConferenceMedia : IConferenceMedia, IPeerHost
{
    /// <summary>
    /// The number of remote voices the mixer accepts.
    /// </summary>
    public const int MAX_REMOTE_PEERS = 4;

    /// <summary>
    /// How many times in a row a microphone that stopped by itself is restarted.
    /// </summary>
    private const int MAX_MICROPHONE_RESTARTS = 3;

    /// <summary>
    /// The pause before a failed microphone is started again.
    /// </summary>
    private static readonly TimeSpan _microphoneRestartDelay = TimeSpan.FromSeconds(1);

    /// <summary>
    /// How long a microphone with echo cancellation must have worked for the canceller not to be blamed when it stops:
    /// a canceller that cannot agree on a format fails at once.
    /// </summary>
    private static readonly TimeSpan _microphoneSettled = TimeSpan.FromSeconds(10);

    /// <summary>
    /// How many times in a row the sound output (or its echo reference) that stopped by itself is started again before
    /// the user is told (or the voices become the only reference).
    /// </summary>
    private const int MAX_PLAYBACK_RESTARTS = 3;

    /// <summary>
    /// The pause before a stopped sound output or echo reference is started again: a device being switched
    /// (headphones plugged in or out) needs a moment before the system offers the new one.
    /// </summary>
    private static readonly TimeSpan _playbackRestartDelay = TimeSpan.FromSeconds(1);

    /// <summary>
    /// How long the sound output or the echo reference must have run for its next stop to count as a new failure, not
    /// one of a series.
    /// </summary>
    private static readonly TimeSpan _playbackSettled = TimeSpan.FromSeconds(30);

    /// <summary>
    /// How often the camera and the microphone are checked for giving nothing.
    /// </summary>
    private static readonly TimeSpan _stallCheckInterval = TimeSpan.FromSeconds(2);

    /// <summary>
    /// The last state of the connection with each participant that was reported, so each change is reported once.
    /// </summary>
    private readonly Dictionary<PeerId, MediaLinkState> _links = [];

    /// <summary>
    /// When the camera last gave a frame, or its pipeline started (a timestamp of <see cref="TimeProvider.System"/>).
    /// </summary>
    private long _videoAlive;

    /// <summary>
    /// When the microphone last gave sound, or its pipeline started (a timestamp of <see cref="TimeProvider.System"/>).
    /// </summary>
    private long _audioAlive;

    /// <summary>
    /// When the microphone pipeline was last started (a timestamp of <see cref="TimeProvider.System"/>).
    /// </summary>
    private long _audioStarted;

    /// <summary>
    /// Whether the running microphone pipeline cancels the echo, so a stall restarts it the way an error would.
    /// </summary>
    private bool _audioEchoCancellation;

    /// <summary>
    /// How many times in a row the sound output was started again.
    /// </summary>
    private int _playbackRestarts;

    /// <summary>
    /// When the running sound output started (a timestamp of <see cref="TimeProvider.System"/>).
    /// </summary>
    private long _playbackStarted;

    /// <summary>
    /// Checks the camera and the microphone for giving nothing, or <see langword="null"/> when that is not checked.
    /// </summary>
    private readonly Timer? _stallTimer;

    /// <summary>
    /// The options.
    /// </summary>
    private readonly GStreamerConferenceOptions _options;

    /// <summary>
    /// The capture and playback elements of the platform.
    /// </summary>
    private readonly IPipelineSources _sources;

    /// <summary>
    /// The logger.
    /// </summary>
    private readonly ILogger _logger;

    /// <summary>
    /// The peers.
    /// </summary>
    private readonly ConcurrentDictionary<PeerId, WebRtcPeer> _peers = new();

    /// <summary>
    /// The voice volumes of participants that differ from 1.
    /// </summary>
    private readonly ConcurrentDictionary<PeerId, double> _voiceVolumes = new();

    /// <summary>
    /// Guards pipeline creation and slot assignment.
    /// </summary>
    private readonly Lock _gate = new();

    /// <summary>
    /// The handle passed to native callbacks.
    /// </summary>
    private readonly GCHandle _self;

    /// <summary>
    /// The video capture pipeline.
    /// </summary>
    private GstPipeline? _videoCapture;

    /// <summary>
    /// The audio capture pipeline.
    /// </summary>
    private GstPipeline? _audioCapture;

    /// <summary>
    /// The playback pipeline.
    /// </summary>
    private GstPipeline? _playback;

    /// <summary>
    /// The pipeline that captures what the loudspeakers play for the echo canceller, or <see langword="null"/>.
    /// </summary>
    private GstPipeline? _echoReference;

    /// <summary>
    /// The automatic restarts of the echo reference since capture was started. Guarded by <see cref="_gate"/>.
    /// </summary>
    private int _echoReferenceRestarts;

    /// <summary>
    /// The timestamp at which the echo reference was last started (<see cref="TimeProvider.System"/>).
    /// </summary>
    private long _echoReferenceStarted;

    /// <summary>
    /// Whether the microphone is muted.
    /// </summary>
    private volatile bool _microphoneMuted;

    /// <summary>
    /// Whether the camera is off.
    /// </summary>
    private volatile bool _cameraOff;

    /// <summary>
    /// The camera chosen for capture, or <see langword="null"/> for the default one.
    /// </summary>
    private CaptureDevice? _camera;

    /// <summary>
    /// The microphone chosen for capture, or <see langword="null"/> for the default one.
    /// </summary>
    private CaptureDevice? _microphone;

    /// <summary>
    /// Whether capture has been started and not stopped.
    /// </summary>
    private bool _captureRequested;

    /// <summary>
    /// The moment of the system clock from which the playback and the microphone pipelines count time, so that
    /// the echo canceller can compare their timestamps.
    /// </summary>
    private readonly ulong _audioOrigin;

    /// <summary>
    /// The automatic restarts of the microphone since it was last started on request. Guarded by <see cref="_gate"/>.
    /// </summary>
    private int _microphoneRestarts;

    /// <summary>
    /// The TURN relay for new connections, or <see langword="null"/>.
    /// </summary>
    private volatile string? _turnServer;

    /// <summary>
    /// The STUN server set for new connections, or <see langword="null"/> for <see cref="GStreamerConferenceOptions.StunServer"/>.
    /// </summary>
    private volatile string? _stunServer;

    /// <summary>
    /// Tells who is speaking.
    /// </summary>
    private readonly VoiceActivityDetector _voices = new();

    /// <summary>
    /// The moment the voice detector counts its time from.
    /// </summary>
    private readonly long _start = TimeProvider.System.GetTimestamp();

    /// <summary>
    /// Ends the speaking state of silent participants.
    /// </summary>
    private readonly Timer _voiceTimer;

    /// <summary>
    /// Chooses the camera stream of each participant.
    /// </summary>
    private readonly Timer? _qualityTimer;

    /// <summary>
    /// Whether a quality update runs.
    /// </summary>
    private int _qualityBusy;

    /// <summary>
    /// The shortest time between two key frames made on request in one camera stream. A key frame is several times
    /// larger than the others: on a weak connection the requests of every participant at every loss would fill it
    /// with key frames and lose more.
    /// </summary>
    private static readonly TimeSpan _keyFrameInterval = TimeSpan.FromMilliseconds(500);

    /// <summary>
    /// When a key frame was last requested from the encoder of each camera stream, by <see cref="VideoQuality"/>
    /// (a timestamp of <see cref="TimeProvider.System"/>, zero before the first one).
    /// </summary>
    private readonly long[] _keyFrameRequested = new long[2];

    /// <summary>
    /// Key frames the encoders were asked for on request of the participants.
    /// </summary>
    private long _keyFramesForced;

    /// <summary>
    /// Initializes a new instance of the <see cref="GStreamerConferenceMedia"/> class.
    /// </summary>
    /// <param name="options">The options.</param>
    /// <param name="logger">The logger.</param>
    public GStreamerConferenceMedia(GStreamerConferenceOptions options, ILogger<GStreamerConferenceMedia>? logger = null)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _sources = PipelineSources.ForCurrentPlatform(options.UseTestSources);
        _logger = logger ?? NullLogger<GStreamerConferenceMedia>.Instance;
        _self = GCHandle.Alloc(this);
        _voiceTimer = new Timer(_ => ExpireVoices(), null, TimeSpan.FromMilliseconds(150), TimeSpan.FromMilliseconds(150));
        if (options.QualityInterval > TimeSpan.Zero)
        {
            _qualityTimer = new Timer(_ => UpdateVideoQuality(), null, options.QualityInterval, options.QualityInterval);
        }

        if (options.CaptureStallTimeout > TimeSpan.Zero)
        {
            _stallTimer = new Timer(_ => CheckCaptureStalls(), null, _stallCheckInterval, _stallCheckInterval);
        }

        IsAvailable = GstRuntime.TryInitialize(options.BundleRoot, options.RegistryFile, out var error);
        _audioOrigin = IsAvailable ? GstPipeline.SystemTime() : 0;
        UnavailableReason = error;
        if (IsAvailable)
        {
            _logger.LogInformation("{Version} is ready", GstRuntime.Version);
        }
    }

    /// <inheritdoc />
    public event EventHandler<ParticipantVideoFrame>? VideoFrameReceived;

    /// <inheritdoc />
    public event EventHandler<ConferenceSignal>? SignalReady;

    /// <inheritdoc />
    public event EventHandler? MuteChanged;

    /// <inheritdoc />
    public event EventHandler? MicrophoneFailed;

    /// <inheritdoc />
    public event EventHandler? CameraFailed;

    /// <inheritdoc />
    public event EventHandler? PlaybackFailed;

    /// <inheritdoc />
    public event EventHandler<MediaLinkChange>? MediaLinkChanged;

    /// <inheritdoc />
    public event EventHandler<VideoQualityChange>? VideoQualityChanged;

    /// <inheritdoc />
    public event EventHandler<MediaPathSample>? MediaPathMeasured;

    /// <inheritdoc />
    public event EventHandler<SpeakingChange>? SpeakingChanged;

    /// <inheritdoc />
    public event PeerDataHandler? DataReceived;

    /// <inheritdoc />
    public IReadOnlyCollection<PeerId> DataPeers => _peers.Where(p => p.Value.IsDataReady).Select(p => p.Key).ToArray();

    /// <inheritdoc />
    public bool TrySendData(PeerId peer, ReadOnlySpan<byte> message)
        => _peers.TryGetValue(peer, out var connection) && connection.TrySendData(message);

    /// <inheritdoc />
    void IPeerHost.DeliverData(PeerId peer, ReadOnlySpan<byte> message) => DataReceived?.Invoke(this, peer, message);

    /// <inheritdoc />
    public void SetVoiceVolume(PeerId peer, double volume)
    {
        var clamped = PcmGain.Clamp(volume);
        if (clamped == 1)
        {
            _voiceVolumes.TryRemove(peer, out _);
        }
        else
        {
            _voiceVolumes[peer] = clamped;
        }
    }

    /// <inheritdoc />
    public void SetRelay(string? turnServer)
    {
        if (turnServer is not null && !turnServer.StartsWith("turn://", StringComparison.Ordinal) && !turnServer.StartsWith("turns://", StringComparison.Ordinal))
        {
            throw new ArgumentException("The relay must be a turn:// or turns:// address.", nameof(turnServer));
        }

        _turnServer = turnServer;
    }

    /// <inheritdoc />
    public void SetStunServer(string? stunServer)
    {
        if (stunServer is not null && !stunServer.StartsWith("stun://", StringComparison.Ordinal))
        {
            throw new ArgumentException("The STUN server must be a stun:// address.", nameof(stunServer));
        }

        _stunServer = stunServer;
    }

    /// <inheritdoc />
    public bool MicrophoneMuted => _microphoneMuted;

    /// <inheritdoc />
    public bool CameraOff => _cameraOff;

    /// <inheritdoc />
    public bool IsAvailable { get; }

    /// <inheritdoc />
    public string? UnavailableReason { get; private set; }

    /// <summary>
    /// Gets the number of connected peers.
    /// </summary>
    public int PeerCount => _peers.Count;

    /// <inheritdoc />
    public IReadOnlyList<ConferencePeerDiagnostics> GetPeerDiagnostics()
        => [.. _peers.Values.Select(peer => peer.Describe())];

    /// <inheritdoc />
    public unsafe IReadOnlyList<CaptureDevice> GetDevices()
    {
        if (!IsAvailable)
        {
            return [];
        }

        var monitor = Gst.DeviceMonitorNew();
        try
        {
            Gst.DeviceMonitorAddFilter(monitor, "Video/Source", 0);
            Gst.DeviceMonitorAddFilter(monitor, "Audio/Source", 0);
            var list = Gst.DeviceMonitorGetDevices(monitor);
            var result = new List<CaptureDevice>();
            for (var node = list; node != null; node = (GList*)node->Next)
            {
                var device = node->Data;
                var name = Gst.TakeString(Gst.DeviceGetDisplayName(device));
                var properties = Gst.DeviceGetProperties(device);
                var api = properties == 0 ? string.Empty : ReadProperty(properties, "device.api");
                var kind = api switch
                {
                    "mediafoundation" or "v4l2" or "avf" or "libcamera" => CaptureDeviceKind.Camera,
                    _ => CaptureDeviceKind.Microphone,
                };
                var id = properties == 0 ? string.Empty
                    : kind == CaptureDeviceKind.Camera ? FirstProperty(properties, "device.path", "api.v4l2.path", "avf.unique_id")
                    : FirstProperty(properties, "device.id", "node.name", "device.strid");
                if (properties != 0)
                {
                    Gst.StructureFree(properties);
                }

                if (id.Length > 0)
                {
                    result.Add(new CaptureDevice(id, name, kind));
                }

                Gst.GstObjectUnref(device);
            }

            Gst.ListFree(list);
            return result;
        }
        finally
        {
            Gst.GstObjectUnref(monitor);
        }
    }

    /// <inheritdoc />
    public Task StartCaptureAsync(CaptureDevice? camera, CaptureDevice? microphone, CancellationToken cancellationToken)
    {
        EnsureAvailable();
        return Task.Run(() =>
        {
            lock (_gate)
            {
                var keepsMicrophone = _audioCapture is not null && Equals(_microphone, microphone);
                _camera = camera;
                _microphone = microphone;
                _captureRequested = true;

                // The echo reference, or the playback without it, owns the probe the canceller of the microphone looks
                // up on start.
                if (_options.EnablePlayback && _playback is null)
                {
                    _playbackRestarts = 0;
                    _echoReferenceRestarts = 0;
                    _echoReference ??= TryStartEchoReference();
                    _playback = TryStartPlayback();
                    keepsMicrophone = keepsMicrophone && _playback is null;
                }

                RestartVideo();

                // A phone asks again on every turn of the screen, for the sake of the camera: the voice must not break.
                if (!keepsMicrophone)
                {
                    RestartAudio();
                }

                if (_videoCapture is null && _audioCapture is null && !_cameraOff && !_microphoneMuted)
                {
                    UnavailableReason = Texts.Get("Conference.DevicesUnavailable");
                }
            }
        }, cancellationToken);
    }

    /// <inheritdoc />
    /// <remarks>
    /// A camera that is off and a muted microphone are released, not only silenced: the device stops (and its
    /// indicator goes out) until it is switched on again.
    /// </remarks>
    public void SetMuted(bool microphoneMuted, bool cameraOff)
    {
        var cameraChanged = _cameraOff != cameraOff;
        var microphoneChanged = _microphoneMuted != microphoneMuted;
        _microphoneMuted = microphoneMuted;
        _cameraOff = cameraOff;
        if (cameraChanged || microphoneChanged)
        {
            MuteChanged?.Invoke(this, EventArgs.Empty);
        }

        if (!IsAvailable || !(cameraChanged || microphoneChanged))
        {
            return;
        }

        _ = Task.Run(() =>
        {
            lock (_gate)
            {
                if (!_captureRequested)
                {
                    return;
                }

                if (cameraChanged)
                {
                    RestartVideo();
                }

                if (microphoneChanged)
                {
                    RestartAudio();
                }
            }
        });
    }

    /// <summary>
    /// Recreates the camera pipeline for the current device, or only stops it while the camera is off. Call under
    /// <see cref="_gate"/>.
    /// </summary>
    private void RestartVideo()
    {
        _videoCapture?.Dispose();
        _videoCapture = _cameraOff ? null : TryStart("camera", PipelineDescriptions.VideoCapture(_sources, _camera ?? _options.DefaultCamera?.Invoke(), _options.VideoBitrate, _options.LowVideoBitrate), pipeline =>
        {
            Connect(pipeline.Element("preview"), Callbacks.Preview);
            Connect(pipeline.Element("venc"), Callbacks.EncodedVideo);
            Connect(pipeline.Element("venclow"), Callbacks.EncodedVideoLow);
            SetEconomyEncoder(pipeline, _peers.Values.Any(p => p.VideoQuality == VideoQuality.Low));
            pipeline.Failed += (_, _) => OnCameraFailed(pipeline);
        });
        Interlocked.Exchange(ref _videoAlive, TimeProvider.System.GetTimestamp());

        if (_videoCapture is null && !_cameraOff)
        {
            _ = Task.Run(() => CameraFailed?.Invoke(this, EventArgs.Empty));
        }
    }

    /// <summary>
    /// Lets go of a camera pipeline that stopped by itself and reports it.
    /// </summary>
    /// <param name="failed">The pipeline that failed.</param>
    private void OnCameraFailed(GstPipeline failed)
        => _ = Task.Run(() =>
        {
            lock (_gate)
            {
                // The pipeline is still the current one: a turn of the screen replaces it all the time.
                if (!ReferenceEquals(_videoCapture, failed))
                {
                    return;
                }

                _logger.LogWarning("The camera stopped");
                failed.Dispose();
                _videoCapture = null;
            }

            CameraFailed?.Invoke(this, EventArgs.Empty);
        });

    /// <summary>
    /// Recreates the microphone pipeline for the current device, or only stops it while the microphone is muted.
    /// Call under <see cref="_gate"/>.
    /// </summary>
    private void RestartAudio()
    {
        _microphoneRestarts = 0;
        StartAudio(echoCancellation: _echoReference is not null || _playback is not null);
    }

    /// <summary>
    /// Replaces the microphone pipeline, falling back to one without echo cancellation. Call under <see cref="_gate"/>.
    /// </summary>
    /// <param name="echoCancellation">Whether to try echo cancellation first.</param>
    private void StartAudio(bool echoCancellation)
    {
        _audioCapture?.Dispose();
        _audioCapture = null;
        if (_microphoneMuted)
        {
            return;
        }

        if (echoCancellation)
        {
            _audioCapture = TryStartMicrophone(echoCancellation: true);
        }

        _audioEchoCancellation = _audioCapture is not null;
        _audioCapture ??= TryStartMicrophone(echoCancellation: false);
        var now = TimeProvider.System.GetTimestamp();
        Interlocked.Exchange(ref _audioAlive, now);
        Interlocked.Exchange(ref _audioStarted, now);
    }

    /// <summary>
    /// Starts the pipeline that plays the voices of the others and reports its own failure. Call under
    /// <see cref="_gate"/>.
    /// </summary>
    /// <returns>The pipeline, or <see langword="null"/> when it could not start.</returns>
    private GstPipeline? TryStartPlayback()
    {
        var playback = TryStart("playback", PipelineDescriptions.Playback(_sources, MAX_REMOTE_PEERS, echoProbe: _echoReference is null), pipeline =>
        {
            pipeline.UseTimeline(_audioOrigin);
            pipeline.Failed += (_, _) => OnPlaybackFailed(pipeline);
        });
        _playbackStarted = TimeProvider.System.GetTimestamp();
        return playback;
    }

    /// <summary>
    /// Starts the sound output again after it stopped by itself (most often the device was switched), and tells the
    /// user when it does not come back: otherwise the voices of the others would go silent for the rest of the
    /// session without a word.
    /// </summary>
    /// <param name="failed">The pipeline that failed.</param>
    private void OnPlaybackFailed(GstPipeline failed)
        => _ = Task.Run(async () =>
        {
            lock (_gate)
            {
                if (!_captureRequested || !ReferenceEquals(_playback, failed))
                {
                    return;
                }

                // A sound output that played for a while and then stopped starts a new series of attempts.
                if (TimeProvider.System.GetElapsedTime(_playbackStarted) >= _playbackSettled)
                {
                    _playbackRestarts = 0;
                }

                failed.Dispose();
                _playback = null;
            }

            while (true)
            {
                await Task.Delay(_playbackRestartDelay).ConfigureAwait(false);
                lock (_gate)
                {
                    if (!_captureRequested || _playback is not null)
                    {
                        return;
                    }

                    if (_playbackRestarts >= MAX_PLAYBACK_RESTARTS)
                    {
                        _logger.LogWarning("The sound output keeps failing; the voices of the others are not played");

                        // Without the echo reference the canceller has nothing to listen to now and is dropped with it.
                        if (_echoReference is null)
                        {
                            RestartAudio();
                        }

                        break;
                    }

                    _playbackRestarts++;
                    _logger.LogWarning("The sound output stopped; starting it again ({Attempt} of {Limit})", _playbackRestarts, MAX_PLAYBACK_RESTARTS);
                    _playback = TryStartPlayback();
                    if (_playback is not null)
                    {
                        // The echo canceller of the microphone finds the probe of the sound output when it starts;
                        // the probe of the echo reference did not go anywhere.
                        if (_echoReference is null)
                        {
                            RestartAudio();
                        }

                        return;
                    }
                }
            }

            PlaybackFailed?.Invoke(this, EventArgs.Empty);
        });

    /// <summary>
    /// Starts the pipeline that captures what the loudspeakers play for the echo canceller. Call under
    /// <see cref="_gate"/>.
    /// </summary>
    /// <returns>The pipeline, or <see langword="null"/> when the platform has none or it could not start.</returns>
    private GstPipeline? TryStartEchoReference()
    {
        if (PipelineDescriptions.EchoReference(_sources) is not { } description)
        {
            return null;
        }

        var reference = TryStart("echo reference", description, pipeline =>
        {
            // The canceller compares the timestamps of what was heard and what was recorded.
            pipeline.UseTimeline(_audioOrigin);
            pipeline.Failed += (_, _) => OnEchoReferenceFailed(pipeline);
        });
        _echoReferenceStarted = TimeProvider.System.GetTimestamp();

        return reference;
    }

    /// <summary>
    /// Starts the echo reference again after it stopped by itself (most often the output device was switched), and
    /// falls back to the voices as the only reference when it does not come back: the film then reaches the others
    /// again, but nothing else breaks.
    /// </summary>
    /// <param name="failed">The pipeline that failed.</param>
    private void OnEchoReferenceFailed(GstPipeline failed)
        => _ = Task.Run(async () =>
        {
            lock (_gate)
            {
                if (!_captureRequested || !ReferenceEquals(_echoReference, failed))
                {
                    return;
                }

                // A reference that worked for a while and then stopped starts a new series of attempts.
                if (TimeProvider.System.GetElapsedTime(_echoReferenceStarted) >= _playbackSettled)
                {
                    _echoReferenceRestarts = 0;
                }

                failed.Dispose();
                _echoReference = null;
            }

            await Task.Delay(_playbackRestartDelay).ConfigureAwait(false);

            lock (_gate)
            {
                if (!_captureRequested || _echoReference is not null)
                {
                    return;
                }

                if (_echoReferenceRestarts < MAX_PLAYBACK_RESTARTS)
                {
                    _echoReferenceRestarts++;
                    _logger.LogWarning("The echo reference stopped; starting it again ({Attempt} of {Limit})", _echoReferenceRestarts, MAX_PLAYBACK_RESTARTS);
                    _echoReference = TryStartEchoReference();
                }

                if (_echoReference is null && _playback is not null)
                {
                    // The voices become the reference again: the sound output carries the probe.
                    _logger.LogWarning("The sound of the loudspeakers cannot be captured; only the voices are taken out of the microphone");
                    _playback.Dispose();
                    _playback = TryStartPlayback();
                }

                // The canceller of the microphone finds the new probe only when it starts.
                RestartAudio();
            }
        });

    /// <summary>
    /// Treats a camera or a microphone that gave nothing for <see cref="GStreamerConferenceOptions.CaptureStallTimeout"/>
    /// as failed: another application took the device, or its driver hung, and no error came.
    /// </summary>
    internal void CheckCaptureStalls()
    {
        var timeout = _options.CaptureStallTimeout;
        if (timeout <= TimeSpan.Zero)
        {
            return;
        }

        lock (_gate)
        {
            var now = TimeProvider.System.GetTimestamp();
            if (_videoCapture is { } video && !_cameraOff && TimeProvider.System.GetElapsedTime(Interlocked.Read(ref _videoAlive), now) >= timeout)
            {
                _logger.LogWarning("The camera gave no frame for {Seconds:0} s", timeout.TotalSeconds);
                Interlocked.Exchange(ref _videoAlive, now);
                OnCameraFailed(video);
            }

            if (_audioCapture is { } audio && !_microphoneMuted && TimeProvider.System.GetElapsedTime(Interlocked.Read(ref _audioAlive), now) >= timeout)
            {
                _logger.LogWarning("The microphone gave no sound for {Seconds:0} s", timeout.TotalSeconds);
                Interlocked.Exchange(ref _audioAlive, now);
                OnMicrophoneFailed(audio, _audioEchoCancellation);
            }
        }
    }

    /// <summary>
    /// Starts a microphone pipeline that reports its own failure.
    /// </summary>
    /// <param name="echoCancellation">Whether to use echo cancellation.</param>
    /// <returns>The pipeline, or <see langword="null"/> when it could not start.</returns>
    private GstPipeline? TryStartMicrophone(bool echoCancellation)
        => TryStart(echoCancellation ? "microphone" : "microphone (without echo cancellation)", PipelineDescriptions.AudioCapture(_sources, _microphone, echoCancellation), pipeline =>
        {
            Connect(pipeline.Element("aenc"), Callbacks.EncodedAudio);
            Connect(pipeline.Element("alevel"), Callbacks.MicrophoneLevel);
            pipeline.Failed += (_, _) => OnMicrophoneFailed(pipeline, echoCancellation);

            // The echo canceller finds what was played at the moment a sound was recorded by the timestamps of the
            // two pipelines. Each counting from its own start, the playback is always "ahead", the canceller gets
            // silence for a reference and removes nothing: the others hear themselves.
            pipeline.UseTimeline(_audioOrigin);
        });

    /// <summary>
    /// Restarts a microphone pipeline that stopped by itself. A pipeline may start and fail a moment later (the
    /// formats of the device and of the echo canceller are agreed on only when sound flows); without this the
    /// microphone would stay shown as on while nothing is sent. A microphone that worked with echo cancellation for a
    /// while comes back with it: otherwise one stall of the device would let the film reach the others for the rest of
    /// the session.
    /// </summary>
    /// <param name="failed">The pipeline that failed.</param>
    /// <param name="echoCancellation">Whether it used echo cancellation.</param>
    private void OnMicrophoneFailed(GstPipeline failed, bool echoCancellation)
        => _ = Task.Run(async () =>
        {
            var keepsEcho = echoCancellation &&
                TimeProvider.System.GetElapsedTime(Interlocked.Read(ref _audioStarted)) >= _microphoneSettled;

            // An echo canceller that failed at once is the first suspect and is dropped without a pause; a device
            // needs a moment.
            if (!echoCancellation || keepsEcho)
            {
                await Task.Delay(_microphoneRestartDelay).ConfigureAwait(false);
            }

            lock (_gate)
            {
                // The pipeline is still the current one: it was not replaced or stopped in the meantime.
                if (!_captureRequested || !ReferenceEquals(_audioCapture, failed))
                {
                    return;
                }

                // A microphone that worked for a while and then stopped starts a new series of attempts.
                if (keepsEcho)
                {
                    _microphoneRestarts = 0;
                }

                if (_microphoneRestarts < MAX_MICROPHONE_RESTARTS)
                {
                    _microphoneRestarts++;
                    if (keepsEcho)
                    {
                        _logger.LogWarning("The microphone stopped; restarting it ({Attempt} of {Limit})", _microphoneRestarts, MAX_MICROPHONE_RESTARTS);
                    }
                    else
                    {
                        _logger.LogWarning("The microphone stopped; restarting it without echo cancellation ({Attempt} of {Limit})", _microphoneRestarts, MAX_MICROPHONE_RESTARTS);
                    }

                    StartAudio(echoCancellation: keepsEcho && (_echoReference is not null || _playback is not null));
                    return;
                }

                // A microphone that cannot be used is off, and says so: to its owner and to the other participants.
                _logger.LogWarning("The microphone keeps failing and is switched off");
                failed.Dispose();
                _audioCapture = null;
                _microphoneMuted = true;
            }

            MuteChanged?.Invoke(this, EventArgs.Empty);
            MicrophoneFailed?.Invoke(this, EventArgs.Empty);
        });

    /// <summary>
    /// Stops the microphone pipeline as a failing device would (tests).
    /// </summary>
    internal void BreakMicrophone()
    {
        lock (_gate)
        {
            _audioCapture?.Break("The microphone was broken by a test.");
        }
    }

    /// <summary>
    /// Stops the camera pipeline as a failing device would (tests).
    /// </summary>
    internal void BreakCamera()
    {
        lock (_gate)
        {
            _videoCapture?.Break("The camera was broken by a test.");
        }
    }

    /// <summary>
    /// Gets a value indicating whether a camera pipeline runs (tests).
    /// </summary>
    internal bool HasCameraPipeline
    {
        get
        {
            lock (_gate)
            {
                return _videoCapture is not null;
            }
        }
    }

    /// <summary>
    /// Gets the microphone pipeline, or <see langword="null"/> (tests).
    /// </summary>
    internal object? MicrophonePipeline
    {
        get
        {
            lock (_gate)
            {
                return _audioCapture;
            }
        }
    }

    /// <inheritdoc />
    public Task ConnectAsync(PeerId peer, bool isOfferer, CancellationToken cancellationToken)
    {
        EnsureAvailable();
        return Task.Run(() => GetOrCreatePeer(peer, isOfferer), cancellationToken);
    }

    /// <inheritdoc />
    public async Task HandleSignalAsync(ConferenceSignal signal, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(signal);
        EnsureAvailable();
        SignalRules.Validate(signal.Kind, signal.Payload);

        // The side that receives an offer first answers it.
        var peer = _peers.TryGetValue(signal.PeerId, out var existing)
            ? existing
            : await Task.Run(() => GetOrCreatePeer(signal.PeerId, isOfferer: false), cancellationToken).ConfigureAwait(false);
        if (peer is not null && signal.Kind == SignalKinds.OFFER && peer.IsOtherConnection(signal.Payload))
        {
            // The other side gave up a connection that failed and made a new one: the new one is answered from scratch.
            var stale = peer;
            peer = await Task.Run(() => ReplacePeer(stale, isOfferer: false, attempt: 0), cancellationToken).ConfigureAwait(false);
        }

        if (peer is not null)
        {
            await peer.HandleSignalAsync(signal.Kind, signal.Payload).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public Task DisconnectAsync(PeerId peer)
        => Task.Run(() =>
        {
            if (_peers.TryRemove(peer, out var removed))
            {
                removed.Dispose();
                _logger.LogInformation("Disconnected from {Peer}", peer.ToShortString());
            }

            // A participant who left is no lost connection; one who comes back starts afresh.
            lock (_links)
            {
                _links.Remove(peer);
            }
        });

    /// <inheritdoc />
    public async Task StopAsync()
    {
        foreach (var peer in _peers.Keys.ToArray())
        {
            await DisconnectAsync(peer).ConfigureAwait(false);
        }

        await Task.Run(() =>
        {
            lock (_gate)
            {
                _captureRequested = false;
                _videoCapture?.Dispose();
                _audioCapture?.Dispose();
                _playback?.Dispose();
                _echoReference?.Dispose();
                _videoCapture = _audioCapture = _playback = _echoReference = null;
            }
        }).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await StopAsync().ConfigureAwait(false);
        await _voiceTimer.DisposeAsync().ConfigureAwait(false);
        if (_qualityTimer is not null)
        {
            await _qualityTimer.DisposeAsync().ConfigureAwait(false);
        }

        if (_stallTimer is not null)
        {
            await _stallTimer.DisposeAsync().ConfigureAwait(false);
        }

        if (_self.IsAllocated)
        {
            _self.Free();
        }
    }

    /// <inheritdoc />
    void IPeerHost.SendSignal(PeerId peer, string kind, string payload)
        => SignalReady?.Invoke(this, new ConferenceSignal(peer, kind, payload));

    /// <inheritdoc />
    void IPeerHost.DeliverVideo(PeerId peer, int width, int height, ReadOnlySpan<byte> pixels)
        => RaiseFrame(peer, width, height, pixels);

    /// <inheritdoc />
    void IPeerHost.RequestKeyFrame(VideoQuality quality)
    {
        var index = (int)quality;
        if ((uint)index >= (uint)_keyFrameRequested.Length)
        {
            return;
        }

        var now = TimeProvider.System.GetTimestamp();
        var last = Interlocked.Read(ref _keyFrameRequested[index]);
        if (last != 0 && TimeProvider.System.GetElapsedTime(last, now) < _keyFrameInterval)
        {
            return;
        }

        if (Interlocked.CompareExchange(ref _keyFrameRequested[index], now, last) != last)
        {
            // Another participant asked at the same moment; one key frame serves both.
            return;
        }

        // The request comes on a thread of the connection, and the camera pipeline is taken under the gate, which
        // may wait for the connections to close.
        _ = Task.Run(() => ForceKeyFrame(quality));
    }

    /// <summary>
    /// Gets the number of key frames the encoders were asked for on request of the participants (tests).
    /// </summary>
    internal long KeyFramesForced => Interlocked.Read(ref _keyFramesForced);

    /// <summary>
    /// Asks a participant for a key frame as if a packet of its camera were lost (tests).
    /// </summary>
    /// <param name="peer">The participant.</param>
    /// <returns><see langword="true"/> when the request went on its way.</returns>
    internal bool AskForKeyFrame(PeerId peer) => _peers.TryGetValue(peer, out var connection) && connection.AskForKeyFrame();

    /// <summary>
    /// Gets the number of requests of a key frame that came from a participant (tests).
    /// </summary>
    /// <param name="peer">The participant.</param>
    /// <returns>The number of requests.</returns>
    internal long KeyFramesRequestedBy(PeerId peer) => _peers.TryGetValue(peer, out var connection) ? connection.KeyFramesRequested : 0;

    /// <summary>
    /// Makes the next frame of a camera stream a key frame.
    /// </summary>
    /// <param name="quality">The stream.</param>
    private void ForceKeyFrame(VideoQuality quality)
    {
        lock (_gate)
        {
            if (_videoCapture is { } capture && KeyFrames.Request(capture.Element(quality == VideoQuality.Low ? "venclow" : "venc")))
            {
                Interlocked.Increment(ref _keyFramesForced);
            }
        }
    }

    /// <inheritdoc />
    void IPeerHost.DeliverAudio(WebRtcPeer peer, ReadOnlySpan<byte> pcm)
    {
        var playback = _playback;
        if (playback is not null)
        {
            if (_voiceVolumes.TryGetValue(peer.Peer, out var volume))
            {
                var scaled = System.Buffers.ArrayPool<byte>.Shared.Rent(pcm.Length);
                try
                {
                    pcm.CopyTo(scaled);
                    PcmGain.Apply(scaled.AsSpan(0, pcm.Length), volume);
                    Samples.Push(playback.Element($"slot{peer.AudioSlot}"), scaled.AsSpan(0, pcm.Length));
                }
                finally
                {
                    System.Buffers.ArrayPool<byte>.Shared.Return(scaled);
                }
            }
            else
            {
                Samples.Push(playback.Element($"slot{peer.AudioSlot}"), pcm);
            }
        }

        DetectVoice(peer.Peer, pcm);
    }

    /// <summary>
    /// Feeds 48 kHz mono 16-bit audio of a participant into the voice detector.
    /// </summary>
    /// <param name="peer">The participant, or <see langword="default"/> for this device.</param>
    /// <param name="pcm">The samples.</param>
    private void DetectVoice(PeerId peer, ReadOnlySpan<byte> pcm)
    {
        var duration = TimeSpan.FromSeconds(pcm.Length / 2 / 48000.0);
        if (_voices.Process(peer, pcm, duration, TimeProvider.System.GetElapsedTime(_start)) is { } change)
        {
            RaiseSpeaking(change);
        }
    }

    /// <summary>
    /// Ends the speaking state of participants that went quiet.
    /// </summary>
    private void ExpireVoices()
    {
        foreach (var change in _voices.Expire(TimeProvider.System.GetElapsedTime(_start)))
        {
            RaiseSpeaking(change);
        }
    }

    /// <summary>
    /// Raises <see cref="SpeakingChanged"/>, ignoring subscriber failures.
    /// </summary>
    /// <param name="change">The change.</param>
    private void RaiseSpeaking(SpeakingChange change)
    {
        try
        {
            SpeakingChanged?.Invoke(this, change);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _logger.LogWarning(ex, "A speaking subscriber failed");
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// The offering side makes the connection again after a pause that grows with every failure in a row; the
    /// answering side waits for the new offer, which replaces its connection.
    /// </remarks>
    void IPeerHost.ReportFailure(WebRtcPeer peer, string reason)
    {
        // Until the connection is back neither side sees or hears the other: the application says so.
        ReportLink(peer, MediaLinkState.Lost);

        if (!peer.IsOfferer)
        {
            _logger.LogWarning("The media connection of {Peer} failed ({Reason}); waiting for a new offer", peer.Peer.ToShortString(), reason);
            return;
        }

        var delay = ConnectionRules.RestartDelay(peer.Attempt);
        _logger.LogWarning("The media connection of {Peer} failed ({Reason}); connecting again in {Delay:0} s", peer.Peer.ToShortString(), reason, delay.TotalSeconds);
        _ = Task.Run(async () =>
        {
            // ICE may find its way back by itself in a moment; such a connection is kept.
            await Task.Delay(delay).ConfigureAwait(false);
            if (peer.IsHealthy)
            {
                peer.Recovered();
                _logger.LogInformation("The media connection of {Peer} recovered", peer.Peer.ToShortString());
                ReportLink(peer, MediaLinkState.Connected);
                return;
            }

            ReplacePeer(peer, isOfferer: true, attempt: peer.IsVerified ? 0 : peer.Attempt + 1);
        });
    }

    /// <inheritdoc />
    void IPeerHost.ReportConnected(WebRtcPeer peer) => ReportLink(peer, MediaLinkState.Connected);

    /// <summary>
    /// Reports the state of the connection with a participant when it changed, and only for the connection that is
    /// still the current one: a replaced connection that fails on its way out says nothing about the new one.
    /// </summary>
    /// <param name="peer">The connection.</param>
    /// <param name="state">The new state.</param>
    private void ReportLink(WebRtcPeer peer, MediaLinkState state)
    {
        MediaLinkChange change;
        lock (_links)
        {
            if (!_peers.TryGetValue(peer.Peer, out var current) || !ReferenceEquals(current, peer))
            {
                return;
            }

            var known = _links.TryGetValue(peer.Peer, out var previous);
            if (known && previous == state)
            {
                return;
            }

            _links[peer.Peer] = state;
            change = new MediaLinkChange(peer.Peer, state, known && previous == MediaLinkState.Lost);
        }

        try
        {
            MediaLinkChanged?.Invoke(this, change);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Raised from native callbacks too: an exception must not leave them.
            _logger.LogWarning(ex, "A connection state subscriber failed");
        }
    }

    /// <inheritdoc />
    void IPeerHost.RejectPeer(WebRtcPeer peer, string reason)
    {
        _logger.LogWarning("Dropping the media connection of {Peer}: {Reason}", peer.Peer.ToShortString(), reason);
        _ = Task.Run(() =>
        {
            // Only this exact connection is removed; a newer one for the same participant stays.
            if (_peers.TryRemove(new KeyValuePair<PeerId, WebRtcPeer>(peer.Peer, peer)))
            {
                peer.Dispose();
            }
        });
    }

    /// <summary>
    /// Handles preview frames.
    /// </summary>
    /// <param name="sink">The appsink.</param>
    /// <param name="data">The media handle.</param>
    /// <returns><see cref="Samples.FLOW_OK"/>.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static unsafe int OnPreviewSample(nint sink, nint data)
    {
        if (From(data) is { } media)
        {
            Interlocked.Exchange(ref media._videoAlive, TimeProvider.System.GetTimestamp());
            Samples.Pull(sink, (pixels, caps) =>
            {
                var (width, height) = Samples.VideoSize(caps);
                if (width > 0 && !media._cameraOff && pixels.Length >= width * height * 4)
                {
                    media.RaiseFrame(default, width, height, pixels);
                }
            });
        }

        return Samples.FLOW_OK;
    }

    /// <summary>
    /// Fans the encoded video out to all peers.
    /// </summary>
    /// <param name="sink">The appsink.</param>
    /// <param name="data">The media handle.</param>
    /// <returns><see cref="Samples.FLOW_OK"/>.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int OnEncodedVideo(nint sink, nint data)
    {
        if (From(data) is { } media)
        {
            Samples.Pull(sink, (frame, _) =>
            {
                if (media._cameraOff)
                {
                    return;
                }

                foreach (var peer in media._peers.Values)
                {
                    peer.PushVideo(frame, VideoQuality.High);
                }
            });
        }

        return Samples.FLOW_OK;
    }

    /// <summary>
    /// Fans the economy video stream out to the peers with weak connections.
    /// </summary>
    /// <param name="sink">The appsink.</param>
    /// <param name="data">The media handle.</param>
    /// <returns><see cref="Samples.FLOW_OK"/>.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int OnEncodedVideoLow(nint sink, nint data)
    {
        if (From(data) is { } media)
        {
            Samples.Pull(sink, (frame, _) =>
            {
                if (media._cameraOff)
                {
                    return;
                }

                foreach (var peer in media._peers.Values)
                {
                    peer.PushVideo(frame, VideoQuality.Low);
                }
            });
        }

        return Samples.FLOW_OK;
    }

    /// <summary>
    /// Chooses the camera stream of every participant from the connection statistics and runs the economy encoder
    /// only while somebody needs it.
    /// </summary>
    internal void UpdateVideoQuality()
    {
        if (Interlocked.Exchange(ref _qualityBusy, 1) != 0)
        {
            return;
        }

        try
        {
            var changes = new List<VideoQualityChange>();
            var samples = new List<MediaPathSample>();
            foreach (var peer in _peers.Values)
            {
                try
                {
                    if (peer.UpdateVideoQuality(out var sample))
                    {
                        changes.Add(new VideoQualityChange(peer.Peer, peer.VideoQuality));
                    }

                    if (sample is not null)
                    {
                        samples.Add(sample);
                    }
                }
                catch (Exception ex) when (ex is GstException or ObjectDisposedException or InvalidOperationException)
                {
                    _logger.LogDebug("Quality of {Peer} not updated: {Error}", peer.Peer.ToShortString(), ex.Message);
                }
            }

            foreach (var sample in samples)
            {
                MediaPathMeasured?.Invoke(this, sample);
            }

            if (changes.Count == 0)
            {
                return;
            }

            lock (_gate)
            {
                if (_videoCapture is { } capture)
                {
                    SetEconomyEncoder(capture, _peers.Values.Any(p => p.VideoQuality == VideoQuality.Low));
                }
            }

            foreach (var change in changes)
            {
                VideoQualityChanged?.Invoke(this, change);
            }
        }
        finally
        {
            Interlocked.Exchange(ref _qualityBusy, 0);
        }
    }

    /// <summary>
    /// Reads the connection statistics of a participant (tests).
    /// </summary>
    /// <param name="peer">The participant.</param>
    /// <returns>The loss and round trip, when reported.</returns>
    internal (double? Loss, double? RoundTrip) ReadNetworkStats(PeerId peer)
        => _peers.TryGetValue(peer, out var connection) ? connection.ReadNetworkStats() : (null, null);

    /// <summary>
    /// Gets the way the camera and voice of a participant take, as the statistics last told it (tests).
    /// </summary>
    /// <param name="peer">The participant.</param>
    /// <returns>The way, or <see langword="null"/>.</returns>
    internal string? MediaPathOf(PeerId peer) => _peers.TryGetValue(peer, out var connection) ? connection.MediaPath : null;

    /// <summary>
    /// Sends a participant the given camera stream regardless of the statistics (tests).
    /// </summary>
    /// <param name="peer">The participant.</param>
    /// <param name="quality">The stream.</param>
    internal void ForceVideoQuality(PeerId peer, VideoQuality quality)
    {
        if (_peers.TryGetValue(peer, out var connection))
        {
            connection.SetVideoQuality(quality);
        }

        lock (_gate)
        {
            if (_videoCapture is { } capture)
            {
                SetEconomyEncoder(capture, _peers.Values.Any(p => p.VideoQuality == VideoQuality.Low));
            }
        }
    }

    /// <summary>
    /// Opens or closes the input of the economy encoder.
    /// </summary>
    /// <param name="capture">The camera pipeline.</param>
    /// <param name="needed">Whether a participant gets the economy stream.</param>
    private static void SetEconomyEncoder(GstPipeline capture, bool needed)
        => Gst.UtilSetObjectArg(capture.Element("lowgate"), "drop", needed ? "false" : "true");

    /// <summary>
    /// Fans the encoded audio out to all peers.
    /// </summary>
    /// <param name="sink">The appsink.</param>
    /// <param name="data">The media handle.</param>
    /// <returns><see cref="Samples.FLOW_OK"/>.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int OnEncodedAudio(nint sink, nint data)
    {
        if (From(data) is { } media)
        {
            Samples.Pull(sink, (frame, _) =>
            {
                if (media._microphoneMuted)
                {
                    return;
                }

                foreach (var peer in media._peers.Values)
                {
                    peer.PushAudio(frame);
                }
            });
        }

        return Samples.FLOW_OK;
    }

    /// <summary>
    /// Measures the loudness of this device's microphone.
    /// </summary>
    /// <param name="sink">The appsink.</param>
    /// <param name="data">The media handle.</param>
    /// <returns><see cref="Samples.FLOW_OK"/>.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int OnMicrophoneLevel(nint sink, nint data)
    {
        if (From(data) is { } media)
        {
            Interlocked.Exchange(ref media._audioAlive, TimeProvider.System.GetTimestamp());
            Samples.Pull(sink, (pcm, _) =>
            {
                if (!media._microphoneMuted)
                {
                    media.DetectVoice(default, pcm);
                }
            });
        }

        return Samples.FLOW_OK;
    }

    /// <summary>
    /// The addresses of the native callbacks.
    /// </summary>
    private static unsafe class Callbacks
    {
        /// <summary>
        /// Gets the preview callback.
        /// </summary>
        public static nint Preview => (nint)(delegate* unmanaged[Cdecl]<nint, nint, int>)&OnPreviewSample;

        /// <summary>
        /// Gets the encoded video callback.
        /// </summary>
        public static nint EncodedVideo => (nint)(delegate* unmanaged[Cdecl]<nint, nint, int>)&OnEncodedVideo;

        /// <summary>
        /// Gets the economy video callback.
        /// </summary>
        public static nint EncodedVideoLow => (nint)(delegate* unmanaged[Cdecl]<nint, nint, int>)&OnEncodedVideoLow;

        /// <summary>
        /// Gets the encoded audio callback.
        /// </summary>
        public static nint EncodedAudio => (nint)(delegate* unmanaged[Cdecl]<nint, nint, int>)&OnEncodedAudio;

        /// <summary>
        /// Gets the microphone level callback.
        /// </summary>
        public static nint MicrophoneLevel => (nint)(delegate* unmanaged[Cdecl]<nint, nint, int>)&OnMicrophoneLevel;
    }

    /// <summary>
    /// Resolves a callback handle.
    /// </summary>
    /// <param name="data">The handle.</param>
    /// <returns>The media or <see langword="null"/>.</returns>
    private static GStreamerConferenceMedia? From(nint data)
    {
        try
        {
            return GCHandle.FromIntPtr(data).Target as GStreamerConferenceMedia;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>
    /// Reads a string property of a device.
    /// </summary>
    /// <param name="properties">The properties structure.</param>
    /// <param name="name">The property.</param>
    /// <returns>The value or an empty string.</returns>
    private static string ReadProperty(nint properties, string name)
    {
        var value = Gst.StructureGetString(properties, name);
        return value == 0 ? string.Empty : Marshal.PtrToStringUTF8(value) ?? string.Empty;
    }

    /// <summary>
    /// Returns the first present property.
    /// </summary>
    /// <param name="properties">The properties structure.</param>
    /// <param name="names">The property names.</param>
    /// <returns>The value or an empty string.</returns>
    private static string FirstProperty(nint properties, params string[] names)
        => names.Select(n => ReadProperty(properties, n)).FirstOrDefault(v => v.Length > 0) ?? string.Empty;

    /// <summary>
    /// Creates and starts a pipeline, logging failures.
    /// </summary>
    /// <param name="name">The pipeline name.</param>
    /// <param name="description">The description.</param>
    /// <param name="connect">Connects callbacks before start.</param>
    /// <returns>The pipeline, or <see langword="null"/> when it could not start.</returns>
    private GstPipeline? TryStart(string name, string description, Action<GstPipeline> connect)
    {
        GstPipeline? pipeline = null;
        try
        {
            pipeline = new GstPipeline(name, description, _logger);
            connect(pipeline);
            pipeline.Play();
            _logger.LogInformation("GStreamer {Pipeline} started", name);
            return pipeline;
        }
        catch (GstException ex)
        {
            _logger.LogWarning("GStreamer {Pipeline} is not available: {Reason}", name, ex.Message);
            pipeline?.Dispose();
            return null;
        }
    }

    /// <summary>
    /// Connects a <c>new-sample</c> handler.
    /// </summary>
    /// <param name="appSink">The appsink.</param>
    /// <param name="callback">The callback.</param>
    private void Connect(nint appSink, nint callback)
        => Gst.SignalConnectData(appSink, "new-sample", callback, GCHandle.ToIntPtr(_self), 0, 0);

    /// <summary>
    /// Returns the peer or creates and starts it.
    /// </summary>
    /// <param name="peer">The participant.</param>
    /// <param name="isOfferer">Whether this side offers.</param>
    /// <returns>The peer, or <see langword="null"/> when all slots are taken.</returns>
    private WebRtcPeer? GetOrCreatePeer(PeerId peer, bool isOfferer)
    {
        lock (_gate)
        {
            return _peers.TryGetValue(peer, out var existing) ? existing : CreatePeer(peer, isOfferer, attempt: 0);
        }
    }

    /// <summary>
    /// Replaces a connection with a new one to the same participant.
    /// </summary>
    /// <param name="stale">The connection to replace.</param>
    /// <param name="isOfferer">Whether this side offers.</param>
    /// <param name="attempt">How many connections in a row failed before the new one.</param>
    /// <returns>The new connection, or <see langword="null"/> when the old one was already disconnected or replaced.</returns>
    private WebRtcPeer? ReplacePeer(WebRtcPeer stale, bool isOfferer, int attempt)
    {
        lock (_gate)
        {
            // Only this exact connection is replaced: a participant who left meanwhile is not connected again.
            if (!_peers.TryRemove(new KeyValuePair<PeerId, WebRtcPeer>(stale.Peer, stale)))
            {
                return null;
            }

            stale.Dispose();
            return CreatePeer(stale.Peer, isOfferer, attempt);
        }
    }

    /// <summary>
    /// Creates and starts a connection to a participant. Call under <see cref="_gate"/>.
    /// </summary>
    /// <param name="peer">The participant.</param>
    /// <param name="isOfferer">Whether this side offers.</param>
    /// <param name="attempt">How many connections in a row failed before this one.</param>
    /// <returns>The peer, or <see langword="null"/> when all slots are taken.</returns>
    private WebRtcPeer? CreatePeer(PeerId peer, bool isOfferer, int attempt)
    {
        var used = _peers.Values.Select(p => p.AudioSlot).ToHashSet();
        var slot = Enumerable.Range(0, MAX_REMOTE_PEERS).FirstOrDefault(i => !used.Contains(i), -1);
        if (slot < 0)
        {
            _logger.LogWarning("No free slot for {Peer}", peer.ToShortString());
            return null;
        }

        var created = new WebRtcPeer(peer, isOfferer, slot, attempt, this, new PeerNetwork(_stunServer ?? _options.StunServer, _turnServer, _options.RelayOnly), _logger);
        _peers[peer] = created;
        created.Start();
        _logger.LogInformation("Connecting to {Peer} as {Role}", peer.ToShortString(), isOfferer ? "offerer" : "answerer");
        return created;
    }

    /// <summary>
    /// Raises a frame event, ignoring subscriber failures.
    /// </summary>
    /// <param name="peer">The participant or <see langword="default"/> for the preview.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="pixels">The pixels.</param>
    private void RaiseFrame(PeerId peer, int width, int height, ReadOnlySpan<byte> pixels)
    {
        var handler = VideoFrameReceived;
        if (handler is null)
        {
            return;
        }

        // The event carries a copy: subscribers may keep the frame beyond the callback.
        var copy = pixels[..(width * height * 4)].ToArray();
        try
        {
            handler(this, new ParticipantVideoFrame(peer, new VideoFrame(width, height, width * 4, copy)));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _logger.LogWarning(ex, "A video frame subscriber failed");
        }
    }

    /// <summary>
    /// Throws when GStreamer is not available.
    /// </summary>
    /// <exception cref="InvalidOperationException">GStreamer is not available.</exception>
    private void EnsureAvailable()
    {
        if (!IsAvailable)
        {
            throw new InvalidOperationException(UnavailableReason ?? "GStreamer is not available.");
        }
    }
}
