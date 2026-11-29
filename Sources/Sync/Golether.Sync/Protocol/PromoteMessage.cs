using Golether.Core.Session;

namespace Golether.Sync.Protocol;

/// <summary>
/// The host asks this participant to become the host now: it is to open its session for the listed members, who
/// come to it without an invitation and without being asked about, and to answer with <see cref="PromotedMessage"/>.
/// </summary>
/// <param name="Members">The members who will come, in the order they joined.</param>
public sealed record PromoteMessage(IReadOnlyList<ParticipantInfo> Members) : SessionMessage;
