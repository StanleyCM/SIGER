using System.Drawing.Drawing2D;
using SIGER.Application.DTOs.Reports;
using SIGER.Desktop.DesignSystem;
using SIGER.Desktop.Helpers;

namespace SIGER.Desktop.Controls;

/// <summary>
/// Gráfico editorial de barras horizontales (doble búfer, GDI+ anti-aliased, DPI-aware)
/// que visualiza los productos más vendidos reales por ingresos (RD$) y unidades vendidas.
/// </summary>
internal sealed class DashboardRevenueChart : Control
{
    private IReadOnlyList<TopSellingProductDto> items = [];
    private string emptyMessage = "Sin ventas registradas en este período.";

    internal DashboardRevenueChart()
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
        Height = 120;
    }

    internal void SetData(IReadOnlyList<TopSellingProductDto> topProducts, string emptyText)
    {
        var next = topProducts.Take(6).ToArray();
        var targetH = next.Length == 0
            ? ThemeMetrics.Scale(96, DeviceDpi)
            : ThemeMetrics.Scale(next.Length * 46 + 8, DeviceDpi);
        if (Height == targetH && emptyMessage == emptyText &&
            items.Select(p => (p.ProductId, p.ProductName, p.Revenue, p.QuantitySold))
                .SequenceEqual(next.Select(p => (p.ProductId, p.ProductName, p.Revenue, p.QuantitySold))))
            return;
        items = next;
        emptyMessage = emptyText;

        if (Height != targetH)
            Height = targetH;

        Invalidate();
    }

    protected override void OnPaintBackground(PaintEventArgs pevent)
    {
        // Pintado completo en OnPaint con doble búfer.
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        using (var bg = new SolidBrush(ThemeColors.Surface))
            g.FillRectangle(bg, e.ClipRectangle);
        if (Width <= 10 || Height <= 10) return;

        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        if (items.Count == 0)
        {
            DrawEmptyState(g);
            return;
        }

        var maxRevenue = items.Max(i => i.Revenue);
        if (maxRevenue <= 0m) maxRevenue = 1m;

        var rowH = ThemeMetrics.Scale(46, DeviceDpi);
        var rankSize = ThemeMetrics.Scale(22, DeviceDpi);
        var barH = ThemeMetrics.Scale(7, DeviceDpi);
        var gapX = ThemeMetrics.Scale(10, DeviceDpi);
        var y = ThemeMetrics.Scale(4, DeviceDpi);

        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            var ratio = Math.Clamp((float)(item.Revenue / maxRevenue), 0.04f, 1f);
            var barColor = i switch
            {
                0 => ThemeColors.Espresso,
                1 or 2 => ThemeColors.Terracotta,
                _ => ThemeColors.Olive
            };

            // Insignia numérica de ranking
            var rankRect = new RectangleF(0f, y + ThemeMetrics.ScaleF(2f, DeviceDpi), rankSize, rankSize);
            using (var rankPath = ThemeMetrics.CreateRoundedRect(rankRect, ThemeMetrics.ScaleF(6f, DeviceDpi)))
            using (var rankBrush = new SolidBrush(i == 0 ? ThemeColors.Espresso : ThemeColors.Cream))
                g.FillPath(rankBrush, rankPath);

            TextRenderer.DrawText(
                g,
                (i + 1).ToString(),
                ThemeTypography.Badge,
                Rectangle.Round(rankRect),
                i == 0 ? ThemeColors.Surface : ThemeColors.InkSoft,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);

            var contentX = rankSize + gapX;
            var contentW = Math.Max(40, Width - contentX);

            var revenueText = DesktopFormat.Money(item.Revenue);
            var qtyText = item.QuantitySold == 1 ? "1 ud." : $"{item.QuantitySold} uds.";
            var rightText = $"{qtyText}  ·  {revenueText}";
            var rightSize = TextRenderer.MeasureText(g, rightText, ThemeTypography.Small, Size.Empty, TextFormatFlags.NoPadding);
            var rightW = Math.Min(contentW / 2 + ThemeMetrics.Scale(24, DeviceDpi), rightSize.Width + ThemeMetrics.Scale(12, DeviceDpi));
            var nameW = Math.Max(24, contentW - rightW - ThemeMetrics.Scale(8, DeviceDpi));

            var textH = ThemeMetrics.Scale(20, DeviceDpi);
            TextRenderer.DrawText(
                g,
                item.ProductName,
                ThemeTypography.Strong,
                new Rectangle(contentX, y, nameW, textH),
                ThemeColors.Ink,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            TextRenderer.DrawText(
                g,
                rightText,
                ThemeTypography.Small,
                new Rectangle(contentX + contentW - rightW, y, rightW, textH),
                ThemeColors.InkSoft,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);

            // Barra proporcional con riel sutil
            var barY = y + textH + ThemeMetrics.Scale(6, DeviceDpi);
            var trackRect = new RectangleF(contentX, barY, contentW, barH);
            using (var trackPath = ThemeMetrics.CreateRoundedRect(trackRect, barH / 2f))
            using (var trackBrush = new SolidBrush(ThemeColors.Cream))
                g.FillPath(trackBrush, trackPath);

            var fillW = MathF.Max(barH, contentW * ratio);
            var fillRect = new RectangleF(contentX, barY, fillW, barH);
            using (var fillPath = ThemeMetrics.CreateRoundedRect(fillRect, barH / 2f))
            using (var fillBrush = new SolidBrush(barColor))
                g.FillPath(fillBrush, fillPath);

            y += rowH;
        }
    }

    private void DrawEmptyState(Graphics g)
    {
        var box = new RectangleF(0.5f, 4f, Width - 1.5f, Height - 8f);
        using (var path = ThemeMetrics.CreateRoundedRect(box, ThemeMetrics.ScaleF(ThemeMetrics.RadiusSm, DeviceDpi)))
        using (var fill = new SolidBrush(ThemeColors.Cream))
            g.FillPath(fill, path);

        var iconSize = ThemeMetrics.ScaleF(20f, DeviceDpi);
        var centerX = Width / 2f;
        var iconY = box.Y + ThemeMetrics.ScaleF(16f, DeviceDpi);
        ThemeIcons.Draw(g, SigerIcon.Reports, new RectangleF(centerX - iconSize / 2f, iconY, iconSize, iconSize), ThemeColors.WarmBrown, 1.5f);

        var textRect = new Rectangle(
            ThemeMetrics.Scale(16, DeviceDpi),
            (int)(iconY + iconSize + ThemeMetrics.ScaleF(8f, DeviceDpi)),
            Math.Max(20, Width - ThemeMetrics.Scale(32, DeviceDpi)),
            ThemeMetrics.Scale(28, DeviceDpi));
        TextRenderer.DrawText(
            g,
            emptyMessage,
            ThemeTypography.Small,
            textRect,
            ThemeColors.Muted,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
    }
}
