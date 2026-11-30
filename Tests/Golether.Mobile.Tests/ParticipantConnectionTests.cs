using NSubstitute;
using Golether.Core.Data.Enums;
using Golether.Core.Networking;
using Golether.Core.Session;
using Golether.Core.Time;
using Golether.Media.Conference;
using Golether.Media.Player.Simulation;
using Golether.Mobile.Services;
using Golether.Security.Admission;
using Golether.Security.Identity;
using Golether.Security.Invites;
using Golether.Session;
using Golether.Sync.Protocol;
using Golether.Transports.Tls;

namespace Golether.Mobile.Tests;

/// <summary>
/// Tests of <see cref="ParticipantConnection"/>: what it tells the screen and what it refuses. The way back itself runs
/// against a real host in the tests of <see cref="ParticipantReconnector"/>.
/// </summary>
public sealed class ParticipantConnectionTests : IDisposable
{
    /// <summary>
    /// The services.
    /// </summary>
    private readonly StubServices _services = new();

    /// <summary>
    /// The connection.
    /// </summary>
    private readonly ParticipantConnection _connection;

    /// <summary>
    /// Initializes a new instance of the <see cref="ParticipantConnectionTests"/> class.
    /// </summary>
    public ParticipantConnectionTests()
        => _connection = new ParticipantConnection(_services, Substitute.For<IConferenceMedia>(), new CurrentSession(), "Катя");

    /// <inheritdoc />
    public void Dispose() => _services.Dispose();

    /// <summary>
    /// How the way back goes reaches the screen.
    /// </summary>
    [Fact]
    public void Report_TellsTheScreen()
    {
        var changes = 0;
        _connection.Changed += (_, _) => changes++;

        ((IReconnectionClient)_connection).Report("пробуем");

        Assert.Equal("пробуем", _connection.ReconnectMessage);
        Assert.Equal(1, changes);
    }

    /// <summary>
    /// A session this connection does not hold gets no ticket: the user may have left.
    /// </summary>
    /// <returns>A task that completes when the test ends.</returns>
    [Fact]
    public async Task GetTicket_ForAnotherSession_GivesNothing()
    {
        await using var stranger = _connection.CreateSession();

        Assert.Null(((IReconnectionClient)_connection).GetTicket(stranger));
    }

    /// <summary>
    /// A session that came back after the user left is not taken.
    /// </summary>
    /// <returns>A task that completes when the test ends.</returns>
    [Fact]
    public async Task Adopt_AfterTheUserLeft_IsRefused()
    {
        await using var ended = _connection.CreateSession();
        await using var restored = _connection.CreateSession();
        var client = (IReconnectionClient)_connection;

        var taken = await client.AdoptAsync(ended, restored, null!, TestContext.Current.CancellationToken);

        Assert.False(taken);
        Assert.Null(_connection.GetSnapshot());
    }

    /// <summary>
    /// A return of the network outside the way back changes nothing.
    /// </summary>
    [Fact]
    public void RetryNow_OutsideTheWayBack_DoesNothing()
    {
        _connection.RetryNow();

        Assert.False(_connection.IsReconnecting);
    }

    /// <summary>
    /// Requests of a user who left are dropped without a failure.
    /// </summary>
    /// <returns>A task that completes when the test ends.</returns>
    [Fact]
    public async Task Request_AfterLeaving_IsDropped()
    {
        await _connection.DisposeAsync();

        await _connection.RequestAsync(new PlaybackRequest(PlaybackRequestKind.Play, null));

        Assert.Null(_connection.GetSnapshot());
    }

    /// <summary>
    /// Closing twice is safe: the screen and the end of a session may both do it.
    /// </summary>
    /// <returns>A task that completes when the test ends.</returns>
    [Fact]
    public async Task Dispose_Twice_IsSafe()
    {
        await _connection.DisposeAsync();
        await _connection.DisposeAsync();

        Assert.Null(_connection.GetSnapshot());
    }

    /// <summary>
    /// A phone that can let people in offers to lead a session as small as the ones it hosts, with a room of its own;
    /// one that cannot does not offer.
    /// </summary>
    /// <returns>A task that completes when the test ends.</returns>
    [Fact]
    public async Task CreateSession_OffersToLeadASmallSession()
    {
        var leader = new ParticipantConnection(_services, Substitute.For<IConferenceMedia>(), new CurrentSession(), "Катя", Substitute.For<IAdmissionPrompt>());
        await using var offering = leader.CreateSession();
        await using var silent = _connection.CreateSession();

        Assert.Equal(HostConnection.MAX_PARTICIPANTS, offering.Candidacy?.MaxParticipants);
        Assert.True(RendezvousPoint.IsValidRoom(offering.Candidacy?.Room));
        Assert.Null(silent.Candidacy);
    }

    /// <summary>
    /// The host of a computer hands the session to the phone: the host sees that the phone can lead, the phone opens
    /// the session for the members the host named, answers with its addresses, waits until the host lets it go, leads
    /// the session and hands it to the screen.
    /// </summary>
    /// <returns>A task that completes when the test ends.</returns>
    [Fact]
    public async Task HandOver_ThePhoneTakesTheSessionAndLeadsIt()
    {
        var token = TestContext.Current.CancellationToken;
        using var hostIdentity = DeviceIdentity.CreateNew(TimeProvider.System);
        var hostPrompt = Substitute.For<IAdmissionPrompt>();
        hostPrompt.AskAsync(Arg.Any<AdmissionRequest>(), Arg.Any<CancellationToken>()).Returns(true);
        var listener = new TlsPeerListener(hostIdentity, new TlsTransportOptions { Port = 0 });
        listener.Start();
        await using var host = new HostSession(
            hostIdentity.PeerId,
            listener,
            new InviteRegistry(TimeProvider.System),
            new AdmissionService(hostPrompt, new AdmissionOptions(), TimeProvider.System),
            contacts: null,
            new SimulatedPlayer(SystemMonotonicClock.Instance, TimeSpan.FromHours(2)),
            SystemMonotonicClock.Instance,
            TimeProvider.System,
            "Вечер кино",
            "Вы",
            new SessionOptions());
        host.Start();
        await using var phone = new ParticipantConnection(_services, Substitute.For<IConferenceMedia>(), new CurrentSession(), "Катя", Substitute.For<IAdmissionPrompt>());
        IHostConnection? leads = null;
        phone.Promoted += (_, promoted) => leads = promoted;

        await phone.JoinAsync(host.CreateInvite([new PeerEndpoint("127.0.0.1", host.Port)]), token);
        await WaitUntilAsync(() => host.GetSnapshot().Participants.Any(p => p.HostLimit == HostConnection.MAX_PARTICIPANTS), token);
        var target = await host.HandOverAsync(_services.Identity.PeerId, hostStays: false, token);

        Assert.Equal(_services.Identity.PeerId, target.PeerId);
        Assert.Equal(_services.Host.CreateInvite(TimeSpan.FromHours(1)).Endpoints, target.Endpoints);

        // The phone leads once the host let it go, so the answer is never lost to a reset connection.
        Assert.False(_services.Host.IsLeading);
        await host.DisposeAsync();
        await WaitUntilAsync(() => leads is not null, token);
        Assert.Same(_services.Host, leads);
        Assert.True(_services.Host.IsLeading);
        Assert.Equal("Вечер кино", _services.Host.StartedAs);
        Assert.Contains(_services.Host.Vouched!, m => m.PeerId == _services.Identity.PeerId);
        Assert.Null(phone.GetSnapshot());
    }

    /// <summary>
    /// The phone that handed its session over comes to the new host before that host opened its session: the attempts
    /// that fail meanwhile show the way, not the end of the session, and the phone gets in once the host is there.
    /// </summary>
    /// <returns>A task that completes when the test ends.</returns>
    [Fact]
    public async Task Follow_BeforeTheNewHostOpened_WaitsAndGetsIn()
    {
        var token = TestContext.Current.CancellationToken;
        using var hostIdentity = DeviceIdentity.CreateNew(TimeProvider.System);
        int port;
        await using (var probe = new TlsPeerListener(hostIdentity, new TlsTransportOptions { Port = 0 }))
        {
            probe.Start();
            port = probe.Port;
        }

        var invite = new Invite
        {
            HostPeerId = hostIdentity.PeerId,
            HostName = "Олег",
            SessionName = "Вечер кино",
            Endpoints = [new PeerEndpoint("127.0.0.1", port)],
            Token = Invite.CreateToken(),
            ExpiresAt = DateTimeOffset.UtcNow.AddHours(1),
        };
        var ended = false;
        _connection.Changed += (_, _) => ended |= _connection.GetSnapshot()?.State == SessionState.Ended && !_connection.IsReconnecting;

        var following = _connection.FollowAsync(invite, token);
        await WaitUntilAsync(() => _connection.IsReconnecting, token);
        await Task.Delay(1500, token);
        Assert.False(following.IsCompleted);
        Assert.Null(_connection.GetSnapshot());

        var prompt = Substitute.For<IAdmissionPrompt>();
        prompt.AskAsync(Arg.Any<AdmissionRequest>(), Arg.Any<CancellationToken>()).Returns(true);
        var listener = new TlsPeerListener(hostIdentity, new TlsTransportOptions { Port = port });
        listener.Start();
        await using var host = new HostSession(
            hostIdentity.PeerId,
            listener,
            new InviteRegistry(TimeProvider.System),
            new AdmissionService(prompt, new AdmissionOptions(), TimeProvider.System),
            contacts: null,
            new SimulatedPlayer(SystemMonotonicClock.Instance, TimeSpan.FromHours(2)),
            SystemMonotonicClock.Instance,
            TimeProvider.System,
            "Вечер кино",
            "Олег",
            new SessionOptions());
        host.Vouch([new ParticipantInfo(_services.Identity.PeerId, "Катя", false)]);
        host.Start();
        await following;

        Assert.False(_connection.IsReconnecting);
        Assert.Equal(SessionState.Active, _connection.GetSnapshot()?.State);
        Assert.False(ended);
    }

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
}
