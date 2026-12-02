using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Drawing.Drawing2D;
using SIGER.Desktop.DesignSystem;

namespace SIGER.Desktop.Controls;

/// <summary>
/// Campo de texto estilizado que envuelve un TextBox nativo para garantizar accesibilidad,
/// atajos de edición, IME y rendimiento, añadiendo borde redondeado, foco animado y botón opcional de visibilidad.
/// </summary>
internal sealed class SigerTextBox : UserControl
{
    private readonly TextBox inner = new()
    {
        BorderStyle = BorderStyle.None,
        BackColor = ThemeColors.Surface,
        ForeColor = ThemeColors.Ink,
        Font = ThemeTypography.BodyLarge
    };

    private readonly Button? togglePasswordButton;
    private readonly bool supportsPasswordToggle;
    private SigerIcon leadingIcon = SigerIcon.None;
    private bool isHovered;
    private bool isFocused;
    private bool hasError;
    private float focusProgress;
    private readonly object focusAnimKey = new();

    internal SigerTextBox(bool passwordField = false)
    {
        supportsPasswordToggle = passwordField;
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
        DoubleBuffered = true;
        BackColor = ThemeColors.Surface;
        MinimumSize = new Size(160, 44);
        Height = 44;
        Padding = new Padding(14, 11, passwordField ? 44 : 14, 10);
        Cursor = Cursors.IBeam;

        if (passwordField)
        {
            inner.UseSystemPasswordChar = true;
            togglePasswordButton = new Button
            {
                FlatStyle = FlatStyle.Flat,
                TabStop = true,
                Cursor = Cursors.Hand,
                BackColor = ThemeColors.Surface,
                AccessibleName = "Mostrar contraseña",
                Size = new Size(34, 34),
                Text = ""
            };
            togglePasswordButton.FlatAppearance.BorderSize = 0;
            togglePasswordButton.FlatAppearance.MouseOverBackColor = ThemeColors.SurfaceAlt;
            togglePasswordButton.FlatAppearance.MouseDownBackColor = ThemeColors.Cream;
            togglePasswordButton.Paint += PaintToggleEye;
            togglePasswordButton.Click += (_, _) =>
            {
                UseSystemPasswordChar = !UseSystemPasswordChar;
                togglePasswordButton.AccessibleName = UseSystemPasswordChar ? "Mostrar contraseña" : "Ocultar contraseña";
                togglePasswordButton.Invalidate();
            };
            Controls.Add(togglePasswordButton);
        }

        Controls.Add(inner);

        inner.GotFocus += (_, _) => SetFocusVisual(true);
        inner.LostFocus += (_, _) => SetFocusVisual(false);
        inner.MouseEnter += (_, _) => { isHovered = true; Invalidate(); };
        inner.MouseLeave += (_, _) => { isHovered = false; Invalidate(); };
        inner.TextChanged += (_, e) => OnTextChanged(e);
        Click += (_, _) => inner.Focus();
    }

    internal TextBox InnerTextBox => inner;

    [AllowNull]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public override string Text
    {
        get => inner.Text;
        set => inner.Text = value ?? "";
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal string PlaceholderText
    {
        get => inner.PlaceholderText;
        set => inner.PlaceholderText = value;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal int MaxLength
    {
        get => inner.MaxLength;
        set => inner.MaxLength = value;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool UseSystemPasswordChar
    {
        get => inner.UseSystemPasswordChar;
        set
        {
            inner.UseSystemPasswordChar = value;
            togglePasswordButton?.Invalidate();
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool HasError
    {
        get => hasError;
        set { hasError = value; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal SigerIcon LeadingIcon
    {
        get => leadingIcon;
        set { leadingIcon = value; PerformLayout(); Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal new string? AccessibleName
    {
        get => inner.AccessibleName;
        set
        {
            base.AccessibleName = value;
            inner.AccessibleName = value;
        }
    }

    internal void Clear() => inner.Clear();

    internal new bool Focus() => inner.Focus();

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        inner.Enabled = Enabled;
        if (togglePasswordButton is not null)
            togglePasswordButton.Enabled = Enabled;

        var surface = Enabled ? ThemeColors.Surface : ThemeColors.SurfaceAlt;
        inner.BackColor = surface;
        if (togglePasswordButton is not null)
            togglePasswordButton.BackColor = surface;
        Invalidate();
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        var padH = ThemeMetrics.Scale(14, DeviceDpi);
        var leftOffset = leadingIcon != SigerIcon.None ? ThemeMetrics.Scale(36, DeviceDpi) : padH;
        var rightReserve = supportsPasswordToggle ? ThemeMetrics.Scale(42, DeviceDpi) : padH;
        var textHeight = inner.PreferredHeight;
        var top = Math.Max(4, (Height - textHeight) / 2);

        inner.Location = new Point(leftOffset, top);
        inner.Width = Math.Max(40, Width - leftOffset - rightReserve);

        if (togglePasswordButton is not null)
        {
            var btnSize = ThemeMetrics.Scale(30, DeviceDpi);
            togglePasswordButton.Size = new Size(btnSize, btnSize);
            togglePasswordButton.Location = new Point(
                Width - btnSize - ThemeMetrics.Scale(7, DeviceDpi),
                (Height - btnSize) / 2);
        }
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

    private void PaintToggleEye(object? sender, PaintEventArgs e)
    {
        if (togglePasswordButton is null) return;
        var iconSize = ThemeMetrics.ScaleF(16f, DeviceDpi);
        var rect = new RectangleF(
            (togglePasswordButton.Width - iconSize) / 2f,
            (togglePasswordButton.Height - iconSize) / 2f,
            iconSize,
            iconSize);
        var icon = UseSystemPasswordChar ? SigerIcon.Eye : SigerIcon.EyeOff;
        ThemeIcons.Draw(e.Graphics, icon, rect, ThemeColors.Muted, ThemeMetrics.ScaleF(1.5f, DeviceDpi));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        var parentBg = Parent?.BackColor ?? ThemeColors.Surface;
        using (var clearBrush = new SolidBrush(parentBg))
            g.FillRectangle(clearBrush, ClientRectangle);

        var surface = Enabled ? ThemeColors.Surface : ThemeColors.SurfaceAlt;
        var inset = ThemeMetrics.ScaleF(1.5f, DeviceDpi);
        var bounds = new RectangleF(inset, inset, Width - inset * 2f - 1f, Height - inset * 2f - 1f);
        var radius = ThemeMetrics.ScaleF(ThemeMetrics.RadiusSm, DeviceDpi);

        using var path = ThemeMetrics.CreateRoundedRect(bounds, radius);
        using (var fillBrush = new SolidBrush(surface))
            g.FillPath(fillBrush, path);

        var baseBorder = hasError
            ? ThemeColors.Error
            : isHovered ? ThemeColors.WarmBrown : ThemeColors.LineStrong;
        var activeBorder = hasError ? ThemeColors.Error : ThemeColors.FocusRing;
        var borderColor = ThemeColors.Blend(baseBorder, activeBorder, focusProgress);
        var borderWidth = isFocused || hasError ? ThemeMetrics.FocusBorder : ThemeMetrics.BorderThin;

        using var borderPen = new Pen(borderColor, borderWidth);
        g.DrawPath(borderPen, path);

        if (leadingIcon != SigerIcon.None)
        {
            var iconSize = ThemeMetrics.ScaleF(15f, DeviceDpi);
            var iconRect = new RectangleF(
                ThemeMetrics.ScaleF(12f, DeviceDpi),
                (Height - iconSize) / 2f,
                iconSize,
                iconSize);
            var iconColor = isFocused ? ThemeColors.Terracotta : ThemeColors.Muted;
            ThemeIcons.Draw(g, leadingIcon, iconRect, iconColor, ThemeMetrics.ScaleF(1.55f, DeviceDpi));
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            ThemeMotion.Cancel(focusAnimKey);
        base.Dispose(disposing);
    }
}
