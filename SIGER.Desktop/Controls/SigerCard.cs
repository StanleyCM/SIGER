using System.ComponentModel;
using System.Drawing.Drawing2D;
using SIGER.Desktop.DesignSystem;

namespace SIGER.Desktop.Controls;

/// <summary>
/// Superficie editorial redondeada (Marfil por defecto) con borde cálido fino,
/// sombra inferior sutil y doble búfer.
/// </summary>
internal class SigerCard : Panel
{
    private Color surfaceColor = ThemeColors.Surface;
    private Color borderColor = ThemeColors.Line;
    private int cornerRadius = ThemeMetrics.RadiusMd;
    private bool interactive;
    private float hoverProgress;
    private readonly object hoverAnimKey = new();

    internal SigerCard()
    {
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
        DoubleBuffered = true;
        BackColor = ThemeColors.Surface;
        Padding = new Padding(ThemeMetrics.SpaceLg);
        Margin = Padding.Empty;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool Interactive
    {
        get => interactive;
        set
        {
            interactive = value;
            if (interactive) Cursor = Cursors.Hand;
        }
    }

    internal void SetHoverState(bool hovered)
    {
        if (!interactive || IsDisposed) return;
        var start = hoverProgress;
        var target = hovered ? 1f : 0f;
        ThemeMotion.Animate(this, hoverAnimKey, ThemeMotion.DurationMicroMs, p =>
        {
            if (IsDisposed) return;
            hoverProgress = start + (target - start) * p;
            Invalidate();
        });
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        if (interactive) SetHoverState(true);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (interactive && !ClientRectangle.Contains(PointToClient(Cursor.Position)))
            SetHoverState(false);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) ThemeMotion.Cancel(hoverAnimKey);
        base.Dispose(disposing);
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Color SurfaceColor
    {
        get => surfaceColor;
        set { surfaceColor = value; BackColor = value; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Color BorderColor
    {
        get => borderColor;
        set { borderColor = value; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal int CornerRadius
    {
        get => cornerRadius;
        set { cornerRadius = value; Invalidate(); }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        var parentBg = Parent?.BackColor ?? ThemeColors.Canvas;
        using (var clearBrush = new SolidBrush(parentBg))
            g.FillRectangle(clearBrush, ClientRectangle);

        var radius = ThemeMetrics.ScaleF(cornerRadius, DeviceDpi);
        var bounds = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 2.5f);

        // Sombra inferior cálida muy sutil (se acentúa levemente al hacer hover en tarjetas interactivas)
        var shadowAlpha = (int)MathF.Round(16 + 14 * hoverProgress);
        var shadowBounds = new RectangleF(1f, 2f + hoverProgress * 0.8f, Width - 2f, Height - 2.5f);
        using (var shadowPath = ThemeMetrics.CreateRoundedRect(shadowBounds, radius))
        using (var shadowBrush = new SolidBrush(Color.FromArgb(shadowAlpha, 30, 23, 18)))
            g.FillPath(shadowBrush, shadowPath);

        using var path = ThemeMetrics.CreateRoundedRect(bounds, radius);
        using (var fillBrush = new SolidBrush(surfaceColor))
            g.FillPath(fillBrush, path);

        var activeBorder = interactive ? ThemeColors.Blend(borderColor, ThemeColors.WarmBrown, hoverProgress) : borderColor;
        if (activeBorder.A > 0)
        {
            var penWidth = interactive && hoverProgress > 0.2f ? 1.35f : ThemeMetrics.BorderThin;
            using var borderPen = new Pen(activeBorder, penWidth);
            g.DrawPath(borderPen, path);
        }
    }
}
