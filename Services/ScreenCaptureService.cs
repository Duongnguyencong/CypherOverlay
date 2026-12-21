using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Media.Imaging;

namespace CypherOverlay.Services;

public static class ScreenCaptureService
{
    public sealed record CaptureResult(byte[] JpegBytes, string Base64Jpeg, BitmapImage Preview, int Width, int Height);

    public static CaptureResult CaptureRegion(Rectangle region, long jpegQuality = 82)
    {
        if (region.Width <= 0 || region.Height <= 0)
            throw new ArgumentException("Vùng chụp không hợp lệ.", nameof(region));

        long clampedQuality = Math.Clamp(jpegQuality, 10L, 100L);

        using var bitmap = new Bitmap(region.Width, region.Height, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.CopyFromScreen(region.Location, Point.Empty, region.Size, CopyPixelOperation.SourceCopy);
        }

        byte[] jpegBytes = EncodeJpeg(bitmap, clampedQuality);
        string base64 = Convert.ToBase64String(jpegBytes);
        BitmapImage preview = CreateBitmapImage(jpegBytes);

        return new CaptureResult(jpegBytes, base64, preview, region.Width, region.Height);
    }

    private static byte[] EncodeJpeg(Bitmap bitmap, long quality)
    {
        var codec = ImageCodecInfo.GetImageEncoders()
            .FirstOrDefault(c => c.FormatID == ImageFormat.Jpeg.Guid);

        using var ms = new MemoryStream();
        if (codec is null)
        {
            bitmap.Save(ms, ImageFormat.Jpeg);
            return ms.ToArray();
        }

        using var encoderParams = new EncoderParameters(1);
        encoderParams.Param[0] = new EncoderParameter(Encoder.Quality, quality);
        bitmap.Save(ms, codec, encoderParams);
        return ms.ToArray();
    }

    private static BitmapImage CreateBitmapImage(byte[] imageBytes)
    {
        var image = new BitmapImage();
        using var ms = new MemoryStream(imageBytes);
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = ms;
        image.EndInit();
        image.Freeze();
        return image;
    }
}
