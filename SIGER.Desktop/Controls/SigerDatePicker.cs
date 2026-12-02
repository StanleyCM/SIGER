using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Globalization;
using SIGER.Desktop.DesignSystem;

namespace SIGER.Desktop.Controls;

/// <summary>
/// Selector de fecha (y hora opcional) moderno con calendario desplegable editorial.
/// Reemplaza al DateTimePicker nativo de Windows Forms.
/// </summary>
internal sealed class SigerDatePicker : Control
{
    private DateTime value = DateTime.Today;
    private bool showTime;
    private bool isHovered;
    private bool isOpen;
    private float focusProgress;
    private readonly object focusAnimKey = new();
    private ToolStripDropDown? activeDropDown;
    private long lastClosedTick;

    internal event EventHandler? ValueChanged;

    internal SigerDatePicker()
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
        MinimumSize = new Size(124, 38);
        AccessibleRole = AccessibleRole.ComboBox;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal DateTime Value
    {
        get => value;
        set
        {
            var normalized = showTime ? value : value.Date;
            if (normalized == this.value) return;
            this.value = normalized;
            AccessibleDescription = FormatDisplay();
            Invalidate();
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool ShowTime
    {
        get => showTime;
        set
        {
            if (showTime == value) return;
            showTime = value;
            if (!showTime) this.value = this.value.Date;
            MinimumSize = new Size(showTime ? 168 : 124, 38);
            Invalidate();
        }
    }

    private string FormatDisplay() =>
        showTime
            ? value.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)
            : value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    protected override bool IsInputKey(Keys keyData) =>
        keyData is Keys.Up or Keys.Down or Keys.Left or Keys.Right or Keys.Enter or Keys.Space || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!Enabled) return;
        switch (e.KeyCode)
        {
            case Keys.Space:
            case Keys.Enter:
            case Keys.F4:
                TogglePopup();
                e.Handled = true;
                break;
            case Keys.Up:
            case Keys.Right:
                Value = value.AddDays(1);
                e.Handled = true;
                break;
            case Keys.Down:
            case Keys.Left:
                Value = value.AddDays(-1);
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
        TogglePopup();
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        if (!Enabled) ClosePopup();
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

    private void TogglePopup()
    {
        if (isOpen)
        {
            ClosePopup();
            return;
        }
        if (Environment.TickCount64 - lastClosedTick < 140)
            return;
        OpenPopup();
    }

    private void OpenPopup()
    {
        if (IsDisposed || !IsHandleCreated) return;
        ClosePopup();

        var cal = new CalendarPopup(value, showTime, DeviceDpi);
        var host = new ToolStripControlHost(cal)
        {
            AutoSize = false,
            Size = cal.Size,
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

        cal.DateSelected += (_, chosen) =>
        {
            Value = chosen;
            if (!showTime && !dropDown.IsDisposed)
                dropDown.Close(ToolStripDropDownCloseReason.ItemClicked);
        };
        cal.ConfirmRequested += (_, chosen) =>
        {
            Value = chosen;
            if (!dropDown.IsDisposed)
                dropDown.Close(ToolStripDropDownCloseReason.ItemClicked);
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
    }

    private void ClosePopup()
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
        var iconSize = ThemeMetrics.ScaleF(15f, DeviceDpi);
        var iconPadR = ThemeMetrics.Scale(11, DeviceDpi);
        var iconRect = new RectangleF(
            Width - iconPadR - iconSize,
            (Height - iconSize) / 2f,
            iconSize,
            iconSize);

        var textRect = new Rectangle(
            padL,
            0,
            Math.Max(10, (int)MathF.Floor(iconRect.Left - padL - ThemeMetrics.Scale(6, DeviceDpi))),
            Height);

        TextRenderer.DrawText(
            g,
            FormatDisplay(),
            Font,
            textRect,
            Enabled ? ThemeColors.Ink : ThemeColors.Muted,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);

        var iconColor = Enabled ? (isOpen ? ThemeColors.Terracotta : ThemeColors.Muted) : ThemeColors.LineStrong;
        ThemeIcons.Draw(g, SigerIcon.Calendar, iconRect, iconColor, ThemeMetrics.ScaleF(1.5f, DeviceDpi));
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        ClosePopup();
        base.OnHandleDestroyed(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            ClosePopup();
            ThemeMotion.Cancel(focusAnimKey);
        }
        base.Dispose(disposing);
    }

    private sealed class CalendarPopup : Panel
    {
        private static readonly CultureInfo EsCulture = CultureInfo.GetCultureInfo("es-ES");
        private static readonly string[] Weekdays = ["Lu", "Ma", "Mi", "Ju", "Vi", "Sá", "Do"];

        private DateTime selectedDateTime;
        private DateTime viewMonth;
        private readonly bool showTime;
        private readonly int dpi;
        private int hoveredDay = -1;

        private Rectangle prevRect;
        private Rectangle nextRect;
        private Rectangle todayRect;
        private Rectangle gridArea;
        private Rectangle hourMinusRect, hourPlusRect, minMinusRect, minPlusRect, okRect;

        internal event EventHandler<DateTime>? DateSelected;
        internal event EventHandler<DateTime>? ConfirmRequested;

        internal CalendarPopup(DateTime initial, bool showTime, int dpi)
        {
            selectedDateTime = initial;
            viewMonth = new DateTime(initial.Year, initial.Month, 1);
            this.showTime = showTime;
            this.dpi = dpi;

            SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer,
                true);
            DoubleBuffered = true;
            BackColor = ThemeColors.Surface;
            Cursor = Cursors.Hand;

            var w = ThemeMetrics.Scale(268, dpi);
            var h = ThemeMetrics.Scale(showTime ? 334 : 284, dpi);
            Size = new Size(w, h);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var day = HitTestDay(e.Location);
            if (day != hoveredDay)
            {
                hoveredDay = day;
                Invalidate();
            }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (prevRect.Contains(e.Location))
            {
                viewMonth = viewMonth.AddMonths(-1);
                Invalidate();
                return;
            }
            if (nextRect.Contains(e.Location))
            {
                viewMonth = viewMonth.AddMonths(1);
                Invalidate();
                return;
            }
            if (todayRect.Contains(e.Location))
            {
                var now = DateTime.Now;
                selectedDateTime = showTime
                    ? new DateTime(now.Year, now.Month, now.Day, selectedDateTime.Hour, selectedDateTime.Minute, 0)
                    : now.Date;
                viewMonth = new DateTime(selectedDateTime.Year, selectedDateTime.Month, 1);
                Invalidate();
                DateSelected?.Invoke(this, selectedDateTime);
                return;
            }

            if (showTime)
            {
                if (hourMinusRect.Contains(e.Location)) { AdjustTime(-1, 0); return; }
                if (hourPlusRect.Contains(e.Location)) { AdjustTime(1, 0); return; }
                if (minMinusRect.Contains(e.Location)) { AdjustTime(0, -15); return; }
                if (minPlusRect.Contains(e.Location)) { AdjustTime(0, 15); return; }
                if (okRect.Contains(e.Location)) { ConfirmRequested?.Invoke(this, selectedDateTime); return; }
            }

            var day = HitTestDay(e.Location);
            if (day > 0)
            {
                selectedDateTime = new DateTime(
                    viewMonth.Year, viewMonth.Month, day,
                    showTime ? selectedDateTime.Hour : 0,
                    showTime ? selectedDateTime.Minute : 0,
                    0);
                Invalidate();
                DateSelected?.Invoke(this, selectedDateTime);
            }
        }

        private void AdjustTime(int hours, int minutes)
        {
            selectedDateTime = selectedDateTime.AddHours(hours).AddMinutes(minutes);
            viewMonth = new DateTime(selectedDateTime.Year, selectedDateTime.Month, 1);
            Invalidate();
            DateSelected?.Invoke(this, selectedDateTime);
        }

        private int HitTestDay(Point pt)
        {
            if (!gridArea.Contains(pt)) return -1;
            var colW = gridArea.Width / 7f;
            var rowH = gridArea.Height / 6f;
            var col = (int)((pt.X - gridArea.X) / colW);
            var row = (int)((pt.Y - gridArea.Y) / rowH);
            if (col < 0 || col > 6 || row < 0 || row > 5) return -1;

            var firstOffset = ((int)viewMonth.DayOfWeek + 6) % 7; // Monday = 0
            var day = row * 7 + col - firstOffset + 1;
            var daysInMonth = DateTime.DaysInMonth(viewMonth.Year, viewMonth.Month);
            return day >= 1 && day <= daysInMonth ? day : -1;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            using (var bg = new SolidBrush(ThemeColors.Surface))
                g.FillRectangle(bg, ClientRectangle);

            var pad = ThemeMetrics.Scale(12, dpi);
            var navSize = ThemeMetrics.Scale(28, dpi);

            // Header: < Month Year >
            prevRect = new Rectangle(pad, pad, navSize, navSize);
            nextRect = new Rectangle(Width - pad - navSize, pad, navSize, navSize);
            DrawMiniButton(g, prevRect, SigerIcon.ChevronLeft);
            DrawMiniButton(g, nextRect, SigerIcon.ChevronRight);

            var monthTitle = EsCulture.TextInfo.ToTitleCase(viewMonth.ToString("MMMM yyyy", EsCulture));
            var titleRect = new Rectangle(prevRect.Right + 4, pad, nextRect.Left - prevRect.Right - 8, navSize);
            TextRenderer.DrawText(g, monthTitle, ThemeTypography.Strong, titleRect, ThemeColors.Ink,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);

            // Weekday labels
            var weekY = prevRect.Bottom + ThemeMetrics.Scale(10, dpi);
            var weekH = ThemeMetrics.Scale(20, dpi);
            var gridW = Width - pad * 2;
            var cellW = gridW / 7f;
            for (var c = 0; c < 7; c++)
            {
                var r = new Rectangle((int)(pad + c * cellW), weekY, (int)cellW, weekH);
                TextRenderer.DrawText(g, Weekdays[c], ThemeTypography.Caption, r, ThemeColors.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            }

            // Day grid (6 rows × 7 cols)
            var gridTop = weekY + weekH + ThemeMetrics.Scale(4, dpi);
            var gridH = ThemeMetrics.Scale(168, dpi);
            gridArea = new Rectangle(pad, gridTop, gridW, gridH);
            var cellH = gridH / 6f;

            var firstOffset = ((int)viewMonth.DayOfWeek + 6) % 7;
            var daysInMonth = DateTime.DaysInMonth(viewMonth.Year, viewMonth.Month);
            var today = DateTime.Today;

            for (var day = 1; day <= daysInMonth; day++)
            {
                var idx = firstOffset + day - 1;
                var row = idx / 7;
                var col = idx % 7;
                var cellRect = new RectangleF(
                    gridArea.X + col * cellW + 2,
                    gridArea.Y + row * cellH + 2,
                    cellW - 4,
                    cellH - 4);

                var date = new DateTime(viewMonth.Year, viewMonth.Month, day);
                var isSelected = date == selectedDateTime.Date;
                var isToday = date == today;
                var isHover = day == hoveredDay;

                if (isSelected)
                {
                    using var p = ThemeMetrics.CreateRoundedRect(cellRect, ThemeMetrics.ScaleF(6f, dpi));
                    using var b = new SolidBrush(ThemeColors.Terracotta);
                    g.FillPath(b, p);
                }
                else if (isHover)
                {
                    using var p = ThemeMetrics.CreateRoundedRect(cellRect, ThemeMetrics.ScaleF(6f, dpi));
                    using var b = new SolidBrush(ThemeColors.SurfaceAlt);
                    g.FillPath(b, p);
                }

                if (isToday && !isSelected)
                {
                    using var p = ThemeMetrics.CreateRoundedRect(cellRect, ThemeMetrics.ScaleF(6f, dpi));
                    using var pen = new Pen(ThemeColors.WarmBrown, 1.25f);
                    g.DrawPath(pen, p);
                }

                var fg = isSelected ? ThemeColors.Surface : (isToday ? ThemeColors.Terracotta : ThemeColors.Ink);
                TextRenderer.DrawText(g, day.ToString(CultureInfo.InvariantCulture),
                    isSelected || isToday ? ThemeTypography.Strong : ThemeTypography.Small,
                    Rectangle.Round(cellRect), fg,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            }

            // Footer: Today + optional Time row
            var footerY = gridArea.Bottom + ThemeMetrics.Scale(8, dpi);
            using (var sep = new Pen(ThemeColors.Line, 1f))
                g.DrawLine(sep, pad, footerY, Width - pad, footerY);

            if (showTime)
            {
                var timeY = footerY + ThemeMetrics.Scale(8, dpi);
                var btnH = ThemeMetrics.Scale(26, dpi);
                var btnW = ThemeMetrics.Scale(26, dpi);

                TextRenderer.DrawText(g, "Hora", ThemeTypography.Small, new Rectangle(pad, timeY, ThemeMetrics.Scale(36, dpi), btnH),
                    ThemeColors.Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

                var x = pad + ThemeMetrics.Scale(42, dpi);
                hourMinusRect = new Rectangle(x, timeY, btnW, btnH);
                DrawMiniButton(g, hourMinusRect, SigerIcon.Minus);
                x += btnW + 4;

                var hourLblRect = new Rectangle(x, timeY, ThemeMetrics.Scale(28, dpi), btnH);
                TextRenderer.DrawText(g, selectedDateTime.Hour.ToString("00", CultureInfo.InvariantCulture),
                    ThemeTypography.Strong, hourLblRect, ThemeColors.Ink,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                x += hourLblRect.Width + 4;

                hourPlusRect = new Rectangle(x, timeY, btnW, btnH);
                DrawMiniButton(g, hourPlusRect, SigerIcon.Plus);
                x += btnW + 6;

                TextRenderer.DrawText(g, ":", ThemeTypography.Strong, new Rectangle(x, timeY, 10, btnH),
                    ThemeColors.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                x += 12;

                minMinusRect = new Rectangle(x, timeY, btnW, btnH);
                DrawMiniButton(g, minMinusRect, SigerIcon.Minus);
                x += btnW + 4;

                var minLblRect = new Rectangle(x, timeY, ThemeMetrics.Scale(28, dpi), btnH);
                TextRenderer.DrawText(g, selectedDateTime.Minute.ToString("00", CultureInfo.InvariantCulture),
                    ThemeTypography.Strong, minLblRect, ThemeColors.Ink,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                x += minLblRect.Width + 4;

                minPlusRect = new Rectangle(x, timeY, btnW, btnH);
                DrawMiniButton(g, minPlusRect, SigerIcon.Plus);

                var actionY = timeY + btnH + ThemeMetrics.Scale(10, dpi);
                var actionH = ThemeMetrics.Scale(28, dpi);
                todayRect = new Rectangle(pad, actionY, ThemeMetrics.Scale(68, dpi), actionH);
                okRect = new Rectangle(Width - pad - ThemeMetrics.Scale(82, dpi), actionY, ThemeMetrics.Scale(82, dpi), actionH);

                DrawPillText(g, todayRect, "Hoy", ThemeColors.SurfaceAlt, ThemeColors.Ink);
                DrawPillText(g, okRect, "Aplicar", ThemeColors.Terracotta, ThemeColors.Surface);
            }
            else
            {
                var actionY = footerY + ThemeMetrics.Scale(8, dpi);
                todayRect = new Rectangle(pad, actionY, Width - pad * 2, ThemeMetrics.Scale(28, dpi));
                DrawPillText(g, todayRect, "Hoy", ThemeColors.SurfaceAlt, ThemeColors.Ink);
            }
        }

        private void DrawMiniButton(Graphics g, Rectangle rect, SigerIcon icon)
        {
            using var path = ThemeMetrics.CreateRoundedRect(rect, ThemeMetrics.ScaleF(5f, dpi));
            using var fill = new SolidBrush(ThemeColors.Canvas);
            g.FillPath(fill, path);
            var iconSize = ThemeMetrics.ScaleF(12f, dpi);
            var iconRect = new RectangleF(
                rect.X + (rect.Width - iconSize) / 2f,
                rect.Y + (rect.Height - iconSize) / 2f,
                iconSize,
                iconSize);
            ThemeIcons.Draw(g, icon, iconRect, ThemeColors.InkSoft, ThemeMetrics.ScaleF(1.5f, dpi));
        }

        private void DrawPillText(Graphics g, Rectangle rect, string text, Color bg, Color fg)
        {
            using var path = ThemeMetrics.CreateRoundedRect(rect, ThemeMetrics.ScaleF(6f, dpi));
            using var fill = new SolidBrush(bg);
            g.FillPath(fill, path);
            TextRenderer.DrawText(g, text, ThemeTypography.Small, rect, fg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }
    }
}
