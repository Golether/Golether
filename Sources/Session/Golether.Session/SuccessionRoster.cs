using Golether.Core.Identity;
using Golether.Core.Session;

namespace Golether.Session;

/// <summary>
/// What the host knows about who could lead after it: the order in which the members joined (a device that comes
/// back keeps its place), the members another host vouched for, and the offers of the participants to lead.
/// </summary>
public sealed class SuccessionRoster
{
    /// <summary>
    /// Guards the roster.
    /// </summary>
    private readonly Lock _gate = new();

    /// <summary>
    /// The place of every device that was ever a member, by the order it first joined.
    /// </summary>
    private readonly Dictionary<PeerId, long> _order = [];

    /// <summary>
    /// The devices another host vouched for: they come in without an invitation and without being asked about.
    /// </summary>
    private readonly HashSet<PeerId> _vouched = [];

    /// <summary>
    /// The offers of the members present to lead.
    /// </summary>
    private readonly Dictionary<PeerId, HostCandidate> _candidates = [];

    /// <summary>
    /// The place the next newcomer takes.
    /// </summary>
    private long _next;

    /// <summary>
    /// Takes the members another host vouched for, in their order, before anybody else joins.
    /// </summary>
    /// <param name="members">The members, in the order they joined the earlier host.</param>
    public void Vouch(IEnumerable<PeerId> members)
    {
        ArgumentNullException.ThrowIfNull(members);

        lock (_gate)
        {
            foreach (var member in members.Where(m => !m.IsEmpty))
            {
                _vouched.Add(member);
                _order.TryAdd(member, _next++);
            }
        }
    }

    /// <summary>
    /// Whether another host vouched for a device.
    /// </summary>
    /// <param name="peer">The device.</param>
    /// <returns><see langword="true"/> when it may come in without an invitation and without being asked about.</returns>
    public bool IsVouched(PeerId peer)
    {
        lock (_gate)
        {
            return _vouched.Contains(peer);
        }
    }

    /// <summary>
    /// Notes that a device joined; one that was a member before keeps its place.
    /// </summary>
    /// <param name="peer">The device.</param>
    public void Joined(PeerId peer)
    {
        lock (_gate)
        {
            _order.TryAdd(peer, _next++);
        }
    }

    /// <summary>
    /// Takes the offer of a member to lead, or its withdrawal.
    /// </summary>
    /// <param name="peer">The authenticated member.</param>
    /// <param name="candidate">The checked offer, or <see langword="null"/> when it withdrew or offered nothing usable.</param>
    /// <returns><see langword="true"/> when the roster changed.</returns>
    public bool Offer(PeerId peer, HostCandidate? candidate)
    {
        lock (_gate)
        {
            if (candidate is null)
            {
                return _candidates.Remove(peer);
            }

            if (_candidates.TryGetValue(peer, out var known) && Same(known, candidate))
            {
                return false;
            }

            _candidates[peer] = candidate with { PeerId = peer };
            return true;
        }
    }

    /// <summary>
    /// Notes that a member left: its offer goes with it, its place stays for when it comes back.
    /// </summary>
    /// <param name="peer">The member.</param>
    /// <returns><see langword="true"/> when it had an offer.</returns>
    public bool Left(PeerId peer)
    {
        lock (_gate)
        {
            return _candidates.Remove(peer);
        }
    }

    /// <summary>
    /// Gets the offer of a member.
    /// </summary>
    /// <param name="peer">The member.</param>
    /// <returns>The offer, or <see langword="null"/>.</returns>
    public HostCandidate? CandidateOf(PeerId peer)
    {
        lock (_gate)
        {
            return _candidates.GetValueOrDefault(peer);
        }
    }

    /// <summary>
    /// Makes the plan of the session as it is now.
    /// </summary>
    /// <param name="host">The host that makes the plan.</param>
    /// <param name="present">The members present, the host apart.</param>
    /// <param name="hostStays">Whether the host stays in the session the plan leads to: then the new host leads one
    /// person more.</param>
    /// <returns>The host and the members present in their order, and the members that can lead all of them.</returns>
    public SuccessionPlan Plan(ParticipantInfo host, IReadOnlyCollection<ParticipantInfo> present, bool hostStays)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(present);

        lock (_gate)
        {
            var others = present.OrderBy(p => _order.GetValueOrDefault(p.PeerId, long.MaxValue)).ToArray();
            var people = others.Length + (hostStays ? 1 : 0);
            var successors = others
                .Select(p => _candidates.GetValueOrDefault(p.PeerId) is { } offer ? offer with { DisplayName = p.DisplayName } : null)
                .OfType<HostCandidate>()
                .Where(c => c.CanLead(people))
                .ToArray();
            return new SuccessionPlan([host, .. others], successors);
        }
    }

    /// <summary>
    /// Whether two offers say the same.
    /// </summary>
    /// <param name="left">One offer.</param>
    /// <param name="right">The other.</param>
    /// <returns><see langword="true"/> when the limit, the addresses and the room are the same.</returns>
    private static bool Same(HostCandidate left, HostCandidate right)
        => left.MaxParticipants == right.MaxParticipants &&
           left.Room == right.Room &&
           left.DisplayName == right.DisplayName &&
           left.Endpoints.SequenceEqual(right.Endpoints);
}
