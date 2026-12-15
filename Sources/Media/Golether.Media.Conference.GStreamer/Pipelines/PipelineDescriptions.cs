namespace Golether.Media.Conference.GStreamer.Pipelines;

/// <summary>
/// Builds the descriptions of the camera, microphone and playback pipelines from the elements of a platform.
/// </summary>
internal static class PipelineDescriptions
{
    /// <summary>
    /// The name of the echo probe the canceller of the microphone looks up when it starts.
    /// </summary>
    private const string ECHO_PROBE = "golether-echo";

    /// <summary>
    /// Builds the video capture description: a preview, the usual encoder and the economy encoder behind a valve.
    /// </summary>
    /// <remarks>
    /// The frame rate of the economy stream only drops frames (<c>drop-only</c>). The valve stays shut for minutes
    /// while nobody needs the stream, and a usual <c>videorate</c> made up the pause when it opened: as many copies of
    /// the last frame before it as the pause had frames, a picture of minutes ago, out of the encoder in a burst.
    /// The economy stream makes a key frame every three seconds, not every second: a key frame takes several times the
    /// bits of a usual one, and at its low bitrate one a second left the frames between them in coarse blocks. A
    /// receiver that lost a piece asks for a key frame anyway (PLI) and gets it at once.
    /// </remarks>
    /// <param name="sources">The elements of the platform.</param>
    /// <param name="camera">The camera or <see langword="null"/> for the default.</param>
    /// <param name="videoBitrate">The bitrate of the usual stream, bits per second.</param>
    /// <param name="lowVideoBitrate">The bitrate of the economy stream, bits per second.</param>
    /// <returns>The description.</returns>
    public static string VideoCapture(IPipelineSources sources, CaptureDevice? camera, int videoBitrate, int lowVideoBitrate)
    {
        var source = sources.VideoSource(camera);

        return $"{source} ! videoconvert ! videoscale ! videorate ! " +
               "video/x-raw,width=640,height=360,framerate=15/1,pixel-aspect-ratio=1/1 ! tee name=split " +
               "split. ! queue leaky=downstream max-size-buffers=2 ! videoconvert ! video/x-raw,format=BGRA ! " +
               "appsink name=preview emit-signals=true max-buffers=1 drop=true sync=false " +
               "split. ! queue leaky=downstream max-size-buffers=5 ! videoconvert ! video/x-raw,format=I420 ! " +
               $"vp8enc deadline=1 cpu-used=8 target-bitrate={videoBitrate} keyframe-max-dist=30 lag-in-frames=0 " +
               "error-resilient=partitions threads=2 ! appsink name=venc emit-signals=true sync=false max-buffers=10 drop=true " +
               "split. ! queue leaky=downstream max-size-buffers=5 ! valve name=lowgate drop=true drop-mode=forward-sticky-events ! videoscale ! videorate drop-only=true ! " +
               "video/x-raw,width=320,height=180,framerate=10/1,pixel-aspect-ratio=1/1 ! videoconvert ! video/x-raw,format=I420 ! " +
               $"vp8enc deadline=1 cpu-used=16 target-bitrate={lowVideoBitrate} keyframe-max-dist=30 lag-in-frames=0 " +
               "error-resilient=partitions threads=1 ! appsink name=venclow emit-signals=true sync=false async=false max-buffers=10 drop=true";
    }

    /// <summary>
    /// Builds the audio capture description. Every voice frame carries a coarse copy of the previous one (Opus in-band
    /// FEC), so a lost packet is restored from the next one instead of becoming a gap.
    /// </summary>
    /// <param name="sources">The elements of the platform.</param>
    /// <param name="microphone">The microphone or <see langword="null"/> for the default.</param>
    /// <param name="echoCancellation">Whether to use <c>webrtcdsp</c>.</param>
    /// <returns>The description.</returns>
    public static string AudioCapture(IPipelineSources sources, CaptureDevice? microphone, bool echoCancellation)
    {
        var source = sources.AudioSource(microphone);
        var dsp = echoCancellation ? $"webrtcdsp probe={ECHO_PROBE} echo-cancel=true noise-suppression=true gain-control=true ! " : string.Empty;

        return $"{source} ! audioconvert ! audioresample ! audio/x-raw,format=S16LE,rate=48000,channels=1 ! {dsp}" +
               "audioconvert ! audio/x-raw,format=S16LE,rate=48000,channels=1 ! tee name=mic " +
               "mic. ! queue max-size-buffers=50 leaky=downstream ! opusenc bitrate=32000 frame-size=20 inband-fec=true packet-loss-percentage=10 ! " +
               "appsink name=aenc emit-signals=true sync=false max-buffers=50 drop=true " +
               "mic. ! queue max-size-buffers=10 leaky=downstream ! appsink name=alevel emit-signals=true sync=false max-buffers=10 drop=true";
    }

    /// <summary>
    /// Builds the description of the echo reference: what the loudspeakers play passes the echo probe, so the
    /// canceller of the microphone takes the film out of the voice, not only the voices of the others.
    /// </summary>
    /// <param name="sources">The elements of the platform.</param>
    /// <returns>The description, or <see langword="null"/> when the platform cannot capture its output.</returns>
    public static string? EchoReference(IPipelineSources sources)
    {
        if (sources.EchoReference is not { } reference)
        {
            return null;
        }

        // The probe places a sound at its timestamp plus the latency of the pipeline, and only a sink that keeps to
        // the clock makes the pipeline count it: with the loopback capture of WASAPI and a sink that ignores the
        // clock, the canceller took nothing out.
        return $"{reference} ! audioconvert ! audioresample ! audio/x-raw,format=S16LE,rate=48000,channels=1 ! " +
               $"webrtcechoprobe name={ECHO_PROBE} ! fakesink sync=true";
    }

    /// <summary>
    /// Builds the playback description with one mixer input per remote peer. A voice is played at the pace it arrives,
    /// so whatever piles up in front of the mixer after a stall of the network (a burst of late packets) would stay
    /// there for good: an input keeps at most 100 ms and lets go of the oldest sound beyond that.
    /// </summary>
    /// <param name="sources">The elements of the platform.</param>
    /// <param name="remotePeers">The number of mixer inputs.</param>
    /// <param name="echoProbe">Whether the voices pass the echo probe: without an echo reference of the whole output
    /// they are the only reference the canceller gets.</param>
    /// <returns>The description.</returns>
    public static string Playback(IPipelineSources sources, int remotePeers, bool echoProbe)
    {
        var slots = string.Concat(Enumerable.Range(0, remotePeers).Select(i =>
            $" appsrc name=slot{i} is-live=true do-timestamp=true format=time " +
            "caps=\"audio/x-raw,format=S16LE,rate=48000,channels=1,layout=interleaved\" ! " +
            "queue max-size-buffers=0 max-size-bytes=0 max-size-time=100000000 leaky=downstream ! mix."));

        var probe = echoProbe ? $"webrtcechoprobe name={ECHO_PROBE} ! audioconvert ! audioresample ! " : string.Empty;

        return $"audiomixer name=mix latency=60000000 ! audioconvert ! audioresample ! {probe}{sources.AudioSink}{slots}";
    }
}
