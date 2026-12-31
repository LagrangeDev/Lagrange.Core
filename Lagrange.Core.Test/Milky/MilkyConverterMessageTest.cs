using System;
using System.Text.Json;
using System.Threading.Tasks;
using Lagrange.Core.Common;
using Lagrange.Core.Common.Entity;
using Lagrange.Core.Message;
using Lagrange.Core.Message.Entities;
using Lagrange.Milky.Caching;
using Lagrange.Milky.Converters;
using Lagrange.Milky.Models.Messages;
using Lagrange.Milky.Models.Segments;
using Lagrange.Milky.Serialization;
using Microsoft.Extensions.Logging.Abstractions;

namespace Lagrange.Core.Test.Milky;

[Parallelizable]
public class MilkyConverterMessageTest
{
    private const long BotUin = 10000;

    private BotContext _context = null!;
    private MilkyConverter _converter = null!;

    [SetUp]
    public void SetUp()
    {
        _context = new BotContext(
            new BotConfig(),
            new BotKeystore { Uin = BotUin },
            BotAppInfo.ProtocolToAppInfo[Protocols.Linux]
        );
        _converter = new MilkyConverter(
            _context,
            new MessageCache(_context, NullLoggerFactory.Instance),
            new ResourceConverter()
        );
    }

    [TearDown]
    public void TearDown()
    {
        _context.Dispose();
    }

    [Test]
    public async Task ToIncomingMessageAsync_Private_ReturnsFriendMessage()
    {
        var sender = new BotFriend(
            20001, "friend", "uid-20001", "remark", "sign", "qid",
            new BotFriendCategory(1, "category", 1, 1)
        );
        var receiver = new BotFriend(
            BotUin, "bot", "uid-bot", "", "", "",
            new BotFriendCategory(0, "", 0, 0)
        );
        var message = new BotMessage(new MessageChain { new TextEntity("hello friend") }, sender, receiver, 1700000001)
        {
            Sequence = 11,
            ClientSequence = 22,
        };

        var result = await _converter.ToIncomingMessageAsync(message);

        var friendMessage = result as FriendIncomingMessage;
        Assert.That(friendMessage, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(friendMessage!.PeerId, Is.EqualTo(20001));
            Assert.That(friendMessage.MessageSeq, Is.EqualTo(22));
            Assert.That(friendMessage.SenderId, Is.EqualTo(20001));
            Assert.That(friendMessage.Time, Is.EqualTo(1700000001));
            Assert.That(friendMessage.Friend.UserId, Is.EqualTo(20001));
            Assert.That(friendMessage.Segments, Has.Count.EqualTo(1));
            Assert.That(friendMessage.Segments[0], Is.InstanceOf<TextIncomingSegment>());
            Assert.That(((TextIncomingSegment)friendMessage.Segments[0]).Data.Text, Is.EqualTo("hello friend"));
        });
        AssertScene(friendMessage!, "friend");
    }

    [Test]
    public async Task ToIncomingMessageAsync_Group_ReturnsGroupMessage()
    {
        var group = new BotGroup(30001, "group", 10, 200, 1700000000, null, null, null);
        var member = new BotGroupMember(
            group, 30002, "uid-30002", "member", GroupMemberPermission.Member, 1,
            "card", null, 1700000000, 1700000000, 0
        );
        var message = new BotMessage(new MessageChain { new TextEntity("hello group") }, member, group, 1700000002)
        {
            Sequence = 33,
            ClientSequence = 44,
        };

        var result = await _converter.ToIncomingMessageAsync(message);

        var groupMessage = result as GroupIncomingMessage;
        Assert.That(groupMessage, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(groupMessage!.PeerId, Is.EqualTo(30001));
            Assert.That(groupMessage.MessageSeq, Is.EqualTo(33));
            Assert.That(groupMessage.SenderId, Is.EqualTo(30002));
            Assert.That(groupMessage.Time, Is.EqualTo(1700000002));
            Assert.That(groupMessage.Group.GroupId, Is.EqualTo(30001));
            Assert.That(groupMessage.GroupMember.UserId, Is.EqualTo(30002));
            Assert.That(groupMessage.Segments, Has.Count.EqualTo(1));
            Assert.That(groupMessage.Segments[0], Is.InstanceOf<TextIncomingSegment>());
            Assert.That(((TextIncomingSegment)groupMessage.Segments[0]).Data.Text, Is.EqualTo("hello group"));
        });
        AssertScene(groupMessage!, "group");
    }

    [Test]
    public async Task ToIncomingMessageAsync_Temp_ReturnsTempMessage()
    {
        var sender = new BotStranger(
            40001, "stranger", "uid-40001", "sign", "remark", 1, BotGender.Male,
            1700000000, null, 20, "qid", "CN", "city", null
        );
        var receiver = new BotStranger(
            BotUin, "bot", "uid-bot", "", "", 0, BotGender.Unset,
            0, null, 0, "", "", "", null
        );
        var message = new BotMessage(new MessageChain { new TextEntity("hello temp") }, sender, receiver, 1700000003)
        {
            Sequence = 55,
            ClientSequence = 66,
        };

        var result = await _converter.ToIncomingMessageAsync(message);

        var tempMessage = result as TempIncomingMessage;
        Assert.That(tempMessage, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(tempMessage!.PeerId, Is.EqualTo(40001));
            Assert.That(tempMessage.MessageSeq, Is.EqualTo(55));
            Assert.That(tempMessage.SenderId, Is.EqualTo(40001));
            Assert.That(tempMessage.Time, Is.EqualTo(1700000003));
            Assert.That(tempMessage.Group, Is.Null);
            Assert.That(tempMessage.Segments, Has.Count.EqualTo(1));
            Assert.That(tempMessage.Segments[0], Is.InstanceOf<TextIncomingSegment>());
            Assert.That(((TextIncomingSegment)tempMessage.Segments[0]).Data.Text, Is.EqualTo("hello temp"));
        });

        var json = AssertScene(tempMessage!, "temp");
        using var document = JsonDocument.Parse(json);
        Assert.That(document.RootElement.TryGetProperty("friend", out _), Is.False);
        Assert.That(document.RootElement.TryGetProperty("group", out var group), Is.True);
        Assert.That(group.ValueKind, Is.EqualTo(JsonValueKind.Null));

        var roundTrip = Serializer.JsonDeserialize<IncomingMessageBase>(json);
        Assert.That(roundTrip, Is.InstanceOf<TempIncomingMessage>());
    }

    [Test]
    public void ToIncomingMessageAsync_UnknownContact_ThrowsArgumentOutOfRangeException()
    {
        var message = new BotMessage(new MessageChain(), new UnknownContact(), new UnknownContact(), 1700000004);

        var exception = Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            async () => await _converter.ToIncomingMessageAsync(message)
        );
        Assert.That(exception!.ParamName, Is.EqualTo("Contact"));
    }

    private static string AssertScene(IncomingMessageBase message, string expectedScene)
    {
        var json = Serializer.JsonSerialize(message);
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("message_scene").GetString(), Is.EqualTo(expectedScene));
            Assert.That(root.GetProperty("peer_id").GetInt64(), Is.EqualTo(message.PeerId));
            Assert.That(root.GetProperty("message_seq").GetInt64(), Is.EqualTo(message.MessageSeq));
            Assert.That(root.GetProperty("sender_id").GetInt64(), Is.EqualTo(message.SenderId));
            Assert.That(root.GetProperty("time").GetInt64(), Is.EqualTo(message.Time));
            Assert.That(root.GetProperty("segments").GetArrayLength(), Is.EqualTo(message.Segments.Count));
        });
        return json;
    }

    private sealed class UnknownContact : BotContact
    {
        public override long Uin => 50001;

        public override string Nickname => "unknown";

        public override string Uid => "uid-50001";
    }
}
