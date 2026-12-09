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
        if (_download.Count < 2 || Bounds.Width <= 0 || Bounds.Height <= 0)
        {
            return;
        }

        var maximum = Maximum;
        Draw(context, _download, maximum, "PrimaryBrush");
        Draw(context, _upload, maximum, "SuccessBrush");
    }

    private static void Append(List<double> values, long bytesPerSecond)
    {
        values.Add(Math.Max(0, bytesPerSecond));

        if (values.Count > Capacity)
        {
            values.RemoveAt(0);
        }
    }

    private void Draw(DrawingContext context, List<double> values, double maximum, string brushKey)
    {
        var brush = Application.Current?.TryFindResource(brushKey, out var resource) == true && resource is IBrush found
            ? found
            : Brushes.Gray;

        var step = Bounds.Width / (Capacity - 1);
        var offset = Capacity - values.Count;
        var geometry = new StreamGeometry();

        using (var stream = geometry.Open())
        {
            var first = new Point(offset * step, Bounds.Height - (values[0] / maximum * Bounds.Height));
            stream.BeginFigure(first, false);

            for (var index = 1; index < values.Count; index++)
            {
                stream.LineTo(new Point(
                    (offset + index) * step,
                    Bounds.Height - (values[index] / maximum * Bounds.Height)));
            }
        }

        context.DrawGeometry(null, new Pen(brush, 1.5), geometry);
    }
}
