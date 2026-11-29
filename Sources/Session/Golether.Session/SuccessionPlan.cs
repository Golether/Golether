using Golether.Core.Session;

namespace Golether.Session;

/// <summary>
/// Who would lead the session after its host: the members in the order they joined and the participants that can
/// become the host, first to last.
/// </summary>
/// <param name="Members">The members of the session in the order they joined; the host that made the plan first.</param>
/// <param name="Successors">The participants that can become the host, in the order they are to try.</param>
public sealed record SuccessionPlan(IReadOnlyList<ParticipantInfo> Members, IReadOnlyList<HostCandidate> Successors)
{
    /// <summary>
    /// Gets the plan of a session nobody has offered to lead.
    /// </summary>
    public static SuccessionPlan Empty { get; } = new([], []);
}
