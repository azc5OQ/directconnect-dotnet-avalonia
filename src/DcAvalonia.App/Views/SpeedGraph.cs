using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using DcAvalonia.Core.Common;
using DcAvalonia.Core.Transfers;

namespace DcAvalonia.App.Views;

/// <summary>
/// Class that draws the download and upload speed of the last minutes as two filled lines.
/// The newest sample is at the right edge. The scale follows the highest speed in view.
/// </summary>
public class SpeedGraph : Control
{
    private const Int32 Capacity = 600;
    private const Double MinimumScale = 64 * 1024;

    /// <summary>
    /// Constructor that redraws the graph when the samples or the colors change.
    /// </summary>
    static SpeedGraph()
    {
        AffectsRender<SpeedGraph>(SamplesProperty, DownloadBrushProperty, UploadBrushProperty, GridBrushProperty, LabelBrushProperty);
    }

    /// <summary>
    /// Method that draws the grid, the scale labels and the two speed lines.
    /// </summary>
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        Rect bounds = new(this.Bounds.Size);
        if (bounds.Width < 20 || bounds.Height < 20)
        {
            return;
        }
        IReadOnlyList<SpeedSample> samples = this.Samples ?? [];
        Double highest = samples.Count == 0 ? 0 : samples.Max(sample => Math.Max(sample.Download, sample.Upload));
        Double scale = GetNiceScale(Math.Max(highest, MinimumScale));
        this.DrawGrid(context, bounds, scale);
        if (samples.Count < 2)
        {
            return;
        }
        this.DrawSeries(context, bounds, samples, scale, sample => sample.Download, this.DownloadBrush);
        this.DrawSeries(context, bounds, samples, scale, sample => sample.Upload, this.UploadBrush);
    }

    /// <summary>
    /// Method that rounds the highest speed up to 1, 2 or 5 times a power of ten kibibytes, so the labels stay readable.
    /// </summary>
    private static Double GetNiceScale(Double value)
    {
        Double unit = 1024;
        while (unit * 10 < value)
        {
            unit *= 10;
        }
        foreach (Double step in new[] { 1.0, 2.0, 5.0, 10.0 })
        {
            if (unit * step >= value)
            {
                return unit * step;
            }
        }
        return unit * 10;
    }

    /// <summary>
    /// Method that draws four horizontal lines with the speed each line stands for.
    /// </summary>
    private void DrawGrid(DrawingContext context, Rect bounds, Double scale)
    {
        IBrush gridBrush = this.GridBrush ?? Brushes.Gray;
        IBrush labelBrush = this.LabelBrush ?? Brushes.Gray;
        Pen pen = new(gridBrush, 1, new DashStyle([2, 4], 0));
        for (Int32 line = 0; line <= 4; line++)
        {
            Double y = Math.Round(bounds.Height * line / 4.0) + 0.5;
            context.DrawLine(pen, new Point(0, y), new Point(bounds.Width, y));
            if (line == 4)
            {
                continue;
            }
            Double speed = scale * (4 - line) / 4.0;
            FormattedText label = new(ByteSize.FormatSpeed(speed), CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, 10.5, labelBrush);
            context.DrawText(label, new Point(4, y + 2));
        }
    }

    /// <summary>
    /// Method that draws one series as a line with a faint fill below it.
    /// </summary>
    private void DrawSeries(DrawingContext context, Rect bounds, IReadOnlyList<SpeedSample> samples, Double scale, Func<SpeedSample, Double> select, IBrush? brush)
    {
        IBrush lineBrush = brush ?? Brushes.DodgerBlue;
        Double step = bounds.Width / (Capacity - 1);
        Double startX = bounds.Width - ((samples.Count - 1) * step);
        StreamGeometry line = new();
        StreamGeometry area = new();
        using (StreamGeometryContext lineContext = line.Open())
        using (StreamGeometryContext areaContext = area.Open())
        {
            areaContext.BeginFigure(new Point(startX, bounds.Height), true);
            for (Int32 index = 0; index < samples.Count; index++)
            {
                Double value = Math.Clamp(select(samples[index]) / scale, 0, 1);
                Point point = new(startX + (index * step), bounds.Height - (value * (bounds.Height - 2)));
                areaContext.LineTo(point);
                if (index == 0)
                {
                    lineContext.BeginFigure(point, false);
                    continue;
                }
                lineContext.LineTo(point);
            }
            areaContext.LineTo(new Point(bounds.Width, bounds.Height));
            areaContext.EndFigure(true);
            lineContext.EndFigure(false);
        }
        Color fillColor = lineBrush is ISolidColorBrush solid ? solid.Color : Colors.DodgerBlue;
        context.DrawGeometry(new SolidColorBrush(fillColor, 0.18), null, area);
        context.DrawGeometry(null, new Pen(lineBrush, 1.6), line);
    }

    /// <summary>
    /// Speed samples, oldest first.
    /// </summary>
    public IReadOnlyList<SpeedSample>? Samples
    {
        get => this.GetValue(SamplesProperty);
        set => this.SetValue(SamplesProperty, value);
    }

    /// <summary>
    /// Color of the download line.
    /// </summary>
    public IBrush? DownloadBrush
    {
        get => this.GetValue(DownloadBrushProperty);
        set => this.SetValue(DownloadBrushProperty, value);
    }

    /// <summary>
    /// Color of the upload line.
    /// </summary>
    public IBrush? UploadBrush
    {
        get => this.GetValue(UploadBrushProperty);
        set => this.SetValue(UploadBrushProperty, value);
    }

    /// <summary>
    /// Color of the grid lines.
    /// </summary>
    public IBrush? GridBrush
    {
        get => this.GetValue(GridBrushProperty);
        set => this.SetValue(GridBrushProperty, value);
    }

    /// <summary>
    /// Color of the scale labels.
    /// </summary>
    public IBrush? LabelBrush
    {
        get => this.GetValue(LabelBrushProperty);
        set => this.SetValue(LabelBrushProperty, value);
    }

    /// <summary>
    /// Property that holds the speed samples.
    /// </summary>
    public static readonly StyledProperty<IReadOnlyList<SpeedSample>?> SamplesProperty = AvaloniaProperty.Register<SpeedGraph, IReadOnlyList<SpeedSample>?>(nameof(Samples));

    /// <summary>
    /// Property that holds the color of the download line.
    /// </summary>
    public static readonly StyledProperty<IBrush?> DownloadBrushProperty = AvaloniaProperty.Register<SpeedGraph, IBrush?>(nameof(DownloadBrush));

    /// <summary>
    /// Property that holds the color of the upload line.
    /// </summary>
    public static readonly StyledProperty<IBrush?> UploadBrushProperty = AvaloniaProperty.Register<SpeedGraph, IBrush?>(nameof(UploadBrush));

    /// <summary>
    /// Property that holds the color of the grid lines.
    /// </summary>
    public static readonly StyledProperty<IBrush?> GridBrushProperty = AvaloniaProperty.Register<SpeedGraph, IBrush?>(nameof(GridBrush));

    /// <summary>
    /// Property that holds the color of the scale labels.
    /// </summary>
    public static readonly StyledProperty<IBrush?> LabelBrushProperty = AvaloniaProperty.Register<SpeedGraph, IBrush?>(nameof(LabelBrush));
}
