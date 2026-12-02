using System.ComponentModel;
using System.Drawing.Drawing2D;
using SIGER.Desktop.DesignSystem;

namespace SIGER.Desktop.Controls;

internal enum SigerBadgeTone
{
    Neutral,
    Accent,
    Success,
    Warning,
    Error,
    DarkSurface
}

/// <summary>
/// Insignia semántica redondeada (píldora moderada) que combina color, texto y punto/icono opcional.
/// </summary>
internal sealed class SigerStatusBadge : Control
{
    private SigerBadgeTone tone = SigerBadgeTone.Neutral;
    private SigerIcon icon = SigerIcon.None;

    internal SigerStatusBadge(string text = "", SigerBadgeTone tone = SigerBadgeTone.Neutral, SigerIcon icon = SigerIcon.None)
    {
        this.tone = tone;
        this.icon = icon;
        Text = text;
        Font = ThemeTypography.Badge;
        AutoSize = true;
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
        DoubleBuffered = true;
        Margin = Padding.Empty;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal SigerBadgeTone Tone
    {
        get => tone;
        set { tone = value; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal SigerIcon Icon
    {
        get => icon;
        set { icon = value; PerformLayout(); Invalidate(); }
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var padH = ThemeMetrics.Scale(12, DeviceDpi);
        var padV = ThemeMetrics.Scale(5, DeviceDpi);
        var iconSpace = icon != SigerIcon.None ? ThemeMetrics.Scale(18, DeviceDpi) : 0;
        var textSize = TextRenderer.MeasureText(Text, Font);
        return new Size(
            textSize.Width + padH * 2 + iconSpace + ThemeMetrics.Scale(6, DeviceDpi),
            Math.Max(ThemeMetrics.Scale(26, DeviceDpi), textSize.Height + padV * 2));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        var parentBg = Parent?.BackColor ?? ThemeColors.Canvas;
        using (var clearBrush = new SolidBrush(parentBg))
            g.FillRectangle(clearBrush, ClientRectangle);

        var (bg, fg, border) = tone switch
        {
            SigerBadgeTone.Success => (ThemeColors.SuccessSurface, ThemeColors.Success, Color.FromArgb(0xC2, 0xD8, 0xB3)),
            SigerBadgeTone.Warning => (ThemeColors.WarningSurface, ThemeColors.Warning, Color.FromArgb(0xE4, 0xCE, 0xA8)),
            SigerBadgeTone.Error => (ThemeColors.ErrorSurface, ThemeColors.Error, Color.FromArgb(0xE8, 0xC1, 0xB5)),
            SigerBadgeTone.Accent => (ThemeColors.SurfaceAlt, ThemeColors.Terracotta, ThemeColors.LineStrong),
            SigerBadgeTone.DarkSurface => (ThemeColors.EspressoSoft, ThemeColors.OliveBright, ThemeColors.LineDark),
            _ => (ThemeColors.SurfaceAlt, ThemeColors.InkSoft, ThemeColors.Line)
        };

        var bounds = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        var radius = bounds.Height / 2f;
        using var path = ThemeMetrics.CreateRoundedRect(bounds, radius);
        using (var bgBrush = new SolidBrush(bg))
            g.FillPath(bgBrush, path);
        using (var pen = new Pen(border, ThemeMetrics.BorderThin))
            g.DrawPath(pen, path);

        var padH = ThemeMetrics.Scale(10, DeviceDpi);
        var cursorX = padH;
        if (icon != SigerIcon.None)
        {
            var iconSize = ThemeMetrics.ScaleF(12f, DeviceDpi);
            var iconRect = new RectangleF(cursorX, (Height - iconSize) / 2f, iconSize, iconSize);
            ThemeIcons.Draw(g, icon, iconRect, fg, ThemeMetrics.ScaleF(1.4f, DeviceDpi));
            cursorX += ThemeMetrics.Scale(16, DeviceDpi);
        }

        var textRect = icon == SigerIcon.None
            ? new Rectangle(0, 0, Width, Height)
            : new Rectangle(cursorX, 0, Math.Max(0, Width - cursorX - padH), Height);
        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
        if (icon == SigerIcon.None)
            flags |= TextFormatFlags.HorizontalCenter;
        TextRenderer.DrawText(g, Text, Font, textRect, fg, flags);
    }
}
