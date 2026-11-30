using System.Net;
using Golether.Core.Session;

namespace Golether.Session;

/// <summary>
/// A participant as shown in the UI.
/// </summary>
/// <param name="Info">The participant.</param>
/// <param name="Status">The latest status, or <see langword="null"/>.</param>
/// <param name="IsLocal">Whether the entry is this device.</param>
public sealed record ParticipantView(ParticipantInfo Info, ParticipantStatus? Status, bool IsLocal)
{
    /// <summary>
    /// Gets how many people (itself included) the participant can lead as the host, or 0 when it cannot become
    /// the host. Known only on the host.
    /// </summary>
    public int HostLimit { get; init; }

    /// <summary>
    /// Gets the address of this host the participant came to, which tells the way it came (a tunnel of the host has an
    /// address of its own), or <see langword="null"/> when the transport does not know it. Known only on the host.
    /// </summary>
    public IPAddress? ReachedAt { get; init; }
}
