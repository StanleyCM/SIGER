using System.ComponentModel;
using System.Drawing.Drawing2D;
using SIGER.Desktop.DesignSystem;

namespace SIGER.Desktop.Controls;

internal enum SigerButtonVariant
{
    Primary,
    Secondary,
    Positive,
    Danger,
    SubtleDanger,
    Ghost,
    SidebarAction
}

internal enum SigerButtonSize
{
    Regular,
    Compact
}

/// <summary>
/// Botón comercial moderno de SIGER.Desktop: geometría simétrica DPI-aware (bordes cerrados sin recortes),
/// tamaños Regular/Compact, texto centrado con precisión, iconos vectoriales y transiciones suaves.
/// </summary>
internal sealed class SigerButton : Button
{
    private SigerButtonVariant variant = SigerButtonVariant.Primary;
    private SigerButtonSize buttonSize = SigerButtonSize.Regular;
    private SigerIcon leadingIcon = SigerIcon.None;
    private SigerIcon trailingIcon = SigerIcon.None;
    private int cornerRadius = ThemeMetrics.RadiusSm;
    private bool isLoading;
    private float hoverProgress;
    private float pressProgress;
    private int dotPhase;
    private System.Windows.Forms.Timer? loadingTimer;
    private readonly object hoverAnimKey = new();
    private readonly object pressAnimKey = new();

    internal SigerButton(string text = "", SigerButtonVariant variant = SigerButtonVariant.Primary)
    {
        this.variant = variant;
        Text = text;
        Font = ThemeTypography.Button;
        Cursor = Cursors.Hand;
        FlatStyle = FlatStyle.Flat;
        UseVisualStyleBackColor = false;
        FlatAppearance.BorderSize = 0;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        MinimumSize = new Size(0, 38);
        Padding = new Padding(14, 6, 14, 6);
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor,
            true);
        BackColor = Color.Transparent;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal SigerButtonVariant Variant
    {
        get => variant;
        set
        {
            if (variant == value) return;
            variant = value;
            Invalidate();
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal SigerButtonSize ButtonSize
    {
        get => buttonSize;
        set
        {
            if (buttonSize == value) return;
            buttonSize = value;
            if (buttonSize == SigerButtonSize.Compact)
            {
                Font = ThemeTypography.ButtonCompact;
                Padding = new Padding(10, 4, 10, 4);
                MinimumSize = new Size(0, 32);
                cornerRadius = 7;
            }
            else
            {
                Font = ThemeTypography.Button;
                Padding = new Padding(14, 6, 14, 6);
                MinimumSize = new Size(0, 38);
                cornerRadius = ThemeMetrics.RadiusSm;
            }
            PerformLayout();
            Invalidate();
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal SigerIcon LeadingIcon
    {
        get => leadingIcon;
        set { leadingIcon = value; PerformLayout(); Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal SigerIcon TrailingIcon
    {
        get => trailingIcon;
        set { trailingIcon = value; PerformLayout(); Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal int CornerRadius
    {
        get => cornerRadius;
        set { cornerRadius = Math.Max(0, value); Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool IsLoading
    {
        get => isLoading;
        set
        {
            if (isLoading == value) return;
            isLoading = value;
            if (isLoading && !ThemeMotion.ReduceMotion)
            {
                dotPhase = 0;
                loadingTimer ??= new System.Windows.Forms.Timer { Interval = 260 };
                loadingTimer.Tick -= OnLoadingTick;
                loadingTimer.Tick += OnLoadingTick;
                loadingTimer.Start();
            }
            else
            {
                loadingTimer?.Stop();
            }
            Invalidate();
        }
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var cleanText = (Text ?? "").Replace("&", "");
        var textSize = TextRenderer.MeasureText(cleanText, Font, Size.Empty, TextFormatFlags.NoPadding);

        var isCompact = buttonSize == SigerButtonSize.Compact || (MinimumSize.Height is > 0 and <= 34);
        var defaultPadH = isCompact ? 10 : 14;
        var defaultPadV = isCompact ? 4 : 6;
        var defaultMinH = isCompact ? 32 : 38;

        var padH = ThemeMetrics.Scale(Math.Max(Padding.Left, Math.Min(defaultPadH, Padding.Left > 0 ? Padding.Left : defaultPadH)), DeviceDpi)
            + ThemeMetrics.Scale(Math.Max(Padding.Right, Math.Min(defaultPadH, Padding.Right > 0 ? Padding.Right : defaultPadH)), DeviceDpi);
        var padV = ThemeMetrics.Scale(Math.Max(Padding.Top, Math.Min(defaultPadV, Padding.Top > 0 ? Padding.Top : defaultPadV)), DeviceDpi)
            + ThemeMetrics.Scale(Math.Max(Padding.Bottom, Math.Min(defaultPadV, Padding.Bottom > 0 ? Padding.Bottom : defaultPadV)), DeviceDpi);

        var iconSpace = 0;
        var iconAndGap = ThemeMetrics.Scale(isCompact ? 19 : 22, DeviceDpi);
        if (!isLoading && leadingIcon != SigerIcon.None) iconSpace += iconAndGap;
        if (!isLoading && trailingIcon != SigerIcon.None) iconSpace += iconAndGap;
        if (isLoading) iconSpace += ThemeMetrics.Scale(24, DeviceDpi);

        var w = textSize.Width + padH + iconSpace + ThemeMetrics.Scale(6, DeviceDpi);
        var h = Math.Max(ThemeMetrics.Scale(defaultMinH, DeviceDpi), textSize.Height + padV + ThemeMetrics.Scale(4, DeviceDpi));

        if (MinimumSize.Width > 0) w = Math.Max(w, MinimumSize.Width);
        if (MinimumSize.Height > 0) h = Math.Max(h, MinimumSize.Height);
        return new Size(w, h);
    }

    private void OnLoadingTick(object? sender, EventArgs e)
    {
        if (IsDisposed || !isLoading)
        {
            loadingTimer?.Stop();
            return;
        }
        dotPhase = (dotPhase + 1) % 4;
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); if (Enabled) AnimateHover(1f); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); AnimateHover(0f); AnimatePress(0f); }
    protected override void OnMouseDown(MouseEventArgs mevent)
    {
        base.OnMouseDown(mevent);
        if (Enabled && mevent.Button == MouseButtons.Left) AnimatePress(1f);
    }
    protected override void OnMouseUp(MouseEventArgs mevent) { base.OnMouseUp(mevent); AnimatePress(0f); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); PerformLayout(); Invalidate(); }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        if (!Enabled)
        {
            ThemeMotion.Cancel(hoverAnimKey);
            ThemeMotion.Cancel(pressAnimKey);
            hoverProgress = 0f;
            pressProgress = 0f;
        }
        Invalidate();
    }

    private void AnimateHover(float target)
    {
        var start = hoverProgress;
        ThemeMotion.Animate(this, hoverAnimKey, ThemeMotion.DurationMicroMs, p =>
        {
            if (IsDisposed) return;
            hoverProgress = start + (target - start) * p;
            Invalidate();
        });
    }

    private void AnimatePress(float target)
    {
        var start = pressProgress;
        ThemeMotion.Animate(this, pressAnimKey, 80, p =>
        {
            if (IsDisposed) return;
            pressProgress = start + (target - start) * p;
            Invalidate();
        });
    }

    protected override void OnPaint(PaintEventArgs pevent)
    {
        if (Width <= 2 || Height <= 2) return;

        var g = pevent.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        var parentBg = ResolveParentBackground();
        using (var clearBrush = new SolidBrush(parentBg))
            g.FillRectangle(clearBrush, ClientRectangle);

        var (bgNormal, bgHover, bgPress, fgColor, borderNormal, borderHover, elevated) = ResolvePalette();

        var fillColor = ThemeColors.Blend(bgNormal, bgHover, hoverProgress);
        fillColor = ThemeColors.Blend(fillColor, bgPress, pressProgress);

        var borderColor = borderNormal.A == 0 && borderHover.A == 0
            ? Color.Transparent
            : ThemeColors.Blend(borderNormal, borderHover, MathF.Max(hoverProgress, pressProgress));

        if (!Enabled && !isLoading)
        {
            fillColor = fillColor.A == 0 ? Color.Transparent : ThemeColors.Blend(fillColor, parentBg, 0.50f);
            fgColor = ThemeColors.Blend(fgColor, parentBg, 0.46f);
            borderColor = borderColor.A == 0 ? Color.Transparent : ThemeColors.Blend(borderColor, parentBg, 0.50f);
            elevated = false;
        }

        // Geometría simétrica DPI-aware: todo el trazo del borde y la sombra permanecen estrictamente
        // dentro de ClientRectangle sin recortarse en ningún lado ni en escalados 100%/125%/150%.
        var penWidth = MathF.Max(1f, ThemeMetrics.ScaleF(ThemeMetrics.BorderThin, DeviceDpi));
        var halfPen = penWidth / 2f;
        var margin = halfPen + 0.5f;
        var shadowDrop = elevated ? ThemeMetrics.ScaleF(1.25f, DeviceDpi) : 0f;

        var bounds = new RectangleF(
            margin,
            margin,
            MathF.Max(2f, Width - margin * 2f),
            MathF.Max(2f, Height - margin * 2f - shadowDrop));

        var radius = MathF.Min(
            ThemeMetrics.ScaleF(cornerRadius, DeviceDpi),
            MathF.Max(0f, MathF.Min(bounds.Width, bounds.Height) / 2f - 0.1f));

        if (elevated && pressProgress < 0.5f)
        {
            var shadowRect = new RectangleF(bounds.X, bounds.Y + shadowDrop, bounds.Width, bounds.Height);
            using var shadowPath = ThemeMetrics.CreateRoundedRect(shadowRect, radius);
            using var shadowBrush = new SolidBrush(Color.FromArgb(24, 30, 23, 18));
            g.FillPath(shadowBrush, shadowPath);
        }

        using var path = ThemeMetrics.CreateRoundedRect(bounds, radius);

        if (fillColor.A > 0)
        {
            using var fillBrush = new SolidBrush(fillColor);
            g.FillPath(fillBrush, path);
        }

        if (borderColor.A > 0)
        {
            using var borderPen = new Pen(borderColor, penWidth) { LineJoin = LineJoin.Round };
            g.DrawPath(borderPen, path);
        }

        // Anillo de foco dibujado hacia adentro para que nunca se corte en botones Dock=Fill o compactos
        if (Focused && ShowFocusCues && Enabled)
        {
            var focusPenWidth = MathF.Max(1.5f, ThemeMetrics.ScaleF(ThemeMetrics.FocusBorder, DeviceDpi));
            var focusInset = penWidth + focusPenWidth * 0.5f;
            var focusRect = RectangleF.Inflate(bounds, -focusInset, -focusInset);
            if (focusRect.Width > 4f && focusRect.Height > 4f)
            {
                var focusRadius = MathF.Max(2f, radius - focusInset);
                using var focusPath = ThemeMetrics.CreateRoundedRect(focusRect, focusRadius);
                var ringColor = variant switch
                {
                    SigerButtonVariant.Primary or SigerButtonVariant.Positive or SigerButtonVariant.Danger => Color.FromArgb(215, ThemeColors.Surface),
                    SigerButtonVariant.SidebarAction => ThemeColors.WarmBrown,
                    _ => ThemeColors.FocusRing
                };
                using var focusPen = new Pen(ringColor, focusPenWidth) { LineJoin = LineJoin.Round };
                g.DrawPath(focusPen, focusPath);
            }
        }

        DrawContent(g, bounds, fgColor);
    }

    private Color ResolveParentBackground()
    {
        var current = Parent;
        while (current is not null)
        {
            if (current.BackColor != Color.Transparent && current.BackColor.A == 255)
                return current.BackColor;
            current = current.Parent;
        }
        return ThemeColors.Canvas;
    }

    private void DrawContent(Graphics g, RectangleF bounds, Color fgColor)
    {
        var isCompact = buttonSize == SigerButtonSize.Compact || bounds.Height <= ThemeMetrics.ScaleF(34f, DeviceDpi);
        var iconSize = ThemeMetrics.ScaleF(isCompact ? 13.5f : 15f, DeviceDpi);
        var gap = ThemeMetrics.ScaleF(isCompact ? 5.5f : 7f, DeviceDpi);
        var nudge = ThemeMetrics.ScaleF(2f * hoverProgress, DeviceDpi);

        var rawText = Text ?? "";
        var cleanText = rawText.Replace("&", "");
        var hidePrefixFlag = ShowKeyboardCues ? TextFormatFlags.Default : TextFormatFlags.HidePrefix;

        var hasLead = !isLoading && leadingIcon != SigerIcon.None;
        var hasTrail = !isLoading && trailingIcon != SigerIcon.None;
        var isLeftAligned = TextAlign is ContentAlignment.MiddleLeft or ContentAlignment.TopLeft or ContentAlignment.BottomLeft;

        // Caso común sin iconos ni estado de carga: centrado exacto directo sobre bounds.
        if (!hasLead && !hasTrail && !isLoading)
        {
            var padX = (int)MathF.Round(ThemeMetrics.ScaleF(isCompact ? 6f : 10f, DeviceDpi));
            var textBox = new Rectangle(
                (int)MathF.Round(bounds.X) + padX,
                (int)MathF.Round(bounds.Y),
                Math.Max(8, (int)MathF.Round(bounds.Width) - padX * 2),
                Math.Max(8, (int)MathF.Round(bounds.Height)));

            var flags = (isLeftAligned ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter)
                | TextFormatFlags.VerticalCenter
                | TextFormatFlags.SingleLine
                | TextFormatFlags.EndEllipsis
                | hidePrefixFlag;

            TextRenderer.DrawText(g, rawText, Font, textBox, fgColor, flags);
            return;
        }

        var textSize = TextRenderer.MeasureText(g, cleanText, Font, Size.Empty, TextFormatFlags.NoPadding);
        var dotsWidth = isLoading ? ThemeMetrics.ScaleF(24f, DeviceDpi) : 0f;
        var totalContentWidth = textSize.Width
            + (hasLead ? iconSize + gap : 0f)
            + (hasTrail ? iconSize + gap : 0f)
            + dotsWidth;

        var minEdge = ThemeMetrics.ScaleF(isCompact ? 7f : 10f, DeviceDpi);
        var startX = isLeftAligned
            ? bounds.X + ThemeMetrics.ScaleF(Math.Max(10, Padding.Left), DeviceDpi)
            : bounds.X + MathF.Max(minEdge, (bounds.Width - totalContentWidth) / 2f);

        var centerY = bounds.Y + bounds.Height / 2f;
        var cursorX = startX;

        if (hasLead)
        {
            var iconRect = new RectangleF(cursorX, centerY - iconSize / 2f, iconSize, iconSize);
            ThemeIcons.Draw(g, leadingIcon, iconRect, fgColor, ThemeMetrics.ScaleF(1.55f, DeviceDpi));
            cursorX += iconSize + gap;
        }

        var reserveRight = hasTrail ? iconSize + gap + minEdge : (isLoading ? dotsWidth + minEdge : minEdge);
        var textRect = new Rectangle(
            (int)MathF.Round(cursorX),
            (int)MathF.Round(bounds.Y),
            Math.Max(10, (int)MathF.Ceiling(bounds.Right - cursorX - reserveRight)),
            Math.Max(8, (int)MathF.Round(bounds.Height)));

        var compositeFlags = TextFormatFlags.Left
            | TextFormatFlags.VerticalCenter
            | TextFormatFlags.SingleLine
            | TextFormatFlags.EndEllipsis
            | TextFormatFlags.NoPadding
            | hidePrefixFlag;

        TextRenderer.DrawText(g, rawText, Font, textRect, fgColor, compositeFlags);

        if (isLoading)
        {
            DrawLoadingDots(g, cursorX + textSize.Width + ThemeMetrics.ScaleF(5f, DeviceDpi), centerY, fgColor);
        }
        else if (hasTrail)
        {
            var trailX = cursorX + textSize.Width + gap + nudge;
            var trailRect = new RectangleF(trailX, centerY - iconSize / 2f, iconSize, iconSize);
            ThemeIcons.Draw(g, trailingIcon, trailRect, fgColor, ThemeMetrics.ScaleF(1.55f, DeviceDpi));
        }
    }

    private void DrawLoadingDots(Graphics g, float startX, float centerY, Color color)
    {
        var diameter = ThemeMetrics.ScaleF(4.2f, DeviceDpi);
        var spacing = ThemeMetrics.ScaleF(7.2f, DeviceDpi);
        var activeCount = ThemeMotion.ReduceMotion ? 3 : dotPhase;
        for (var i = 0; i < 3; i++)
        {
            var alpha = i < activeCount ? 255 : 80;
            using var brush = new SolidBrush(Color.FromArgb(alpha, color));
            g.FillEllipse(brush, startX + i * spacing, centerY - diameter / 2f + ThemeMetrics.ScaleF(1.5f, DeviceDpi), diameter, diameter);
        }
    }

    private (Color Normal, Color Hover, Color Press, Color Fg, Color BorderNormal, Color BorderHover, bool Elevated) ResolvePalette() => variant switch
    {
        SigerButtonVariant.Primary => (
            ThemeColors.Espresso,
            ThemeColors.EspressoSoft,
            ThemeColors.EspressoPress,
            ThemeColors.Surface,
            Color.Transparent,
            Color.Transparent,
            true),

        SigerButtonVariant.Positive => (
            ThemeColors.Olive,
            ThemeColors.OliveDeep,
            ThemeColors.Success,
            ThemeColors.Surface,
            Color.Transparent,
            Color.Transparent,
            true),

        SigerButtonVariant.Danger => (
            ThemeColors.Error,
            ThemeColors.ErrorDeep,
            ThemeColors.ErrorDeep,
            ThemeColors.Surface,
            Color.Transparent,
            Color.Transparent,
            true),

        SigerButtonVariant.SubtleDanger => (
            ThemeColors.Surface,
            ThemeColors.ErrorSurface,
            ThemeColors.Blend(ThemeColors.ErrorSurface, ThemeColors.Error, 0.14f),
            ThemeColors.Error,
            ThemeColors.ErrorLine,
            ThemeColors.Error,
            false),

        SigerButtonVariant.Secondary => (
            ThemeColors.Surface,
            ThemeColors.Cream,
            ThemeColors.SurfaceAlt,
            ThemeColors.Ink,
            ThemeColors.LineStrong,
            ThemeColors.WarmBrown,
            false),

        SigerButtonVariant.Ghost => (
            Color.Transparent,
            ThemeColors.SurfaceAlt,
            ThemeColors.Cream,
            ThemeColors.InkSoft,
            Color.Transparent,
            Color.Transparent,
            false),

        SigerButtonVariant.SidebarAction => (
            ThemeColors.EspressoSoft,
            ThemeColors.EspressoActive,
            ThemeColors.DarkBrown,
            ThemeColors.OnDarkSoft,
            ThemeColors.LineDark,
            ThemeColors.WarmBrown,
            false),

        _ => (ThemeColors.Espresso, ThemeColors.EspressoSoft, ThemeColors.EspressoPress, ThemeColors.Surface, Color.Transparent, Color.Transparent, true)
    };

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            ThemeMotion.Cancel(hoverAnimKey);
            ThemeMotion.Cancel(pressAnimKey);
            if (loadingTimer is not null)
            {
                loadingTimer.Stop();
                loadingTimer.Tick -= OnLoadingTick;
                loadingTimer.Dispose();
                loadingTimer = null;
            }
        }
        base.Dispose(disposing);
    }
}
