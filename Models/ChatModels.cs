using System.Text.Json.Serialization;

namespace CypherOverlay.Models;

public sealed class ChatMessageItem
{
    public string Role { get; set; } = "user"; // "user" | "assistant" | "system"
    public string Content { get; set; } = string.Empty;
    public DateTime Timestamp { get; set; } = DateTime.Now;
    public bool HasImage { get; set; }

    [JsonIgnore]
    public string? ImageBase64Jpeg { get; set; }
}

public sealed class ChatSession
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];
    public string Title { get; set; } = "Phiên mới";
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
    public List<ChatMessageItem> Messages { get; set; } = [];
}

public sealed class ChatSessionSummary
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public DateTime UpdatedAt { get; set; }
    public int MessageCount { get; set; }

    public string DisplayLine => $"{Title}  ({MessageCount} tin · {UpdatedAt:dd/MM HH:mm})";
}
