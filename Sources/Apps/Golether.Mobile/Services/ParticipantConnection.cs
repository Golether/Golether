using Microsoft.Extensions.Logging;
using Golether.Core.Data.Enums;
using Golether.Core.Networking;
using Golether.Core.Session;
using Golether.Core.Time;
using Golether.Localization;
using Golether.Media.Conference;
using Golether.Media.Player.Mpv;
using Golether.Media.Streaming.Caching;
using Golether.Security.Admission;
using Golether.Security.Invites;
using Golether.Session;
using Golether.Session.Hosting;
using Golether.Sync.Protocol;
using Golether.Transports.Rendezvous;
using Golether.Transports.Tls;
using Golether.Transports.WebRtc;

namespace Golether.Mobile.Services;

/// <summary>
/// The place of this device in a session: the session of the moment and the way back to it. A phone changes networks,
/// and the first session is replaced by a new one after every such change.
/// </summary>
public sealed class ParticipantConnection : IParticipantConnection, IReconnectionClient
{
    /// <summary>
    /// How much of the film is kept in memory: a phone is closed by the system for using as much as a computer may,
    /// and the part read ahead of the picture (128 MiB) must still fit.
    /// </summary>
    private const long MEDIA_CACHE_CAPACITY = 256L * 1024 * 1024;

    /// <summary>
    /// How many times the phone tries to come to the participant it handed its session to: the new host opens its
    /// session only once this phone let it go.
    /// </summary>
    private const int FOLLOW_ATTEMPTS = 8;

    /// <summary>
    /// The pause between the attempts to come to the new host.
    /// </summary>
    private static readonly TimeSpan _followRetry = TimeSpan.FromSeconds(1);

    /// <summary>
    /// The services.
    /// </summary>
    private readonly IMobileServices _services;

    /// <summary>
    /// The cameras and voices.
    /// </summary>
    private readonly IConferenceMedia _conference;

    /// <summary>
    /// The way through the signalling, made with the first session that needs it.
    /// </summary>
    private WebRtcSessionConnector? _signalConnector;

    /// <summary>
    /// What follows the session of the moment: the chat, the pen and the shown pictures.
    /// </summary>
    private readonly CurrentSession _current;

    /// <summary>
    /// The name shown to others.
    /// </summary>
    private readonly string _displayName;

    /// <summary>
    /// Asks the user whether a participant may come in when this device takes the session over, or <see langword="null"/>
    /// when it does not offer to lead.
    /// </summary>
    private readonly IAdmissionPrompt? _prompt;

    /// <summary>
    /// The logger.
    /// </summary>
    private readonly ILogger<ParticipantConnection> _logger;

    /// <summary>
    /// The pieces of the film this phone downloaded, kept for the session that comes back after a broken connection.
    /// </summary>
    private readonly ChunkCacheKeeper _mediaCaches = new();

    /// <summary>
    /// The session of the moment, <see langword="null"/> once the user left.
    /// </summary>
    private ParticipantSession? _session;

    /// <summary>
    /// The session this device answered that it leads, <see langword="null"/> otherwise: its end is the host letting
    /// it go, not a broken connection or the end of the session.
    /// </summary>
    private volatile ParticipantSession? _released;

    /// <summary>
    /// The ticket to come back with, <see langword="null"/> until the host has let the device in.
    /// </summary>
    private Invite? _ticket;

    /// <summary>
    /// Stops the way back, <see langword="null"/> when the device is not on it.
    /// </summary>
    private CancellationTokenSource? _reconnecting;

    /// <summary>
    /// Whether the phone is on its way to the participant it handed its session to: the screen keeps the session, with
    /// the way shown over it, and an attempt that fails ends nothing.
    /// </summary>
    private volatile bool _following;

    /// <summary>
    /// Whether the user left: the way to the new host stops.
    /// </summary>
    private volatile bool _left;

    /// <summary>
    /// The reason of the end when the way back failed.
    /// </summary>
    private string? _failure;

    /// <summary>
    /// The attempts to come back that run now, <see langword="null"/> outside them.
    /// </summary>
    private ParticipantReconnector? _reconnector;

    /// <summary>
    /// The picture of the user, sent into every session this connection joins, or <see langword="null"/>.
    /// </summary>
    private byte[]? _avatar;

    /// <summary>
    /// Initializes a new instance of the <see cref="ParticipantConnection"/> class.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="conference">The cameras and voices.</param>
    /// <param name="current">What follows the session of the moment.</param>
    /// <param name="displayName">The name shown to others.</param>
    /// <param name="prompt">Asks the user whether a participant may come in when this device takes the session over, or
    /// <see langword="null"/> when it does not offer to lead.</param>
    public ParticipantConnection(IMobileServices services, IConferenceMedia conference, CurrentSession current, string displayName, IAdmissionPrompt? prompt = null)
    {
        _services = services ?? throw new ArgumentNullException(nameof(services));
        _conference = conference ?? throw new ArgumentNullException(nameof(conference));
        _current = current ?? throw new ArgumentNullException(nameof(current));
        _displayName = displayName;
        _prompt = prompt;
        _logger = services.LoggerFactory.CreateLogger<ParticipantConnection>();
    }

    /// <inheritdoc />
    public event EventHandler? Changed;

    /// <inheritdoc />
    public event EventHandler<AvatarUpdate>? AvatarReceived;

    /// <inheritdoc />
    public event EventHandler<IHostConnection>? Promoted;

    /// <inheritdoc />
    public bool IsReconnecting => _reconnecting is not null || _following;

    /// <inheritdoc />
    public string ReconnectMessage { get; private set; } = string.Empty;

    /// <inheritdoc />
    public string? EndReason => _failure ?? _session?.EndReason;

    /// <inheritdoc />
    public Task JoinAsync(Invite invite, CancellationToken cancellationToken)
        => EnterAsync(invite, returning: false, cancellationToken);

    /// <inheritdoc />
    public async Task FollowAsync(Invite invite, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(invite);

        // The screen keeps the session with the way shown over it: an attempt that fails before the new host opened
        // its session must not look like the end of the session.
        _following = true;
        ReconnectMessage = Texts.Format("Session.Reconnect.Moving", invite.HostName);
        Changed?.Invoke(this, EventArgs.Empty);
        try
        {
            for (var attempt = 1; ; attempt++)
            {
                if (_left)
                {
                    throw new OperationCanceledException("The user left on the way to the new host.");
                }

                try
                {
                    await EnterAsync(invite, returning: true, cancellationToken);
                    return;
                }
                catch (SessionJoinException) when (attempt < FOLLOW_ATTEMPTS && !_left)
                {
                    // The new host has not opened its session yet: the failed attempt is let go before the next one.
                    if (Interlocked.Exchange(ref _session, null) is { } failed)
                    {
                        _current.Detach();
                        await failed.DisposeAsync();
                    }

                    await Task.Delay(_followRetry, TimeProvider.System, cancellationToken);
                }
            }
        }
        finally
        {
            _following = false;
            ReconnectMessage = string.Empty;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <inheritdoc />
    public async Task SetAvatarAsync(byte[]? image)
    {
        _avatar = image;

        if (_session is { } session)
        {
            await SendAvatarAsync(session, CancellationToken.None);
        }
    }

    /// <inheritdoc />
    /// <remarks>Nothing on the way to the new host: the screen keeps the session as it was until this device is in.</remarks>
    public SessionSnapshot? GetSnapshot() => _following ? null : _session?.GetSnapshot();

    /// <inheritdoc />
    public void RetryNow() => _reconnector?.Retry();

    /// <inheritdoc />
    public Task RequestAsync(PlaybackRequest request)
        => _session is { } session ? session.RequestAsync(request, CancellationToken.None) : Task.CompletedTask;

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        _left = true;
        var reconnecting = Interlocked.Exchange(ref _reconnecting, null);
        if (reconnecting is not null)
        {
            await reconnecting.CancelAsync();
        }

        _ticket = null;
        _mediaCaches.Clear();
        var session = Interlocked.Exchange(ref _session, null);

        // A device that took the session over holds no session here any more, and what follows the session follows
        // the one it leads.
        if (session is not null)
        {
            _current.Detach();
            await session.DisposeAsync();
        }

        if (Interlocked.Exchange(ref _signalConnector, null) is { } connector)
        {
            await connector.DisposeAsync();
        }
    }

    /// <inheritdoc />
    Invite? IReconnectionClient.GetTicket(ParticipantSession ended) => ReferenceEquals(_session, ended) ? _ticket : null;

    /// <inheritdoc />
    async Task<bool> IReconnectionClient.AdoptAsync(ParticipantSession ended, ParticipantSession session, Invite ticket, CancellationToken cancellationToken)
    {
        if (!ReferenceEquals(Interlocked.CompareExchange(ref _session, session, ended), ended))
        {
            return false;
        }

        _ticket = session.ReconnectInvite ?? ticket;
        _current.Attach(session);
        await SendAvatarAsync(session, cancellationToken);

        return true;
    }

    /// <inheritdoc />
    async Task<bool> IReconnectionClient.TakeOverAsync(ParticipantSession ended, HostCandidate self, SuccessionPlan plan, CancellationToken cancellationToken)
    {
        if (_prompt is not { } prompt)
        {
            return false;
        }

        var host = _services.CreateHost(_conference, _current, prompt);
        try
        {
            OpenSuccessor(host, ended, self.Room, plan.Members);
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning("The session was not taken over: {Reason}", ex.Message);
            await host.DisposeAsync();
            return false;
        }

        return await SwitchToHostAsync(ended, host);
    }

    /// <inheritdoc />
    void IReconnectionClient.Report(string text)
    {
        ReconnectMessage = text;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc />
    public ParticipantSession CreateSession()
    {
        var connector = new TlsPeerConnector(_services.Identity, new TlsTransportOptions());
        if (_signalConnector is null && _services.DataLinks is { } links)
        {
            _signalConnector = new WebRtcSessionConnector(DeviceSigners.From(_services.Identity), links, logger: _services.LoggerFactory.CreateLogger<WebRtcSessionConnector>());
        }

        var session = new ParticipantSession(
            _services.Identity.PeerId,
            connector,
            _services.Playback,
            new MpvMediaUriRegistry(),
            SystemMonotonicClock.Instance,
            TimeProvider.System,
            _displayName,
            new SessionOptions { MediaCacheCapacity = MEDIA_CACHE_CAPACITY },
            _services.LoggerFactory,
            _conference,
            new RendezvousPeerConnector(connector, new RendezvousDialer()),
            _signalConnector)
        {
            // The phone follows the session to another host, and offers to lead a small one itself.
            FollowsMoves = true,
            Candidacy = _prompt is null ? null : CreateOffer(),
            MediaCaches = _mediaCaches,
        };

        session.Changed += (_, _) => OnSessionChanged(session);
        session.AvatarReceived += (_, update) => AvatarReceived?.Invoke(this, update);

        // Off the loop that reads the host: becoming the host releases this session, and its release waits for that loop.
        session.PromotionRequested += (_, request) => _ = Task.Run(() => PromoteAsync(session, request));
        return session;
    }

    /// <summary>
    /// Makes the offer of this device to lead the session it joins after its host: a small session on the usual port,
    /// the addresses of that port and a room of its own on the rendezvous server of the session (a phone seldom has an
    /// open port, so the others mostly find it there).
    /// </summary>
    /// <returns>The offer.</returns>
    private static HostOffer CreateOffer()
    {
        const int PORT = TlsTransportOptions.DEFAULT_PORT;

        IReadOnlyList<PeerEndpoint> endpoints;
        try
        {
            endpoints = EndpointDiscovery.Discover(PORT, []);
        }
        catch (System.Net.NetworkInformation.NetworkInformationException)
        {
            // Without addresses the others still find this device through its room.
            endpoints = [];
        }

        return new HostOffer(HostConnection.MAX_PARTICIPANTS, PORT, endpoints, RendezvousPoint.CreateRoom());
    }

    /// <summary>
    /// Becomes the host because the host asked: opens the session, tells the host how it is reached and takes the place
    /// of the participant session. A session that cannot be opened is a refusal the host learns about.
    /// </summary>
    /// <param name="session">The session of this participant.</param>
    /// <param name="request">What the host asked.</param>
    /// <returns>A task that completes when this device hosts the session or refused.</returns>
    private async Task PromoteAsync(ParticipantSession session, PromotionRequest request)
    {
        IHostConnection? host = null;
        try
        {
            if (_prompt is not { } prompt || !ReferenceEquals(_session, session))
            {
                throw new InvalidOperationException("The session asked to lead is not the current one.");
            }

            host = _services.CreateHost(_conference, _current, prompt);
            var room = session.Candidacy?.Room;
            var invite = OpenSuccessor(host, session, room, request.Members);
            _released = session;
            await session.AnswerPromotionAsync(invite.Endpoints, invite.Rendezvous?.Room, CancellationToken.None);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or ObjectDisposedException)
        {
            _logger.LogWarning("The session was not taken over: {Reason}", ex.Message);
            _released = null;
            if (host is not null)
            {
                await host.DisposeAsync();
            }

            await AnswerRefusalAsync(session);
            return;
        }

        // The host closes the connection once it sent the others on; leaving first could reset the connection and
        // lose the answer. A host that keeps it did not take the answer: this device stays a participant.
        if (!await session.WaitForReleaseAsync(CancellationToken.None))
        {
            _logger.LogWarning("The host did not take the answer: the session stays with it");
            _released = null;
            await host.DisposeAsync();
            return;
        }

        await SwitchToHostAsync(session, host);
    }

    /// <summary>
    /// Opens the session this device takes over: the same name, the rendezvous server and signalling of the session
    /// with the room this device offered.
    /// </summary>
    /// <param name="host">The session to open.</param>
    /// <param name="session">The session of this participant.</param>
    /// <param name="room">The room this device offered.</param>
    /// <param name="members">The members who will come.</param>
    /// <returns>The invitation with the addresses the others reach the session at.</returns>
    /// <exception cref="InvalidOperationException">The session could not be opened.</exception>
    private Invite OpenSuccessor(IHostConnection host, ParticipantSession session, string? room, IReadOnlyList<ParticipantInfo> members)
    {
        var invitation = session.Invitation;
        var rendezvous = invitation?.Rendezvous is { } point && RendezvousPoint.IsValidRoom(room) ? new RendezvousPoint(point.Server, room) : null;

        return host.OpenForSuccession(session.GetSnapshot().SessionName, _displayName, rendezvous, invitation?.Signal, members);
    }

    /// <summary>
    /// Tells the host that this device cannot lead; the connection may be gone already.
    /// </summary>
    /// <param name="session">The session of this participant.</param>
    /// <returns>A task that completes when the answer was sent or could not be.</returns>
    private static async Task AnswerRefusalAsync(ParticipantSession session)
    {
        try
        {
            await session.AnswerPromotionAsync(null, null, CancellationToken.None);
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException)
        {
            // The host waits for its answer only so long, and learns the same from the silence.
        }
    }

    /// <summary>
    /// Puts the session this device opened as the host in the place of its participant session and hands it to the
    /// screen.
    /// </summary>
    /// <param name="session">The participant session that ends.</param>
    /// <param name="host">The opened session, not started yet.</param>
    /// <returns><see langword="false"/> when the user left meanwhile and the opened session was closed.</returns>
    private async Task<bool> SwitchToHostAsync(ParticipantSession session, IHostConnection host)
    {
        if (!ReferenceEquals(Interlocked.CompareExchange(ref _session, null, session), session))
        {
            await host.DisposeAsync();
            return false;
        }

        // The participant session shares the player and the cameras with the new one: it is released before the new
        // one starts, or its shutdown would stop what the new session has just started.
        _ticket = null;
        _mediaCaches.Clear();
        _current.Detach();
        await session.DisposeAsync();
        await host.LeadAsync();

        Promoted?.Invoke(this, host);
        return true;
    }

    /// <summary>
    /// Connects to the host of an invitation and makes the session the one of the moment.
    /// </summary>
    /// <param name="invite">The invitation.</param>
    /// <param name="returning">Whether this device comes as a member the host knows, not a newcomer.</param>
    /// <param name="cancellationToken">Stops joining.</param>
    /// <returns>A task that completes when the host has answered.</returns>
    private async Task EnterAsync(Invite invite, bool returning, CancellationToken cancellationToken)
    {
        var session = CreateSession();
        _session = session;
        _current.Attach(session);

        if (returning)
        {
            await session.RejoinAsync(invite, cancellationToken);
        }
        else
        {
            await session.JoinAsync(invite, cancellationToken);
        }

        _ticket = session.ReconnectInvite;
        await SendAvatarAsync(session, cancellationToken);
    }

    /// <summary>
    /// Sends the picture of the user into a session; a broken connection is no failure, the way back sends it again.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="cancellationToken">Stops sending.</param>
    /// <returns>A task that completes when the picture is sent.</returns>
    private async Task SendAvatarAsync(ParticipantSession session, CancellationToken cancellationToken)
    {
        if (_avatar is not { Length: > 0 } avatar)
        {
            return;
        }

        try
        {
            await session.SendAvatarAsync(avatar, cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException or OperationCanceledException)
        {
            // The connection broke: the way back sends the picture again.
        }
    }

    /// <summary>
    /// Starts the way back when the connection of the session of the moment broke.
    /// </summary>
    /// <param name="session">The session that changed.</param>
    private void OnSessionChanged(ParticipantSession session)
    {
        // The host lets the device that leads now go: the screen waits for the new session, not for this end.
        if (ReferenceEquals(_released, session))
        {
            return;
        }

        if (session.GetSnapshot().State == SessionState.Ended)
        {
            StartReconnecting(session);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Starts coming back to the session. Only a broken connection is restored: when the host ended the session or
    /// removed this device, knocking again would only bother the host.
    /// </summary>
    /// <param name="session">The session that ended.</param>
    private void StartReconnecting(ParticipantSession session)
    {
        if (!ReferenceEquals(_session, session) || session.ClosedByHost || _ticket is null)
        {
            return;
        }

        var cancellation = new CancellationTokenSource();
        if (Interlocked.CompareExchange(ref _reconnecting, cancellation, null) is not null)
        {
            cancellation.Dispose();
            return;
        }

        _ = ReconnectAsync(session, cancellation);
    }

    /// <summary>
    /// Goes back to the session and remembers why it ended if that did not work.
    /// </summary>
    /// <param name="ended">The session that ended.</param>
    /// <param name="cancellation">Stops the way back.</param>
    /// <returns>A task that completes when the session is back or the attempts stop.</returns>
    private async Task ReconnectAsync(ParticipantSession ended, CancellationTokenSource cancellation)
    {
        try
        {
            var logger = _services.LoggerFactory.CreateLogger<ParticipantReconnector>();
            var reconnector = new ParticipantReconnector(this, TimeProvider.System, logger);
            _reconnector = reconnector;
            var restored = ended.MovedTo is { } target
                ? await reconnector.FollowAsync(ended, SuccessionInvites.For(target, ended.GetSnapshot().SessionName, ended.Invitation?.Rendezvous, ended.Invitation?.Signal, TimeProvider.System.GetUtcNow()), cancellation.Token)
                : await reconnector.RunAsync(ended, cancellation.Token);
            _failure = restored ? null : Texts.Get("Session.Reconnect.Failed");
        }
        catch (OperationCanceledException)
        {
            // The user left, and the view has already gone on.
        }
        catch (Exception ex) when (ex is not (OutOfMemoryException or StackOverflowException))
        {
            _failure = ex.Message;
        }
        finally
        {
            _reconnector = null;
            Interlocked.CompareExchange(ref _reconnecting, null, cancellation);
            ReconnectMessage = string.Empty;
            cancellation.Dispose();
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
