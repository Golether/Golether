namespace Golether.Sync.Protocol;

/// <summary>
/// The first message of a participant.
/// </summary>
/// <param name="Version">The protocol version of the participant.</param>
/// <param name="DisplayName">The participant name.</param>
/// <param name="InviteToken">The invitation token; <see langword="null"/> when rejoining as a known participant.</param>
public sealed record HelloMessage(int Version, string DisplayName, string? InviteToken) : SessionMessage
{
    /// <summary>
    /// Gets a value indicating whether the participant can show the pictures of a folder. A participant of an
    /// earlier version does not say so and is never sent the messages of pictures, which it would take for a broken
    /// connection.
    /// </summary>
    public bool Gallery { get; init; }

    /// <summary>
    /// Gets a value indicating whether the participant follows the session when it changes hosts: it understands
    /// the plan of succession, the request to become the host and the move to another one. A participant of an
    /// earlier version does not say so and is never sent these messages.
    /// </summary>
    public bool Succession { get; init; }

    /// <summary>
    /// Gets the commitment to the random number of the participant for the verification code: the SHA-256 of the
    /// number, 64 lowercase hexadecimal digits. The number itself follows only after the host named its own.
    /// </summary>
    public string? SasCommit { get; init; }
}
