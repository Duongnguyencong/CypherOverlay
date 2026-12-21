using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace CypherOverlay.Services;

/// <summary>
/// Local offline OCR using Windows.Media.Ocr (WinRT).
/// </summary>
public static class OcrService
{
    public sealed record OcrOutcome(bool Success, string Text, string LanguageUsed, string? ErrorMessage = null);

    public static IReadOnlyList<string> GetAvailableLanguageTags() =>
        OcrEngine.AvailableRecognizerLanguages.Select(l => l.LanguageTag).ToList();

    public static async Task<OcrOutcome> RecognizeFromImageBytesAsync(byte[] imageBytes, string? preferredLanguageTag = null)
    {
        try
        {
            OcrEngine? engine = CreateEngine(preferredLanguageTag);
            if (engine is null)
            {
                return new OcrOutcome(
                    false,
                    string.Empty,
                    string.Empty,
                    "Chưa có gói ngôn ngữ Windows OCR nào được cài trên máy. " +
                    "Vào Windows Settings → Time & Language → Language & region để cài thêm.");
            }

            using var stream = new InMemoryRandomAccessStream();
            await stream.WriteAsync(imageBytes.AsBuffer());
            stream.Seek(0);

            BitmapDecoder decoder = await BitmapDecoder.CreateAsync(stream);
            using SoftwareBitmap softwareBitmap = await decoder.GetSoftwareBitmapAsync(
                BitmapPixelFormat.Bgra8,
                BitmapAlphaMode.Premultiplied);

            OcrResult result = await engine.RecognizeAsync(softwareBitmap);
            string text = string.Join(Environment.NewLine, result.Lines.Select(l => l.Text)).Trim();

            return new OcrOutcome(true, text, engine.RecognizerLanguage.LanguageTag);
        }
        catch (Exception ex)
        {
            return new OcrOutcome(false, string.Empty, string.Empty, $"Lỗi OCR cục bộ: {ex.Message}");
        }
    }

    private static OcrEngine? CreateEngine(string? preferredLanguageTag)
    {
        if (!string.IsNullOrWhiteSpace(preferredLanguageTag))
        {
            try
            {
                var lang = new Language(preferredLanguageTag.Trim());
                if (OcrEngine.IsLanguageSupported(lang))
                    return OcrEngine.TryCreateFromLanguage(lang);
            }
            catch
            {
                // Fall back to user profile language
            }
        }

        return OcrEngine.TryCreateFromUserProfileLanguages()
               ?? OcrEngine.AvailableRecognizerLanguages
                   .Select(OcrEngine.TryCreateFromLanguage)
                   .FirstOrDefault(e => e is not null);
    }
}
