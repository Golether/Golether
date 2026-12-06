using System.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Golether.Media.Conference.GStreamer.Native;
using Golether.Media.Conference.GStreamer.Pipelines;

namespace Golether.Media.Conference.GStreamer.Tests;

/// <summary>
/// The encoded camera streams of the real capture pipeline, fed with a test pattern.
/// </summary>
public sealed class CameraPipelineTests
{
    /// <summary>
    /// The bitrate of the usual camera stream in the tests.
    /// </summary>
    private const int VIDEO_BITRATE = 600_000;

    /// <summary>
    /// The bitrate of the economy camera stream in the tests.
    /// </summary>
    private const int LOW_VIDEO_BITRATE = 150_000;

    /// <summary>
    /// The frame rate of the economy stream.
    /// </summary>
    private const int ECONOMY_FRAME_RATE = 10;

    /// <summary>
    /// The economy stream that was closed for a while starts again with the camera as it is now: it does not make up
    /// the pause with copies of the last frame from before it, which a participant would see as the picture of minutes
    /// ago, coming out of the encoder in a burst far faster than the frame rate.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task EconomyStream_AfterAPause_DoesNotReplayThePicture()
    {
        var skip = SkipReason();
        Assert.SkipWhen(skip is not null, skip ?? string.Empty);
        var token = TestContext.Current.CancellationToken;
        var reopened = 0.0;

        var frames = await RecordAsync("venclow", async (capture, watch) =>
        {
            Open(capture, true);
            await Task.Delay(TimeSpan.FromSeconds(1), token);
            Open(capture, false);
            await Task.Delay(TimeSpan.FromSeconds(5), token);
            reopened = watch.Elapsed.TotalSeconds;
            Open(capture, true);
            await Task.Delay(TimeSpan.FromSeconds(1.5), token);
        }, token);

        var burst = frames.Count(f => f.At >= reopened && f.At < reopened + 1);
        Assert.True(burst <= ECONOMY_FRAME_RATE * 2, $"The economy stream gave {burst} frames in the second after the pause.");
        Assert.True(burst > 0, "The economy stream came back after the pause.");
    }

    /// <summary>
    /// A request of a key frame makes the usual encoder give one at once, not at its next scheduled key frame two
    /// seconds later: a participant who lost a piece of the picture gets it whole again within a frame or two.
    /// </summary>
    /// <returns>A task that completes when the test is done.</returns>
    [Fact]
    public async Task KeyFrameRequest_IsAnsweredAtOnce()
    {
        var skip = SkipReason();
        Assert.SkipWhen(skip is not null, skip ?? string.Empty);
        var token = TestContext.Current.CancellationToken;
        var requests = new List<(double At, bool Taken)>();

        var frames = await RecordAsync("venc", async (capture, watch) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(1), token);
            for (var i = 0; i < 5; i++)
            {
                requests.Add((watch.Elapsed.TotalSeconds, KeyFrames.Request(capture.Element("venc"))));
                await Task.Delay(TimeSpan.FromMilliseconds(500), token);
            }
        }, token);

        Assert.All(requests, request => Assert.True(request.Taken, "The encoder takes the request."));
        foreach (var (at, _) in requests)
        {
            Assert.True(frames.Any(f => f.Key && f.At >= at && f.At < at + 0.3), $"A key frame follows the request at {at:0.00} s.");
        }
    }

    /// <summary>
    /// Tells why the tests cannot run here, or nothing when GStreamer is ready.
    /// </summary>
    /// <returns>The reason, or <see langword="null"/>.</returns>
    private static string? SkipReason()
    {
        var bundle = TestBundle.Find();
        if (TestBundle.SkipReason(bundle) is { } skip)
        {
            return skip;
        }

        return GstRuntime.TryInitialize(bundle, TestBundle.RegistryFile, out var reason) ? null : reason ?? "GStreamer is not available.";
    }

    /// <summary>
    /// Runs the camera pipeline with the test pattern through a scenario and notes what one of its encoders gave.
    /// </summary>
    /// <param name="sink">The appsink of the encoder.</param>
    /// <param name="scenario">What happens to the pipeline, given the time of the test.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>The moment of each encoded frame in seconds and whether it is a key frame.</returns>
    private static async Task<List<(double At, bool Key)>> RecordAsync(string sink, Func<GstPipeline, Stopwatch, Task> scenario, CancellationToken cancellationToken)
    {
        var sources = new TestPipelineSources(new WindowsPipelineSources());
        using var capture = new GstPipeline("camera", PipelineDescriptions.VideoCapture(sources, null, VIDEO_BITRATE, LOW_VIDEO_BITRATE), NullLogger.Instance);
        var watch = Stopwatch.StartNew();
        var frames = new List<(double At, bool Key)>();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        capture.Play();
        var reader = Task.Run(() => Read(capture.Element(sink), watch, frames, stop.Token), cancellationToken);
        try
        {
            await scenario(capture, watch);
        }
        finally
        {
            // A stopped pipeline lets a waiting pull go, so the reader ends before the pipeline is released.
            await stop.CancelAsync();
            capture.Break("the test is over");
            await reader.WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
        }

        lock (frames)
        {
            return [.. frames];
        }
    }

    /// <summary>
    /// Opens or closes the valve in front of the economy encoder.
    /// </summary>
    /// <param name="capture">The camera pipeline.</param>
    /// <param name="open">Whether the economy stream is needed.</param>
    private static void Open(GstPipeline capture, bool open)
        => Gst.UtilSetObjectArg(capture.Element("lowgate"), "drop", open ? "false" : "true");

    /// <summary>
    /// Notes the moment each frame of an encoder comes out and whether it is a key frame, until stopped.
    /// </summary>
    /// <param name="sink">The appsink of the encoder.</param>
    /// <param name="watch">The time of the test.</param>
    /// <param name="frames">Receives the moments in seconds.</param>
    /// <param name="cancellationToken">Stops reading.</param>
    private static void Read(nint sink, Stopwatch watch, List<(double At, bool Key)> frames, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            Samples.Pull(sink, (frame, _) =>
            {
                var key = VideoQualityPolicy.IsVp8KeyFrame(frame);
                lock (frames)
                {
                    frames.Add((watch.Elapsed.TotalSeconds, key));
                }
            });
        }
    }
}
