using System.ComponentModel;
using System.Drawing.Drawing2D;
using SIGER.Desktop.DesignSystem;

namespace SIGER.Desktop.Controls;

/// <summary>
/// Barra de desplazamiento vertical moderna y minimalista alineada con Superior Kitchen Essentials.
/// Soporta arrastre del pulgar, clic en el riel (PageUp/PageDown), rueda del ratón y escalado DPI.
/// </summary>
internal sealed class SigerScrollBar : Control
{
    private int contentHeight;
    private int viewportHeight;
    private int value;
    private bool isHovered;
    private bool isDragging;
    private int dragStartY;
    private int dragStartValue;
    private Color trackBackColor = ThemeColors.Canvas;

    internal event EventHandler? ValueChanged;

    internal SigerScrollBar()
    {
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
        DoubleBuffered = true;
        Width = 12;
        Cursor = Cursors.Hand;
        TabStop = false;
        AccessibleRole = AccessibleRole.ScrollBar;
        AccessibleName = "Barra de desplazamiento vertical";
        Visible = false;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Color TrackBackColor
    {
        get => trackBackColor;
        set { trackBackColor = value; BackColor = value; Invalidate(); }
    }

    internal int MaxScroll => Math.Max(0, contentHeight - viewportHeight);

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal int Value
    {
        get => value;
        set => SetValueInternal(value, raiseEvent: true);
    }

    internal void UpdateMetrics(int newContentHeight, int newViewportHeight)
    {
        var height = Math.Max(0, newContentHeight);
        var page = Math.Max(0, newViewportHeight);
        var changed = contentHeight != height || viewportHeight != page;
        contentHeight = height;
        viewportHeight = page;

        var needed = contentHeight > viewportHeight + 1;
        if (Visible != needed)
            Visible = needed;

        var clamped = Math.Clamp(value, 0, MaxScroll);
        if (clamped != value)
        {
            value = clamped;
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }

        if (changed) Invalidate();
    }

    internal void ScrollBy(int deltaPixels)
    {
        if (MaxScroll <= 0 || deltaPixels == 0) return;
        SetValueInternal(value + deltaPixels, raiseEvent: true);
    }

    private void SetValueInternal(int next, bool raiseEvent)
    {
        var clamped = Math.Clamp(next, 0, MaxScroll);
        if (clamped == value) return;
        value = clamped;
        Invalidate();
        if (raiseEvent)
            ValueChanged?.Invoke(this, EventArgs.Empty);
    }

    private RectangleF GetThumbRect()
    {
        var padY = ThemeMetrics.ScaleF(4f, DeviceDpi);
        var trackH = MathF.Max(1f, Height - padY * 2f);
        var minThumbH = ThemeMetrics.ScaleF(32f, DeviceDpi);
        var ratio = contentHeight > 0 ? Math.Clamp((float)viewportHeight / contentHeight, 0.05f, 1f) : 1f;
        var thumbH = MathF.Min(trackH, MathF.Max(minThumbH, trackH * ratio));

        var travel = MathF.Max(0f, trackH - thumbH);
        var progress = MaxScroll > 0 ? (float)value / MaxScroll : 0f;
        var thumbY = padY + travel * progress;

        var thumbW = ThemeMetrics.ScaleF(isDragging || isHovered ? 7.5f : 5.5f, DeviceDpi);
        var thumbX = (Width - thumbW) / 2f;
        return new RectangleF(thumbX, thumbY, thumbW, thumbH);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        isHovered = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        isHovered = false;
        if (!isDragging) Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || MaxScroll <= 0) return;

        var thumb = GetThumbRect();
        if (e.Y >= thumb.Top - 4f && e.Y <= thumb.Bottom + 4f)
        {
            isDragging = true;
            dragStartY = e.Y;
            dragStartValue = value;
            Capture = true;
            Invalidate();
        }
        else
        {
            var pageStep = Math.Max(40, (int)(viewportHeight * 0.85f));
            ScrollBy(e.Y < thumb.Top ? -pageStep : pageStep);
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!isDragging || MaxScroll <= 0) return;

        var padY = ThemeMetrics.ScaleF(4f, DeviceDpi);
        var trackH = MathF.Max(1f, Height - padY * 2f);
        var thumbH = GetThumbRect().Height;
        var travel = MathF.Max(1f, trackH - thumbH);

        var dy = e.Y - dragStartY;
        var next = dragStartValue + (int)MathF.Round(dy / travel * MaxScroll);
        SetValueInternal(next, raiseEvent: true);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (isDragging)
        {
            isDragging = false;
            Capture = false;
            Invalidate();
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (MaxScroll <= 0) return;
        var step = ThemeMetrics.Scale(72, DeviceDpi);
        ScrollBy(-(e.Delta / 120) * step);
    }

    protected override void OnPaintBackground(PaintEventArgs pevent)
    {
        // Pintado completo en OnPaint con doble búfer.
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width <= 0 || Height <= 0) return;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        using (var bg = new SolidBrush(trackBackColor))
            g.FillRectangle(bg, ClientRectangle);

        if (MaxScroll <= 0) return;

        if (isHovered || isDragging)
        {
            var padY = ThemeMetrics.ScaleF(4f, DeviceDpi);
            var railW = ThemeMetrics.ScaleF(6f, DeviceDpi);
            var railRect = new RectangleF((Width - railW) / 2f, padY, railW, MathF.Max(4f, Height - padY * 2f));
            using var railPath = ThemeMetrics.CreateRoundedRect(railRect, railW / 2f);
            using var railBrush = new SolidBrush(Color.FromArgb(42, ThemeColors.LineStrong));
            g.FillPath(railBrush, railPath);
        }

        var thumbRect = GetThumbRect();
        var thumbColor = isDragging
            ? ThemeColors.Terracotta
            : isHovered
                ? ThemeColors.WarmBrown
                : ThemeColors.LineStrong;

        using var thumbPath = ThemeMetrics.CreateRoundedRect(thumbRect, thumbRect.Width / 2f);
        using var thumbBrush = new SolidBrush(thumbColor);
        g.FillPath(thumbBrush, thumbPath);
    }
}
