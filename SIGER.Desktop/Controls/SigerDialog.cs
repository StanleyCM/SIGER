using SIGER.Desktop.DesignSystem;

namespace SIGER.Desktop.Controls;

/// <summary>
/// Ventana modal reutilizable para creación y edición bajo demanda (Usuarios, Productos, Categorías, Mesas, etc.).
/// </summary>
internal sealed class SigerDialog : Form
{
    private readonly SigerScrollPanel bodyHost = new()
    {
        Dock = DockStyle.Fill,
        BackColor = ThemeColors.Surface,
        Padding = new Padding(24, 16, 16, 16)
    };
    private readonly FlowLayoutPanel footerActions = new()
    {
        Dock = DockStyle.Fill,
        FlowDirection = FlowDirection.RightToLeft,
        WrapContents = false,
        BackColor = ThemeColors.Canvas,
        Padding = new Padding(24, 12, 24, 12),
        Margin = Padding.Empty
    };
    private readonly SigerBanner banner = new();

    internal SigerDialog(string title, int width = 520, int height = 460)
    {
        Text = title;
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(width, height);
        Font = ThemeTypography.Body;
        BackColor = ThemeColors.Surface;
        DoubleBuffered = true;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Margin = Padding.Empty
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 62));

        var header = new Panel
        {
            Dock = DockStyle.Top,
            Height = 62,
            BackColor = ThemeColors.Surface,
            Padding = new Padding(24, 16, 24, 12)
        };
        header.Paint += (_, e) =>
        {
            using var topBar = new SolidBrush(ThemeColors.Espresso);
            e.Graphics.FillRectangle(topBar, 0, 0, header.Width, 3);
            using var pen = new Pen(ThemeColors.Line, 1f);
            e.Graphics.DrawLine(pen, 0, header.Height - 1, header.Width, header.Height - 1);
        };
        header.Controls.Add(new Label
        {
            Text = title,
            Font = ThemeTypography.PageTitle,
            ForeColor = ThemeColors.Ink,
            AutoSize = true,
            Dock = DockStyle.Left
        });

        var footer = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = ThemeColors.Canvas
        };
        footer.Paint += (_, e) =>
        {
            using var pen = new Pen(ThemeColors.Line, 1f);
            e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
        };
        footer.Controls.Add(footerActions);

        layout.Controls.Add(header, 0, 0);
        layout.Controls.Add(bodyHost, 0, 1);
        layout.Controls.Add(footer, 0, 2);
        Controls.Add(layout);
    }

    internal SigerBanner Banner => banner;

    internal void SetBody(Control content)
    {
        bodyHost.BeginContentUpdate();
        try
        {
            bodyHost.ContentControls.Clear();
            var stack = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                ColumnCount = 1,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                BackColor = ThemeColors.Surface,
                Padding = new Padding(0, 0, 8, 0),
                Margin = Padding.Empty
            };
            stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            banner.Dock = DockStyle.Top;
            banner.Margin = new Padding(0, 0, 0, 12);
            stack.Controls.Add(banner);

            content.Dock = DockStyle.Top;
            stack.Controls.Add(content);
            bodyHost.ContentControls.Add(stack);
        }
        finally
        {
            bodyHost.EndContentUpdate(resetScroll: true);
        }
    }

    internal void AddFooterButton(SigerButton button)
    {
        button.Height = 38;
        button.MinimumSize = new Size(104, 38);
        button.Margin = new Padding(8, 0, 0, 0);
        footerActions.Controls.Add(button);
    }
}
