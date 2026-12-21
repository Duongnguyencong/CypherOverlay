using System.IO;
using System.Text.Json;
using CypherOverlay.Models;

namespace CypherOverlay.Services;

public sealed class HistoryService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public string SessionsDirectory { get; }

    public HistoryService(string appDataDirectory)
    {
        SessionsDirectory = Path.Combine(appDataDirectory, "sessions");
        Directory.CreateDirectory(SessionsDirectory);
    }

    private string GetSessionPath(string sessionId)
    {
        string safeId = string.Concat(sessionId.Where(char.IsLetterOrDigit));
        return Path.Combine(SessionsDirectory, $"{safeId}.json");
    }

    public void SaveSession(ChatSession session)
    {
        if (session.Messages.Count == 0)
            return;

        session.UpdatedAt = DateTime.Now;
        if (session.Title == "Phiên mới")
        {
            var firstUser = session.Messages.FirstOrDefault(m => m.Role == "user");
            if (firstUser is not null && !string.IsNullOrWhiteSpace(firstUser.Content))
            {
                string trimmed = firstUser.Content.Replace("\r", " ").Replace("\n", " ").Trim();
                session.Title = trimmed.Length > 42 ? trimmed[..42] + "…" : trimmed;
            }
        }

        Directory.CreateDirectory(SessionsDirectory);
        string json = JsonSerializer.Serialize(session, JsonOptions);
        File.WriteAllText(GetSessionPath(session.Id), json);
    }

    public ChatSession? LoadSession(string sessionId)
    {
        string path = GetSessionPath(sessionId);
        if (!File.Exists(path))
            return null;

        try
        {
            string json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<ChatSession>(json, JsonOptions);
        }
        catch
        {
            return null;
        }
    }

    public List<ChatSessionSummary> ListSessions()
    {
        var result = new List<ChatSessionSummary>();
        if (!Directory.Exists(SessionsDirectory))
            return result;

        foreach (string file in Directory.EnumerateFiles(SessionsDirectory, "*.json"))
        {
            try
            {
                string json = File.ReadAllText(file);
                var session = JsonSerializer.Deserialize<ChatSession>(json, JsonOptions);
                if (session is null)
                    continue;

                result.Add(new ChatSessionSummary
                {
                    Id = session.Id,
                    Title = session.Title,
                    UpdatedAt = session.UpdatedAt,
                    MessageCount = session.Messages.Count
                });
            }
            catch
            {
                // Skip corrupted session files
            }
        }

        return result.OrderByDescending(s => s.UpdatedAt).ToList();
    }

    public void DeleteSession(string sessionId)
    {
        string path = GetSessionPath(sessionId);
        if (File.Exists(path))
            File.Delete(path);
    }
}
