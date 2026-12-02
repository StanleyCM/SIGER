using System.ComponentModel;
using System.Drawing.Drawing2D;
using SIGER.Desktop.DesignSystem;

namespace SIGER.Desktop.Controls;

/// <summary>
/// Barra de pestañas limpia y plana para agrupar vistas relacionadas sin el aspecto gris de TabControl nativo.
/// </summary>
internal sealed class SigerTabBar : Panel
{
    private readonly FlowLayoutPanel flow = new()
    {
        Dock = DockStyle.Fill,
        FlowDirection = FlowDirection.LeftToRight,
        WrapContents = false,
        BackColor = ThemeColors.Canvas,
        Margin = Padding.Empty,
        Padding = Padding.Empty
    };

    private readonly List<TabButton> tabs = [];
    private int selectedIndex = -1;
    private float indicatorX;
    private float indicatorW;
    private bool hasIndicator;
    private readonly object indicatorAnimKey = new();

    internal event EventHandler<int>? SelectedIndexChanged;

    internal SigerTabBar()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer, true);
        Dock = DockStyle.Top;
        Height = 42;
        BackColor = ThemeColors.Canvas;
        Margin = new Padding(0, 0, 0, 12);
        flow.Height = 39;
        flow.Dock = DockStyle.Top;
        Controls.Add(flow);
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal int SelectedIndex
    {
        get => selectedIndex;
        set
        {
            if (value < 0 || value >= tabs.Count || value == selectedIndex) return;
            selectedIndex = value;
            for (var i = 0; i < tabs.Count; i++)
                tabs[i].SetSelected(i == selectedIndex);
            MoveIndicatorTo(tabs[selectedIndex], animate: hasIndicator && IsHandleCreated);
            SelectedIndexChanged?.Invoke(this, selectedIndex);
        }
    }

    internal void SetTabs(params string[] titles)
    {
        if (tabs.Select(tab => tab.Text).SequenceEqual(titles, StringComparer.Ordinal)) return;

        ThemeMotion.Cancel(indicatorAnimKey);
        selectedIndex = -1;
        hasIndicator = false;
        flow.SuspendLayout();
        try
        {
            while (tabs.Count > titles.Length)
            {
                tabs[^1].Dispose();
                tabs.RemoveAt(tabs.Count - 1);
            }
            for (var i = 0; i < titles.Length; i++)
            {
                if (i < tabs.Count)
                {
                    tabs[i].Text = titles[i];
                    tabs[i].SetSelected(false);
                    continue;
                }
                var index = i;
                var btn = new TabButton(titles[i]) { Margin = new Padding(0, 0, 6, 0) };
                btn.Click += (_, _) => SelectedIndex = index;
                tabs.Add(btn);
                flow.Controls.Add(btn);
            }
        }
        finally
        {
            flow.ResumeLayout(performLayout: true);
        }

        if (tabs.Count > 0)
            SelectedIndex = 0;
        else
            Invalidate();
    }

    internal void UpdateTabText(int index, string text)
    {
        if (index >= 0 && index < tabs.Count)
        {
            tabs[index].Text = text;
            if (index == selectedIndex)
                MoveIndicatorTo(tabs[index], animate: false);
        }
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        if (selectedIndex >= 0 && selectedIndex < tabs.Count)
            MoveIndicatorTo(tabs[selectedIndex], animate: false);
    }

    private void MoveIndicatorTo(TabButton target, bool animate)
    {
        var desiredX = target.Left + ThemeMetrics.ScaleF(8f, DeviceDpi);
        var desiredW = MathF.Max(14f, target.Width - ThemeMetrics.ScaleF(16f, DeviceDpi));

        if (!animate)
        {
            ThemeMotion.Cancel(indicatorAnimKey);
            if (hasIndicator && indicatorX == desiredX && indicatorW == desiredW) return;
            indicatorX = desiredX;
            indicatorW = desiredW;
            hasIndicator = true;
            Invalidate();
            return;
        }

        var startX = indicatorX;
        var startW = indicatorW;
        hasIndicator = true;
        ThemeMotion.Animate(this, indicatorAnimKey, ThemeMotion.DurationFastMs, p =>
        {
            if (IsDisposed) return;
            indicatorX = startX + (desiredX - startX) * p;
            indicatorW = startW + (desiredW - startW) * p;
            Invalidate();
        });
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var pen = new Pen(ThemeColors.Line, ThemeMetrics.BorderThin))
            g.DrawLine(pen, 0, Height - 1, Width, Height - 1);

        if (hasIndicator && indicatorW > 0)
        {
            var barH = ThemeMetrics.ScaleF(3f, DeviceDpi);
            var barRect = new RectangleF(indicatorX, Height - barH, indicatorW, barH);
            using var path = ThemeMetrics.CreateRoundedRect(barRect, barH / 2f);
            using var brush = new SolidBrush(ThemeColors.Terracotta);
            g.FillPath(brush, path);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) ThemeMotion.Cancel(indicatorAnimKey);
        base.Dispose(disposing);
    }

    private sealed class TabButton : Button
    {
        private bool isSelected;
        private bool isHovered;

        internal TabButton(string text)
        {
            Text = text;
            AccessibleName = text;
            Font = ThemeTypography.Body;
            AutoSize = true;
            MinimumSize = new Size(76, 40);
            Padding = new Padding(14, 0, 14, 0);
            Cursor = Cursors.Hand;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            UseVisualStyleBackColor = false;
            SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true);
            BackColor = ThemeColors.Canvas;
        }

        internal void SetSelected(bool selected)
        {
            isSelected = selected;
            Font = selected ? ThemeTypography.Strong : ThemeTypography.Body;
            AccessibleDescription = selected ? "Pestaña activa" : null;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); isHovered = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); isHovered = false; Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            var g = pevent.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var bg = new SolidBrush(ThemeColors.Canvas))
                g.FillRectangle(bg, ClientRectangle);

            if (isHovered && !isSelected)
            {
                var hoverRect = new RectangleF(2, 4, Width - 4, Height - 10);
                using var path = ThemeMetrics.CreateRoundedRect(hoverRect, ThemeMetrics.ScaleF(ThemeMetrics.RadiusSm, DeviceDpi));
                using var fill = new SolidBrush(ThemeColors.SurfaceAlt);
                g.FillPath(fill, path);
            }

            var fg = isSelected ? ThemeColors.Ink : (isHovered ? ThemeColors.Ink : ThemeColors.Muted);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(0, 0, Width, Height), fg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);

            if (Focused && ShowFocusCues)
            {
                using var pen = new Pen(ThemeColors.FocusRing, 1.5f);
                g.DrawRectangle(pen, 1, 2, Width - 3, Height - 5);
            }
        }
    }
}
