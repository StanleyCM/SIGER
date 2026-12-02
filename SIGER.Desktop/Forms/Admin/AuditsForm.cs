using SIGER.Application.DTOs.Audits;
using SIGER.Desktop.Controls;
using SIGER.Desktop.DesignSystem;
using SIGER.Desktop.Helpers;
using SIGER.Desktop.Services;

namespace SIGER.Desktop.Forms.Admin;

/// <summary>
/// Auditoría simplificada: resumen legible por defecto y detalle técnico (JSON) bajo demanda en modal.
/// </summary>
internal sealed class AuditsForm : UserControl
{
    private const int DefaultPageSize = 20;
    private readonly AuditApiService audits;

    private readonly SigerTextBox entityFilter = new()
    {
        AccessibleName = "Filtrar por módulo o entidad",
        MaxLength = 80,
        PlaceholderText = "Filtrar entidad (ej. Order, Table)…",
        LeadingIcon = SigerIcon.Search,
        Width = 240,
        Height = 38,
        MinimumSize = new Size(180, 38)
    };
    private readonly SigerToggle dateRangeToggle = new("Por fecha", false);
    private readonly SigerDatePicker startDatePicker = new() { Width = 136, Enabled = false, AccessibleName = "Fecha inicial" };
    private readonly SigerDatePicker endDatePicker = new() { Width = 136, Enabled = false, AccessibleName = "Fecha final" };
    private readonly SigerButton searchButton = new("&Consultar", SigerButtonVariant.Secondary) { LeadingIcon = SigerIcon.Search, Height = 38, MinimumSize = new Size(112, 38) };
    private readonly SigerButton detailButton = new("Ver detalle técnico", SigerButtonVariant.Secondary) { Height = 38, MinimumSize = new Size(150, 38), Enabled = false };

    private readonly SigerBanner feedback = new();
    private readonly DataGridView grid = new();
    private readonly SigerSkeletonOverlay gridSkeleton = new(SigerSkeletonLayout.TableGrid, rowCount: 7);
    private bool hasLoaded;
    private readonly SigerButton prevPageButton = new("Anterior", SigerButtonVariant.Secondary) { ButtonSize = SigerButtonSize.Compact, MinimumSize = new Size(84, 32) };
    private readonly SigerButton nextPageButton = new("Siguiente", SigerButtonVariant.Secondary) { ButtonSize = SigerButtonSize.Compact, MinimumSize = new Size(84, 32) };
    private readonly Label pageStatusLabel = new() { Text = "Página 1 de 1", Font = ThemeTypography.Small, ForeColor = ThemeColors.Muted, AutoSize = true };

    private IReadOnlyList<AuditDto> currentAudits = [];
    private AuditDto? selectedAudit;
    private int currentPage = 1;
    private int totalPages = 1;
    private int totalCount;
    private bool suppressSelectionChanged;
    private CancellationTokenSource? pendingOperation;

    internal AuditsForm(AuditApiService audits)
    {
        this.audits = audits;
        Dock = DockStyle.Fill;
        BackColor = ThemeColors.Canvas;
        Font = ThemeTypography.Body;
        Margin = Padding.Empty;
        DoubleBuffered = true;

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = ThemeColors.Canvas,
            Margin = Padding.Empty
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        root.Controls.Add(BuildToolbar(), 0, 0);

        feedback.Dock = DockStyle.Top;
        feedback.Margin = new Padding(0, 0, 0, 10);
        root.Controls.Add(feedback, 0, 1);

        root.Controls.Add(BuildGridCard(), 0, 2);
        Controls.Add(root);

        dateRangeToggle.CheckedChanged += (_, _) =>
            startDatePicker.Enabled = endDatePicker.Enabled = dateRangeToggle.Checked && pendingOperation is null;
        searchButton.Click += async (_, _) => await LoadAuditsAsync(1);
        detailButton.Click += (_, _) => ShowTechnicalDetailDialog();
        prevPageButton.Click += async (_, _) => { if (currentPage > 1) await LoadAuditsAsync(currentPage - 1); };
        nextPageButton.Click += async (_, _) => { if (currentPage < totalPages) await LoadAuditsAsync(currentPage + 1); };

        grid.SelectionChanged += (_, _) =>
        {
            if (suppressSelectionChanged) return;
            selectedAudit = grid.CurrentRow?.Tag as AuditDto;
            detailButton.Enabled = selectedAudit is not null && pendingOperation is null;
        };
        grid.CellDoubleClick += (_, _) => ShowTechnicalDetailDialog();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            pendingOperation?.Cancel();
            pendingOperation?.Dispose();
        }
        base.Dispose(disposing);
    }

    internal async Task EnsureLoadedAsync() => await LoadAuditsAsync(currentPage);

    private async Task LoadAuditsAsync(int pageNumber)
    {
        if (pendingOperation is not null) return;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Form1.GetModuleReadToken(this));
        pendingOperation = cts;
        SetBusy(true);
        feedback.Clear();
        if (!hasLoaded && grid.Parent is { } host)
            SigerSkeletonOverlay.ToggleOverlay(host, grid, gridSkeleton, true);

        try
        {
            DateTimeOffset? start = null;
            DateTimeOffset? end = null;
            if (dateRangeToggle.Checked)
            {
                var (s, e) = ReportApiService.RestaurantDateRange(
                    DateOnly.FromDateTime(startDatePicker.Value),
                    DateOnly.FromDateTime(endDatePicker.Value));
                start = s;
                end = e;
            }

            var entity = string.IsNullOrWhiteSpace(entityFilter.Text) ? null : entityFilter.Text.Trim();
            var page = await audits.GetPagedAsync(pageNumber, DefaultPageSize, null, entity, start, end, cts.Token);
            if (cts.IsCancellationRequested || IsDisposed) return;

            hasLoaded = true;
            if (grid.Parent is { } h) SigerSkeletonOverlay.ToggleOverlay(h, grid, gridSkeleton, false);
            currentAudits = page.Items.ToArray();
            currentPage = page.PageNumber;
            totalPages = Math.Max(1, page.TotalPages);
            totalCount = page.TotalCount;

            BindGrid();
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            if (!IsDisposed && !hasLoaded && grid.Parent is { } h) SigerSkeletonOverlay.ToggleOverlay(h, grid, gridSkeleton, false);
        }
        catch (ApiException ex)
        {
            if (!cts.IsCancellationRequested && !IsDisposed)
            {
                if (!hasLoaded && grid.Parent is { } h) SigerSkeletonOverlay.ToggleOverlay(h, grid, gridSkeleton, false);
                feedback.ShowMessage(ex.Message, SigerBannerTone.Error);
            }
        }
        finally
        {
            pendingOperation = null;
            if (!IsDisposed) SetBusy(false);
        }
    }

    private void ShowTechnicalDetailDialog()
    {
        if (selectedAudit is not { } audit) return;

        using var dialog = new SigerDialog($"Evento #{audit.Id} · {FormatEntity(audit.Entity)}", 580, 440);
        var stack = DesktopTheme.Stack();
        stack.Dock = DockStyle.Top;
        stack.BackColor = ThemeColors.Surface;

        var summary = new Label
        {
            Text = $"{audit.Action} en {FormatEntity(audit.Entity)} (registro #{audit.EntityId}) · {DesktopFormat.DateTimeShort(audit.Timestamp)} · {audit.UserName ?? "Sistema"}",
            Font = ThemeTypography.Strong,
            ForeColor = ThemeColors.Ink,
            AutoSize = true,
            MaximumSize = new Size(510, 0),
            Margin = new Padding(0, 0, 0, 12)
        };
        stack.Controls.Add(summary);

        stack.Controls.Add(new Label { Text = "Datos anteriores", Font = ThemeTypography.Small, ForeColor = ThemeColors.Muted, AutoSize = true, Margin = new Padding(0, 0, 0, 4) });
        stack.Controls.Add(new TextBox
        {
            Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
            Dock = DockStyle.Top, Height = 100, BackColor = ThemeColors.Canvas, ForeColor = ThemeColors.Ink,
            Text = string.IsNullOrWhiteSpace(audit.PreviousData) ? "(sin datos anteriores)" : audit.PreviousData,
            Margin = new Padding(0, 0, 0, 10)
        });

        stack.Controls.Add(new Label { Text = "Datos nuevos", Font = ThemeTypography.Small, ForeColor = ThemeColors.Muted, AutoSize = true, Margin = new Padding(0, 0, 0, 4) });
        stack.Controls.Add(new TextBox
        {
            Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
            Dock = DockStyle.Top, Height = 100, BackColor = ThemeColors.Canvas, ForeColor = ThemeColors.Ink,
            Text = string.IsNullOrWhiteSpace(audit.NewData) ? "(sin datos nuevos)" : audit.NewData
        });

        dialog.SetBody(stack);
        var closeBtn = new SigerButton("Cerrar", SigerButtonVariant.Secondary) { DialogResult = DialogResult.OK };
        dialog.AddFooterButton(closeBtn);
        dialog.CancelButton = closeBtn;
        dialog.ShowDialog(FindForm());
    }

    private void BindGrid()
    {
        suppressSelectionChanged = true;
        try
        {
            grid.Rows.Clear();
            foreach (var a in currentAudits)
            {
                var idx = grid.Rows.Add(
                    DesktopFormat.DateTimeShort(a.Timestamp),
                    a.UserName ?? "Sistema",
                    a.Action,
                    FormatEntity(a.Entity),
                    a.EntityId > 0 ? $"#{a.EntityId}" : "—");
                grid.Rows[idx].Tag = a;
            }
            if (currentAudits.Count > 0)
            {
                grid.Rows[0].Selected = true;
                selectedAudit = currentAudits[0];
            }
            else selectedAudit = null;
        }
        finally
        {
            suppressSelectionChanged = false;
        }

        pageStatusLabel.Text = $"Página {currentPage} de {totalPages} · {totalCount} eventos";
        prevPageButton.Enabled = pendingOperation is null && currentPage > 1;
        nextPageButton.Enabled = pendingOperation is null && currentPage < totalPages;
        detailButton.Enabled = selectedAudit is not null && pendingOperation is null;
    }

    private static string FormatEntity(string entity) => entity switch
    {
        "Order" => "Orden",
        "Table" => "Mesa",
        "Reservation" => "Reservación",
        "Payment" => "Pago",
        "Product" => "Producto",
        "Category" => "Categoría",
        "Promotion" => "Promoción",
        "User" => "Empleado",
        _ => entity
    };

    private Control BuildToolbar()
    {
        var bar = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, RowCount = 1, AutoSize = true, BackColor = ThemeColors.Canvas, Margin = new Padding(0, 0, 0, 12) };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var left = new FlowLayoutPanel { AutoSize = true, WrapContents = true, BackColor = ThemeColors.Canvas };
        entityFilter.Margin = new Padding(0, 0, 10, 4);
        dateRangeToggle.Margin = new Padding(0, 2, 10, 4);
        startDatePicker.Margin = new Padding(0, 0, 8, 4);
        endDatePicker.Margin = new Padding(0, 0, 10, 4);
        left.Controls.Add(entityFilter);
        left.Controls.Add(dateRangeToggle);
        left.Controls.Add(startDatePicker);
        left.Controls.Add(endDatePicker);
        left.Controls.Add(searchButton);

        bar.Controls.Add(left, 0, 0);
        bar.Controls.Add(detailButton, 1, 0);
        return bar;
    }

    private Control BuildGridCard()
    {
        var card = new SigerCard { Dock = DockStyle.Fill, CornerRadius = ThemeMetrics.RadiusMd, Padding = new Padding(16, 14, 16, 14) };
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = ThemeColors.Surface, Margin = Padding.Empty };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        DesktopTheme.ConfigureFillGrid(grid, "Historial de auditoría");
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Date", HeaderText = "Fecha", FillWeight = 22 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "User", HeaderText = "Usuario", FillWeight = 24 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Action", HeaderText = "Acción", FillWeight = 20 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Entity", HeaderText = "Módulo", FillWeight = 20 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Ref", HeaderText = "Referencia", FillWeight = 14 });
        layout.Controls.Add(grid, 0, 0);

        var pager = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, RowCount = 1, AutoSize = true, BackColor = ThemeColors.Surface, Margin = new Padding(0, 12, 0, 0) };
        pager.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        pager.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        pageStatusLabel.Anchor = AnchorStyles.Left;

        var nav = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = ThemeColors.Surface };
        prevPageButton.Margin = new Padding(0, 0, 6, 0);
        nav.Controls.Add(prevPageButton);
        nav.Controls.Add(nextPageButton);
        pager.Controls.Add(pageStatusLabel, 0, 0);
        pager.Controls.Add(nav, 1, 0);
        layout.Controls.Add(pager, 0, 1);

        card.Controls.Add(layout);
        return card;
    }

    private void SetBusy(bool busy)
    {
        entityFilter.Enabled = dateRangeToggle.Enabled = searchButton.Enabled = grid.Enabled = !busy;
        startDatePicker.Enabled = endDatePicker.Enabled = !busy && dateRangeToggle.Checked;
        detailButton.Enabled = !busy && selectedAudit is not null;
        UseWaitCursor = busy;
    }
}
