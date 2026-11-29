namespace Golether.Client.Enums;

/// <summary>
/// What the host chose when leaving a session others are in.
/// </summary>
public enum LeaveChoice
{
    /// <summary>
    /// The host changed their mind: the session goes on.
    /// </summary>
    Stay = 0,

    /// <summary>
    /// The session ends for everybody.
    /// </summary>
    EndForAll = 1,

    /// <summary>
    /// The host hands the session to a participant and leaves; the session goes on with the new host.
    /// </summary>
    HandOver = 2,
}
