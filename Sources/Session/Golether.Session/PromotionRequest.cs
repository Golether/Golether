using Golether.Core.Session;

namespace Golether.Session;

/// <summary>
/// The host asked this device to become the host now. The application opens a session for the members and answers
/// with <see cref="ParticipantSession.AnswerPromotionAsync"/>.
/// </summary>
/// <param name="Members">The members who will come, in the order they joined.</param>
public sealed record PromotionRequest(IReadOnlyList<ParticipantInfo> Members);
