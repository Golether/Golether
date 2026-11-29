using Golether.Core.Session;

namespace Golether.Sync.Protocol;

/// <summary>
/// Who would lead the session if the host vanished: the members in the order they joined (the host first) and the
/// participants that can become the host, in the same order. Sent only to participants that said in their hello
/// that they follow the host.
/// </summary>
/// <param name="Members">The members of the session in the order they joined.</param>
/// <param name="Successors">The participants that can become the host, first to last.</param>
public sealed record SuccessionMessage(IReadOnlyList<ParticipantInfo> Members, IReadOnlyList<HostCandidate> Successors) : SessionMessage
{
    /// <summary>
    /// The most members a list may name; a session holds far fewer.
    /// </summary>
    public const int MAX_MEMBERS = 16;

    /// <summary>
    /// Checks the plan that came from the host.
    /// </summary>
    /// <returns>The plan with only well-formed members and candidates (a candidate must be a member), or
    /// <see langword="null"/> when nothing of it can be used.</returns>
    public SuccessionMessage? Sanitize()
    {
        var members = SanitizeMembers(Members);
        if (members.Count == 0)
        {
            return null;
        }

        var successors = (Successors ?? [])
            .Select(s => s?.Sanitize())
            .OfType<HostCandidate>()
            .Where(s => members.Any(m => m.PeerId == s.PeerId))
            .DistinctBy(s => s.PeerId)
            .Take(MAX_MEMBERS)
            .ToArray();
        return new SuccessionMessage(members, successors);
    }

    /// <summary>
    /// Keeps the well-formed members of a list that came over the network, without repeats and with normalized names.
    /// </summary>
    /// <param name="members">The members, or <see langword="null"/>.</param>
    /// <returns>At most <see cref="MAX_MEMBERS"/> members in their order.</returns>
    public static IReadOnlyList<ParticipantInfo> SanitizeMembers(IReadOnlyList<ParticipantInfo>? members)
        => (members ?? [])
            .Where(m => m is not null && !m.PeerId.IsEmpty)
            .DistinctBy(m => m.PeerId)
            .Take(MAX_MEMBERS)
            .Select(m => m with { DisplayName = ParticipantInfo.NormalizeDisplayName(m.DisplayName) })
            .ToArray();
}
