using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using Golether.Core.Data.Enums;
using Golether.Media.Conference.GStreamer.Native;

namespace Golether.Media.Conference.GStreamer;

/// <summary>
/// The adaptive camera quality of a peer: the connection statistics decide which encoded stream the peer gets.
/// </summary>
internal sealed partial class WebRtcPeer
{
    /// <summary>
    /// The name of the statistics the remote side reports about what it receives.
    /// </summary>
    private const string REMOTE_INBOUND_TYPE = "remote-inbound-rtp";

    /// <summary>
    /// The name of the same statistics in GStreamer releases before 1.24.
    /// </summary>
    private const string REMOTE_INBOUND_STATS = "rtp-remote-inbound-stream-stats";

    /// <summary>
    /// The name of the statistics of the candidate this side uses.
    /// </summary>
    private const string LOCAL_CANDIDATE_TYPE = "local-candidate";

    /// <summary>
    /// The name of the statistics of the candidate the other side uses.
    /// </summary>
    private const string REMOTE_CANDIDATE_TYPE = "remote-candidate";

    /// <summary>
    /// How long a statistics request may take.
    /// </summary>
    private static readonly TimeSpan _statsTimeout = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Decides the quality from the statistics.
    /// </summary>
    private readonly VideoQualityPolicy _qualityPolicy = new();

    /// <summary>
    /// The stream the peer gets (<see cref="VideoQuality"/>).
    /// </summary>
    private volatile int _videoQuality;

    /// <summary>
    /// Whether frames are skipped until a key frame of the newly chosen stream.
    /// </summary>
    private volatile bool _awaitingKeyFrame;

    /// <summary>
    /// The way the camera and voice take, as the statistics last told it, or <see langword="null"/>.
    /// </summary>
    private volatile string? _mediaPath;

    /// <summary>
    /// Gets the way the camera and voice take: the kind and protocol of the candidate of this side, then of the other
    /// side (<c>host/udp ↔ srflx/udp</c>: directly; <c>relay/tcp</c>: through the relay of the host over TCP), or
    /// <see langword="null"/> before the statistics told it.
    /// </summary>
    public string? MediaPath => _mediaPath;

    /// <summary>
    /// Gets the camera quality sent to the peer.
    /// </summary>
    public VideoQuality VideoQuality => (VideoQuality)_videoQuality;

    /// <summary>
    /// Sends an encoded video frame of one of the streams; frames of the other stream are ignored.
    /// </summary>
    /// <param name="data">The VP8 frame.</param>
    /// <param name="quality">The stream of the frame.</param>
    public void PushVideo(ReadOnlySpan<byte> data, VideoQuality quality)
    {
        if ((int)quality != _videoQuality)
        {
            return;
        }

        if (_awaitingKeyFrame)
        {
            // A decoder cannot continue a stream it has not seen: the switch happens on a key frame.
            if (!VideoQualityPolicy.IsVp8KeyFrame(data))
            {
                return;
            }

            _awaitingKeyFrame = false;
        }

        PushVideo(data);
    }

    /// <summary>
    /// Reads the connection statistics and switches the camera stream when the connection changed.
    /// </summary>
    /// <param name="sample">Receives the measurement, or <see langword="null"/> when nothing was measured.</param>
    /// <returns><see langword="true"/> when the stream changed.</returns>
    public bool UpdateVideoQuality(out MediaPathSample? sample)
    {
        sample = null;
        if (!_verified || _disposed)
        {
            return false;
        }

        var (loss, roundTrip) = ReadNetworkStats();
        if (loss is not null || roundTrip is not null)
        {
            sample = new MediaPathSample(Peer, loss, roundTrip is { } seconds ? TimeSpan.FromSeconds(seconds) : null);
        }

        if (!_qualityPolicy.Update(loss, roundTrip))
        {
            return false;
        }

        _awaitingKeyFrame = true;
        _videoQuality = (int)_qualityPolicy.Quality;
        _logger.LogInformation(
            "Camera stream for {Peer}: {Quality} (loss {Loss:P0}, round trip {RoundTrip:0.000} s)",
            Peer.ToShortString(), _qualityPolicy.Quality, loss ?? 0, roundTrip ?? 0);
        return true;
    }

    /// <summary>
    /// Switches the camera stream at the next key frame.
    /// </summary>
    /// <param name="quality">The stream.</param>
    internal void SetVideoQuality(VideoQuality quality)
    {
        if ((int)quality != _videoQuality)
        {
            _awaitingKeyFrame = true;
            _videoQuality = (int)quality;
        }
    }

    /// <summary>
    /// Asks webrtcbin for its statistics and takes the worst loss and round trip the remote side reports.
    /// </summary>
    /// <returns>The share of lost packets and the round trip in seconds, when reported.</returns>
    internal unsafe (double? Loss, double? RoundTrip) ReadNetworkStats()
    {
        nint promise;
        lock (_nativeGate)
        {
            if (_disposed)
            {
                return (null, null);
            }

            promise = Gst.PromiseNew();
            try
            {
                Signals.Emit(_pipeline.Element("webrtc"), "get-stats", SignalArg.Object(Gst.PadGetType(), 0), SignalArg.Boxed(Gst.PromiseGetType(), promise));
            }
            catch (GstException ex)
            {
                Gst.MiniObjectUnref(promise);
                _logger.LogDebug("Statistics of {Peer} are not available: {Error}", Peer.ToShortString(), ex.Message);
                return (null, null);
            }
        }

        try
        {
            // The wait runs aside, so a closing pipeline that never answers cannot block the caller.
            if (WaitForPromise(promise, _statsTimeout) != PROMISE_REPLIED)
            {
                return (null, null);
            }

            var reply = Gst.PromiseGetReply(promise);
            if (reply == 0)
            {
                return (null, null);
            }

            var collector = new StatsCollector();
            var handle = GCHandle.Alloc(collector);
            try
            {
                Gst.StructureForeach(reply, &OnStatistic, GCHandle.ToIntPtr(handle));
            }
            finally
            {
                handle.Free();
            }

            // Which way the media take decides much of their delay: TCP holds everything behind a lost packet.
            if (collector.LocalCandidate is { } local && collector.RemoteCandidate is { } remote &&
                $"{local} ↔ {remote}" is var path && path != _mediaPath)
            {
                _mediaPath = path;
                _logger.LogInformation("Media path to {Peer}: {Path}", Peer.ToShortString(), path);
            }

            return (collector.Loss, collector.RoundTrip);
        }
        finally
        {
            Gst.MiniObjectUnref(promise);
        }
    }

    /// <summary>
    /// Takes one entry of the statistics.
    /// </summary>
    /// <param name="field">The field quark.</param>
    /// <param name="value">The value.</param>
    /// <param name="data">The collector handle.</param>
    /// <returns>1 to continue.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static unsafe int OnStatistic(uint field, GValue* value, nint data)
    {
        if (value == null || value->GType != Gst.StructureGetType() ||
            GCHandle.FromIntPtr(data).Target is not StatsCollector collector)
        {
            return 1;
        }

        var structure = Gst.ValueGetStructure(value);
        var name = structure == 0 ? null : Marshal.PtrToStringUTF8(Gst.StructureGetName(structure));

        // The statistics describe only the pair of candidates the connection uses.
        if (name is LOCAL_CANDIDATE_TYPE or REMOTE_CANDIDATE_TYPE)
        {
            var candidate = $"{StringField(structure, "candidate-type")}/{StringField(structure, "relay-protocol") ?? StringField(structure, "protocol")}";
            if (name == LOCAL_CANDIDATE_TYPE)
            {
                collector.LocalCandidate = candidate;
            }
            else
            {
                collector.RemoteCandidate = candidate;
            }

            return 1;
        }

        if (name is null || !(name == REMOTE_INBOUND_TYPE || name.StartsWith(REMOTE_INBOUND_STATS, StringComparison.Ordinal)))
        {
            return 1;
        }

        if (Gst.StructureGetDouble(structure, "fraction-lost", out var loss) != 0 && double.IsFinite(loss))
        {
            collector.Loss = Math.Max(collector.Loss ?? 0, Math.Clamp(loss, 0, 1));
        }

        if (Gst.StructureGetDouble(structure, "round-trip-time", out var roundTrip) != 0 && double.IsFinite(roundTrip) && roundTrip > 0)
        {
            collector.RoundTrip = Math.Max(collector.RoundTrip ?? 0, roundTrip);
        }

        return 1;
    }

    /// <summary>
    /// Reads a text field of a statistics entry.
    /// </summary>
    /// <param name="structure">The entry.</param>
    /// <param name="field">The field.</param>
    /// <returns>The text, or <see langword="null"/> when the field is missing or empty.</returns>
    private static string? StringField(nint structure, string field)
    {
        var text = Gst.StructureGetString(structure, field);

        return text == 0 ? null : Marshal.PtrToStringUTF8(text) is { Length: > 0 } value ? value : null;
    }

    /// <summary>
    /// The values gathered from the statistics.
    /// </summary>
    private sealed class StatsCollector
    {
        /// <summary>
        /// Gets or sets the kind and protocol of the candidate this side uses (<c>host/udp</c>, <c>relay/tcp</c>, …).
        /// </summary>
        public string? LocalCandidate { get; set; }

        /// <summary>
        /// Gets or sets the kind and protocol of the candidate of the other side.
        /// </summary>
        public string? RemoteCandidate { get; set; }

        /// <summary>
        /// Gets or sets the worst loss.
        /// </summary>
        public double? Loss { get; set; }

        /// <summary>
        /// Gets or sets the longest round trip.
        /// </summary>
        public double? RoundTrip { get; set; }
    }
}
