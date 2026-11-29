using Golether.Core.Session;

namespace Golether.Sync.Protocol;

/// <summary>
/// The session moves to another host: this connection ends, and the participant comes to the named one, whose key
/// it pins. The new host knows the participant already and lets it in without asking.
/// </summary>
/// <param name="Host">The new host.</param>
public sealed record MoveMessage(HostCandidate Host) : SessionMessage;
