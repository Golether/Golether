using Golether.Core.Identity;

namespace Golether.Media.Conference;

/// <summary>
/// A measurement of the connection that carries the camera and voice of a participant, as the other side reports
/// what it receives.
/// </summary>
/// <param name="Peer">The participant.</param>
/// <param name="Loss">The share of lost packets from 0 to 1, or <see langword="null"/> when not reported.</param>
/// <param name="RoundTrip">The round trip, or <see langword="null"/> when not reported.</param>
public sealed record MediaPathSample(PeerId Peer, double? Loss, TimeSpan? RoundTrip);
