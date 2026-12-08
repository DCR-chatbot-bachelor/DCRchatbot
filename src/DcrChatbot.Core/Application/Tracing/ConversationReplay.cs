using DcrChatbot.Core.Domain.Entities;

namespace DcrChatbot.Core.Application.Tracing;

public sealed record ReplayMessage(DateTimeOffset Timestamp, string Sender, string Content);

/// <summary>
/// Genskaber samtalen (borger og bot på skift) ud fra trace-linjerne for én session.
/// </summary>
public static class ConversationReplay
{
    public static List<ReplayMessage> Rebuild(IEnumerable<TraceRecord> records)
    {
        var messages = new List<ReplayMessage>();
        foreach (var record in records.OrderBy(r => r.Timestamp))
        {
            var userText = !string.IsNullOrWhiteSpace(record.Input)
                ? record.Input
                : record.Action switch
                {
                    "confirm" => "[Bekræftede svaret]",
                    "reject" => "[Afviste svaret]",
                    "return" => "[Gik tilbage til en tidligere besked]",
                    _ => null
                };
            if (userText is not null)
            {
                messages.Add(new ReplayMessage(record.Timestamp, ChatMessage.User, userText));
            }

            var botText = record.Error is not null ? $"[Fejl: {record.Error}]" : record.Reply;
            if (!string.IsNullOrWhiteSpace(botText))
            {
                messages.Add(new ReplayMessage(record.Timestamp, ChatMessage.Bot, botText));
            }
        }

        return messages;
    }
}
