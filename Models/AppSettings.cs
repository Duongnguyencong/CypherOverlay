namespace CypherOverlay.Models;

public sealed class AppSettings
{
    public string BaseUrl { get; set; } = "https://api.openai.com/v1";
    public string Model { get; set; } = "gpt-4o-mini";
    public string EncryptedApiKey { get; set; } = string.Empty;
    public string SystemPrompt { get; set; } =
        "Bạn là trợ lý AI ngắn gọn, chính xác hiển thị trên overlay. " +
        "Trả lời trực tiếp bằng tiếng Việt (trừ khi người dùng yêu cầu ngôn ngữ khác).";
    public bool ExcludeFromCapture { get; set; } = true;
    public bool NoActivateMode { get; set; } = false;
    public bool SendImageWithOcr { get; set; } = false;
    public long JpegQuality { get; set; } = 82;
    public int AutoTypeDelayMs { get; set; } = 12;
    public double WindowOpacity { get; set; } = 0.96;
    public string OcrLanguageTag { get; set; } = string.Empty; // Empty = user profile language
}
