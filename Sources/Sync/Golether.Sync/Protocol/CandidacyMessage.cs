using Golether.Core.Networking;

namespace Golether.Sync.Protocol;

/// <summary>
/// The offer of a participant to become the host if the session needs one: how many people it can lead and how the
/// others would reach it. Sent only to a host that said in its welcome that it takes such offers; the host puts in
/// the authenticated sender and its name itself.
/// </summary>
/// <param name="MaxParticipants">How many people (itself included) a session of this device holds.</param>
/// <param name="Endpoints">The addresses of its session port.</param>
/// <param name="Room">The room it would hold on the rendezvous server of the session, or <see langword="null"/>.</param>
public sealed record CandidacyMessage(int MaxParticipants, IReadOnlyList<PeerEndpoint> Endpoints, string? Room) : SessionMessage;
