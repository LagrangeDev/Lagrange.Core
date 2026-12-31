using System.Text.Json.Serialization;

namespace Lagrange.Milky.Models.Messages;

public class TempIncomingMessage : IncomingMessageBase
{
    [JsonPropertyName("group")] public Group? Group { get; init; }
}
