using Golether.Core.Networking;

namespace Golether.Sync.Protocol;

/// <summary>
/// The answer of a participant asked to become the host: whether its session is open and how it is reached.
/// </summary>
/// <param name="Accepted">Whether the session of the participant is open.</param>
/// <param name="Endpoints">The addresses of its session port.</param>
/// <param name="Room">The room it holds on the rendezvous server of the session, or <see langword="null"/>.</param>
public sealed record PromotedMessage(bool Accepted, IReadOnlyList<PeerEndpoint> Endpoints, string? Room) : SessionMessage;
