using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Golether.Core.Data.Enums;
using Golether.Core.Networking;
using Golether.Core.Session;
using Golether.Core.Time;
using Golether.Media.Player.Simulation;
using Golether.Media.Streaming.Caching;
using Golether.Security.Admission;
using Golether.Security.Identity;
using Golether.Security.Invites;
using Golether.Transports.Tls;

namespace Golether.Session.Tests;

/// <summary>
/// Tests of a session that changes hosts, over real TLS on loopback: the host hands the session over, or vanishes and
/// the next participant in line takes it over; the others follow, and the new host lets them in without asking.
/// </summary>
public sealed class SuccessionIntegrationTests : IAsyncLifetime
{
    /// <summary>
    /// The transport of every side.
    /// </summary>
    private static readonly TlsTransportOptions _transport = new() { Port = 0, HandshakeTimeout = TimeSpan.FromSeconds(10) };

    /// <summary>
    /// Fast session timings.
    /// </summary>
    private static readonly SessionOptions _options = new()
    {
        TickInterval = TimeSpan.FromMilliseconds(50),
        StatusInterval = TimeSpan.FromMilliseconds(200),
        SilenceTimeout = TimeSpan.FromSeconds(3),
    };

    /// <summary>
    /// The first host.
    /// </summary>
    private readonly DeviceIdentity _first = DeviceIdentity.CreateNew(TimeProvider.System);

    /// <summary>
    /// The participant next in line: it joins first and can lead.
    /// </summary>
    private readonly DeviceIdentity _next = DeviceIdentity.CreateNew(TimeProvider.System);

    /// <summary>
    /// Another participant.
    /// </summary>
    private readonly DeviceIdentity _other = DeviceIdentity.CreateNew(TimeProvider.System);

    /// <summary>
    /// The question of the first host: it lets everybody in.
    /// </summary>
    private readonly IAdmissionPrompt _firstPrompt = Substitute.For<IAdmissionPrompt>();

    /// <summary>
    /// The question of the new host: it must never be asked about the members it took over.
    /// </summary>
    private readonly IAdmissionPrompt _nextPrompt = Substitute.For<IAdmissionPrompt>();

    /// <summary>
    /// The listener the participant next in line will lead on, opened before it offers to lead.
    /// </summary>
    private TlsPeerListener _nextListener = null!;

    /// <summary>
    /// The session of the first host.
    /// </summary>
    private HostSession _host = null!;

    /// <summary>
    /// The session the participant next in line opens when it becomes the host.
    /// </summary>
    private HostSession? _newHost;

    /// <inheritdoc />
    public ValueTask InitializeAsync()
    {
        _firstPrompt.AskAsync(Arg.Any<AdmissionRequest>(), Arg.Any<CancellationToken>()).Returns(true);
        _nextPrompt.AskAsync(Arg.Any<AdmissionRequest>(), Arg.Any<CancellationToken>()).Returns(false);
        _nextListener = new TlsPeerListener(_next, _transport);
        _nextListener.Start();
        _host = CreateHost(_first, new TlsPeerListener(_first, _transport), _firstPrompt, "Вы");
        _host.Start();
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await _host.DisposeAsync();
        if (_newHost is not null)
        {
            await _newHost.DisposeAsync();
        }
        else
        {
            await _nextListener.DisposeAsync();
        }
    }

    /// <summary>
    /// The host sees who can lead, hands the session over and stays: the new host opens its session for the members,
    /// the other participant and the earlier host come to it, and nobody is asked about there.
    /// </summary>
    /// <returns>A task that completes when the test ends.</returns>
    [Fact]
    public async Task HandOver_MovesEverybodyToTheNewHost()
    {
        var token = TestContext.Current.CancellationToken;
        await using var next = CreateGuest(_next, "Марина", Offer());
        next.PromotionRequested += (_, request) => _ = PromoteAsync(next, request);
        await next.JoinAsync(Invite(), token);
        await using var other = CreateGuest(_other, "Олег", null);
        await other.JoinAsync(Invite(), token);
        await WaitUntilAsync(() => _host.GetSnapshot().Participants.Any(p => p.Info.PeerId == _next.PeerId && p.HostLimit == 5), token);
        Assert.Equal(0, _host.GetSnapshot().Participants.Single(p => p.Info.PeerId == _other.PeerId).HostLimit);
        // The host knows the address each one came to: a participant of its tunnel comes to the address of the tunnel.
        Assert.Equal(System.Net.IPAddress.Loopback, _host.GetSnapshot().Participants.Single(p => p.Info.PeerId == _other.PeerId).ReachedAt);

        var target = await _host.HandOverAsync(_next.PeerId, hostStays: true, token);

        Assert.Equal(_next.PeerId, target.PeerId);
        await WaitUntilAsync(() => other.MovedTo is not null && other.GetSnapshot().State == SessionState.Ended, token);
        Assert.Equal(_next.PeerId, other.MovedTo!.PeerId);
        Assert.False(other.ClosedByHost);

        var client = new FollowingClient(() => CreateGuest(_other, "Олег", null));
        var reconnector = new ParticipantReconnector(client, new NoWaitClock(), NullLogger<ParticipantReconnector>.Instance);
        Assert.True(await reconnector.FollowAsync(other, SuccessionInvites.For(other.MovedTo, "Вечер кино", null, null, DateTimeOffset.UtcNow), token));
        await using var formerHost = CreateGuest(_first, "Вы", null);
        await formerHost.RejoinAsync(SuccessionInvites.For(target, "Вечер кино", null, null, DateTimeOffset.UtcNow), token);

        await WaitUntilAsync(() => _newHost!.GetSnapshot().Participants.Count == 3, token);
        Assert.Equal("Вечер кино", _newHost!.SessionName);
        await _nextPrompt.DidNotReceive().AskAsync(Arg.Any<AdmissionRequest>(), Arg.Any<CancellationToken>());
        await using var adopted = client.Adopted!;
    }

    /// <summary>
    /// The new host leaves its participant session right after it answers, as the applications do: the host sees the
    /// end of that connection together with the answer and still hands the session over.
    /// </summary>
    /// <returns>A task that completes when the test ends.</returns>
    [Fact]
    public async Task HandOver_SuccessorThatLeavesAtOnce_TakesTheSession()
    {
        var token = TestContext.Current.CancellationToken;
        var next = CreateGuest(_next, "Марина", Offer());
        next.PromotionRequested += (_, request) => _ = Task.Run(async () =>
        {
            await PromoteAsync(next, request);
            await next.DisposeAsync();
        });
        await next.JoinAsync(Invite(), token);
        await WaitUntilAsync(() => _host.GetSnapshot().Participants.Any(p => p.HostLimit > 0), token);

        var target = await _host.HandOverAsync(_next.PeerId, hostStays: true, token);

        Assert.Equal(_next.PeerId, target.PeerId);
        await next.DisposeAsync();
    }

    /// <summary>
    /// The new host waits after its answer until the host lets it go: the host hands the session over and leaves, and
    /// only that ends the connection of the new host.
    /// </summary>
    /// <returns>A task that completes when the test ends.</returns>
    [Fact]
    public async Task HandOver_TheHostLetsTheSuccessorGo()
    {
        var token = TestContext.Current.CancellationToken;
        await using var next = CreateGuest(_next, "Марина", Offer());
        Task<bool>? released = null;
        next.PromotionRequested += (_, request) => released = Task.Run(async () =>
        {
            await PromoteAsync(next, request);
            return await next.WaitForReleaseAsync(token);
        });
        await next.JoinAsync(Invite(), token);
        await WaitUntilAsync(() => _host.GetSnapshot().Participants.Any(p => p.HostLimit > 0), token);

        await _host.HandOverAsync(_next.PeerId, hostStays: false, token);
        Assert.False(released!.IsCompleted);
        await _host.DisposeAsync();

        Assert.True(await released);
        Assert.Equal(SessionState.Ended, next.GetSnapshot().State);
    }

    /// <summary>
    /// A host that keeps the connection after the answer did not take it: the participant is not let go and stays.
    /// </summary>
    /// <returns>A task that completes when the test ends.</returns>
    [Fact]
    public async Task WaitForRelease_HostKeepsTheConnection_IsFalse()
    {
        var token = TestContext.Current.CancellationToken;
        await using var next = CreateGuest(_next, "Марина", Offer(), options: _options with { ReleaseTimeout = TimeSpan.FromMilliseconds(300) });
        await next.JoinAsync(Invite(), token);

        Assert.False(await next.WaitForReleaseAsync(token));
        Assert.Equal(SessionState.Active, next.GetSnapshot().State);
    }

    /// <summary>
    /// A participant that cannot open its session refuses, and the host keeps the session.
    /// </summary>
    /// <returns>A task that completes when the test ends.</returns>
    [Fact]
    public async Task HandOver_FailsWhenTheSuccessorCannotLead()
    {
        var token = TestContext.Current.CancellationToken;
        await using var next = CreateGuest(_next, "Марина", Offer());
        next.PromotionRequested += (_, _) => _ = next.AnswerPromotionAsync(null, null, CancellationToken.None);
        await next.JoinAsync(Invite(), token);
        await WaitUntilAsync(() => _host.GetSnapshot().Participants.Any(p => p.HostLimit > 0), token);

        await Assert.ThrowsAsync<InvalidOperationException>(() => _host.HandOverAsync(_next.PeerId, hostStays: false, token));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _host.HandOverAsync(_other.PeerId, hostStays: false, token));

        Assert.Equal(SessionState.Active, next.GetSnapshot().State);
        Assert.Null(next.MovedTo);
    }

    /// <summary>
    /// The host vanishes: the participant next in line takes the session over after waiting, the other one comes to
    /// it, and the new host lets it in without asking.
    /// </summary>
    /// <returns>A task that completes when the test ends.</returns>
    [Fact]
    public async Task LostHost_NextInLineTakesOver()
    {
        var token = TestContext.Current.CancellationToken;
        var next = CreateGuest(_next, "Марина", Offer());
        await next.JoinAsync(Invite(), token);
        var other = CreateGuest(_other, "Олег", null);
        await other.JoinAsync(Invite(), token);
        await WaitUntilAsync(() => other.Succession is { Successors.Count: 1 } && next.Succession is { Successors.Count: 1 }, token);
        Assert.Equal([_first.PeerId, _next.PeerId, _other.PeerId], other.Succession!.Members.Select(m => m.PeerId));

        // The host is gone for good. It goes first: a host that is still there tells the others about whoever leaves.
        await _host.DisposeAsync();
        await WaitUntilAsync(() => next.GetSnapshot().State == SessionState.Ended && other.GetSnapshot().State == SessionState.Ended, token);

        var leader = new FollowingClient(() => CreateGuest(_next, "Марина", Offer()))
        {
            TakeOver = (self, plan) =>
            {
                _newHost = CreateHost(_next, _nextListener, _nextPrompt, self.DisplayName);
                _newHost.Vouch(plan.Members);
                _newHost.Start();
                return true;
            },
        };
        Assert.True(await new ParticipantReconnector(leader, new NoWaitClock(), NullLogger<ParticipantReconnector>.Instance, TimeSpan.Zero).RunAsync(next, token));
        var follower = new FollowingClient(() => CreateGuest(_other, "Олег", null));
        Assert.True(await new ParticipantReconnector(follower, new NoWaitClock(), NullLogger<ParticipantReconnector>.Instance, TimeSpan.Zero).RunAsync(other, token));

        await using var adopted = follower.Adopted!;
        await WaitUntilAsync(() => _newHost!.GetSnapshot().Participants.Count == 2, token);
        await _nextPrompt.DidNotReceive().AskAsync(Arg.Any<AdmissionRequest>(), Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// A participant that does not follow the host (an earlier version) is sent no plan; one that follows is.
    /// </summary>
    /// <returns>A task that completes when the test ends.</returns>
    [Fact]
    public async Task Plan_GoesOnlyToFollowers()
    {
        var token = TestContext.Current.CancellationToken;
        await using var next = CreateGuest(_next, "Марина", Offer());
        await next.JoinAsync(Invite(), token);
        await using var earlier = CreateGuest(_other, "Олег", null, follows: false);
        await earlier.JoinAsync(Invite(), token);

        await WaitUntilAsync(() => next.Succession is { Successors.Count: 1 }, token);
        await Task.Delay(300, token);

        Assert.Null(earlier.Succession);
        Assert.Equal(SessionState.Active, earlier.GetSnapshot().State);
        Assert.DoesNotContain(next.Succession!.Members, m => m.PeerId == _other.PeerId);
    }

    /// <summary>
    /// Opens the session of the participant asked to lead and answers the host.
    /// </summary>
    /// <param name="session">The session of the participant.</param>
    /// <param name="request">What the host asked.</param>
    /// <returns>A task that completes when the answer was sent.</returns>
    private async Task PromoteAsync(ParticipantSession session, PromotionRequest request)
    {
        _newHost = CreateHost(_next, _nextListener, _nextPrompt, "Марина");
        _newHost.Vouch(request.Members);
        await session.AnswerPromotionAsync([new PeerEndpoint("127.0.0.1", _nextListener.Port)], null, CancellationToken.None);
        _newHost.Start();
    }

    /// <summary>
    /// Makes the offer of the participant next in line to lead on its listener.
    /// </summary>
    /// <returns>The offer.</returns>
    private HostOffer Offer() => new(5, _nextListener.Port, [new PeerEndpoint("127.0.0.1", _nextListener.Port)], RendezvousPoint.CreateRoom());

    /// <summary>
    /// Makes an invitation of the first host.
    /// </summary>
    /// <returns>The invitation.</returns>
    private Invite Invite() => _host.CreateInvite([new PeerEndpoint("127.0.0.1", _host.Port)]);

    /// <summary>
    /// Creates the session of a host.
    /// </summary>
    /// <param name="identity">The device.</param>
    /// <param name="listener">Its started listener.</param>
    /// <param name="prompt">Its question about newcomers.</param>
    /// <param name="name">The name of the host.</param>
    /// <returns>The session, not started.</returns>
    private static HostSession CreateHost(DeviceIdentity identity, TlsPeerListener listener, IAdmissionPrompt prompt, string name)
    {
        if (listener.Port == 0)
        {
            listener.Start();
        }

        return new HostSession(
            identity.PeerId,
            listener,
            new InviteRegistry(TimeProvider.System),
            new AdmissionService(prompt, new AdmissionOptions(), TimeProvider.System),
            contacts: null,
            new SimulatedPlayer(SystemMonotonicClock.Instance, TimeSpan.FromHours(2)),
            SystemMonotonicClock.Instance,
            TimeProvider.System,
            "Вечер кино",
            name,
            _options);
    }

    /// <summary>
    /// Creates the session of a participant.
    /// </summary>
    /// <param name="identity">The device.</param>
    /// <param name="name">The name of the participant.</param>
    /// <param name="offer">Its offer to lead, or <see langword="null"/>.</param>
    /// <param name="follows">Whether it follows the session to another host.</param>
    /// <param name="options">Its timings, or <see langword="null"/> for the fast ones of these tests.</param>
    /// <returns>The session.</returns>
    private static ParticipantSession CreateGuest(DeviceIdentity identity, string name, HostOffer? offer, bool follows = true, SessionOptions? options = null)
        => new(
            identity.PeerId,
            new TlsPeerConnector(identity, _transport),
            new SimulatedPlayer(SystemMonotonicClock.Instance, TimeSpan.FromHours(2)),
            new NullRegistry(),
            SystemMonotonicClock.Instance,
            TimeProvider.System,
            name,
            options ?? _options)
        {
            FollowsMoves = follows,
            Candidacy = offer,
        };

    /// <summary>
    /// Waits until a condition holds.
    /// </summary>
    /// <param name="condition">The condition.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the condition holds.</returns>
    private static async Task WaitUntilAsync(Func<bool> condition, CancellationToken cancellationToken)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("The condition was not met in time.");
            }

            await Task.Delay(25, cancellationToken);
        }
    }

    /// <summary>
    /// The application around a participant that follows the session to another host.
    /// </summary>
    /// <param name="create">Creates the sessions of the attempts.</param>
    private sealed class FollowingClient(Func<ParticipantSession> create) : IReconnectionClient
    {
        /// <summary>
        /// Gets or sets what taking the session over does; it fails when <see langword="null"/>.
        /// </summary>
        public Func<HostCandidate, SuccessionPlan, bool>? TakeOver { get; init; }

        /// <summary>
        /// Gets the session the participant ended up in.
        /// </summary>
        public ParticipantSession? Adopted { get; private set; }

        /// <inheritdoc />
        public Invite? GetTicket(ParticipantSession ended) => ended.ReconnectInvite;

        /// <inheritdoc />
        public ParticipantSession CreateSession() => create();

        /// <inheritdoc />
        public Task<bool> AdoptAsync(ParticipantSession ended, ParticipantSession session, Invite ticket, CancellationToken cancellationToken)
        {
            Adopted = session;
            return Task.FromResult(true);
        }

        /// <inheritdoc />
        public Task<bool> TakeOverAsync(ParticipantSession ended, HostCandidate self, SuccessionPlan plan, CancellationToken cancellationToken)
            => Task.FromResult(TakeOver?.Invoke(self, plan) ?? false);

        /// <inheritdoc />
        public void Report(string text)
        {
        }
    }

    /// <summary>
    /// A clock that does not wait: the timers of the attempts fire at once.
    /// </summary>
    private sealed class NoWaitClock : TimeProvider
    {
        /// <inheritdoc />
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
            => System.CreateTimer(callback, state, TimeSpan.Zero, period);
    }

    /// <summary>
    /// Registers nothing: these tests show no film.
    /// </summary>
    private sealed class NullRegistry : IMediaUriRegistry
    {
        /// <inheritdoc />
        public Uri Register(Func<Stream> factory) => new("golether://test");

        /// <inheritdoc />
        public void Unregister(Uri uri)
        {
        }
    }
}
