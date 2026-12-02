using SIGER.Application.DTOs.Tables;
using SIGER.Desktop.Controls;
using SIGER.Desktop.DesignSystem;
using SIGER.Desktop.Services;
using SIGER.Domain.Enums;

namespace SIGER.Desktop.Forms.Admin;

/// <summary>
/// Administración de mesas: listado limpio a ancho completo + creación/edición en modal bajo demanda.
/// </summary>
internal sealed class TablesForm : UserControl
{
    private readonly TableApiService tables;

    private readonly SigerButton refreshButton = new("&Actualizar", SigerButtonVariant.Secondary) { LeadingIcon = SigerIcon.Refresh, Height = 38, MinimumSize = new Size(118, 38) };
    private readonly SigerButton editButton = new("Editar", SigerButtonVariant.Secondary) { Height = 38, MinimumSize = new Size(88, 38), Enabled = false };
    private readonly SigerButton statusButton = new("Cambiar estado", SigerButtonVariant.Secondary) { Height = 38, MinimumSize = new Size(134, 38), Enabled = false };
    private readonly SigerButton newButton = new("Nueva mesa", SigerButtonVariant.Primary) { LeadingIcon = SigerIcon.Plus, Height = 38, MinimumSize = new Size(136, 38) };

    private readonly SigerBanner feedback = new();
    private readonly DataGridView grid = new();
    private readonly SigerSkeletonOverlay gridSkeleton = new(SigerSkeletonLayout.TableGrid, rowCount: 6);
    private bool hasLoaded;

    private IReadOnlyList<TableDto> currentTables = [];
    private TableDto? selectedTable;
    private bool suppressSelectionChanged;
    private CancellationTokenSource? pendingOperation;

    internal TablesForm(TableApiService tables)
    {
        this.tables = tables;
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

        var card = new SigerCard { Dock = DockStyle.Fill, CornerRadius = ThemeMetrics.RadiusMd, Padding = new Padding(16, 14, 16, 14) };
        DesktopTheme.ConfigureFillGrid(grid, "Mesas del restaurante");
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Number", HeaderText = "Mesa", FillWeight = 18 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Capacity", HeaderText = "Capacidad", FillWeight = 18 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Location", HeaderText = "Ubicación", FillWeight = 40 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Status", HeaderText = "Estado", FillWeight = 24 });
        card.Controls.Add(grid);
        root.Controls.Add(card, 0, 2);
        Controls.Add(root);

        refreshButton.Click += async (_, _) => await RefreshTablesAsync(selectedTable?.Id);
        newButton.Click += async (_, _) => await OpenTableDialogAsync(null);
        editButton.Click += async (_, _) => { if (selectedTable is not null) await OpenTableDialogAsync(selectedTable); };
        statusButton.Click += async (_, _) => { if (selectedTable is not null) await OpenStatusDialogAsync(selectedTable); };
        grid.SelectionChanged += (_, _) =>
        {
            if (suppressSelectionChanged) return;
            selectedTable = grid.CurrentRow?.Tag as TableDto;
            UpdateButtons();
        };
        grid.CellDoubleClick += async (_, _) => { if (selectedTable is not null) await OpenTableDialogAsync(selectedTable); };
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

    internal async Task RefreshTablesAsync(long? preferredId = null)
    {
        if (pendingOperation is not null) return;
        Form1.CancelOperationalRead(this);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Form1.GetModuleReadToken(this));
        pendingOperation = cts;
        SetBusy(true);
        feedback.Clear();
        if (!hasLoaded && grid.Parent is { } host)
            SigerSkeletonOverlay.ToggleOverlay(host, grid, gridSkeleton, true);

        try
        {
            await LoadTablesAsync(preferredId, cts.Token, forceRender: true);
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

    internal Task SynchronizeAsync(CancellationToken token) =>
        pendingOperation is null ? LoadTablesAsync(selectedTable?.Id, token, forceRender: false) : Task.CompletedTask;

    private async Task LoadTablesAsync(long? preferredId, CancellationToken token, bool forceRender)
    {
        var next = await tables.GetAllAsync(token);
        if (token.IsCancellationRequested || IsDisposed || (hasLoaded && !forceRender && TableApiService.SameTables(currentTables, next))) return;
        hasLoaded = true;
        if (grid.Parent is { } h) SigerSkeletonOverlay.ToggleOverlay(h, grid, gridSkeleton, false);
        currentTables = next;
        BindGrid(preferredId);
    }

    private async Task OpenTableDialogAsync(TableDto? existing)
    {
        var isCreate = existing is null;
        using var dialog = new SigerDialog(isCreate ? "Nueva mesa" : $"Editar Mesa {existing!.Number:00}", 440, 350);

        var number = new SigerNumberInput { Minimum = 1, Maximum = 9999, Value = existing?.Number ?? (currentTables.Count > 0 ? currentTables.Max(t => t.Number) + 1 : 1), Dock = DockStyle.Top, AccessibleName = "Número de mesa" };
        var capacity = new SigerNumberInput { Minimum = 1, Maximum = 100, Value = existing?.Capacity ?? 4, Dock = DockStyle.Top, AccessibleName = "Capacidad" };
        var location = new SigerTextBox { MaxLength = 100, PlaceholderText = "Ej. Salón principal, Terraza", Text = existing?.Location ?? "", Height = 38, MinimumSize = new Size(100, 38) };

        var stack = DesktopTheme.Stack();
        stack.Dock = DockStyle.Top;
        stack.BackColor = ThemeColors.Surface;
        stack.Controls.Add(Field("Número de mesa", number, 12));
        stack.Controls.Add(Field("Capacidad (personas)", capacity, 12));
        stack.Controls.Add(Field("Ubicación (opcional)", location, 4));
        dialog.SetBody(stack);

        var cancelBtn = new SigerButton("Cancelar", SigerButtonVariant.Secondary) { DialogResult = DialogResult.Cancel };
        var saveBtn = new SigerButton(isCreate ? "Crear mesa" : "Guardar cambios", SigerButtonVariant.Primary);
        dialog.AddFooterButton(saveBtn);
        dialog.AddFooterButton(cancelBtn);
        dialog.CancelButton = cancelBtn;

        saveBtn.Click += async (_, _) =>
        {
            saveBtn.Enabled = false;
            saveBtn.IsLoading = true;
            try
            {
                if (isCreate)
                {
                    await tables.CreateAsync(new CreateTableRequestDto
                    {
                        Number = (int)number.Value,
                        Capacity = (int)capacity.Value,
                        Location = string.IsNullOrWhiteSpace(location.Text) ? null : location.Text.Trim()
                    }, CancellationToken.None);
                }
                else
                {
                    await tables.UpdateAsync(existing!.Id, new UpdateTableRequestDto
                    {
                        Number = (int)number.Value,
                        Capacity = (int)capacity.Value,
                        Location = string.IsNullOrWhiteSpace(location.Text) ? null : location.Text.Trim(),
                        Version = existing.Version
                    }, CancellationToken.None);
                }
                dialog.DialogResult = DialogResult.OK;
                dialog.Close();
            }
            catch (ApiException ex)
            {
                dialog.Banner.ShowMessage(ex.Message, SigerBannerTone.Error);
                saveBtn.IsLoading = false;
                saveBtn.Enabled = true;
            }
        };

        if (dialog.ShowDialog(FindForm()) == DialogResult.OK)
        {
            await RefreshTablesAsync(existing?.Id);
            feedback.ShowMessage("Mesa guardada correctamente.", SigerBannerTone.Success);
        }
    }

    private async Task OpenStatusDialogAsync(TableDto table)
    {
        using var dialog = new SigerDialog($"Estado — Mesa {table.Number:00}", 420, 260);
        var select = new SigerSelect { Dock = DockStyle.Top, AccessibleName = "Nuevo estado" };
        var idx = 0;
        var all = Enum.GetValues<TableStatus>();
        var items = new List<object>();
        for (var i = 0; i < all.Length; i++)
        {
            items.Add(new StatusItem(all[i], TableApiService.FormatStatus(all[i])));
            if (all[i] == table.Status) idx = i;
        }
        select.SetItems(items, idx);

        dialog.SetBody(Field("Nuevo estado", select, 4));
        var cancelBtn = new SigerButton("Cancelar", SigerButtonVariant.Secondary) { DialogResult = DialogResult.Cancel };
        var saveBtn = new SigerButton("Aplicar estado", SigerButtonVariant.Primary);
        dialog.AddFooterButton(saveBtn);
        dialog.AddFooterButton(cancelBtn);
        dialog.CancelButton = cancelBtn;

        saveBtn.Click += async (_, _) =>
        {
            if (select.SelectedItem is not StatusItem chosen) return;
            saveBtn.Enabled = false;
            saveBtn.IsLoading = true;
            try
            {
                await tables.ChangeStatusAsync(table.Id, chosen.Status, table.Version, CancellationToken.None);
                dialog.DialogResult = DialogResult.OK;
                dialog.Close();
            }
            catch (ApiException ex)
            {
                dialog.Banner.ShowMessage(ex.Message, SigerBannerTone.Error);
                saveBtn.IsLoading = false;
                saveBtn.Enabled = true;
            }
        };

        if (dialog.ShowDialog(FindForm()) == DialogResult.OK)
        {
            await RefreshTablesAsync(table.Id);
            feedback.ShowMessage($"Estado de Mesa {table.Number:00} actualizado.", SigerBannerTone.Success);
        }
    }

    private void BindGrid(long? preferredId)
    {
        suppressSelectionChanged = true;
        try
        {
            grid.Rows.Clear();
            var sel = -1;
            for (var i = 0; i < currentTables.Count; i++)
            {
                var t = currentTables[i];
                var idx = grid.Rows.Add($"Mesa {t.Number:00}", $"{t.Capacity} personas", string.IsNullOrWhiteSpace(t.Location) ? "Salón principal" : t.Location, TableApiService.FormatStatus(t.Status));
                grid.Rows[idx].Tag = t;
                if (preferredId.HasValue && t.Id == preferredId.Value) sel = idx;
            }
            if (sel >= 0) { grid.Rows[sel].Selected = true; selectedTable = currentTables[sel]; }
            else if (currentTables.Count > 0) { grid.Rows[0].Selected = true; selectedTable = currentTables[0]; }
            else selectedTable = null;
        }
        finally
        {
            suppressSelectionChanged = false;
        }
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        var has = selectedTable is not null && pendingOperation is null;
        editButton.Enabled = statusButton.Enabled = has;
    }

    private Control BuildToolbar()
    {
        var bar = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, RowCount = 1, AutoSize = true, BackColor = ThemeColors.Canvas, Margin = new Padding(0, 0, 0, 12) };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.Controls.Add(refreshButton, 0, 0);

        var right = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = ThemeColors.Canvas };
        editButton.Margin = new Padding(0, 0, 8, 0);
        statusButton.Margin = new Padding(0, 0, 8, 0);
        right.Controls.Add(editButton);
        right.Controls.Add(statusButton);
        right.Controls.Add(newButton);
        bar.Controls.Add(right, 1, 0);
        return bar;
    }

    private static Control Field(string caption, Control input, int bottomMargin)
    {
        var p = DesktopTheme.Stack();
        p.Dock = DockStyle.Top;
        p.BackColor = ThemeColors.Surface;
        p.Margin = new Padding(0, 0, 0, bottomMargin);
        p.Controls.Add(new Label { Text = caption, Font = ThemeTypography.Small, ForeColor = ThemeColors.InkSoft, AutoSize = true, Margin = new Padding(0, 0, 0, 4) });
        input.Dock = DockStyle.Top;
        p.Controls.Add(input);
        return p;
    }

    private void SetBusy(bool busy)
    {
        refreshButton.Enabled = newButton.Enabled = grid.Enabled = !busy;
        UpdateButtons();
        UseWaitCursor = busy;
    }

    private sealed record StatusItem(TableStatus Status, string Label) { public override string ToString() => Label; }
}
