using Lagrange.Core.Common.Entity;
using Lagrange.Core.Events;
using Lagrange.Core.Message;

namespace Lagrange.Core.Internal.Events.Message;

internal class LongMsgSendEventReq(BotContact receiver, List<BotMessage> messages, IReadOnlyDictionary<string, List<BotMessage>> nested) : ProtocolEvent
{
    public BotContact Receiver { get; } = receiver;

    public List<BotMessage> Messages { get; } = messages;

    public IReadOnlyDictionary<string, List<BotMessage>> Nested { get; } = nested;
}

internal class LongMsgSendEventResp(string resId) : ProtocolEvent
{
    public string ResId { get; } = resId;
}