using System.ComponentModel;
using System.Drawing.Drawing2D;
using SIGER.Desktop.DesignSystem;

namespace SIGER.Desktop.Controls;

/// <summary>
/// Interruptor moderno tipo toggle switch animado con ThemeMotion.
/// Reemplaza al CheckBox clásico de Windows Forms manteniendo accesibilidad y soporte por teclado.
/// </summary>
internal sealed class SigerToggle : Control
{
    private bool isChecked;
    private bool isHovered;
    private float toggleProgress;
    private readonly object toggleAnimKey = new();

    internal event EventHandler? CheckedChanged;

    internal SigerToggle(string text = "", bool initialChecked = false)
    {
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.Selectable |
            ControlStyles.SupportsTransparentBackColor,
            true);
        DoubleBuffered = true;
        TabStop = true;
        Cursor = Cursors.Hand;
        Font = ThemeTypography.Body;
        ForeColor = ThemeColors.Ink;
        BackColor = Color.Transparent;
        AutoSize = true;
        MinimumSize = new Size(44, 34);
        AccessibleRole = AccessibleRole.CheckButton;

        Text = text;
        isChecked = initialChecked;
        toggleProgress = initialChecked ? 1f : 0f;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool Checked
    {
        get => isChecked;
        set
        {
            if (isChecked == value) return;
            isChecked = value;
            AccessibleDescription = isChecked ? "Activado" : "Desactivado";
            AnimateToggle(isChecked ? 1f : 0f);
            CheckedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var trackW = ThemeMetrics.Scale(40, DeviceDpi);
        var gap = string.IsNullOrWhiteSpace(Text) ? 0 : ThemeMetrics.Scale(10, DeviceDpi);
        var textSize = string.IsNullOrWhiteSpace(Text)
            ? Size.Empty
            : TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPadding);
        var w = trackW + gap + textSize.Width + ThemeMetrics.Scale(6, DeviceDpi);
        var h = Math.Max(ThemeMetrics.Scale(34, DeviceDpi), textSize.Height + ThemeMetrics.Scale(8, DeviceDpi));
        return new Size(w, h);
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        AccessibleName = Text;
        PerformLayout();
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); isHovered = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); isHovered = false; Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (!Enabled || e.Button != MouseButtons.Left) return;
        Focus();
        Checked = !Checked;
    }

    protected override bool IsInputKey(Keys keyData) =>
        keyData is Keys.Space or Keys.Enter || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!Enabled) return;
        if (e.KeyCode is Keys.Space or Keys.Enter)
        {
            Checked = !Checked;
            e.Handled = true;
        }
    }

    private void AnimateToggle(float target)
    {
        var start = toggleProgress;
        ThemeMotion.Animate(this, toggleAnimKey, ThemeMotion.DurationMicroMs, p =>
        {
            if (IsDisposed) return;
            toggleProgress = start + (target - start) * p;
            Invalidate();
        });
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        var parentBg = Parent?.BackColor ?? ThemeColors.Canvas;
        using (var clearBrush = new SolidBrush(parentBg))
            g.FillRectangle(clearBrush, ClientRectangle);

        var trackW = ThemeMetrics.ScaleF(38f, DeviceDpi);
        var trackH = ThemeMetrics.ScaleF(22f, DeviceDpi);
        var trackY = (Height - trackH) / 2f;
        var trackRect = new RectangleF(ThemeMetrics.ScaleF(2f, DeviceDpi), trackY, trackW, trackH);

        var offColor = isHovered ? ThemeColors.WarmBrown : ThemeColors.LineStrong;
        var onColor = isHovered ? ThemeColors.OliveDeep : ThemeColors.Olive;
        var trackColor = ThemeColors.Blend(offColor, onColor, toggleProgress);
        if (!Enabled)
            trackColor = ThemeColors.Blend(trackColor, parentBg, 0.5f);

        using (var trackPath = ThemeMetrics.CreateRoundedRect(trackRect, trackH / 2f))
        using (var trackBrush = new SolidBrush(trackColor))
            g.FillPath(trackBrush, trackPath);

        if (Focused && ShowFocusCues)
        {
            var focusRect = RectangleF.Inflate(trackRect, 2f, 2f);
            using var focusPath = ThemeMetrics.CreateRoundedRect(focusRect, focusRect.Height / 2f);
            using var focusPen = new Pen(ThemeColors.FocusRing, ThemeMetrics.FocusBorder);
            g.DrawPath(focusPen, focusPath);
        }

        var thumbMargin = ThemeMetrics.ScaleF(3f, DeviceDpi);
        var thumbSize = trackH - thumbMargin * 2f;
        var thumbTravel = trackW - thumbSize - thumbMargin * 2f;
        var thumbX = trackRect.X + thumbMargin + thumbTravel * toggleProgress;
        var thumbY = trackRect.Y + thumbMargin;

        using (var thumbBrush = new SolidBrush(ThemeColors.Surface))
            g.FillEllipse(thumbBrush, thumbX, thumbY, thumbSize, thumbSize);

        if (!string.IsNullOrWhiteSpace(Text))
        {
            var textX = (int)MathF.Ceiling(trackRect.Right + ThemeMetrics.ScaleF(10f, DeviceDpi));
            var textRect = new Rectangle(textX, 0, Math.Max(10, Width - textX), Height);
            TextRenderer.DrawText(
                g,
                Text,
                Font,
                textRect,
                Enabled ? ForeColor : ThemeColors.Muted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            ThemeMotion.Cancel(toggleAnimKey);
        base.Dispose(disposing);
    }
}
