using System.ComponentModel;
using System.Drawing.Drawing2D;
using SIGER.Desktop.DesignSystem;

namespace SIGER.Desktop.Controls;

/// <summary>
/// Selector moderno que reemplaza al ComboBox nativo de Windows Forms.
/// Superficie Marfil redondeada, menú desplegable cálido con selección clara, teclado completo y accesibilidad.
/// </summary>
internal sealed class SigerSelect : Control
{
    private readonly List<object> items = [];
    private int selectedIndex = -1;
    private bool isHovered;
    private bool isOpen;
    private float focusProgress;
    private readonly object focusAnimKey = new();
    private ToolStripDropDown? activeDropDown;
    private long lastClosedTick;
    private string placeholderText = "Seleccionar…";

    internal event EventHandler? SelectedIndexChanged;

    internal SigerSelect()
    {
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.Selectable,
            true);
        DoubleBuffered = true;
        TabStop = true;
        Cursor = Cursors.Hand;
        Font = ThemeTypography.Body;
        BackColor = ThemeColors.Surface;
        ForeColor = ThemeColors.Ink;
        Height = 38;
        MinimumSize = new Size(100, 38);
        AccessibleRole = AccessibleRole.ComboBox;
    }

    internal int ItemCount => items.Count;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal string PlaceholderText
    {
        get => placeholderText;
        set { placeholderText = value ?? ""; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal int SelectedIndex
    {
        get => selectedIndex;
        set
        {
            var clamped = items.Count == 0 ? -1 : Math.Clamp(value, -1, items.Count - 1);
            if (clamped == selectedIndex) return;
            selectedIndex = clamped;
            AccessibleDescription = SelectedItem?.ToString();
            Invalidate();
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal object? SelectedItem
    {
        get => selectedIndex >= 0 && selectedIndex < items.Count ? items[selectedIndex] : null;
        set
        {
            if (value is null)
            {
                SelectedIndex = -1;
                return;
            }
            var idx = items.IndexOf(value);
            if (idx >= 0) SelectedIndex = idx;
        }
    }

    internal void ClearItems()
    {
        items.Clear();
        selectedIndex = -1;
        Invalidate();
    }

    internal void AddItem(object item)
    {
        items.Add(item);
        Invalidate();
    }

    internal void SetItems(IEnumerable<object> newItems, int selectIndex = -1)
    {
        items.Clear();
        items.AddRange(newItems);
        var target = items.Count == 0 ? -1 : Math.Clamp(selectIndex, -1, items.Count - 1);
        var changed = target != selectedIndex;
        selectedIndex = target;
        AccessibleDescription = SelectedItem?.ToString();
        Invalidate();
        if (changed) SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override bool IsInputKey(Keys keyData) =>
        keyData is Keys.Up or Keys.Down or Keys.Enter or Keys.Space or Keys.Home or Keys.End || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!Enabled || items.Count == 0) return;

        switch (e.KeyCode)
        {
            case Keys.Space:
            case Keys.Enter:
            case Keys.F4:
                ToggleDropDown();
                e.Handled = true;
                break;
            case Keys.Down:
                if (e.Alt) ToggleDropDown();
                else SelectedIndex = Math.Min(items.Count - 1, selectedIndex + 1);
                e.Handled = true;
                break;
            case Keys.Up:
                SelectedIndex = Math.Max(0, selectedIndex - 1);
                e.Handled = true;
                break;
            case Keys.Home:
                SelectedIndex = 0;
                e.Handled = true;
                break;
            case Keys.End:
                SelectedIndex = items.Count - 1;
                e.Handled = true;
                break;
        }
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); isHovered = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); isHovered = false; Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); AnimateFocus(1f); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); if (!isOpen) AnimateFocus(0f); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (!Enabled || e.Button != MouseButtons.Left) return;
        Focus();
        ToggleDropDown();
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        if (!Enabled) CloseDropDown();
        Invalidate();
    }

    private void AnimateFocus(float target)
    {
        var start = focusProgress;
        ThemeMotion.Animate(this, focusAnimKey, ThemeMotion.DurationMicroMs, p =>
        {
            if (IsDisposed) return;
            focusProgress = start + (target - start) * p;
            Invalidate();
        });
    }

    private void ToggleDropDown()
    {
        if (isOpen)
        {
            CloseDropDown();
            return;
        }
        // Evitar reapertura inmediata cuando el clic sobre el trigger acaba de cerrar el desplegable
        if (Environment.TickCount64 - lastClosedTick < 140)
            return;
        OpenDropDown();
    }

    private void OpenDropDown()
    {
        if (items.Count == 0 || IsDisposed || !IsHandleCreated) return;
        CloseDropDown();

        var itemHeight = ThemeMetrics.Scale(34, DeviceDpi);
        var maxVisible = Math.Min(8, items.Count);
        var popupWidth = Math.Max(Width, ThemeMetrics.Scale(170, DeviceDpi));
        var popupHeight = maxVisible * itemHeight + ThemeMetrics.Scale(8, DeviceDpi);

        var listPanel = new SelectPopupList(items, selectedIndex, itemHeight, DeviceDpi)
        {
            Size = new Size(popupWidth, popupHeight)
        };

        var host = new ToolStripControlHost(listPanel)
        {
            AutoSize = false,
            Size = listPanel.Size,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };

        var dropDown = new ToolStripDropDown
        {
            AutoClose = true,
            DropShadowEnabled = true,
            Margin = Padding.Empty,
            Padding = new Padding(1),
            BackColor = ThemeColors.LineStrong
        };
        dropDown.Items.Add(host);

        listPanel.ItemChosen += (_, idx) =>
        {
            if (!dropDown.IsDisposed)
                dropDown.Close(ToolStripDropDownCloseReason.ItemClicked);
            SelectedIndex = idx;
            if (!IsDisposed && CanFocus) Focus();
        };
        listPanel.CancelRequested += (_, _) =>
        {
            if (!dropDown.IsDisposed)
                dropDown.Close(ToolStripDropDownCloseReason.Keyboard);
            if (!IsDisposed && CanFocus) Focus();
        };

        var dispatcher = SynchronizationContext.Current as WindowsFormsSynchronizationContext ?? new WindowsFormsSynchronizationContext();
        dropDown.Closed += (_, _) =>
        {
            isOpen = false;
            lastClosedTick = Environment.TickCount64;
            if (ReferenceEquals(activeDropDown, dropDown))
                activeDropDown = null;
            if (!IsDisposed)
            {
                if (!Focused) AnimateFocus(0f);
                Invalidate();
            }
            // Liberar después de ModalMenuFilter, incluso si se destruye el handle del control.
            dispatcher.Post(_ => dropDown.Dispose(), null);
        };

        isOpen = true;
        activeDropDown = dropDown;
        AnimateFocus(1f);
        Invalidate();

        dropDown.Show(this, new Point(0, Height + ThemeMetrics.Scale(3, DeviceDpi)));
        if (!listPanel.IsDisposed && listPanel.CanFocus)
            listPanel.Focus();
    }

    private void CloseDropDown()
    {
        if (activeDropDown is not null && !activeDropDown.IsDisposed)
            activeDropDown.Close();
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

        var baseBorder = isHovered || isOpen ? ThemeColors.WarmBrown : ThemeColors.LineStrong;
        var borderColor = ThemeColors.Blend(baseBorder, ThemeColors.FocusRing, focusProgress);
        var borderWidth = (Focused || isOpen) ? ThemeMetrics.FocusBorder : ThemeMetrics.BorderThin;
        using (var borderPen = new Pen(borderColor, borderWidth))
            g.DrawPath(borderPen, path);

        var padL = ThemeMetrics.Scale(12, DeviceDpi);
        var chevronSize = ThemeMetrics.ScaleF(14f, DeviceDpi);
        var chevronPadR = ThemeMetrics.Scale(11, DeviceDpi);
        var chevronRect = new RectangleF(
            Width - chevronPadR - chevronSize,
            (Height - chevronSize) / 2f,
            chevronSize,
            chevronSize);

        var displayText = SelectedItem?.ToString();
        var hasValue = !string.IsNullOrEmpty(displayText);
        var textColor = !Enabled
            ? ThemeColors.Muted
            : hasValue ? ThemeColors.Ink : ThemeColors.Muted;

        var textRect = new Rectangle(
            padL,
            0,
            Math.Max(10, (int)MathF.Floor(chevronRect.Left - padL - ThemeMetrics.Scale(6, DeviceDpi))),
            Height);

        TextRenderer.DrawText(
            g,
            hasValue ? displayText : placeholderText,
            Font,
            textRect,
            textColor,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        var chevronColor = Enabled ? (isOpen ? ThemeColors.Terracotta : ThemeColors.Muted) : ThemeColors.LineStrong;
        ThemeIcons.Draw(g, SigerIcon.ChevronDown, chevronRect, chevronColor, ThemeMetrics.ScaleF(1.55f, DeviceDpi));
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        CloseDropDown();
        base.OnHandleDestroyed(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            CloseDropDown();
            ThemeMotion.Cancel(focusAnimKey);
        }
        base.Dispose(disposing);
    }

    private sealed class SelectPopupList : Panel
    {
        private readonly IReadOnlyList<object> items;
        private readonly int itemHeight;
        private readonly int selectedIndex;
        private int highlightedIndex;
        private readonly int dpi;

        internal event EventHandler<int>? ItemChosen;
        internal event EventHandler? CancelRequested;

        internal SelectPopupList(IReadOnlyList<object> items, int selectedIndex, int itemHeight, int dpi)
        {
            this.items = items;
            this.selectedIndex = selectedIndex;
            this.itemHeight = itemHeight;
            this.dpi = dpi;
            highlightedIndex = selectedIndex >= 0 ? selectedIndex : 0;

            SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.Selectable,
                true);
            DoubleBuffered = true;
            BackColor = ThemeColors.Surface;
            AutoScroll = true;
            AutoScrollMinSize = new Size(0, items.Count * itemHeight + ThemeMetrics.Scale(8, dpi));
            Cursor = Cursors.Hand;

            if (selectedIndex > 0)
            {
                var targetY = Math.Max(0, selectedIndex * itemHeight - itemHeight * 2);
                AutoScrollPosition = new Point(0, targetY);
            }
        }

        protected override bool IsInputKey(Keys keyData) =>
            keyData is Keys.Up or Keys.Down or Keys.Enter or Keys.Escape || base.IsInputKey(keyData);

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            switch (e.KeyCode)
            {
                case Keys.Down:
                    highlightedIndex = Math.Min(items.Count - 1, highlightedIndex + 1);
                    EnsureVisible(highlightedIndex);
                    Invalidate();
                    e.Handled = true;
                    break;
                case Keys.Up:
                    highlightedIndex = Math.Max(0, highlightedIndex - 1);
                    EnsureVisible(highlightedIndex);
                    Invalidate();
                    e.Handled = true;
                    break;
                case Keys.Enter:
                    if (highlightedIndex >= 0 && highlightedIndex < items.Count)
                        ItemChosen?.Invoke(this, highlightedIndex);
                    e.Handled = true;
                    break;
                case Keys.Escape:
                    CancelRequested?.Invoke(this, EventArgs.Empty);
                    e.Handled = true;
                    break;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var idx = IndexAtY(e.Y);
            if (idx >= 0 && idx != highlightedIndex)
            {
                highlightedIndex = idx;
                Invalidate();
            }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            var idx = IndexAtY(e.Y);
            if (idx >= 0 && idx < items.Count)
                ItemChosen?.Invoke(this, idx);
        }

        private int IndexAtY(int clientY)
        {
            var padTop = ThemeMetrics.Scale(4, dpi);
            var y = clientY - AutoScrollPosition.Y - padTop;
            if (y < 0) return -1;
            var idx = y / itemHeight;
            return idx >= 0 && idx < items.Count ? idx : -1;
        }

        private void EnsureVisible(int index)
        {
            var padTop = ThemeMetrics.Scale(4, dpi);
            var top = padTop + index * itemHeight;
            var bottom = top + itemHeight;
            var scrollTop = -AutoScrollPosition.Y;
            if (top < scrollTop)
                AutoScrollPosition = new Point(0, top);
            else if (bottom > scrollTop + ClientSize.Height)
                AutoScrollPosition = new Point(0, bottom - ClientSize.Height);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            using (var bg = new SolidBrush(ThemeColors.Surface))
                g.FillRectangle(bg, ClientRectangle);

            var padTop = ThemeMetrics.Scale(4, dpi);
            var padH = ThemeMetrics.Scale(4, dpi);
            var radius = ThemeMetrics.ScaleF(5f, dpi);
            var checkSize = ThemeMetrics.ScaleF(13f, dpi);
            var scrollY = AutoScrollPosition.Y;

            for (var i = 0; i < items.Count; i++)
            {
                var y = padTop + i * itemHeight + scrollY;
                if (y + itemHeight < 0 || y > ClientSize.Height) continue;

                var rowRect = new RectangleF(padH, y + 1, ClientSize.Width - padH * 2, itemHeight - 2);
                var isSelected = i == selectedIndex;
                var isHighlighted = i == highlightedIndex;

                if (isHighlighted || isSelected)
                {
                    var fill = isSelected ? ThemeColors.GridSelection : ThemeColors.SurfaceAlt;
                    using var path = ThemeMetrics.CreateRoundedRect(rowRect, radius);
                    using var brush = new SolidBrush(fill);
                    g.FillPath(brush, path);
                }

                var textRect = new Rectangle(
                    (int)rowRect.X + ThemeMetrics.Scale(10, dpi),
                    (int)rowRect.Y,
                    Math.Max(10, (int)rowRect.Width - ThemeMetrics.Scale(32, dpi)),
                    (int)rowRect.Height);

                var font = isSelected ? ThemeTypography.Strong : ThemeTypography.Body;
                var fg = isSelected ? ThemeColors.Terracotta : ThemeColors.Ink;

                TextRenderer.DrawText(
                    g,
                    items[i]?.ToString() ?? "",
                    font,
                    textRect,
                    fg,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                if (isSelected)
                {
                    var checkRect = new RectangleF(
                        rowRect.Right - checkSize - ThemeMetrics.Scale(9, dpi),
                        rowRect.Y + (rowRect.Height - checkSize) / 2f,
                        checkSize,
                        checkSize);
                    ThemeIcons.Draw(g, SigerIcon.Check, checkRect, ThemeColors.Terracotta, ThemeMetrics.ScaleF(1.7f, dpi));
                }
            }
        }
    }
}
