using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace StardewModManager.App.Services;

public static class ImageDecoder
{
    /// <summary>
    /// Giải mã dữ liệu ảnh (hỗ trợ đầy đủ WebP từ Nexus Mods CDN cũng như PNG, JPEG, GIF, BMP)
    /// sang System.Drawing.Bitmap cho WinForms.
    /// </summary>
    public static Bitmap? DecodeToBitmap(byte[] bytes)
    {
        if (bytes is null || bytes.Length == 0)
            return null;

        try
        {
            using var skBitmap = SKBitmap.Decode(bytes);
            if (skBitmap is not null && skBitmap.Width > 0 && skBitmap.Height > 0)
            {
                return ConvertToDrawingBitmap(skBitmap);
            }
        }
        catch
        {
            // Fallback sang GDI+ bên dưới nếu SkiaSharp không giải mã được
        }

        try
        {
            using var ms = new MemoryStream(bytes);
            using var img = Image.FromStream(ms);
            return new Bitmap(img);
        }
        catch
        {
            return null;
        }
    }

    private static Bitmap ConvertToDrawingBitmap(SKBitmap source)
    {
        var info = new SKImageInfo(source.Width, source.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var converted = new SKBitmap(info);
        if (!source.CopyTo(converted, SKColorType.Bgra8888))
        {
            // Nếu CopyTo không hỗ trợ trực tiếp định dạng màu nguồn, vẽ qua canvas trung gian
            using var canvas = new SKCanvas(converted);
            canvas.Clear(SKColors.Transparent);
            using var image = SKImage.FromBitmap(source);
            canvas.DrawImage(image, 0, 0, SKSamplingOptions.Default);
        }

        var bitmap = new Bitmap(converted.Width, converted.Height, PixelFormat.Format32bppPArgb);
        var rect = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
        var bitmapData = bitmap.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
        try
        {
            var srcPtr = converted.GetPixels();
            var srcRowBytes = converted.RowBytes;
            var dstStride = bitmapData.Stride;
            var rowBuffer = new byte[Math.Min(srcRowBytes, dstStride)];

            for (int y = 0; y < converted.Height; y++)
            {
                Marshal.Copy(IntPtr.Add(srcPtr, y * srcRowBytes), rowBuffer, 0, rowBuffer.Length);
                Marshal.Copy(rowBuffer, 0, IntPtr.Add(bitmapData.Scan0, y * dstStride), rowBuffer.Length);
            }
        }
        finally
        {
            bitmap.UnlockBits(bitmapData);
        }

        return bitmap;
    }
}
