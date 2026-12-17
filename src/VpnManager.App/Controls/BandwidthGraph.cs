// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace VpnManager.App.Controls;

internal sealed class BandwidthGraph : Control
{
    internal const int Capacity = 60;

    private readonly List<double> _download = [];
    private readonly List<double> _upload = [];

    internal int SampleCount => _download.Count;

    internal double Maximum => Math.Max(1, Math.Max(_download.DefaultIfEmpty(0).Max(), _upload.DefaultIfEmpty(0).Max()));

    internal void Sample(long downloadBytesPerSecond, long uploadBytesPerSecond)
    {
        Append(_download, downloadBytesPerSecond);
        Append(_upload, uploadBytesPerSecond);
        InvalidateVisual();
    }

    internal void Clear()
    {
        _download.Clear();
        _upload.Clear();
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        if (Bounds.Width <= 0 || Bounds.Height <= 0)
        {
            return;
        }

        DrawGrid(context);

        if (_download.Count < 2 && _upload.Count < 2)
        {
            return;
        }

        var maximum = Maximum;
        DrawSeries(context, _download, maximum, "AccentWashBrush", "AccentBrush", fill: true);
        DrawSeries(context, _upload, maximum, null, "InkMutedBrush", fill: false);
    }

    private static void Append(List<double> values, long bytesPerSecond)
    {
        values.Add(Math.Max(0, bytesPerSecond));

        if (values.Count > Capacity)
        {
            values.RemoveAt(0);
        }
    }

    private static IBrush? Resolve(string key) =>
        Application.Current?.TryFindResource(key, out var resource) == true && resource is IBrush found
            ? found
            : null;

    private void DrawGrid(DrawingContext context)
    {
        var brush = Resolve("RuleBrush");

        if (brush is null)
        {
            return;
        }

        var pen = new Pen(brush, 1);
        for (var step = 1; step <= 4; step++)
        {
            var y = Bounds.Height * step / 4.0;
            context.DrawLine(pen, new Point(0, y), new Point(Bounds.Width, y));
        }
    }

    private void DrawSeries(DrawingContext context, List<double> values, double maximum, string? fillKey, string lineKey, bool fill)
    {
        if (values.Count < 2)
        {
            return;
        }

        var lineBrush = Resolve(lineKey) ?? Brushes.Gray;
        var step = Bounds.Width / (Capacity - 1);
        var offset = Capacity - values.Count;
        var baseline = Bounds.Height;
        var points = new List<Point>(values.Count);

        for (var index = 0; index < values.Count; index++)
        {
            points.Add(new Point(
                (offset + index) * step,
                Math.Clamp(baseline - (values[index] / maximum * Bounds.Height), 0, baseline)));
        }

        if (fill && fillKey is not null && Resolve(fillKey) is { } fillBrush)
        {
            var area = new StreamGeometry();
            using (var stream = area.Open())
            {
                stream.BeginFigure(new Point(points[0].X, baseline), true);
                stream.LineTo(points[0]);
                TraceCurve(stream, points);
                stream.LineTo(new Point(points[^1].X, baseline));
                stream.EndFigure(true);
            }

            context.DrawGeometry(fillBrush, null, area);
        }

        var geometry = new StreamGeometry();
        using (var stream = geometry.Open())
        {
            stream.BeginFigure(points[0], false);
            TraceCurve(stream, points);
        }

        context.DrawGeometry(null, new Pen(lineBrush, 1.75), geometry);
    }

    private static void TraceCurve(StreamGeometryContext stream, List<Point> points)
    {
        for (var index = 0; index < points.Count - 1; index++)
        {
            var before = points[Math.Max(0, index - 1)];
            var start = points[index];
            var end = points[index + 1];
            var after = points[Math.Min(points.Count - 1, index + 2)];

            var control1 = new Point(start.X + ((end.X - before.X) / 6), start.Y + ((end.Y - before.Y) / 6));
            var control2 = new Point(end.X - ((after.X - start.X) / 6), end.Y - ((after.Y - start.Y) / 6));
            stream.CubicBezierTo(control1, control2, end);
        }
    }
}
