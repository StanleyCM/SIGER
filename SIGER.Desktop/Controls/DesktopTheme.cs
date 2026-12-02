using System.Drawing.Drawing2D;
using System.Reflection;
using System.Windows.Forms.Automation;
using SIGER.Desktop.DesignSystem;

namespace SIGER.Desktop.Controls;

/// <summary>
/// Utilidades globales de tema, tablas estilizadas con píldoras de estado y soporte responsive.
/// </summary>
internal static class DesktopTheme
{
    internal static Color Cream => ThemeColors.Canvas;
    internal static Color Paper => ThemeColors.Surface;
    internal static Color Ink => ThemeColors.Ink;
    internal static Color Muted => ThemeColors.Muted;
    internal static Color Sidebar => ThemeColors.Espresso;
    internal static Color SidebarHover => ThemeColors.EspressoSoft;
    internal static Color Olive => ThemeColors.Olive;
    internal static Color SoftOlive => ThemeColors.LightGreen;
    internal static Color Line => ThemeColors.Line;
    internal static Color Error => ThemeColors.Error;

    internal static Font Body => ThemeTypography.Body;
    internal static Font Small => ThemeTypography.Small;
    internal static Font Strong => ThemeTypography.Strong;
    internal static Font Display => ThemeTypography.PageTitle;
    internal static Font Brand => ThemeTypography.SectionTitle;
    internal static Font BrandSubtitle => ThemeTypography.BrandSubtitle;

    internal static Label Label(string text, Font font, Color color) =>
        new() { Text = text, Font = font, ForeColor = color, AutoSize = true, Margin = Padding.Empty };

    internal static Button Button(string text, Color background, Color foreground, Color hover)
    {
        var variant = background == ThemeColors.Error
            ? SigerButtonVariant.Danger
            : background == ThemeColors.Olive || background == ThemeColors.Terracotta
                ? SigerButtonVariant.Primary
                : SigerButtonVariant.Secondary;
        return new SigerButton(text, variant);
    }

    internal static TableLayoutPanel Stack() =>
        new() { ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = Padding.Empty };

    internal static Control LabeledField(string caption, Control input, int rightMargin = 12)
    {
        var panel = Stack();
        panel.Margin = new Padding(0, 0, rightMargin, 4);
        var label = Label(caption, Small, Muted);
        label.Margin = new Padding(0, 0, 0, 4);
        panel.Controls.Add(label);
        panel.Controls.Add(input);
        return panel;
    }

    internal static Control FeedbackBar(Label feedback, ProgressBar progress, string progressAccessibleName, int maxWidth = 920)
    {
        var host = Stack();
        host.Dock = DockStyle.Top;
        host.Margin = new Padding(0, 0, 0, 12);
        feedback.AccessibleRole = AccessibleRole.Alert;
        feedback.MaximumSize = new Size(maxWidth, 0);
        feedback.Margin = new Padding(0, 0, 0, 4);
        progress.AccessibleName = progressAccessibleName;
        host.Controls.Add(feedback);
        host.Controls.Add(progress);
        return host;
    }

    internal static void ShowFeedback(Label feedback, string message, bool isError)
    {
        feedback.ForeColor = isError ? ThemeColors.Error : ThemeColors.Muted;
        feedback.Text = message;
        if (message.Length > 0 && feedback.IsHandleCreated)
            feedback.AccessibilityObject.RaiseAutomationNotification(
                AutomationNotificationKind.ActionCompleted, AutomationNotificationProcessing.ImportantMostRecent, message);
    }

    internal static void StyleComboBox(ComboBox combo)
    {
        combo.FlatStyle = FlatStyle.Flat;
        combo.BackColor = ThemeColors.Surface;
        combo.ForeColor = ThemeColors.Ink;
        combo.Font = ThemeTypography.Body;
    }

    internal static void ConfigureFillGrid(DataGridView grid, string accessibleName)
    {
        ConfigureGridCore(grid, accessibleName);
        grid.Dock = DockStyle.Fill;
    }

    internal static void ConfigureGrid(DataGridView grid, string accessibleName, int height)
    {
        ConfigureGridCore(grid, accessibleName);
        grid.Dock = DockStyle.Top;
        grid.Height = height;
    }

    private static void ConfigureGridCore(DataGridView grid, string accessibleName)
    {
        // Doble búfer para eliminar parpadeo al redimensionar o hacer scroll en DataGridView
        typeof(DataGridView)
            .GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic)
            ?.SetValue(grid, true);

        grid.AccessibleName = accessibleName;
        grid.BackgroundColor = ThemeColors.Surface;
        grid.BorderStyle = BorderStyle.None;
        grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        grid.GridColor = ThemeColors.Line;
        grid.AllowUserToAddRows = false;
        grid.AllowUserToDeleteRows = false;
        grid.AllowUserToResizeRows = false;
        grid.ReadOnly = true;
        grid.MultiSelect = false;
        grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        grid.RowHeadersVisible = false;
        grid.EnableHeadersVisualStyles = false;
        grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
        grid.ColumnHeadersDefaultCellStyle.BackColor = ThemeColors.Canvas;
        grid.ColumnHeadersDefaultCellStyle.ForeColor = ThemeColors.Muted;
        grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = ThemeColors.Canvas;
        grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = ThemeColors.Muted;
        grid.ColumnHeadersDefaultCellStyle.Font = ThemeTypography.Caption;
        grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(14, 6, 14, 6);
        grid.ColumnHeadersHeight = 40;
        grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        grid.DefaultCellStyle.BackColor = ThemeColors.Surface;
        grid.DefaultCellStyle.ForeColor = ThemeColors.Ink;
        grid.DefaultCellStyle.SelectionBackColor = ThemeColors.GridSelection;
        grid.DefaultCellStyle.SelectionForeColor = ThemeColors.Ink;
        grid.DefaultCellStyle.Font = ThemeTypography.Body;
        grid.DefaultCellStyle.Padding = new Padding(14, 6, 14, 6);
        grid.AlternatingRowsDefaultCellStyle.BackColor = ThemeColors.Surface;
        grid.RowTemplate.Height = 46;

        AttachRowHover(grid);
        AttachStatusBadgePainter(grid);
    }

    private static void AttachRowHover(DataGridView grid)
    {
        var hoveredRow = -1;
        grid.CellMouseEnter += (_, e) =>
        {
            if (e.RowIndex == hoveredRow) return;
            var prev = hoveredRow;
            hoveredRow = e.RowIndex;
            if (prev >= 0 && prev < grid.Rows.Count)
                grid.Rows[prev].DefaultCellStyle.BackColor = Color.Empty;
            if (hoveredRow >= 0 && hoveredRow < grid.Rows.Count)
                grid.Rows[hoveredRow].DefaultCellStyle.BackColor = ThemeColors.Cream;
        };
        grid.MouseLeave += (_, _) =>
        {
            if (hoveredRow >= 0 && hoveredRow < grid.Rows.Count)
                grid.Rows[hoveredRow].DefaultCellStyle.BackColor = Color.Empty;
            hoveredRow = -1;
        };
    }

    /// <summary>
    /// Pinta automáticamente las columnas llamadas "Status" como píldoras semánticas limpias.
    /// </summary>
    private static void AttachStatusBadgePainter(DataGridView grid)
    {
        grid.CellPainting += (sender, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0 || sender is not DataGridView dgv) return;
            if (!string.Equals(dgv.Columns[e.ColumnIndex].Name, "Status", StringComparison.OrdinalIgnoreCase)) return;

            var text = e.FormattedValue?.ToString();
            if (string.IsNullOrWhiteSpace(text)) return;

            e.PaintBackground(e.CellBounds, (e.State & DataGridViewElementStates.Selected) != 0);

            var (bg, fg) = ResolveStatusColors(text);
            var g = e.Graphics!;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var measured = TextRenderer.MeasureText(text, ThemeTypography.Badge);
            var dotSpace = 12;
            var pillW = Math.Min(e.CellBounds.Width - 16, measured.Width + 20 + dotSpace);
            var pillH = Math.Min(e.CellBounds.Height - 14, 26);
            var pillX = e.CellBounds.X + 12;
            var pillY = e.CellBounds.Y + (e.CellBounds.Height - pillH) / 2;

            var pillRect = new RectangleF(pillX, pillY, Math.Max(26, pillW), Math.Max(20, pillH));
            using (var path = ThemeMetrics.CreateRoundedRect(pillRect, pillRect.Height / 2f))
            using (var brush = new SolidBrush(bg))
                g.FillPath(brush, path);

            // Punto indicador semántico para accesibilidad (color + forma + texto)
            var dotSize = 6f;
            using (var dotBrush = new SolidBrush(fg))
                g.FillEllipse(dotBrush, pillRect.X + 9f, pillRect.Y + (pillRect.Height - dotSize) / 2f, dotSize, dotSize);

            var textBounds = new Rectangle(
                (int)MathF.Round(pillRect.X + 18f),
                (int)MathF.Round(pillRect.Y),
                Math.Max(10, (int)MathF.Round(pillRect.Width - 24f)),
                (int)MathF.Round(pillRect.Height));

            TextRenderer.DrawText(
                g,
                text,
                ThemeTypography.Badge,
                textBounds,
                fg,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            e.Handled = true;
        };
    }

    private static (Color Bg, Color Fg) ResolveStatusColors(string status)
    {
        var s = status.Trim().ToLowerInvariant();
        if (s.Contains("activ") || s.Contains("disponib") || s.Contains("pagad") || s.Contains("list") || s.Contains("complet") || s.Contains("servid"))
            return (ThemeColors.SuccessSurface, ThemeColors.Success);
        if (s.Contains("pendien") || s.Contains("preparac") || s.Contains("ocupad") || s.Contains("cuenta"))
            return (ThemeColors.WarningSurface, ThemeColors.Warning);
        if (s.Contains("inactiv") || s.Contains("cancel") || s.Contains("agotad") || s.Contains("fuera"))
            return (ThemeColors.ErrorSurface, ThemeColors.Error);
        return (ThemeColors.SurfaceAlt, ThemeColors.Terracotta);
    }

    /// <summary>
    /// Ajusta dinámicamente el ancho de las tarjetas de un FlowLayoutPanel para llenar el espacio disponible sin recortes.
    /// </summary>
    internal static void ApplyResponsiveCardWidths(FlowLayoutPanel flow, int minCardWidth, int maxCardWidth, int gap = 12)
    {
        if (flow.IsDisposed || flow.Controls.Count == 0) return;
        var available = flow.ClientSize.Width - flow.Padding.Horizontal - 4;
        if (available <= minCardWidth) return;

        var cols = Math.Max(1, (available + gap) / (minCardWidth + gap));
        var computed = Math.Clamp((available - gap * (cols - 1)) / cols, minCardWidth, maxCardWidth);

        flow.SuspendLayout();
        try
        {
            foreach (Control c in flow.Controls)
            {
                if (c.Width != computed)
                    c.Width = computed;
            }
        }
        finally
        {
            flow.ResumeLayout(true);
        }
    }
}
