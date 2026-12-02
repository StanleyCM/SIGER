using System.Drawing.Drawing2D;
using SIGER.Application.DTOs.Reports;
using SIGER.Desktop.DesignSystem;
using SIGER.Desktop.Helpers;
using SIGER.Desktop.Services;
using SIGER.Domain.Enums;

namespace SIGER.Desktop.Controls;

/// <summary>
/// Panel visual en vivo (doble búfer, GDI+ anti-aliased) del estado del salón (matriz compacta de mesas)
/// y del pulso de cocina (barra segmentada + comandas más antiguas en curso).
/// </summary>
internal sealed class DashboardFloorPulse : Control
{
    private DashboardFloorDto floor = new(0, 0, 0, 0, []);
    private DashboardKitchenDto kitchen = new(0, 0, 0, []);
    private IReadOnlyList<DashboardTableDto> tables => floor.Tables;
    private IReadOnlyList<DashboardKitchenOrderDto> kitchenOrders => kitchen.OldestOrders;

    internal DashboardFloorPulse()
    {
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
        DoubleBuffered = true;
        BackColor = ThemeColors.Surface;
        TabStop = false;
        Height = 250;
    }

    internal void SetData(DashboardFloorDto currentFloor, DashboardKitchenDto currentKitchen)
    {
        floor = currentFloor;
        kitchen = currentKitchen;
        RecalculateHeight();
        Invalidate();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        RecalculateHeight();
    }

    private void RecalculateHeight()
    {
        var w = Math.Max(180, Width);
        var chipW = ThemeMetrics.Scale(58, DeviceDpi);
        var chipH = ThemeMetrics.Scale(28, DeviceDpi);
        var gap = ThemeMetrics.Scale(6, DeviceDpi);
        var cols = Math.Max(1, (w + gap) / (chipW + gap));
        var tableRows = tables.Count == 0 ? 1 : Math.Min(4, (int)Math.Ceiling((double)tables.Count / cols));
        var tablesSectionH = ThemeMetrics.Scale(26, DeviceDpi) + tableRows * (chipH + gap) + ThemeMetrics.Scale(24, DeviceDpi);

        var kitchenPreviewRows = Math.Min(3, kitchenOrders.Count);
        var kitchenSectionH = kitchenPreviewRows == 0
            ? ThemeMetrics.Scale(88, DeviceDpi)
            : ThemeMetrics.Scale(64, DeviceDpi) + kitchenPreviewRows * ThemeMetrics.Scale(32, DeviceDpi);

        var totalH = tablesSectionH + ThemeMetrics.Scale(14, DeviceDpi) + kitchenSectionH;
        if (Height != totalH)
            Height = totalH;
    }

    protected override void OnPaintBackground(PaintEventArgs pevent)
    {
        // Pintado integral en OnPaint con doble búfer.
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        using (var bg = new SolidBrush(ThemeColors.Surface))
            g.FillRectangle(bg, e.ClipRectangle);
        if (Width <= 20 || Height <= 20) return;

        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        var y = DrawTablesMatrix(g, 0);
        y += ThemeMetrics.Scale(12, DeviceDpi);

        using (var sep = new Pen(ThemeColors.Line, 1f))
            g.DrawLine(sep, 0, y, Width, y);

        y += ThemeMetrics.Scale(12, DeviceDpi);
        DrawKitchenPulse(g, y);
    }

    private int DrawTablesMatrix(Graphics g, int startY)
    {
        var titleH = ThemeMetrics.Scale(20, DeviceDpi);
        TextRenderer.DrawText(
            g,
            "Mapa rápido de mesas",
            ThemeTypography.Strong,
            new Rectangle(0, startY, Width / 2, titleH),
            ThemeColors.Ink,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        var legend = $"{floor.Available} libres · {floor.Occupied} ocup. · {floor.Reserved} res.";
        TextRenderer.DrawText(
            g,
            legend,
            ThemeTypography.Small,
            new Rectangle(Width / 2 - 20, startY, Width / 2 + 20, titleH),
            ThemeColors.Muted,
            TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        var y = startY + titleH + ThemeMetrics.Scale(10, DeviceDpi);
        if (tables.Count == 0)
        {
            DrawCompactEmptyBox(g, y, ThemeMetrics.Scale(40, DeviceDpi), "Sin mesas configuradas en el salón.");
            return y + ThemeMetrics.Scale(44, DeviceDpi);
        }

        var chipW = ThemeMetrics.Scale(58, DeviceDpi);
        var chipH = ThemeMetrics.Scale(28, DeviceDpi);
        var gap = ThemeMetrics.Scale(6, DeviceDpi);
        var cols = Math.Max(1, (Width + gap) / (chipW + gap));
        var maxDisplay = cols * 4;
        var shown = Math.Min(tables.Count, maxDisplay);
        var dotSize = ThemeMetrics.ScaleF(6f, DeviceDpi);

        for (var i = 0; i < shown; i++)
        {
            var table = tables[i];
            var col = i % cols;
            var row = i / cols;
            var x = col * (chipW + gap);
            var cy = y + row * (chipH + gap);

            var (bgColor, fgColor, dotColor) = table.Status switch
            {
                TableStatus.Available => (ThemeColors.SuccessSurface, ThemeColors.Success, ThemeColors.Olive),
                TableStatus.Occupied => (ThemeColors.WarningSurface, ThemeColors.Warning, ThemeColors.Warning),
                TableStatus.Reserved => (ThemeColors.Cream, ThemeColors.Terracotta, ThemeColors.WarmBrown),
                _ => (ThemeColors.SurfaceAlt, ThemeColors.Muted, ThemeColors.Muted)
            };

            var chipRect = new RectangleF(x, cy, chipW, chipH);
            using (var path = ThemeMetrics.CreateRoundedRect(chipRect, ThemeMetrics.ScaleF(7f, DeviceDpi)))
            using (var fill = new SolidBrush(bgColor))
                g.FillPath(fill, path);

            using (var dotBrush = new SolidBrush(dotColor))
                g.FillEllipse(dotBrush, x + ThemeMetrics.ScaleF(8f, DeviceDpi), cy + (chipH - dotSize) / 2f, dotSize, dotSize);

            var label = $"M{table.Number:00}";
            TextRenderer.DrawText(
                g,
                label,
                ThemeTypography.Badge,
                new Rectangle(x + ThemeMetrics.Scale(16, DeviceDpi), cy, chipW - ThemeMetrics.Scale(18, DeviceDpi), chipH),
                fgColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        var usedRows = (int)Math.Ceiling((double)shown / cols);
        return y + usedRows * (chipH + gap);
    }

    private void DrawKitchenPulse(Graphics g, int startY)
    {
        var pending = kitchen.Pending;
        var inPrep = kitchen.InPreparation;
        var ready = kitchen.Ready;
        var total = pending + inPrep + ready;

        var titleH = ThemeMetrics.Scale(20, DeviceDpi);
        TextRenderer.DrawText(
            g,
            "Pulso de cocina",
            ThemeTypography.Strong,
            new Rectangle(0, startY, Width / 2, titleH),
            ThemeColors.Ink,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        var summary = total == 0 ? "Al día" : $"{pending} pend. · {inPrep} prep. · {ready} listas";
        TextRenderer.DrawText(
            g,
            summary,
            ThemeTypography.Small,
            new Rectangle(Width / 2 - 20, startY, Width / 2 + 20, titleH),
            ThemeColors.Muted,
            TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        var y = startY + titleH + ThemeMetrics.Scale(10, DeviceDpi);
        if (total == 0)
        {
            DrawCompactEmptyBox(g, y, ThemeMetrics.Scale(44, DeviceDpi), "Cocina al día — sin comandas pendientes.");
            return;
        }

        // Barra proporcional segmentada
        var barH = ThemeMetrics.Scale(8, DeviceDpi);
        var barRect = new RectangleF(0, y, Width, barH);
        using (var clipPath = ThemeMetrics.CreateRoundedRect(barRect, barH / 2f))
        {
            var state = g.Save();
            g.SetClip(clipPath, CombineMode.Intersect);
            var cx = 0f;
            DrawSegment(g, ref cx, y, barH, Width * ((float)pending / total), ThemeColors.Warning);
            DrawSegment(g, ref cx, y, barH, Width * ((float)inPrep / total), ThemeColors.Terracotta);
            DrawSegment(g, ref cx, y, barH, MathF.Max(0f, Width - cx), ThemeColors.Olive);
            g.Restore(state);
        }

        y += barH + ThemeMetrics.Scale(12, DeviceDpi);
        var rowH = ThemeMetrics.Scale(30, DeviceDpi);
        var now = DateTimeOffset.UtcNow;

        foreach (var order in kitchenOrders)
        {
            var dest = order.Type == OrderType.TakeAway
                ? "Para llevar"
                : order.TableNumber.HasValue ? $"Mesa {order.TableNumber.Value:00}" : "Salón";
            var elapsedMin = Math.Max(0, (int)Math.Floor((now - order.OrderDateTime).TotalMinutes));
            var elapsedText = elapsedMin < 1 ? "ahora" : $"{elapsedMin} min";

            var dotColor = order.Status switch
            {
                OrderStatus.Pending => ThemeColors.Warning,
                OrderStatus.InPreparation => ThemeColors.Terracotta,
                _ => ThemeColors.Olive
            };
            var dotSize = ThemeMetrics.ScaleF(7f, DeviceDpi);
            using (var dotBrush = new SolidBrush(dotColor))
                g.FillEllipse(dotBrush, 2f, y + (rowH - dotSize) / 2f, dotSize, dotSize);

            var leftText = $"#{order.Id} · {dest} · {order.ItemCount} ítems";
            TextRenderer.DrawText(
                g,
                leftText,
                ThemeTypography.Small,
                new Rectangle(ThemeMetrics.Scale(16, DeviceDpi), y, Width - ThemeMetrics.Scale(120, DeviceDpi), rowH),
                ThemeColors.Ink,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            var rightText = $"{OrderApiService.FormatStatus(order.Status)} · {elapsedText}";
            TextRenderer.DrawText(
                g,
                rightText,
                ThemeTypography.Badge,
                new Rectangle(Width - ThemeMetrics.Scale(132, DeviceDpi), y, ThemeMetrics.Scale(132, DeviceDpi), rowH),
                dotColor,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

            y += rowH + ThemeMetrics.Scale(2, DeviceDpi);
        }
    }

    private static void DrawSegment(Graphics g, ref float x, float y, float h, float width, Color color)
    {
        if (width <= 0.5f) return;
        using var brush = new SolidBrush(color);
        g.FillRectangle(brush, x, y, width + 0.5f, h);
        x += width;
    }

    private void DrawCompactEmptyBox(Graphics g, int y, int height, string text)
    {
        var rect = new RectangleF(0.5f, y, Width - 1.5f, height);
        using (var path = ThemeMetrics.CreateRoundedRect(rect, ThemeMetrics.ScaleF(ThemeMetrics.RadiusSm, DeviceDpi)))
        using (var fill = new SolidBrush(ThemeColors.Cream))
            g.FillPath(fill, path);

        TextRenderer.DrawText(
            g,
            text,
            ThemeTypography.Small,
            Rectangle.Round(rect),
            ThemeColors.Muted,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }
}
