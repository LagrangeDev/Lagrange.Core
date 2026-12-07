using System.IO.Compression;
using Lagrange.Core.Common;
using Lagrange.Core.Internal.Events.Message;
using Lagrange.Core.Internal.Logic;
using Lagrange.Core.Internal.Packets.Message;
using Lagrange.Core.Message;
using Lagrange.Core.Message.Entities;
using Lagrange.Core.Services;
using Lagrange.Core.Utility;
using Lagrange.Core.Utility.Extension;

namespace Lagrange.Core.Internal.Services.Message;

[EventSubscribe<LongMsgRecvEventReq>(Protocols.All)]
[Service("trpc.group.long_msg_interface.MsgService.SsoRecvLongMsg")]
internal class LongMsgRecvService : BaseService<LongMsgRecvEventReq, LongMsgRecvEventResp>
{
    protected override ValueTask<ReadOnlyMemory<byte>> Build(LongMsgRecvEventReq input, BotContext context)
    {
        var packet = new LongMsgInterfaceReq
        {
            RecvReq = new LongMsgRecvReq
            {
                PeerInfo = new LongMsgPeerInfo { PeerUid = context.Keystore.Uid },
                ResId = input.ResId,
                MsgType = input.IsGroup ? 1u : 3u, // 4 for wpamsg, 5 for grpmsg temp
            },
            Attr = new LongMsgAttr
            {
                SubCmd = context.Config.Protocol.IsAndroid() ? 3u : 2u, // 1 -> Android 2 -> NTPC 0 -> Undefined
                ClientType = context.Config.Protocol switch
                {
                    Protocols.Windows or Protocols.MacOs or Protocols.Linux => 1u,
                    Protocols.AndroidPhone => 2u,
                    // Protocols.IOS => 3u,
                    // Protocols.IPad => 4u,
                    Protocols.AndroidPad => 5u,
                    _ => 0u
                },
                Platform = context.Config.Protocol switch
                {
                    Protocols.Windows => 3u,
                    Protocols.Linux => 6u,
                    Protocols.MacOs => 7u,
                    // Protocols.IOS => 8u,
                    Protocols.AndroidPad or Protocols.AndroidPhone => 9u,
                    _ => 0u
                },
                ProxyType = 0
            }
        };

        return ValueTask.FromResult(ProtoHelper.Serialize(packet));
    }

    protected override async ValueTask<LongMsgRecvEventResp> Parse(ReadOnlyMemory<byte> input, BotContext context)
    {
        var rsp = ProtoHelper.Deserialize<LongMsgInterfaceRsp>(input.Span);

        await using var src = new MemoryStream(rsp.RecvRsp.Payload);
        await using var gzip = new GZipStream(src, CompressionMode.Decompress);
        await using var dest = new MemoryStream();
        await gzip.CopyToAsync(dest);
        var content = ProtoHelper.Deserialize<PbMultiMsgTransmit>(dest.ToArray());

        var items = new Dictionary<string, List<CommonMessage>>();
        foreach (var item in content.Items)
        {
            if (item.FileName.Length == 0 || item.Buffer?.Msg is not { } messages) continue;
            items[item.FileName] = messages;
        }

        if (!items.TryGetValue("MultiMsg", out var rootMessages)) throw new InvalidOperationException("No `MultiMsg` item"); // TODO:

        var logic = context.EventContext.GetLogic<MessagingLogic>();

        var root = new List<BotMessage>(rootMessages.Count);
        foreach (var message in rootMessages) root.Add(await logic.Parse(message));

        var pending = new Stack<MultiMsgEntity>();
        var visited = new HashSet<string>();
        PushPending(root);

        while (pending.Count > 0)
        {
            var multiMsg = pending.Pop();
            if (multiMsg.FileName == null) continue;
            if (!visited.Add(multiMsg.FileName)) continue;
            if (!items.TryGetValue(multiMsg.FileName, out var children)) continue;

            var parsed = new List<BotMessage>(children.Count);
            foreach (var child in children) parsed.Add(await logic.Parse(child));

            multiMsg.Messages.AddRange(parsed);
            PushPending(parsed);
        }

        return new LongMsgRecvEventResp(root);

        void PushPending(List<BotMessage> messages)
        {
            foreach (var message in messages)
            {
                foreach (var entity in message.Entities)
                {
                    if (entity is not MultiMsgEntity multiMsg) continue;
                    if (!string.IsNullOrEmpty(multiMsg.ResId)) continue;
                    if (multiMsg.FileName == null) continue;
                    if (!items.ContainsKey(multiMsg.FileName)) continue;
                    pending.Push(multiMsg);
                }
            }
        }
    }
}