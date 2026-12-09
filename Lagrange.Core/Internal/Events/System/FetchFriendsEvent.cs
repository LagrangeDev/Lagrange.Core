using Lagrange.Core.Events;
using Lagrange.Core.Internal.Packets.Service;

namespace Lagrange.Core.Internal.Events.System;

internal class FetchFriendsEventReq(byte[]? cookie) : ProtocolEvent
{
    public byte[]? Cookie { get; set; } = cookie; // for the request of next page
}

internal class FetchFriendsEventResp(List<IncPullResponseFriend> friends, List<IncPullResponseCategory> categories, byte[]? cookie) : ProtocolEvent
{
    public List<IncPullResponseFriend> Friends { get; } = friends;
    public List<IncPullResponseCategory> Categories { get; } = categories;
    public byte[]? Cookie { get; } = cookie;
}