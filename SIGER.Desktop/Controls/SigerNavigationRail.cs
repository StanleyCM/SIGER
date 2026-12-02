using System.Drawing.Drawing2D;
using SIGER.Desktop.DesignSystem;

namespace SIGER.Desktop.Controls;

internal sealed record NavSectionItem(string Key, string Title, string Description, SigerIcon Icon);

/// <summary>
/// Lista de navegación lateral limpia y compacta sobre Espresso, sin barra de scroll visible,
/// con iconos vectoriales, hover suave e indicador activo deslizante.
/// </summary>
internal sealed class SigerNavigationRail : Panel
{
    private readonly Dictionary<string, NavItemButton> items = new(StringComparer.Ordinal);
    private float indicatorTop;
    private float indicatorHeight = 20f;
    private bool hasActiveIndicator;
    private readonly object indicatorAnimKey = new();

    internal event EventHandler<NavSectionItem>? SectionSelected;

    internal SigerNavigationRail(string roleLabel, IReadOnlyList<NavSectionItem> sections)
    {
        SetStyle(
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.ResizeRedraw,
            true);
        DoubleBuffered = true;
        Dock = DockStyle.Fill;
        AutoScroll = false;
        BackColor = ThemeColors.Espresso;
        Padding = new Padding(8, 6, 8, 6);
        Margin = Padding.Empty;
        AccessibleName = "Navegación para " + roleLabel;

        var stack = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 1,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Color.Transparent,
            Padding = new Padding(6, 0, 0, 0),
            Margin = Padding.Empty
        };
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var itemHeight = sections.Count > 7 ? 36 : 40;

        foreach (var section in sections)
        {
            var item = new NavItemButton(section.Title, section.Icon, itemHeight)
            {
                Dock = DockStyle.Top,
                Margin = new Padding(0, 2, 0, 2)
            };
            item.Click += (_, _) => SectionSelected?.Invoke(this, section);
            items[section.Key] = item;
            stack.Controls.Add(item);
        }

        Controls.Add(stack);
    }

    internal void SetActiveKey(string key)
    {
        NavItemButton? targetButton = null;
        foreach (var (itemKey, button) in items)
        {
            var isActive = string.Equals(itemKey, key, StringComparison.Ordinal);
            button.SetActive(isActive);
            if (isActive)
                targetButton = button;
        }

        if (targetButton is null) return;

        var relativeTop = targetButton.Top + (targetButton.Parent?.Top ?? 0);
        var desiredTop = relativeTop + targetButton.Height * 0.22f;
        var desiredHeight = targetButton.Height * 0.56f;

        if (!hasActiveIndicator || !IsHandleCreated)
        {
            indicatorTop = desiredTop;
            indicatorHeight = desiredHeight;
            hasActiveIndicator = true;
            Invalidate();
            return;
        }

        var startTop = indicatorTop;
        var startHeight = indicatorHeight;
        ThemeMotion.Animate(this, indicatorAnimKey, ThemeMotion.DurationFastMs, p =>
        {
            if (IsDisposed) return;
            indicatorTop = startTop + (desiredTop - startTop) * p;
            indicatorHeight = startHeight + (desiredHeight - startHeight) * p;
            Invalidate();
        });
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (!hasActiveIndicator) return;

        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var barWidth = ThemeMetrics.ScaleF(3f, DeviceDpi);
        var barX = ThemeMetrics.ScaleF(6f, DeviceDpi);
        var barRect = new RectangleF(barX, indicatorTop, barWidth, MathF.Max(12f, indicatorHeight));
        using var path = ThemeMetrics.CreateRoundedRect(barRect, barWidth / 2f);
        using var brush = new SolidBrush(ThemeColors.WarmBrown);
        g.FillPath(brush, path);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            ThemeMotion.Cancel(indicatorAnimKey);
        base.Dispose(disposing);
    }

    private sealed class NavItemButton : Button
    {
        private readonly SigerIcon icon;
        private bool isActive;
        private float hoverProgress;
        private readonly object hoverAnimKey = new();

        internal NavItemButton(string title, SigerIcon icon, int height)
        {
            this.icon = icon;
            Text = title;
            AccessibleName = title;
            Font = ThemeTypography.NavItem;
            Height = height;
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
            BackColor = ThemeColors.Espresso;
        }

        internal void SetActive(bool active)
        {
            isActive = active;
            Font = active ? ThemeTypography.NavItemActive : ThemeTypography.NavItem;
            AccessibleDescription = active ? "Sección actual" : null;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); AnimateHover(1f); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); AnimateHover(0f); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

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

        protected override void OnPaint(PaintEventArgs pevent)
        {
            var g = pevent.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            using (var clearBrush = new SolidBrush(ThemeColors.Espresso))
                g.FillRectangle(clearBrush, ClientRectangle);

            var bgBase = isActive ? ThemeColors.EspressoActive : ThemeColors.Espresso;
            var bgHover = isActive ? ThemeColors.EspressoActive : ThemeColors.EspressoHover;
            var bgColor = ThemeColors.Blend(bgBase, bgHover, hoverProgress);

            var bounds = new RectangleF(1f, 1f, Width - 3f, Height - 3f);
            var radius = ThemeMetrics.ScaleF(ThemeMetrics.RadiusSm, DeviceDpi);
            using var path = ThemeMetrics.CreateRoundedRect(bounds, radius);

            if (bgColor != ThemeColors.Espresso)
            {
                using var fillBrush = new SolidBrush(bgColor);
                g.FillPath(fillBrush, path);
            }

            if (Focused && ShowFocusCues)
            {
                using var focusPen = new Pen(ThemeColors.WarmBrown, ThemeMetrics.FocusBorder);
                g.DrawPath(focusPen, path);
            }

            var iconColor = isActive
                ? ThemeColors.OliveBright
                : ThemeColors.Blend(ThemeColors.OnDarkMuted, ThemeColors.OnDark, hoverProgress);
            var textColor = isActive
                ? ThemeColors.OnDark
                : ThemeColors.Blend(ThemeColors.OnDarkSoft, ThemeColors.OnDark, hoverProgress);

            var iconSize = ThemeMetrics.ScaleF(16f, DeviceDpi);
            var padLeft = ThemeMetrics.ScaleF(11f, DeviceDpi);
            var iconRect = new RectangleF(padLeft, (Height - iconSize) / 2f, iconSize, iconSize);
            ThemeIcons.Draw(g, icon, iconRect, iconColor, ThemeMetrics.ScaleF(1.5f, DeviceDpi));

            var textX = (int)MathF.Round(padLeft + iconSize + ThemeMetrics.ScaleF(11f, DeviceDpi));
            var textRect = new Rectangle(textX, 0, Math.Max(0, Width - textX - 8), Height);
            TextRenderer.DrawText(g, Text, Font, textRect, textColor,
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                ThemeMotion.Cancel(hoverAnimKey);
            base.Dispose(disposing);
        }
    }
}
