using System.Drawing.Drawing2D;
using SIGER.Desktop.DesignSystem;

namespace SIGER.Desktop.Controls;

/// <summary>
/// Tarjeta editorial de indicador operativo con icono semántico discreto,
/// tipografía numérica prominente y espaciado respirado en cualquier DPI.
/// </summary>
internal sealed class SigerKpiCard : SigerCard
{
    private readonly Label titleLabel;
    private readonly Label valueLabel;
    private readonly Label detailLabel;
    private readonly KpiSkeletonStrip skeletonStrip;
    private bool isLoading;
    private readonly SigerIcon icon;

    internal SigerKpiCard(string title, string initialValue = "—", string initialDetail = "", SigerIcon icon = SigerIcon.None)
    {
        this.icon = icon;
        SurfaceColor = ThemeColors.Surface;
        BorderColor = ThemeColors.Line;
        CornerRadius = ThemeMetrics.RadiusMd;
        Padding = new Padding(20, 16, 20, 16);
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        MinimumSize = new Size(160, 108);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = ThemeColors.Surface,
            Margin = Padding.Empty
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var head = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 2,
            RowCount = 1,
            AutoSize = true,
            BackColor = ThemeColors.Surface,
            Margin = new Padding(0, 0, 0, 8)
        };
        head.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        head.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        titleLabel = new Label
        {
            Text = title,
            Font = ThemeTypography.Small,
            ForeColor = ThemeColors.Muted,
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = Padding.Empty
        };
        head.Controls.Add(titleLabel, 0, 0);

        if (icon != SigerIcon.None)
        {
            var badge = new IconTile(icon) { Anchor = AnchorStyles.Right };
            head.Controls.Add(badge, 1, 0);
        }

        valueLabel = new Label
        {
            Text = initialValue,
            Font = ThemeTypography.KpiValue,
            ForeColor = ThemeColors.Ink,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 4)
        };

        detailLabel = new Label
        {
            Text = initialDetail,
            Font = ThemeTypography.Small,
            ForeColor = ThemeColors.InkSoft,
            AutoSize = true,
            Margin = Padding.Empty
        };

        skeletonStrip = new KpiSkeletonStrip { Dock = DockStyle.Top, Visible = false };

        layout.RowCount = 4;
        layout.Controls.Add(head, 0, 0);
        layout.Controls.Add(valueLabel, 0, 1);
        layout.Controls.Add(detailLabel, 0, 2);
        layout.Controls.Add(skeletonStrip, 0, 3);
        Controls.Add(layout);
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (detailLabel is null || valueLabel is null) return;
        var maxTextWidth = Math.Max(100, ClientSize.Width - Padding.Horizontal - 4);
        detailLabel.MaximumSize = new Size(maxTextWidth, 0);
        UpdateValueFont(maxTextWidth);
    }

    internal void SetLoading(bool loading)
    {
        if (isLoading == loading) return;
        isLoading = loading;
        var layout = skeletonStrip.Parent!;
        layout.SuspendLayout();
        try
        {
            valueLabel.Visible = !loading;
            detailLabel.Visible = !loading;
            skeletonStrip.Visible = loading;
        }
        finally
        {
            layout.ResumeLayout(performLayout: true);
        }
    }

    internal void SetData(string value, string detail, Color? valueColor = null)
    {
        if (isLoading)
            SetLoading(false);
        valueLabel.Text = value;
        detailLabel.Text = detail;
        if (valueColor.HasValue)
            valueLabel.ForeColor = valueColor.Value;
        var maxTextWidth = Math.Max(100, ClientSize.Width - Padding.Horizontal - 4);
        UpdateValueFont(maxTextWidth);
    }

    private sealed class KpiSkeletonStrip : Control
    {
        private bool registered;

        internal KpiSkeletonStrip()
        {
            SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true);
            DoubleBuffered = true;
            BackColor = ThemeColors.Surface;
            Height = 46;
            Margin = Padding.Empty;
            TabStop = false;
        }

        protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); Sync(); }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Sync(); }
        protected override void OnHandleDestroyed(EventArgs e) { Unreg(); base.OnHandleDestroyed(e); }
        protected override void Dispose(bool disposing) { if (disposing) Unreg(); base.Dispose(disposing); }

        private void Sync()
        {
            if (!IsDisposed && Visible && IsHandleCreated)
            {
                if (!registered) { ShimmerEngine.Register(this); registered = true; }
            }
            else Unreg();
        }

        private void Unreg()
        {
            if (!registered) return;
            ShimmerEngine.Unregister(this);
            registered = false;
        }

        protected override void OnPaintBackground(PaintEventArgs pevent) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            using (var bg = new SolidBrush(ThemeColors.Surface))
                e.Graphics.FillRectangle(bg, e.ClipRectangle);
            if (Width <= 16 || Height <= 16) return;
            var r = ThemeMetrics.ScaleF(5f, DeviceDpi);
            ShimmerEngine.DrawBlock(e.Graphics, new RectangleF(0, 2f, Width * 0.56f, ThemeMetrics.ScaleF(22f, DeviceDpi)), r, Width);
            ShimmerEngine.DrawBlock(e.Graphics, new RectangleF(0, ThemeMetrics.ScaleF(30f, DeviceDpi), Width * 0.78f, ThemeMetrics.ScaleF(11f, DeviceDpi)), ThemeMetrics.ScaleF(4f, DeviceDpi), Width, soft: true);
        }
    }

    private void UpdateValueFont(int maxTextWidth)
    {
        var fullW = TextRenderer.MeasureText(valueLabel.Text, ThemeTypography.KpiValue, Size.Empty, TextFormatFlags.NoPadding).Width;
        var desired = fullW > maxTextWidth ? ThemeTypography.KpiValueCompact : ThemeTypography.KpiValue;
        if (!ReferenceEquals(valueLabel.Font, desired))
            valueLabel.Font = desired;
    }

    private sealed class IconTile : Control
    {
        private readonly SigerIcon icon;

        internal IconTile(SigerIcon icon)
        {
            this.icon = icon;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Size = new Size(30, 30);
            Margin = Padding.Empty;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var clear = new SolidBrush(ThemeColors.Surface))
                g.FillRectangle(clear, ClientRectangle);

            var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using var path = ThemeMetrics.CreateRoundedRect(rect, ThemeMetrics.ScaleF(8f, DeviceDpi));
            using (var bg = new SolidBrush(ThemeColors.Canvas))
                g.FillPath(bg, path);

            var iconSize = ThemeMetrics.ScaleF(14f, DeviceDpi);
            var iconRect = new RectangleF((Width - iconSize) / 2f, (Height - iconSize) / 2f, iconSize, iconSize);
            ThemeIcons.Draw(g, icon, iconRect, ThemeColors.Terracotta, ThemeMetrics.ScaleF(1.5f, DeviceDpi));
        }
    }
}
