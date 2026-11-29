using Golether.Core.Identity;
using Golether.Core.Networking;
using Golether.Core.Session;
using Golether.Sync.Protocol;

namespace Golether.Sync.Tests;

/// <summary>
/// Tests of the messages that hand the session to another host: what travels and what a side accepts.
/// </summary>
public sealed class SuccessionProtocolTests
{
    /// <summary>
    /// The host.
    /// </summary>
    private static readonly PeerId _host = PeerId.Parse(new string('a', 64));

    /// <summary>
    /// A participant that can lead.
    /// </summary>
    private static readonly PeerId _next = PeerId.Parse(new string('b', 64));

    /// <summary>
    /// A room on the rendezvous server.
    /// </summary>
    private static readonly string _room = RendezvousPoint.CreateRoom();

    /// <summary>
    /// Makes a well-formed candidate.
    /// </summary>
    /// <returns>The candidate.</returns>
    private static HostCandidate Candidate() => new(_next, "Марина", 5, [new PeerEndpoint("192.168.1.20", 47900)], _room);

    /// <summary>
    /// Every new message keeps its content on the way through the channel.
    /// </summary>
    [Fact]
    public void Messages_SurviveTheChannel()
    {
        var members = new[] { new ParticipantInfo(_host, "Вы", true), new ParticipantInfo(_next, "Марина", false) };
        SessionMessage[] messages =
        [
            new CandidacyMessage(5, [new PeerEndpoint("192.168.1.20", 47900)], _room),
            new SuccessionMessage(members, [Candidate()]),
            new PromoteMessage(members),
            new PromotedMessage(true, [new PeerEndpoint("192.168.1.20", 47900)], _room),
            new MoveMessage(Candidate()),
        ];

        foreach (var message in messages)
        {
            var back = SessionMessageChannel.Deserialize(SessionMessageChannel.Serialize(message));
            Assert.Equal(SessionMessageChannel.Serialize(message), SessionMessageChannel.Serialize(back));
        }

        Assert.Contains("\"$t\":\"move\"", System.Text.Encoding.UTF8.GetString(SessionMessageChannel.Serialize(messages[4])), StringComparison.Ordinal);
    }

    /// <summary>
    /// A candidate without a device, with a limit no device has or without any way to reach it is dropped; bad
    /// addresses and a bad room are left out of one that stays.
    /// </summary>
    [Fact]
    public void Candidate_IsCheckedBeforeUse()
    {
        Assert.Null((Candidate() with { PeerId = default }).Sanitize());
        Assert.Null((Candidate() with { MaxParticipants = 1 }).Sanitize());
        Assert.Null((Candidate() with { MaxParticipants = HostCandidate.MAX_LIMIT + 1 }).Sanitize());
        Assert.Null((Candidate() with { Endpoints = [new PeerEndpoint("bad host", 0)], Room = "short" }).Sanitize());

        var cleaned = (Candidate() with
        {
            DisplayName = "  Марина\u0007 ",
            Endpoints = [new PeerEndpoint("192.168.1.20", 47900), new PeerEndpoint("192.168.1.20", 47900), new PeerEndpoint("x", 70000)],
            Room = "../room",
        }).Sanitize();
        Assert.NotNull(cleaned);
        Assert.Equal("Марина", cleaned.DisplayName);
        Assert.Equal([new PeerEndpoint("192.168.1.20", 47900)], cleaned.Endpoints);
        Assert.Null(cleaned.Room);
    }

    /// <summary>
    /// A plan keeps its members in their order, once each, and only candidates that are members.
    /// </summary>
    [Fact]
    public void Plan_KeepsMembersAndTheirCandidates()
    {
        var stranger = Candidate() with { PeerId = PeerId.Parse(new string('c', 64)) };
        var plan = new SuccessionMessage(
            [new ParticipantInfo(_host, "Вы", true), new ParticipantInfo(_next, "Марина", false), new ParticipantInfo(_next, "дубль", false)],
            [Candidate(), Candidate(), stranger]).Sanitize();

        Assert.NotNull(plan);
        Assert.Equal([_host, _next], plan.Members.Select(m => m.PeerId));
        Assert.Equal(_next, Assert.Single(plan.Successors).PeerId);
        Assert.Null(new SuccessionMessage([], [Candidate()]).Sanitize());
    }

    /// <summary>
    /// A candidate leads as many people as its sessions hold, itself included.
    /// </summary>
    [Fact]
    public void Candidate_LeadsUpToItsLimit()
    {
        var phone = Candidate() with { MaxParticipants = 3 };

        Assert.True(phone.CanLead(3));
        Assert.False(phone.CanLead(4));
    }
}
