using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using DcAvalonia.Core.Common;
using SkiaSharp;

namespace DcAvalonia.App.Views;

/// <summary>
/// Class that shows the animated loading spinner from Assets/loading-spinner.gif while a longer operation runs, for example
/// reading a file list or loading the hub lists. Avalonia shows only the first frame of a GIF, so the frames are decoded once
/// with SkiaSharp, the drawing library Avalonia uses, and drawn in turn. The GIF is made for a light background, where its moving
/// segment is dark. In the dark theme the frames are drawn with the colours turned around and the opacity kept, so the moving
/// segment is light. One timer serves all spinners in the window, and only spinners that are visible are drawn again.
/// </summary>
public sealed class LoadingSpinner : Control
{
    /// <summary>
    /// Method that draws the frame that belongs to the time since the animation started.
    /// </summary>
    public override void Render(DrawingContext context)
    {
        Animation animation = _animation.Value;
        if (animation.Frames.Count == 0)
        {
            return;
        }
        bool isDark = this.ActualThemeVariant == ThemeVariant.Dark;
        Bitmap frame = animation.GetFrame(_clock.Elapsed, isDark);
        context.DrawImage(frame, new Rect(this.Bounds.Size));
    }

    /// <summary>
    /// Method that registers the spinner with the shared timer when it enters the window.
    /// </summary>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _spinners.Add(this);
        if (!_timer.IsEnabled)
        {
            _timer.Start();
        }
    }

    /// <summary>
    /// Method that removes the spinner from the shared timer when it leaves the window, and stops the timer when no spinner is left.
    /// </summary>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _spinners.Remove(this);
        if (_spinners.Count == 0)
        {
            _timer.Stop();
        }
    }

    /// <summary>
    /// Method that redraws the visible spinners. Hidden spinners, for example on a page that is not shown, are skipped.
    /// </summary>
    private static void OnTick(Object? sender, EventArgs args)
    {
        foreach (LoadingSpinner spinner in _spinners)
        {
            if (spinner.IsEffectivelyVisible)
            {
                spinner.InvalidateVisual();
            }
        }
    }

    /// <summary>
    /// Method that decodes all frames of the GIF. A frame of a GIF may only change some pixels of the frame before it,
    /// so such a frame is decoded on a copy of the frame it builds on. It returns an animation without frames when the file
    /// cannot be read, and the spinner then draws nothing.
    /// </summary>
    private static Animation LoadAnimation()
    {
        try
        {
            using Stream asset = AssetLoader.Open(new Uri("avares://DcAvalonia/Assets/loading-spinner.gif"));
            using MemoryStream memory = new();
            asset.CopyTo(memory);
            memory.Position = 0;
            using SKCodec codec = SKCodec.Create(memory);
            SKImageInfo info = new(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
            SKCodecFrameInfo[] frameInfos = codec.FrameInfo;
            Int32 count = Math.Max(1, frameInfos.Length);
            List<SKBitmap> decoded = [];
            List<Bitmap> frames = [];
            List<Bitmap> darkFrames = [];
            List<TimeSpan> durations = [];
            for (Int32 index = 0; index < count; index++)
            {
                Int32 required = frameInfos.Length > 0 ? frameInfos[index].RequiredFrame : -1;
                SKBitmap bitmap = required >= 0 ? decoded[required].Copy() : new SKBitmap(info);
                if (required < 0)
                {
                    bitmap.Erase(SKColors.Transparent);
                }
                SKCodecOptions options = required >= 0 ? new SKCodecOptions(index, required) : new SKCodecOptions(index);
                codec.GetPixels(info, bitmap.GetPixels(), options);
                decoded.Add(bitmap);
                frames.Add(ToAvaloniaBitmap(bitmap));
                using SKBitmap inverted = Invert(bitmap);
                darkFrames.Add(ToAvaloniaBitmap(inverted));

                // A GIF frame without a usable duration is shown for 100 milliseconds, as browsers do.
                Int32 milliseconds = frameInfos.Length > 0 ? frameInfos[index].Duration : 0;
                durations.Add(TimeSpan.FromMilliseconds(milliseconds > 10 ? milliseconds : 100));
            }
            foreach (SKBitmap bitmap in decoded)
            {
                bitmap.Dispose();
            }
            return new Animation(frames, darkFrames, durations);
        }
        catch (Exception exception)
        {
            AppLog.Warn($"The loading spinner could not be read: {exception.Message}");
            return new Animation([], [], []);
        }
    }

    /// <summary>
    /// Method that returns a copy of the frame with every colour channel turned around (255 minus the value) and the opacity kept.
    /// </summary>
    private static SKBitmap Invert(SKBitmap bitmap)
    {
        SKBitmap inverted = bitmap.Copy();
        for (Int32 y = 0; y < inverted.Height; y++)
        {
            for (Int32 x = 0; x < inverted.Width; x++)
            {
                SKColor color = inverted.GetPixel(x, y);
                inverted.SetPixel(x, y, new SKColor((Byte)(255 - color.Red), (Byte)(255 - color.Green), (Byte)(255 - color.Blue), color.Alpha));
            }
        }
        return inverted;
    }

    /// <summary>
    /// Method that turns a SkiaSharp bitmap into an Avalonia bitmap through a PNG in memory.
    /// </summary>
    private static Bitmap ToAvaloniaBitmap(SKBitmap bitmap)
    {
        using SKImage image = SKImage.FromBitmap(bitmap);
        using SKData png = image.Encode(SKEncodedImageFormat.Png, 100);
        return new Bitmap(png.AsStream());
    }

    private static readonly Lazy<Animation> _animation = new(LoadAnimation);
    private static readonly Stopwatch _clock = Stopwatch.StartNew();
    private static readonly HashSet<LoadingSpinner> _spinners = [];
    private static readonly DispatcherTimer _timer = new(TimeSpan.FromMilliseconds(40), DispatcherPriority.Render, OnTick);

    /// <summary>
    /// Class that holds the decoded frames of the spinner and how long each one is shown.
    /// </summary>
    private sealed class Animation
    {
        /// <summary>
        /// Constructor that stores the frames for both themes and their durations and adds up the length of one round.
        /// </summary>
        public Animation(IReadOnlyList<Bitmap> frames, IReadOnlyList<Bitmap> darkFrames, IReadOnlyList<TimeSpan> durations)
        {
            this.Frames = frames;
            this._darkFrames = darkFrames;
            this._durations = durations;
            this._length = TimeSpan.FromTicks(durations.Sum(duration => duration.Ticks));
        }

        /// <summary>
        /// Method that returns the frame shown at the given time since the start, from the frames for the dark or the light theme.
        /// </summary>
        public Bitmap GetFrame(TimeSpan elapsed, bool isDark)
        {
            IReadOnlyList<Bitmap> frames = isDark ? this._darkFrames : this.Frames;
            if (this._length <= TimeSpan.Zero)
            {
                return frames[0];
            }
            TimeSpan position = TimeSpan.FromTicks(elapsed.Ticks % this._length.Ticks);
            for (Int32 index = 0; index < frames.Count; index++)
            {
                if (position < this._durations[index])
                {
                    return frames[index];
                }
                position -= this._durations[index];
            }
            return frames[^1];
        }

        /// <summary>
        /// Decoded frames in their order.
        /// </summary>
        public IReadOnlyList<Bitmap> Frames { get; }

        private readonly IReadOnlyList<Bitmap> _darkFrames;
        private readonly IReadOnlyList<TimeSpan> _durations;
        private readonly TimeSpan _length;
    }
}
