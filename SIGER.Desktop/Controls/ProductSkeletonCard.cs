using System.Drawing.Drawing2D;
using SIGER.Desktop.DesignSystem;

namespace SIGER.Desktop.Controls;

internal enum SigerCardSkeletonVariant
{
    CatalogProduct,
    PosTile,
    SalonTable,
    KitchenTicket
}

/// <summary>
/// Tarjeta skeleton ligera de un solo HWND (cero controles hijos) suscrita al ShimmerEngine compartido.
/// Replica las proporciones exactas de Catálogo, POS, Salón (Mesas) y Cocina (KDS).
/// </summary>
internal sealed class ProductSkeletonCard : Control
{
    private readonly SigerCardSkeletonVariant variant;
    private bool isRegistered;

    internal ProductSkeletonCard(int width, int height, SigerCardSkeletonVariant variant = SigerCardSkeletonVariant.CatalogProduct)
    {
        this.variant = variant;
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
        DoubleBuffered = true;
        BackColor = ThemeColors.Canvas;
        Width = width;
        Height = height;
        Margin = new Padding(0, 0, 14, 14);
        TabStop = false;
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        SyncRegistration();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        SyncRegistration();
    }

    protected override void OnParentChanged(EventArgs e)
    {
        base.OnParentChanged(e);
        SyncRegistration();
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        Unregister();
        base.OnHandleDestroyed(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) Unregister();
        base.Dispose(disposing);
    }

    private void SyncRegistration()
    {
        if (!IsDisposed && Parent is not null && Visible && IsHandleCreated)
        {
            if (!isRegistered)
            {
                ShimmerEngine.Register(this);
                isRegistered = true;
            }
        }
        else
        {
            Unregister();
        }
    }

    private void Unregister()
    {
        if (!isRegistered) return;
        ShimmerEngine.Unregister(this);
        isRegistered = false;
    }

    protected override void OnPaintBackground(PaintEventArgs pevent)
    {
        // Pintado integral en OnPaint con doble búfer.
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var parentBg = Parent?.BackColor ?? ThemeColors.Canvas;
        using (var clearBrush = new SolidBrush(parentBg))
            g.FillRectangle(clearBrush, e.ClipRectangle);
        if (Width <= 4 || Height <= 4) return;

        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        var radius = ThemeMetrics.ScaleF(ThemeMetrics.RadiusMd, DeviceDpi);
        var cardBounds = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 2.5f);

        using var cardPath = ThemeMetrics.CreateRoundedRect(cardBounds, radius);
        using (var surfaceBrush = new SolidBrush(ThemeColors.Surface))
            g.FillPath(surfaceBrush, cardPath);
        using (var borderPen = new Pen(ThemeColors.Line, MathF.Max(1f, ThemeMetrics.ScaleF(ThemeMetrics.BorderThin, DeviceDpi))))
            g.DrawPath(borderPen, cardPath);

        switch (variant)
        {
            case SigerCardSkeletonVariant.CatalogProduct:
                DrawCatalogProduct(g, radius);
                break;
            case SigerCardSkeletonVariant.PosTile:
                DrawPosTile(g, radius);
                break;
            case SigerCardSkeletonVariant.SalonTable:
                DrawSalonTable(g);
                break;
            case SigerCardSkeletonVariant.KitchenTicket:
                DrawKitchenTicket(g);
                break;
        }
    }

    private void DrawCatalogProduct(Graphics g, float radius)
    {
        var imgH = ThemeMetrics.Scale(146, DeviceDpi);
        var imgRect = new RectangleF(1.5f, 1.5f, Width - 3.5f, Math.Min(imgH, Height * 0.52f));
        ShimmerEngine.DrawBlock(g, imgRect, MathF.Max(2f, radius - 1f), Width);

        var padX = ThemeMetrics.ScaleF(12f, DeviceDpi);
        var y = imgRect.Bottom + ThemeMetrics.ScaleF(14f, DeviceDpi);
        var contentW = MathF.Max(24f, Width - padX * 2f);
        var barR = ThemeMetrics.ScaleF(4f, DeviceDpi);

        ShimmerEngine.DrawBlock(g, new RectangleF(padX, y, contentW * 0.72f, ThemeMetrics.ScaleF(13f, DeviceDpi)), barR, Width);
        y += ThemeMetrics.ScaleF(22f, DeviceDpi);

        ShimmerEngine.DrawBlock(g, new RectangleF(padX, y, contentW * 0.44f, ThemeMetrics.ScaleF(10f, DeviceDpi)), barR, Width, soft: true);
        ShimmerEngine.DrawBlock(g, new RectangleF(Width - padX - contentW * 0.28f, y, contentW * 0.28f, ThemeMetrics.ScaleF(11f, DeviceDpi)), barR, Width);

        var btnH = ThemeMetrics.ScaleF(32f, DeviceDpi);
        var btnY = Height - ThemeMetrics.ScaleF(14f, DeviceDpi) - btnH;
        var gap = ThemeMetrics.ScaleF(8f, DeviceDpi);
        var btnW = (contentW - gap) / 2f;
        var btnR = ThemeMetrics.ScaleF(7f, DeviceDpi);
        if (btnY > y + ThemeMetrics.ScaleF(12f, DeviceDpi))
        {
            ShimmerEngine.DrawBlock(g, new RectangleF(padX, btnY, btnW, btnH), btnR, Width, soft: true);
            ShimmerEngine.DrawBlock(g, new RectangleF(padX + btnW + gap, btnY, btnW, btnH), btnR, Width, soft: true);
        }
    }

    private void DrawPosTile(Graphics g, float radius)
    {
        var imgH = ThemeMetrics.Scale(114, DeviceDpi);
        var imgRect = new RectangleF(1.5f, 1.5f, Width - 3.5f, Math.Min(imgH, Height * 0.56f));
        ShimmerEngine.DrawBlock(g, imgRect, MathF.Max(2f, radius - 1f), Width);

        var padX = ThemeMetrics.ScaleF(10f, DeviceDpi);
        var contentW = MathF.Max(20f, Width - padX * 2f);
        var r = ThemeMetrics.ScaleF(4f, DeviceDpi);
        var y = imgRect.Bottom + ThemeMetrics.ScaleF(12f, DeviceDpi);

        ShimmerEngine.DrawBlock(g, new RectangleF(padX, y, contentW * 0.78f, ThemeMetrics.ScaleF(12f, DeviceDpi)), r, Width);
        ShimmerEngine.DrawBlock(g, new RectangleF(padX, y + ThemeMetrics.ScaleF(22f, DeviceDpi), contentW * 0.42f, ThemeMetrics.ScaleF(12f, DeviceDpi)), r, Width, soft: true);
    }

    private void DrawSalonTable(Graphics g)
    {
        var pad = ThemeMetrics.ScaleF(16f, DeviceDpi);
        var cw = MathF.Max(30f, Width - pad * 2f);
        var r = ThemeMetrics.ScaleF(4f, DeviceDpi);
        var y = pad;

        ShimmerEngine.DrawBlock(g, new RectangleF(pad, y, cw * 0.46f, ThemeMetrics.ScaleF(16f, DeviceDpi)), r, Width);
        var pillH = ThemeMetrics.ScaleF(22f, DeviceDpi);
        ShimmerEngine.DrawBlock(g, new RectangleF(pad + cw * 0.62f, y - 2f, cw * 0.38f, pillH), pillH / 2f, Width, soft: true);
        y += ThemeMetrics.ScaleF(32f, DeviceDpi);

        ShimmerEngine.DrawBlock(g, new RectangleF(pad, y, cw * 0.58f, ThemeMetrics.ScaleF(11f, DeviceDpi)), r, Width, soft: true);
        y += ThemeMetrics.ScaleF(22f, DeviceDpi);
        ShimmerEngine.DrawBlock(g, new RectangleF(pad, y, cw * 0.40f, ThemeMetrics.ScaleF(10f, DeviceDpi)), r, Width, soft: true);

        var btnH = ThemeMetrics.ScaleF(32f, DeviceDpi);
        ShimmerEngine.DrawBlock(g, new RectangleF(pad, Height - pad - btnH, cw, btnH), ThemeMetrics.ScaleF(7f, DeviceDpi), Width, soft: true);
    }

    private void DrawKitchenTicket(Graphics g)
    {
        var pad = ThemeMetrics.ScaleF(16f, DeviceDpi);
        var cw = MathF.Max(30f, Width - pad * 2f);
        var r = ThemeMetrics.ScaleF(4f, DeviceDpi);
        var y = pad;

        // Cabecera de comanda (#orden + badge estado)
        ShimmerEngine.DrawBlock(g, new RectangleF(pad, y, cw * 0.44f, ThemeMetrics.ScaleF(16f, DeviceDpi)), r, Width);
        var pillH = ThemeMetrics.ScaleF(22f, DeviceDpi);
        ShimmerEngine.DrawBlock(g, new RectangleF(pad + cw * 0.64f, y - 2f, cw * 0.36f, pillH), pillH / 2f, Width, soft: true);
        y += ThemeMetrics.ScaleF(30f, DeviceDpi);

        ShimmerEngine.DrawBlock(g, new RectangleF(pad, y, cw * 0.52f, ThemeMetrics.ScaleF(10f, DeviceDpi)), r, Width, soft: true);
        y += ThemeMetrics.ScaleF(22f, DeviceDpi);

        // 3 platos
        for (var i = 0; i < 3; i++)
        {
            ShimmerEngine.DrawBlock(g, new RectangleF(pad, y, cw * (0.76f - i * 0.08f), ThemeMetrics.ScaleF(12f, DeviceDpi)), r, Width);
            y += ThemeMetrics.ScaleF(24f, DeviceDpi);
        }

        var btnH = ThemeMetrics.ScaleF(36f, DeviceDpi);
        ShimmerEngine.DrawBlock(g, new RectangleF(pad, Height - pad - btnH, cw, btnH), ThemeMetrics.ScaleF(8f, DeviceDpi), Width);
    }
}
