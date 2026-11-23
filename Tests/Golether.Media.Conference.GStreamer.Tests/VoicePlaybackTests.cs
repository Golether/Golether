using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Golether.Media.Conference.GStreamer.Native;
using Golether.Media.Conference.GStreamer.Pipelines;

namespace Golether.Media.Conference.GStreamer.Tests;

/// <summary>
/// The playback of the voices against a network that stalls, without audio devices: the sound comes out of an appsink
/// that keeps to the clock, as a loudspeaker does.
/// </summary>
public sealed class VoicePlaybackTests
{
    /// <summary>
    /// The length of one block of a voice in milliseconds, as the Opus decoder gives it.
    /// </summary>
    private const int BLOCK_MILLISECONDS = 20;

    /// <summary>
    /// A voice whose packets stopped for 0.8 s and then came all at once is heard again with the delay it had: the
    /// late sound does not pile up in front of the mixer and lag behind the lips for the rest of the session.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task Voice_CatchesUp_AfterABurstOfLatePackets()
    {
        var bundle = TestBundle.Find();
        var skip = TestBundle.SkipReason(bundle);
        Assert.SkipWhen(skip is not null, skip ?? string.Empty);
        Assert.SkipWhen(!GstRuntime.TryInitialize(bundle, TestBundle.RegistryFile, out var reason), reason ?? string.Empty);
        var token = TestContext.Current.CancellationToken;

        using var playback = new GstPipeline("playback", PipelineDescriptions.Playback(new Loudspeaker(), 1, echoProbe: false), NullLogger.Instance);
        playback.UseTimeline(GstPipeline.SystemTime());
        playback.Play();

        var watch = Stopwatch.StartNew();
        var pushed = new ConcurrentDictionary<short, double>();
        var lags = new ConcurrentQueue<(double At, double Lag)>();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        var loudspeaker = Task.Run(() => Listen(playback, watch, pushed, lags, stop.Token), token);

        await SpeakAsync(playback, watch, pushed, stallFrom: 1.0, stallTo: 1.8, end: 4.0, token);

        await stop.CancelAsync();
        Samples.Push(playback.Element("slot0"), new byte[BLOCK_MILLISECONDS * 96]);
        await loudspeaker.WaitAsync(TimeSpan.FromSeconds(5), token);

        var before = lags.Where(l => l.At < 1.0).Select(l => l.Lag).DefaultIfEmpty(double.NaN).Max();
        var after = lags.Where(l => l.At > 3.0).Select(l => l.Lag).DefaultIfEmpty(double.NaN).Max();
        Assert.True(before < 300, $"The voice plays without a stall in time ({before:0} ms).");
        Assert.True(after < 300, $"The voice catches up after the stall (it lags {after:0} ms).");
    }

    /// <summary>
    /// Pushes a voice block every 20 ms, each filled with its number, holding the blocks back during the stall and
    /// pushing them all at once after it, as a congested connection delivers them.
    /// </summary>
    /// <param name="playback">The playback pipeline.</param>
    /// <param name="watch">The time of the test.</param>
    /// <param name="pushed">Receives the moment each block was pushed, in milliseconds.</param>
    /// <param name="stallFrom">The start of the stall, in seconds.</param>
    /// <param name="stallTo">The end of the stall, in seconds.</param>
    /// <param name="end">The end of the voice, in seconds.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task that completes when the voice ends.</returns>
    private static async Task SpeakAsync(GstPipeline playback, Stopwatch watch, ConcurrentDictionary<short, double> pushed, double stallFrom, double stallTo, double end, CancellationToken cancellationToken)
    {
        var due = new Queue<short>();
        short number = 1;
        for (var block = 0; watch.Elapsed.TotalSeconds < end;)
        {
            for (; block * BLOCK_MILLISECONDS < watch.ElapsedMilliseconds; block++)
            {
                due.Enqueue(number++);
            }

            var seconds = watch.Elapsed.TotalSeconds;
            var stalled = seconds > stallFrom && seconds < stallTo;
            while (!stalled && due.TryDequeue(out var value))
            {
                var pcm = new byte[BLOCK_MILLISECONDS * 96];
                for (var i = 0; i < pcm.Length; i += 2)
                {
                    BinaryPrimitives.WriteInt16LittleEndian(pcm.AsSpan(i), value);
                }

                pushed[value] = watch.Elapsed.TotalMilliseconds;
                Samples.Push(playback.Element("slot0"), pcm);
            }

            await Task.Delay(5, cancellationToken);
        }
    }

    /// <summary>
    /// Reads what the loudspeaker plays and notes, for each block heard, how long ago it was pushed.
    /// </summary>
    /// <param name="playback">The playback pipeline.</param>
    /// <param name="watch">The time of the test.</param>
    /// <param name="pushed">The moments the blocks were pushed, in milliseconds.</param>
    /// <param name="lags">Receives the moment of hearing in seconds and the delay in milliseconds.</param>
    /// <param name="cancellationToken">Stops listening.</param>
    private static void Listen(GstPipeline playback, Stopwatch watch, ConcurrentDictionary<short, double> pushed, ConcurrentQueue<(double At, double Lag)> lags, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            Samples.Pull(playback.Element("out"), (pcm, _) =>
            {
                if (pcm.Length >= 2 && pushed.TryGetValue(BinaryPrimitives.ReadInt16LittleEndian(pcm), out var at))
                {
                    lags.Enqueue((watch.Elapsed.TotalSeconds, watch.Elapsed.TotalMilliseconds - at));
                }
            });
        }
    }

    /// <summary>
    /// A platform whose loudspeaker is an appsink that keeps to the clock.
    /// </summary>
    private sealed class Loudspeaker : IPipelineSources
    {
        /// <inheritdoc />
        public string AudioSink => "audioconvert ! audio/x-raw,format=S16LE,channels=1 ! appsink name=out sync=true max-buffers=1000 drop=false";

        /// <inheritdoc />
        public string? EchoReference => null;

        /// <inheritdoc />
        public string VideoSource(CaptureDevice? camera) => "videotestsrc is-live=true";

        /// <inheritdoc />
        public string AudioSource(CaptureDevice? microphone) => "audiotestsrc is-live=true";
    }
}
