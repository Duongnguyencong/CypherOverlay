using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using CypherOverlay.Models;

namespace CypherOverlay.Services;

/// <summary>
/// OpenAI-compatible Chat Completions client supporting SSE streaming and Vision (base64 JPEG).
/// Works with OpenAI, OpenRouter, Groq, Gemini OpenAI-compat endpoint, Ollama, LM Studio, etc.
/// </summary>
public sealed class LlmClientService : IDisposable
{
    private readonly HttpClient _httpClient;

    public LlmClientService()
    {
        _httpClient = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(120)
        };
    }

    public async Task<string> StreamChatCompletionAsync(
        AppSettings settings,
        string apiKey,
        IReadOnlyList<ChatMessageItem> history,
        Action<string> onToken,
        CancellationToken cancellationToken)
    {
        string baseUrl = settings.BaseUrl.Trim().TrimEnd('/');
        if (string.IsNullOrWhiteSpace(baseUrl))
            throw new InvalidOperationException("Chưa cấu hình Base URL trong Cài đặt.");

        string endpoint = baseUrl.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase)
            ? baseUrl
            : $"{baseUrl}/chat/completions";

        var messagesPayload = new List<object>();
        if (!string.IsNullOrWhiteSpace(settings.SystemPrompt))
        {
            messagesPayload.Add(new
            {
                role = "system",
                content = settings.SystemPrompt
            });
        }

        foreach (var msg in history)
        {
            if (msg.Role == "user" && !string.IsNullOrEmpty(msg.ImageBase64Jpeg))
            {
                var contentParts = new object[]
                {
                    new { type = "text", text = msg.Content },
                    new
                    {
                        type = "image_url",
                        image_url = new
                        {
                            url = $"data:image/jpeg;base64,{msg.ImageBase64Jpeg}"
                        }
                    }
                };
                messagesPayload.Add(new { role = msg.Role, content = contentParts });
            }
            else
            {
                messagesPayload.Add(new { role = msg.Role, content = msg.Content });
            }
        }

        var requestBody = new
        {
            model = string.IsNullOrWhiteSpace(settings.Model) ? "gpt-4o-mini" : settings.Model.Trim(),
            messages = messagesPayload,
            stream = true
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        }
        request.Content = new StringContent(
            JsonSerializer.Serialize(requestBody),
            Encoding.UTF8,
            "application/json");

        using var response = await _httpClient.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            string errBody = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new HttpRequestException(
                $"API lỗi HTTP {(int)response.StatusCode}: {Truncate(errBody, 400)}");
        }

        string mediaType = response.Content.Headers.ContentType?.MediaType ?? string.Empty;
        if (!mediaType.Contains("event-stream", StringComparison.OrdinalIgnoreCase))
        {
            // Fallback for endpoints that ignore stream=true
            string json = await response.Content.ReadAsStringAsync(cancellationToken);
            string fullText = ParseNonStreamingResponse(json);
            if (!string.IsNullOrEmpty(fullText))
                onToken(fullText);
            return fullText;
        }

        var sb = new StringBuilder();
        using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var reader = new StreamReader(stream, Encoding.UTF8);

        while (!reader.EndOfStream && !cancellationToken.IsCancellationRequested)
        {
            string? line = await reader.ReadLineAsync(cancellationToken);
            if (string.IsNullOrWhiteSpace(line) || !line.StartsWith("data:", StringComparison.Ordinal))
                continue;

            string data = line[5..].Trim();
            if (data == "[DONE]")
                break;

            string? delta = TryExtractStreamDelta(data);
            if (!string.IsNullOrEmpty(delta))
            {
                sb.Append(delta);
                onToken(delta);
            }
        }

        return sb.ToString();
    }

    private static string? TryExtractStreamDelta(string jsonData)
    {
        try
        {
            using var doc = JsonDocument.Parse(jsonData);
            if (!doc.RootElement.TryGetProperty("choices", out var choices) || choices.GetArrayLength() == 0)
                return null;

            var first = choices[0];
            if (first.TryGetProperty("delta", out var delta) &&
                delta.TryGetProperty("content", out var content) &&
                content.ValueKind == JsonValueKind.String)
            {
                return content.GetString();
            }

            if (first.TryGetProperty("message", out var message) &&
                message.TryGetProperty("content", out var msgContent) &&
                msgContent.ValueKind == JsonValueKind.String)
            {
                return msgContent.GetString();
            }
        }
        catch (JsonException)
        {
            // Ignore malformed SSE chunks
        }
        return null;
    }

    private static string ParseNonStreamingResponse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.TryGetProperty("choices", out var choices) && choices.GetArrayLength() > 0)
        {
            var msg = choices[0].GetProperty("message");
            if (msg.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.String)
                return content.GetString() ?? string.Empty;
        }
        return string.Empty;
    }

    private static string Truncate(string s, int maxLen) =>
        s.Length <= maxLen ? s : s[..maxLen] + "…";

    public void Dispose() => _httpClient.Dispose();
}
