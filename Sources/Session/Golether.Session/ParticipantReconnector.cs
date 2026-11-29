using System.Globalization;
using Microsoft.Extensions.Logging;
using Golether.Localization;
using Golether.Security.Invites;

namespace Golether.Session;

/// <summary>
/// Brings a participant back after the connection to the host broke: the ticket from the session is used, so no new
/// invitation is needed, and the host is asked again on every attempt. When the host does not come back, the
/// participant goes to the next host of the plan of succession, or becomes the host itself when it is next. When the
/// host handed the session to another one, the participant follows it there.
/// </summary>
public sealed class ParticipantReconnector
{
    /// <summary>
    /// The number of attempts.
    /// </summary>
    private const int ATTEMPTS = 8;

    /// <summary>
    /// The waits before the attempts; the last one repeats.
    /// </summary>
    private static readonly TimeSpan[] _delays =
    [
        TimeSpan.FromSeconds(2),
        TimeSpan.FromSeconds(3),
        TimeSpan.FromSeconds(5),
        TimeSpan.FromSeconds(10),
        TimeSpan.FromSeconds(20),
        TimeSpan.FromSeconds(30),
    ];

    /// <summary>
    /// The waits before the attempts to reach a successor: it needs a few seconds to open its session.
    /// </summary>
    private static readonly TimeSpan[] _successorDelays =
    [
        TimeSpan.FromSeconds(3),
        TimeSpan.FromSeconds(5),
        TimeSpan.FromSeconds(8),
    ];

    /// <summary>
    /// The waits before the attempts to reach the host the session moved to: it has opened its session already.
    /// </summary>
    private static readonly TimeSpan[] _moveDelays =
    [
        TimeSpan.FromSeconds(1),
        TimeSpan.FromSeconds(2),
        TimeSpan.FromSeconds(3),
        TimeSpan.FromSeconds(5),
        TimeSpan.FromSeconds(8),
        TimeSpan.FromSeconds(13),
    ];

    /// <summary>
    /// How long the host is waited for before the session goes to its successor, by default: the first five attempts.
    /// </summary>
    private static readonly TimeSpan _defaultSuccessionAfter = TimeSpan.FromSeconds(40);

    /// <summary>
    /// The application that holds the session.
    /// </summary>
    private readonly IReconnectionClient _client;

    /// <summary>
    /// The clock of the waits.
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// The logger.
    /// </summary>
    private readonly ILogger<ParticipantReconnector> _logger;

    /// <summary>
    /// How long the host is waited for before the session goes to its successor.
    /// </summary>
    private readonly TimeSpan _successionAfter;

    /// <summary>
    /// Ends the current wait.
    /// </summary>
    private readonly SemaphoreSlim _retry = new(0, 1);

    /// <summary>
    /// Initializes a new instance of the <see cref="ParticipantReconnector"/> class.
    /// </summary>
    /// <param name="client">The application that holds the session.</param>
    /// <param name="timeProvider">The clock of the waits.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="successionAfter">How long the host is waited for before the session goes to its successor;
    /// 40 seconds when <see langword="null"/>.</param>
    public ParticipantReconnector(IReconnectionClient client, TimeProvider timeProvider, ILogger<ParticipantReconnector> logger, TimeSpan? successionAfter = null)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _successionAfter = successionAfter ?? _defaultSuccessionAfter;
    }

    /// <summary>
    /// How one attempt to join ended.
    /// </summary>
    private enum Outcome
    {
        /// <summary>
        /// The session is back.
        /// </summary>
        Joined,

        /// <summary>
        /// The host was not reached or the connection broke; another attempt may work.
        /// </summary>
        Failed,

        /// <summary>
        /// The host answered and said no.
        /// </summary>
        Refused,

        /// <summary>
        /// The user left meanwhile.
        /// </summary>
        Left,
    }

    /// <summary>
    /// Starts the next attempt without waiting any longer: the network is back. Kept for the next wait when no wait runs.
    /// </summary>
    public void Retry()
    {
        try
        {
            _retry.Release();
        }
        catch (SemaphoreFullException)
        {
            // One signal is enough for the next attempt.
        }
    }

    /// <summary>
    /// Tries to come back to the session, waiting longer after every failed attempt. When the host has not come back
    /// for a while and the session has a plan of succession, the session goes on with the next host of the plan.
    /// </summary>
    /// <param name="ended">The session that ended.</param>
    /// <param name="cancellationToken">Stops the attempts.</param>
    /// <returns><see langword="true"/> when the session is back.</returns>
    /// <exception cref="OperationCanceledException">The attempts were stopped.</exception>
    public async Task<bool> RunAsync(ParticipantSession ended, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ended);

        var lost = _timeProvider.GetTimestamp();
        for (var attempt = 1; attempt <= ATTEMPTS && !cancellationToken.IsCancellationRequested; attempt++)
        {
            var delay = _delays[Math.Min(attempt - 1, _delays.Length - 1)];
            _client.Report(Texts.Format("Session.Reconnect.Lost", attempt, ATTEMPTS, delay.TotalSeconds.ToString("0", CultureInfo.InvariantCulture)));
            await WaitAsync(delay, cancellationToken).ConfigureAwait(false);

            if (_client.GetTicket(ended) is not { } ticket)
            {
                return false;
            }

            _client.Report(Texts.Format("Session.Reconnect.Trying", attempt, ATTEMPTS));
            _logger.LogInformation("Reconnect attempt {Attempt} of {Limit}", attempt, ATTEMPTS);
            var outcome = await TryJoinAsync(ended, ticket, cancellationToken).ConfigureAwait(false);
            if (outcome == Outcome.Joined)
            {
                _client.Report(Texts.Get("Session.Reconnect.Restored"));
                _logger.LogInformation("Back in the session after reconnect attempt {Attempt}", attempt);
                return true;
            }

            if (outcome == Outcome.Left)
            {
                return false;
            }

            if (outcome == Outcome.Refused)
            {
                // The host answered and said no: asking again would only bother it, and it is there to lead.
                break;
            }

            if (_timeProvider.GetElapsedTime(lost) >= _successionAfter && ended.Succession is { Successors.Count: > 0 } plan)
            {
                return await SucceedAsync(ended, plan, cancellationToken).ConfigureAwait(false);
            }
        }

        cancellationToken.ThrowIfCancellationRequested();

        _client.Report(Texts.Get("Session.Reconnect.Failed"));
        _logger.LogWarning("The session could not be restored");
        return false;
    }

    /// <summary>
    /// Follows the session to the host it moved to.
    /// </summary>
    /// <param name="ended">The session that ended with the move.</param>
    /// <param name="ticket">The way to the new host.</param>
    /// <param name="cancellationToken">Stops the attempts.</param>
    /// <returns><see langword="true"/> when this device is in the session of the new host.</returns>
    /// <exception cref="OperationCanceledException">The attempts were stopped.</exception>
    public async Task<bool> FollowAsync(ParticipantSession ended, Invite ticket, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ended);
        ArgumentNullException.ThrowIfNull(ticket);

        _client.Report(Texts.Format("Session.Reconnect.Moving", ticket.HostName));
        if (await TryEachAsync(ended, ticket, _moveDelays, cancellationToken).ConfigureAwait(false))
        {
            _client.Report(Texts.Format("Session.Reconnect.Moved", ticket.HostName));
            return true;
        }

        cancellationToken.ThrowIfCancellationRequested();
        _client.Report(Texts.Get("Session.Reconnect.Failed"));
        _logger.LogWarning("The session did not reach the host it moved to");
        return false;
    }

    /// <summary>
    /// Goes on with the next host of the plan: becomes the host when this device is next, and otherwise joins the
    /// successors in their order until one of them answers.
    /// </summary>
    /// <param name="ended">The session whose host vanished.</param>
    /// <param name="plan">Its plan of succession.</param>
    /// <param name="cancellationToken">Stops the attempts.</param>
    /// <returns><see langword="true"/> when the session goes on.</returns>
    private async Task<bool> SucceedAsync(ParticipantSession ended, SuccessionPlan plan, CancellationToken cancellationToken)
    {
        var sessionName = ended.GetSnapshot().SessionName;
        foreach (var next in plan.Successors)
        {
            if (_client.GetTicket(ended) is null)
            {
                return false;
            }

            if (next.PeerId == ended.LocalPeer)
            {
                _client.Report(Texts.Get("Session.Reconnect.TakingOver"));
                _logger.LogInformation("The host did not come back: this device takes the session over");
                await ended.DisposeAsync().ConfigureAwait(false);
                if (await _client.TakeOverAsync(ended, next, plan, cancellationToken).ConfigureAwait(false))
                {
                    return true;
                }

                // The others give up on this device after their attempts and go to the next one; so does this one.
                continue;
            }

            _client.Report(Texts.Format("Session.Reconnect.Successor", next.DisplayName));
            _logger.LogInformation("The host did not come back: joining {Peer}", next.PeerId.ToShortString());
            var ticket = SuccessionInvites.For(next, sessionName, ended.Invitation?.Rendezvous, ended.Invitation?.Signal, _timeProvider.GetUtcNow());
            if (await TryEachAsync(ended, ticket, _successorDelays, cancellationToken).ConfigureAwait(false))
            {
                _client.Report(Texts.Format("Session.Reconnect.Moved", next.DisplayName));
                return true;
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        _client.Report(Texts.Get("Session.Reconnect.Failed"));
        _logger.LogWarning("No successor of the host could be reached");
        return false;
    }

    /// <summary>
    /// Tries to join a host once after each of the waits.
    /// </summary>
    /// <param name="ended">The session being replaced.</param>
    /// <param name="ticket">The way to the host.</param>
    /// <param name="delays">The waits before the attempts.</param>
    /// <param name="cancellationToken">Stops the attempts.</param>
    /// <returns><see langword="true"/> when the session is joined.</returns>
    private async Task<bool> TryEachAsync(ParticipantSession ended, Invite ticket, IReadOnlyList<TimeSpan> delays, CancellationToken cancellationToken)
    {
        foreach (var delay in delays)
        {
            await WaitAsync(delay, cancellationToken).ConfigureAwait(false);
            if (_client.GetTicket(ended) is null)
            {
                return false;
            }

            switch (await TryJoinAsync(ended, ticket, cancellationToken).ConfigureAwait(false))
            {
                case Outcome.Joined:
                    return true;
                case Outcome.Left:
                case Outcome.Refused:
                    return false;
            }
        }

        return false;
    }

    /// <summary>
    /// Makes one attempt to join a host in place of the ended session.
    /// </summary>
    /// <param name="ended">The session being replaced.</param>
    /// <param name="ticket">The way to the host.</param>
    /// <param name="cancellationToken">Stops the attempts.</param>
    /// <returns>How the attempt ended.</returns>
    private async Task<Outcome> TryJoinAsync(ParticipantSession ended, Invite ticket, CancellationToken cancellationToken)
    {
        // The ended session shares the player and the cameras with the new one. It is released before the new one
        // starts: released afterwards, its shutdown would stop the film and the cameras the new session has just
        // started.
        await ended.DisposeAsync().ConfigureAwait(false);
        var session = _client.CreateSession();
        try
        {
            await session.RejoinAsync(ticket, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException))
        {
            // Whatever went wrong, the half-open session is released: left behind, it would keep its connection and
            // its loops for ever.
            var refused = session.ClosedByHost;
            await session.DisposeAsync().ConfigureAwait(false);
            _logger.LogInformation("The attempt to join {Peer} failed: {Error}", ticket.HostPeerId.ToShortString(), ex.Message);
            return refused ? Outcome.Refused : Outcome.Failed;
        }
        catch (OperationCanceledException)
        {
            // The user left while the attempt was running: the half-open session must not stay behind.
            await session.DisposeAsync().ConfigureAwait(false);
            throw;
        }

        if (!await _client.AdoptAsync(ended, session, ticket, cancellationToken).ConfigureAwait(false))
        {
            // The user left while the host was admitting this device.
            await session.DisposeAsync().ConfigureAwait(false);
            return Outcome.Left;
        }

        return Outcome.Joined;
    }

    /// <summary>
    /// Waits before an attempt, until the time is up or <see cref="Retry"/> ends the wait.
    /// </summary>
    /// <param name="delay">The wait.</param>
    /// <param name="cancellationToken">Stops the attempts.</param>
    /// <returns>A task that completes when the next attempt may start.</returns>
    private async Task WaitAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var retry = _retry.WaitAsync(wait.Token);
        var time = Task.Delay(delay, _timeProvider, wait.Token);

        await Task.WhenAny(retry, time).ConfigureAwait(false);
        await wait.CancelAsync().ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
    }
}
