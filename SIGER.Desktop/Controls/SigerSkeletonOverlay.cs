using System.ComponentModel;
using System.Drawing.Drawing2D;
using SIGER.Desktop.DesignSystem;

namespace SIGER.Desktop.Controls;

internal enum SigerSkeletonLayout
{
    TableGrid,
    RevenueChart,
    FloorAndKitchen,
    CheckoutPos,
    OrderDetail
}

/// <summary>
/// Control skeleton estructural de un solo HWND (doble búfer real, DPI-aware) conectado al
/// ShimmerEngine compartido. Reproduce la silueta real de tablas, gráficos, pulso en vivo,
/// caja POS o detalles de orden sin crear controles hijos ni provocar saltos de distribución.
/// </summary>
internal sealed class SigerSkeletonOverlay : Control
{
    private SigerSkeletonLayout layoutKind;
    private Color surfaceBackColor = ThemeColors.Surface;
    private int rowCount = 6;
    private bool isRegistered;

    internal SigerSkeletonOverlay(SigerSkeletonLayout layoutKind = SigerSkeletonLayout.TableGrid, int rowCount = 6)
    {
        this.layoutKind = layoutKind;
        this.rowCount = Math.Max(2, rowCount);

        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
        DoubleBuffered = true;
        BackColor = ThemeColors.Surface;
        Dock = DockStyle.Fill;
        TabStop = false;
        Visible = false;
        AccessibleName = "Cargando contenido";
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal SigerSkeletonLayout LayoutKind
    {
        get => layoutKind;
        set { layoutKind = value; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Color SurfaceBackColor
    {
        get => surfaceBackColor;
        set { surfaceBackColor = value; BackColor = value; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal int RowCount
    {
        get => rowCount;
        set { rowCount = Math.Max(2, value); Invalidate(); }
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        SyncShimmerRegistration();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        SyncShimmerRegistration();
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        UnregisterShimmer();
        base.OnHandleDestroyed(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) UnregisterShimmer();
        base.Dispose(disposing);
    }

    private void SyncShimmerRegistration()
    {
        if (!IsDisposed && Visible && IsHandleCreated)
        {
            if (!isRegistered)
            {
                ShimmerEngine.Register(this);
                isRegistered = true;
            }
        }
        else
        {
            UnregisterShimmer();
        }
    }

    private void UnregisterShimmer()
    {
        if (!isRegistered) return;
        ShimmerEngine.Unregister(this);
        isRegistered = false;
    }

    protected override void OnPaintBackground(PaintEventArgs pevent)
    {
        // Pintado completo en OnPaint con doble búfer.
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        using (var bg = new SolidBrush(surfaceBackColor))
            g.FillRectangle(bg, e.ClipRectangle);
        if (Width <= 8 || Height <= 8) return;

        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        switch (layoutKind)
        {
            case SigerSkeletonLayout.TableGrid:
                DrawTableSkeleton(g);
                break;
            case SigerSkeletonLayout.RevenueChart:
                DrawRevenueChartSkeleton(g);
                break;
            case SigerSkeletonLayout.FloorAndKitchen:
                DrawFloorAndKitchenSkeleton(g);
                break;
            case SigerSkeletonLayout.CheckoutPos:
                DrawCheckoutSkeleton(g);
                break;
            case SigerSkeletonLayout.OrderDetail:
                DrawOrderDetailSkeleton(g);
                break;
        }
    }

    private void DrawTableSkeleton(Graphics g)
    {
        var padX = ThemeMetrics.ScaleF(12f, DeviceDpi);
        var headerH = ThemeMetrics.ScaleF(38f, DeviceDpi);
        var rowH = ThemeMetrics.ScaleF(44f, DeviceDpi);
        var r = ThemeMetrics.ScaleF(4f, DeviceDpi);
        var contentW = MathF.Max(40f, Width - padX * 2f);

        // Franja de cabecera tipo tabla SIGER
        using (var hdrBrush = new SolidBrush(ThemeColors.Canvas))
            g.FillRectangle(hdrBrush, 0, 0, Width, headerH);
        using (var sep = new Pen(ThemeColors.Line, 1f))
            g.DrawLine(sep, 0, headerH, Width, headerH);

        float[] colX = [0f, 0.14f, 0.44f, 0.68f, 0.86f];
        float[] colW = [0.09f, 0.22f, 0.16f, 0.12f, 0.11f];
        for (var c = 0; c < colX.Length; c++)
        {
            ShimmerEngine.DrawBlock(g,
                new RectangleF(padX + contentW * colX[c], (headerH - ThemeMetrics.ScaleF(10f, DeviceDpi)) / 2f, contentW * colW[c], ThemeMetrics.ScaleF(10f, DeviceDpi)),
                r, Width, soft: true);
        }

        var maxRows = Math.Min(rowCount, Math.Max(2, (int)((Height - headerH) / rowH)));
        var y = headerH;
        for (var i = 0; i < maxRows; i++)
        {
            var barH = ThemeMetrics.ScaleF(11f, DeviceDpi);
            var barY = y + (rowH - barH) / 2f;
            var vary = (i % 3) * 0.04f;

            ShimmerEngine.DrawBlock(g, new RectangleF(padX, barY, contentW * 0.08f, barH), r, Width, soft: true);
            ShimmerEngine.DrawBlock(g, new RectangleF(padX + contentW * 0.14f, barY, contentW * (0.24f - vary), barH), r, Width);
            ShimmerEngine.DrawBlock(g, new RectangleF(padX + contentW * 0.44f, barY, contentW * (0.17f + vary * 0.5f), barH), r, Width, soft: true);
            // Píldora de estado
            var pillH = ThemeMetrics.ScaleF(20f, DeviceDpi);
            ShimmerEngine.DrawBlock(g, new RectangleF(padX + contentW * 0.68f, y + (rowH - pillH) / 2f, contentW * 0.12f, pillH), pillH / 2f, Width, soft: true);
            ShimmerEngine.DrawBlock(g, new RectangleF(padX + contentW * 0.86f, barY, contentW * 0.12f, barH), r, Width);

            y += rowH;
            using var rowSep = new Pen(ThemeColors.Line, 1f);
            g.DrawLine(rowSep, 0, y, Width, y);
        }
    }

    private void DrawRevenueChartSkeleton(Graphics g)
    {
        var rowH = ThemeMetrics.ScaleF(46f, DeviceDpi);
        var rankSize = ThemeMetrics.ScaleF(22f, DeviceDpi);
        var gapX = ThemeMetrics.ScaleF(10f, DeviceDpi);
        var barH = ThemeMetrics.ScaleF(7f, DeviceDpi);
        var r = ThemeMetrics.ScaleF(4f, DeviceDpi);
        var y = ThemeMetrics.ScaleF(4f, DeviceDpi);
        var count = Math.Min(5, Math.Max(3, (int)((Height - 8) / rowH)));
        float[] widths = [0.92f, 0.78f, 0.64f, 0.48f, 0.34f];

        for (var i = 0; i < count; i++)
        {
            ShimmerEngine.DrawBlock(g, new RectangleF(0, y + 2f, rankSize, rankSize), ThemeMetrics.ScaleF(6f, DeviceDpi), Width, soft: true);
            var cx = rankSize + gapX;
            var cw = MathF.Max(40f, Width - cx);
            ShimmerEngine.DrawBlock(g, new RectangleF(cx, y + 3f, cw * (0.44f - i * 0.03f), ThemeMetrics.ScaleF(12f, DeviceDpi)), r, Width);
            ShimmerEngine.DrawBlock(g, new RectangleF(cx + cw * 0.72f, y + 4f, cw * 0.28f, ThemeMetrics.ScaleF(10f, DeviceDpi)), r, Width, soft: true);
            ShimmerEngine.DrawBlock(g, new RectangleF(cx, y + ThemeMetrics.ScaleF(24f, DeviceDpi), cw * widths[i % widths.Length], barH), barH / 2f, Width, soft: true);
            y += rowH;
        }
    }

    private void DrawFloorAndKitchenSkeleton(Graphics g)
    {
        var r = ThemeMetrics.ScaleF(4f, DeviceDpi);
        var y = 0f;

        // Cabecera de mesas
        ShimmerEngine.DrawBlock(g, new RectangleF(0, y, Width * 0.42f, ThemeMetrics.ScaleF(13f, DeviceDpi)), r, Width);
        ShimmerEngine.DrawBlock(g, new RectangleF(Width * 0.64f, y + 1f, Width * 0.36f, ThemeMetrics.ScaleF(10f, DeviceDpi)), r, Width, soft: true);
        y += ThemeMetrics.ScaleF(26f, DeviceDpi);

        // 2 filas de chips de mesas
        var chipW = ThemeMetrics.ScaleF(58f, DeviceDpi);
        var chipH = ThemeMetrics.ScaleF(28f, DeviceDpi);
        var gap = ThemeMetrics.ScaleF(6f, DeviceDpi);
        var cols = Math.Max(1, (int)((Width + gap) / (chipW + gap)));
        for (var row = 0; row < 2; row++)
        {
            for (var col = 0; col < Math.Min(cols, 5); col++)
                ShimmerEngine.DrawBlock(g, new RectangleF(col * (chipW + gap), y, chipW, chipH), ThemeMetrics.ScaleF(7f, DeviceDpi), Width, soft: true);
            y += chipH + gap;
        }

        y += ThemeMetrics.ScaleF(10f, DeviceDpi);
        using (var sep = new Pen(ThemeColors.Line, 1f))
            g.DrawLine(sep, 0, y, Width, y);
        y += ThemeMetrics.ScaleF(14f, DeviceDpi);

        // Pulso de cocina + barra + 3 líneas
        ShimmerEngine.DrawBlock(g, new RectangleF(0, y, Width * 0.36f, ThemeMetrics.ScaleF(13f, DeviceDpi)), r, Width);
        ShimmerEngine.DrawBlock(g, new RectangleF(Width * 0.66f, y + 1f, Width * 0.34f, ThemeMetrics.ScaleF(10f, DeviceDpi)), r, Width, soft: true);
        y += ThemeMetrics.ScaleF(24f, DeviceDpi);

        var pulseH = ThemeMetrics.ScaleF(8f, DeviceDpi);
        ShimmerEngine.DrawBlock(g, new RectangleF(0, y, Width, pulseH), pulseH / 2f, Width, soft: true);
        y += pulseH + ThemeMetrics.ScaleF(14f, DeviceDpi);

        for (var i = 0; i < 3; i++)
        {
            ShimmerEngine.DrawBlock(g, new RectangleF(0, y, Width * (0.58f - i * 0.05f), ThemeMetrics.ScaleF(11f, DeviceDpi)), r, Width);
            ShimmerEngine.DrawBlock(g, new RectangleF(Width * 0.72f, y, Width * 0.28f, ThemeMetrics.ScaleF(11f, DeviceDpi)), r, Width, soft: true);
            y += ThemeMetrics.ScaleF(28f, DeviceDpi);
        }
    }

    private void DrawCheckoutSkeleton(Graphics g)
    {
        var gap = ThemeMetrics.ScaleF(14f, DeviceDpi);
        var leftW = MathF.Max(140f, (Width - gap) * 0.56f);
        var rightX = leftW + gap;
        var rightW = MathF.Max(120f, Width - rightX);
        var cardR = ThemeMetrics.ScaleF(ThemeMetrics.RadiusMd, DeviceDpi);
        var r = ThemeMetrics.ScaleF(4f, DeviceDpi);

        // Panel izquierdo (cuentas por cobrar)
        DrawCardFrame(g, new RectangleF(0.5f, 0.5f, leftW - 1f, Height - 2f), cardR);
        var ly = ThemeMetrics.ScaleF(18f, DeviceDpi);
        var lx = ThemeMetrics.ScaleF(18f, DeviceDpi);
        var lcw = MathF.Max(40f, leftW - lx * 2f);
        ShimmerEngine.DrawBlock(g, new RectangleF(lx, ly, lcw * 0.45f, ThemeMetrics.ScaleF(14f, DeviceDpi)), r, Width);
        ly += ThemeMetrics.ScaleF(30f, DeviceDpi);
        for (var i = 0; i < 6 && ly + 36 < Height; i++)
        {
            ShimmerEngine.DrawBlock(g, new RectangleF(lx, ly, lcw, ThemeMetrics.ScaleF(32f, DeviceDpi)), ThemeMetrics.ScaleF(6f, DeviceDpi), Width, soft: i % 2 == 1);
            ly += ThemeMetrics.ScaleF(42f, DeviceDpi);
        }

        // Panel derecho (cobro)
        DrawCardFrame(g, new RectangleF(rightX + 0.5f, 0.5f, rightW - 1.5f, Height - 2f), cardR);
        var rx = rightX + ThemeMetrics.ScaleF(18f, DeviceDpi);
        var ry = ThemeMetrics.ScaleF(18f, DeviceDpi);
        var rcw = MathF.Max(40f, rightW - ThemeMetrics.ScaleF(36f, DeviceDpi));
        ShimmerEngine.DrawBlock(g, new RectangleF(rx, ry, rcw * 0.55f, ThemeMetrics.ScaleF(15f, DeviceDpi)), r, Width);
        ry += ThemeMetrics.ScaleF(32f, DeviceDpi);
        ShimmerEngine.DrawBlock(g, new RectangleF(rx, ry, rcw, ThemeMetrics.ScaleF(54f, DeviceDpi)), ThemeMetrics.ScaleF(8f, DeviceDpi), Width, soft: true);
        ry += ThemeMetrics.ScaleF(68f, DeviceDpi);
        ShimmerEngine.DrawBlock(g, new RectangleF(rx, ry, rcw, ThemeMetrics.ScaleF(38f, DeviceDpi)), ThemeMetrics.ScaleF(8f, DeviceDpi), Width, soft: true);
        ry += ThemeMetrics.ScaleF(52f, DeviceDpi);
        ShimmerEngine.DrawBlock(g, new RectangleF(rx, ry, rcw, ThemeMetrics.ScaleF(42f, DeviceDpi)), ThemeMetrics.ScaleF(8f, DeviceDpi), Width);
    }

    private void DrawOrderDetailSkeleton(Graphics g)
    {
        var pad = ThemeMetrics.ScaleF(14f, DeviceDpi);
        var cw = MathF.Max(40f, Width - pad * 2f);
        var r = ThemeMetrics.ScaleF(4f, DeviceDpi);
        var y = pad;

        ShimmerEngine.DrawBlock(g, new RectangleF(pad, y, cw * 0.52f, ThemeMetrics.ScaleF(16f, DeviceDpi)), r, Width);
        ShimmerEngine.DrawBlock(g, new RectangleF(pad + cw * 0.68f, y, cw * 0.32f, ThemeMetrics.ScaleF(20f, DeviceDpi)), ThemeMetrics.ScaleF(10f, DeviceDpi), Width, soft: true);
        y += ThemeMetrics.ScaleF(34f, DeviceDpi);

        for (var i = 0; i < 4 && y + 36 < Height - 60; i++)
        {
            ShimmerEngine.DrawBlock(g, new RectangleF(pad, y, cw * 0.62f, ThemeMetrics.ScaleF(12f, DeviceDpi)), r, Width);
            ShimmerEngine.DrawBlock(g, new RectangleF(pad + cw * 0.72f, y, cw * 0.28f, ThemeMetrics.ScaleF(12f, DeviceDpi)), r, Width, soft: true);
            y += ThemeMetrics.ScaleF(32f, DeviceDpi);
        }

        var btnY = MathF.Max(y + 12f, Height - ThemeMetrics.ScaleF(52f, DeviceDpi));
        ShimmerEngine.DrawBlock(g, new RectangleF(pad, btnY, cw, ThemeMetrics.ScaleF(38f, DeviceDpi)), ThemeMetrics.ScaleF(8f, DeviceDpi), Width);
    }

    internal static void ToggleOverlay(Control host, Control target, SigerSkeletonOverlay skeleton, bool loading)
    {
        if (host.IsDisposed) return;
        host.SuspendLayout();
        try
        {
            if (loading)
            {
                if (!ReferenceEquals(skeleton.Parent, host))
                {
                    host.Controls.Add(skeleton);
                    skeleton.BringToFront();
                }
                target.Visible = false;
                skeleton.Visible = true;
            }
            else
            {
                skeleton.Visible = false;
                target.Visible = true;
            }
        }
        finally
        {
            host.ResumeLayout(performLayout: true);
        }
    }

    private void DrawCardFrame(Graphics g, RectangleF bounds, float radius)
    {
        using var path = ThemeMetrics.CreateRoundedRect(bounds, radius);
        using var fill = new SolidBrush(ThemeColors.Surface);
        g.FillPath(fill, path);
        using var border = new Pen(ThemeColors.Line, MathF.Max(1f, ThemeMetrics.ScaleF(ThemeMetrics.BorderThin, DeviceDpi)));
        g.DrawPath(border, path);
    }
}
