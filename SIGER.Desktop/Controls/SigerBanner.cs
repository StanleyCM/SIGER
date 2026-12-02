using System.Drawing.Drawing2D;
using System.Windows.Forms.Automation;
using SIGER.Desktop.DesignSystem;

namespace SIGER.Desktop.Controls;

internal enum SigerBannerTone
{
    Info,
    Success,
    Warning,
    Error
}

/// <summary>
/// Banner de retroalimentación semántica con icono, superficie cálida y soporte completo de accesibilidad.
/// </summary>
internal sealed class SigerBanner : Control
{
    private SigerBannerTone tone = SigerBannerTone.Info;
    private string message = "";

    internal SigerBanner()
    {
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
        DoubleBuffered = true;
        Font = ThemeTypography.Small;
        AccessibleRole = AccessibleRole.Alert;
        Visible = false;
        Margin = Padding.Empty;
    }

    internal void ShowMessage(string text, SigerBannerTone bannerTone)
    {
        message = text ?? "";
        tone = bannerTone;
        Text = message;
        AccessibleName = message;
        Visible = message.Length > 0;
        UpdateMeasuredHeight();
        Invalidate();

        if (message.Length > 0 && IsHandleCreated)
        {
            AccessibilityObject.RaiseAutomationNotification(
                AutomationNotificationKind.ActionCompleted,
                AutomationNotificationProcessing.ImportantMostRecent,
                message);
        }
    }

    internal void Clear() => ShowMessage("", SigerBannerTone.Info);

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        UpdateMeasuredHeight();
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        if (message.Length == 0)
            return new Size(proposedSize.Width > 0 ? proposedSize.Width : 0, 0);

        var targetWidth = proposedSize.Width > 80 ? proposedSize.Width : Math.Max(260, Width);
        var h = MeasureHeightForWidth(targetWidth);
        return new Size(targetWidth, h);
    }

    private int MeasureHeightForWidth(int width)
    {
        var padH = ThemeMetrics.Scale(14, DeviceDpi);
        var padV = ThemeMetrics.Scale(10, DeviceDpi);
        var iconReserve = ThemeMetrics.Scale(24, DeviceDpi);
        var availableWidth = Math.Max(120, width - padH * 2 - iconReserve);
        var measured = TextRenderer.MeasureText(
            message,
            Font,
            new Size(availableWidth, int.MaxValue),
            TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        return Math.Max(ThemeMetrics.Scale(42, DeviceDpi), measured.Height + padV * 2);
    }

    private void UpdateMeasuredHeight()
    {
        if (message.Length == 0)
        {
            Height = 0;
            MinimumSize = Size.Empty;
            Parent?.PerformLayout();
            return;
        }

        var target = MeasureHeightForWidth(Math.Max(260, Width));
        MinimumSize = new Size(0, target);
        if (Height != target)
            Height = target;
        Parent?.PerformLayout();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (message.Length == 0) return;

        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        var parentBg = Parent?.BackColor ?? ThemeColors.Surface;
        using (var clearBrush = new SolidBrush(parentBg))
            g.FillRectangle(clearBrush, ClientRectangle);

        var (bg, fg, border, icon) = tone switch
        {
            SigerBannerTone.Error => (ThemeColors.ErrorSurface, ThemeColors.Error, Color.FromArgb(0xE6, 0xBE, 0xB3), SigerIcon.Alert),
            SigerBannerTone.Success => (ThemeColors.SuccessSurface, ThemeColors.Success, Color.FromArgb(0xC2, 0xD8, 0xB3), SigerIcon.Check),
            SigerBannerTone.Warning => (ThemeColors.WarningSurface, ThemeColors.Warning, Color.FromArgb(0xE4, 0xCE, 0xA8), SigerIcon.Alert),
            _ => (ThemeColors.SurfaceAlt, ThemeColors.InkSoft, ThemeColors.LineStrong, SigerIcon.Info)
        };

        var bounds = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        var radius = ThemeMetrics.ScaleF(ThemeMetrics.RadiusSm, DeviceDpi);
        using var path = ThemeMetrics.CreateRoundedRect(bounds, radius);
        using (var fillBrush = new SolidBrush(bg))
            g.FillPath(fillBrush, path);
        using (var pen = new Pen(border, ThemeMetrics.BorderThin))
            g.DrawPath(pen, path);

        var padH = ThemeMetrics.Scale(12, DeviceDpi);
        var padV = ThemeMetrics.Scale(10, DeviceDpi);
        var iconSize = ThemeMetrics.ScaleF(16f, DeviceDpi);
        var iconRect = new RectangleF(padH, padV + 1f, iconSize, iconSize);
        ThemeIcons.Draw(g, icon, iconRect, fg, ThemeMetrics.ScaleF(1.6f, DeviceDpi));

        var textX = padH + ThemeMetrics.Scale(24, DeviceDpi);
        var textRect = new Rectangle(textX, padV, Math.Max(40, Width - textX - padH), Math.Max(16, Height - padV * 2));
        TextRenderer.DrawText(g, message, Font, textRect, fg,
            TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter);
    }
}
