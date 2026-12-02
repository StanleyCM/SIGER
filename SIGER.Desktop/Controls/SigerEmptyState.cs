using SIGER.Desktop.DesignSystem;

namespace SIGER.Desktop.Controls;

/// <summary>
/// Estado vacío editorial reutilizable para módulos o listas sin registros.
/// </summary>
internal sealed class SigerEmptyState : SigerCard
{
    private readonly Label titleLabel;
    private readonly Label messageLabel;
    private readonly Panel iconHost;
    private SigerIcon icon = SigerIcon.Empty;

    internal SigerEmptyState(string title, string message, SigerIcon icon = SigerIcon.Empty)
    {
        this.icon = icon;
        SurfaceColor = ThemeColors.Surface;
        BorderColor = ThemeColors.Line;
        CornerRadius = ThemeMetrics.RadiusLg;
        Padding = new Padding(ThemeMetrics.Space2Xl, ThemeMetrics.SpaceXl, ThemeMetrics.Space2Xl, ThemeMetrics.SpaceXl);
        MinimumSize = new Size(0, 170);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        iconHost = new Panel
        {
            Size = new Size(44, 44),
            BackColor = ThemeColors.SurfaceAlt,
            Margin = new Padding(0, 0, 0, 12)
        };
        iconHost.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var bgPath = ThemeMetrics.CreateRoundedRect(new RectangleF(0, 0, iconHost.Width - 1, iconHost.Height - 1), ThemeMetrics.ScaleF(ThemeMetrics.RadiusMd, DeviceDpi));
            using var bgBrush = new SolidBrush(ThemeColors.SurfaceAlt);
            g.FillPath(bgBrush, bgPath);
            var s = ThemeMetrics.ScaleF(20f, DeviceDpi);
            ThemeIcons.Draw(g, this.icon, new RectangleF((iconHost.Width - s) / 2f, (iconHost.Height - s) / 2f, s, s), ThemeColors.Terracotta, 1.6f);
        };

        titleLabel = new Label
        {
            Text = title,
            Font = ThemeTypography.SectionTitle,
            ForeColor = ThemeColors.Ink,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 6)
        };

        messageLabel = new Label
        {
            Text = message,
            Font = ThemeTypography.Body,
            ForeColor = ThemeColors.Muted,
            AutoSize = true,
            MaximumSize = new Size(560, 0),
            Margin = Padding.Empty
        };

        layout.Controls.Add(iconHost, 0, 0);
        layout.Controls.Add(titleLabel, 0, 1);
        layout.Controls.Add(messageLabel, 0, 2);
        Controls.Add(layout);
    }

    internal void UpdateContent(string title, string message, SigerIcon newIcon = SigerIcon.Empty)
    {
        icon = newIcon;
        titleLabel.Text = title;
        messageLabel.Text = message;
        iconHost.Invalidate();
    }
}
