using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Globalization;
using SIGER.Desktop.DesignSystem;

namespace SIGER.Desktop.Controls;

/// <summary>
/// Campo numérico moderno con botones táctiles − / + integrados y edición directa.
/// Reemplaza al NumericUpDown nativo de Windows Forms.
/// </summary>
internal sealed class SigerNumberInput : UserControl
{
    private readonly TextBox inner = new()
    {
        BorderStyle = BorderStyle.None,
        BackColor = ThemeColors.Surface,
        ForeColor = ThemeColors.Ink,
        Font = ThemeTypography.Body,
        TextAlign = HorizontalAlignment.Center
    };

    private decimal minimum = 0m;
    private decimal maximum = 100m;
    private decimal increment = 1m;
    private decimal value = 0m;
    private int decimalPlaces;
    private bool isHovered;
    private bool isFocused;
    private int hoverButton; // -1 = minus, 1 = plus, 0 = none
    private float focusProgress;
    private readonly object focusAnimKey = new();
    private bool suppressTextSync;

    private Rectangle minusRect;
    private Rectangle plusRect;

    internal event EventHandler? ValueChanged;

    internal SigerNumberInput()
    {
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
        DoubleBuffered = true;
        BackColor = ThemeColors.Surface;
        Height = 38;
        MinimumSize = new Size(104, 38);
        Controls.Add(inner);

        inner.GotFocus += (_, _) => SetFocusVisual(true);
        inner.LostFocus += (_, _) => { CommitText(); SetFocusVisual(false); };
        inner.KeyDown += OnInnerKeyDown;
        inner.MouseEnter += (_, _) => { isHovered = true; Invalidate(); };
        inner.MouseLeave += (_, _) => { isHovered = false; Invalidate(); };
        inner.TextChanged += (_, _) =>
        {
            if (suppressTextSync) return;
            if (decimal.TryParse(inner.Text.Trim(), NumberStyles.Number, CultureInfo.CurrentCulture, out var parsed) ||
                decimal.TryParse(inner.Text.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out parsed))
            {
                var clamped = Math.Clamp(Math.Round(parsed, decimalPlaces), minimum, maximum);
                if (clamped != value)
                {
                    value = clamped;
                    ValueChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        };

        SyncText();
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal decimal Minimum
    {
        get => minimum;
        set
        {
            minimum = value;
            if (maximum < minimum) maximum = minimum;
            Value = Math.Clamp(this.value, minimum, maximum);
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal decimal Maximum
    {
        get => maximum;
        set
        {
            maximum = value;
            if (minimum > maximum) minimum = maximum;
            Value = Math.Clamp(this.value, minimum, maximum);
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal decimal Increment
    {
        get => increment;
        set => increment = Math.Max(0.01m, value);
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal int DecimalPlaces
    {
        get => decimalPlaces;
        set
        {
            decimalPlaces = Math.Clamp(value, 0, 4);
            SyncText();
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal decimal Value
    {
        get => value;
        set
        {
            var clamped = Math.Clamp(Math.Round(value, decimalPlaces), minimum, maximum);
            var changed = clamped != this.value;
            this.value = clamped;
            SyncText();
            if (changed) ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal new string? AccessibleName
    {
        get => inner.AccessibleName;
        set { base.AccessibleName = value; inner.AccessibleName = value; }
    }

    private void SyncText()
    {
        suppressTextSync = true;
        try
        {
            var fmt = decimalPlaces > 0 ? $"F{decimalPlaces}" : "F0";
            inner.Text = value.ToString(fmt, CultureInfo.InvariantCulture);
        }
        finally
        {
            suppressTextSync = false;
        }
    }

    private void CommitText()
    {
        if (decimal.TryParse(inner.Text.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed) ||
            decimal.TryParse(inner.Text.Trim(), NumberStyles.Number, CultureInfo.CurrentCulture, out parsed))
        {
            Value = parsed;
        }
        else
        {
            SyncText();
        }
    }

    private void Step(int direction)
    {
        if (!Enabled) return;
        CommitText();
        Value = Math.Clamp(value + increment * direction, minimum, maximum);
    }

    private void OnInnerKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Up)
        {
            Step(1);
            e.Handled = true;
        }
        else if (e.KeyCode == Keys.Down)
        {
            Step(-1);
            e.Handled = true;
        }
        else if (e.KeyCode == Keys.Enter)
        {
            CommitText();
        }
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        var btnW = ThemeMetrics.Scale(32, DeviceDpi);
        var pad = ThemeMetrics.Scale(3, DeviceDpi);
        minusRect = new Rectangle(pad, pad, btnW, Height - pad * 2);
        plusRect = new Rectangle(Width - pad - btnW, pad, btnW, Height - pad * 2);

        var textH = inner.PreferredHeight;
        inner.Location = new Point(minusRect.Right + 4, Math.Max(4, (Height - textH) / 2));
        inner.Width = Math.Max(24, plusRect.Left - minusRect.Right - 8);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var next = minusRect.Contains(e.Location) ? -1 : plusRect.Contains(e.Location) ? 1 : 0;
        if (next != hoverButton)
        {
            hoverButton = next;
            Cursor = next != 0 ? Cursors.Hand : Cursors.IBeam;
            Invalidate();
        }
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); isHovered = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); isHovered = false; hoverButton = 0; Invalidate(); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (!Enabled || e.Button != MouseButtons.Left) return;
        if (minusRect.Contains(e.Location)) Step(-1);
        else if (plusRect.Contains(e.Location)) Step(1);
        else inner.Focus();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (Enabled && (isFocused || isHovered))
            Step(e.Delta > 0 ? 1 : -1);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        inner.Enabled = Enabled;
        inner.BackColor = Enabled ? ThemeColors.Surface : ThemeColors.SurfaceAlt;
        Invalidate();
    }

    private void SetFocusVisual(bool focused)
    {
        isFocused = focused;
        var start = focusProgress;
        var target = focused ? 1f : 0f;
        ThemeMotion.Animate(this, focusAnimKey, ThemeMotion.DurationMicroMs, p =>
        {
            if (IsDisposed) return;
            focusProgress = start + (target - start) * p;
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

        var surface = Enabled ? ThemeColors.Surface : ThemeColors.SurfaceAlt;
        var inset = ThemeMetrics.ScaleF(1.5f, DeviceDpi);
        var bounds = new RectangleF(inset, inset, Width - inset * 2f - 1f, Height - inset * 2f - 1f);
        var radius = ThemeMetrics.ScaleF(ThemeMetrics.RadiusSm, DeviceDpi);

        using var path = ThemeMetrics.CreateRoundedRect(bounds, radius);
        using (var fillBrush = new SolidBrush(surface))
            g.FillPath(fillBrush, path);

        var baseBorder = isHovered ? ThemeColors.WarmBrown : ThemeColors.LineStrong;
        var borderColor = ThemeColors.Blend(baseBorder, ThemeColors.FocusRing, focusProgress);
        var borderWidth = isFocused ? ThemeMetrics.FocusBorder : ThemeMetrics.BorderThin;
        using (var borderPen = new Pen(borderColor, borderWidth))
            g.DrawPath(borderPen, path);

        DrawStepButton(g, minusRect, SigerIcon.Minus, hoverButton == -1, Enabled && value > minimum);
        DrawStepButton(g, plusRect, SigerIcon.Plus, hoverButton == 1, Enabled && value < maximum);
    }

    private void DrawStepButton(Graphics g, Rectangle rect, SigerIcon icon, bool hovered, bool canStep)
    {
        var bg = hovered && canStep ? ThemeColors.SurfaceAlt : ThemeColors.Canvas;
        using var p = ThemeMetrics.CreateRoundedRect(rect, ThemeMetrics.ScaleF(4f, DeviceDpi));
        using (var b = new SolidBrush(bg))
            g.FillPath(b, p);

        var iconSize = ThemeMetrics.ScaleF(12f, DeviceDpi);
        var iconRect = new RectangleF(
            rect.X + (rect.Width - iconSize) / 2f,
            rect.Y + (rect.Height - iconSize) / 2f,
            iconSize,
            iconSize);
        var color = canStep ? ThemeColors.Ink : ThemeColors.LineStrong;
        ThemeIcons.Draw(g, icon, iconRect, color, ThemeMetrics.ScaleF(1.6f, DeviceDpi));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            ThemeMotion.Cancel(focusAnimKey);
        base.Dispose(disposing);
    }
}
