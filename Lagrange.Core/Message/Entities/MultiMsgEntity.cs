using System.IO.Compression;
using System.Text.Json.Nodes;
using System.Xml;
using Lagrange.Core.Common.Entity;
using Lagrange.Core.Internal.Events.Message;
using Lagrange.Core.Internal.Packets.Message;
using Lagrange.Core.Internal.Packets.Service;
using Lagrange.Core.Utility;

namespace Lagrange.Core.Message.Entities;

public class MultiMsgEntity(string? resId, string? fileName = null) : IMessageEntity
{
    private string? _uniSeq;

    public List<BotMessage> Messages { get; } = [];

    public string? ResId { get; private set; } = resId;

    internal string? FileName { get; private set; } = fileName;

    internal string UniSeq => _uniSeq ??= FileName ?? Guid.NewGuid().ToString("N");

    public MultiMsgEntity(List<BotMessage> messages) : this(default(string))
    {
        Messages = messages;
    }

    public MultiMsgEntity() : this(default(string)) { }

    public async Task Preprocess(BotContext context, BotMessage message)
    {
        if (!string.IsNullOrEmpty(ResId)) return;

        var nested = new Dictionary<string, List<BotMessage>>();
        var visited = new HashSet<MultiMsgEntity> { this };

        var pending = new Stack<MultiMsgEntity>();
        pending.Push(this);

        while (pending.Count > 0)
        {
            var node = pending.Pop();

            foreach (var msg in node.Messages)
            {
                foreach (var entity in msg.Entities)
                {
                    switch (entity)
                    {
                        case MultiMsgEntity child when string.IsNullOrEmpty(child.ResId):
                        {
                            child.FileName ??= Guid.NewGuid().ToString("N");
                            nested[child.FileName] = child.Messages;
                            if (visited.Add(child)) pending.Push(child);
                            break;
                        }
                        case MultiMsgEntity:
                        {
                            break;
                        }
                        default:
                        {
                            await entity.Preprocess(context, message);
                            break;
                        }
                    }
                }
            }
        }

        var result = await context.EventContext.SendEvent<LongMsgSendEventResp>(new LongMsgSendEventReq(message.Receiver, Messages, nested));
        ResId = result.ResId;
    }

    public async Task Postprocess(BotContext context, BotMessage message)
    {
        if (string.IsNullOrEmpty(ResId)) return;

        bool isGroup = message.Contact is BotGroupMember;

        var result = await context.EventContext.SendEvent<LongMsgRecvEventResp>(new LongMsgRecvEventReq(isGroup, ResId));

        Messages.Clear();
        Messages.AddRange(result.Messages);
    }

    Elem[] IMessageEntity.Build()
    {
        if (ResId is null && FileName is null) return [];

        int count = Math.Clamp(Messages.Count, 0, 4);
        var news = new JsonArray(Messages[..count].Select(x => new JsonObject { { "text", $"{x.Contact.Nickname}: {string.Join(' ', x.Entities.Select(e => e.ToPreviewString()))}" } }).Cast<JsonNode>().ToArray());

        var detail = new JsonObject
        {
            { "news", news },
            { "resid", ResId ?? string.Empty },
            { "source", "聊天记录" },
            { "summary", $"查看{Messages.Count}条转发消息" },
            { "uniseq", UniSeq }
        };

        var lightApp = new LightApp
        {
            App = "com.tencent.multimsg",
            Config = new Config
            {
                Autosize = 1,
                Forward = 1,
                Round = 1,
                Type = "normal",
                Width = 300
            },
            Meta = new JsonObject { { "detail", detail } },
            Desc = "[聊天记录]",
            Extra = JsonHelper.Serialize(new JsonObject
            {
                { "filename", UniSeq },
                { "tsum", count }
            }),
            Prompt = "[聊天记录]",
            Ver = "0.0.0.5",
            View = "contact"
        };

        var data = JsonHelper.SerializeToUtf8Bytes(lightApp).Span;

        using var dest = new MemoryStream();
        dest.WriteByte(0x01);

        using var zlib = new ZLibStream(dest, CompressionLevel.Optimal, true);
        zlib.Write(data);
        zlib.Close();

        return [new Elem { LightAppElem = new LightAppElem { BytesData = dest.ToArray() } }];
    }

    IMessageEntity? IMessageEntity.Parse(List<Elem> elements, Elem target)
    {
        if (target.RichMsg is not { ServiceId: 35 } richMsg) return null;

        using var source = new MemoryStream();
        using var inflate = new DeflateStream(source, CompressionMode.Decompress);
        using var dest = new MemoryStream();
        source.Write(richMsg.BytesTemplate1.Span[3..^4]);
        source.Seek(0, SeekOrigin.Begin);
        inflate.CopyTo(dest);

        dest.Seek(0, SeekOrigin.Begin);
        using var xmlReader = XmlReader.Create(dest);
        xmlReader.Read();
        var doc = new XmlDocument();
        doc.Load(xmlReader);

        string? resId = doc["msg"]?.Attributes["m_resid"]?.Value;
        string? fileName = doc["msg"]?.Attributes["m_fileName"]?.Value;
        return new MultiMsgEntity(resId, fileName);
    }

    string IMessageEntity.ToPreviewString() => "[聊天记录]";
}