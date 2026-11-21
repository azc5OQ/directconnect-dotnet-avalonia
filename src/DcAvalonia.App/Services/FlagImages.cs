using Avalonia.Media.Imaging;
using Avalonia.Platform;
using DcAvalonia.Core.Common;
using SkiaSharp;
using Svg.Skia;

namespace DcAvalonia.App.Services;

/// <summary>
/// Class that draws the SVG country flags into small images and keeps each one after the first use.
/// </summary>
public static class FlagImages
{
    /// <summary>
    /// Width of a drawn flag in pixels, three times the size in the user list, so it stays sharp at a larger interface size.
    /// </summary>
    private const Int32 ImageWidth = 69;

    /// <summary>
    /// Height of a drawn flag in pixels. The flags have a 3:2 shape.
    /// </summary>
    private const Int32 ImageHeight = 46;

    /// <summary>
    /// Method that returns the flag of a two-letter country code, or null when the app has no flag for it.
    /// It runs on the interface thread.
    /// </summary>
    public static Bitmap? Get(String countryCode)
    {
        String code = countryCode.ToUpperInvariant();
        if (code.Length != 2)
        {
            return null;
        }
        Bitmap? image = null;
        bool isCached = FlagImages._cache.TryGetValue(code, out image);
        if (isCached)
        {
            return image;
        }
        Bitmap? drawn = FlagImages.Draw(code);
        FlagImages._cache[code] = drawn;
        return drawn;
    }

    /// <summary>
    /// Method that draws one flag from its SVG file.
    /// </summary>
    private static Bitmap? Draw(String code)
    {
        Uri address = new($"avares://DcAvalonia/Assets/Flags/{code}.svg");
        bool exists = AssetLoader.Exists(address);
        if (!exists)
        {
            return null;
        }
        try
        {
            using Stream svgStream = AssetLoader.Open(address);
            using SKSvg svg = new();
            SKPicture? picture = svg.Load(svgStream);
            if (picture == null || picture.CullRect.Width <= 0 || picture.CullRect.Height <= 0)
            {
                AppLog.Warn($"The flag {code} has no drawing");
                return null;
            }
            SKRect bounds = picture.CullRect;
            // The flag covers the whole image. A flag of another shape keeps its proportions and loses a little at two edges.
            Single scale = Math.Max(FlagImages.ImageWidth / bounds.Width, FlagImages.ImageHeight / bounds.Height);
            Single offsetX = (FlagImages.ImageWidth - (bounds.Width * scale)) / 2;
            Single offsetY = (FlagImages.ImageHeight - (bounds.Height * scale)) / 2;
            using SKBitmap bitmap = new(FlagImages.ImageWidth, FlagImages.ImageHeight, SKColorType.Rgba8888, SKAlphaType.Premul);
            using (SKCanvas canvas = new(bitmap))
            {
                canvas.Clear(SKColors.Transparent);
                canvas.Translate(offsetX, offsetY);
                canvas.Scale(scale);
                canvas.Translate(-bounds.Left, -bounds.Top);
                canvas.DrawPicture(picture);
            }
            using SKData png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
            using Stream pngStream = png.AsStream();
            return new Bitmap(pngStream);
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or ArgumentException or FormatException)
        {
            AppLog.Warn($"Drawing the flag {code} failed: {exception.Message}");
            return null;
        }
    }

    private static readonly Dictionary<String, Bitmap?> _cache = new(StringComparer.Ordinal);
}
