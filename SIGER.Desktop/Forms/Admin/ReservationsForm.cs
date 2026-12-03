using SIGER.Application.DTOs.Orders;
using SIGER.Application.DTOs.Reservations;
using SIGER.Application.DTOs.Tables;
using SIGER.Desktop.Controls;
using SIGER.Desktop.DesignSystem;
using SIGER.Desktop.Helpers;
using SIGER.Desktop.Services;
using SIGER.Domain.Enums;

namespace SIGER.Desktop.Forms.Admin;

internal sealed record ReservationOrdersNavigationArgs(ReservationDto Reservation, OrderDto? LinkedOrder);

/// <summary>
/// Reservaciones simplificadas: listado limpio a la izquierda, panel de recepción rápida y preorden a la derecha,
/// y creación/edición en modal bajo demanda.
/// </summary>
internal sealed class ReservationsForm : UserControl
{
    private const int DefaultPageSize = 20;

    private readonly ReservationApiService reservations;
    private readonly TableApiService tables;
    private readonly long currentActorUserId;

    private readonly SigerSelect statusFilterSelect = new() { AccessibleName = "Filtrar por estado", Width = 180, Height = 38 };
    private readonly SigerSelect tableFilterSelect = new() { AccessibleName = "Filtrar por mesa", Width = 166, Height = 38 };
    private readonly SigerButton refreshButton = new("&Actualizar", SigerButtonVariant.Secondary) { LeadingIcon = SigerIcon.Refresh, Height = 38, MinimumSize = new Size(118, 38) };
    private readonly SigerButton newButton = new("Nueva reserva", SigerButtonVariant.Primary) { LeadingIcon = SigerIcon.Plus, Height = 38, MinimumSize = new Size(146, 38) };

    private readonly SigerBanner feedback = new();
    private readonly DataGridView grid = new();
    private readonly SigerSkeletonOverlay gridSkeleton = new(SigerSkeletonLayout.TableGrid, rowCount: 6);
    private readonly SigerButton prevPageButton = new("Anterior", SigerButtonVariant.Secondary) { ButtonSize = SigerButtonSize.Compact, MinimumSize = new Size(84, 32) };
    private readonly SigerButton nextPageButton = new("Siguiente", SigerButtonVariant.Secondary) { ButtonSize = SigerButtonSize.Compact, MinimumSize = new Size(84, 32) };
    private readonly Label pageStatusLabel = new() { Text = "Página 1 de 1", Font = ThemeTypography.Small, ForeColor = ThemeColors.Muted, AutoSize = true };

    // Panel derecho de recepción rápida
    private readonly Label detailTitleLabel = new() { Text = "Selecciona una reservación", Font = ThemeTypography.SectionTitle, ForeColor = ThemeColors.Ink, AutoSize = true };
    private readonly Label detailMetaLabel = new() { Text = "", Font = ThemeTypography.Small, ForeColor = ThemeColors.Muted, AutoSize = true };
    private readonly Label detailContactLabel = new() { Text = "", Font = ThemeTypography.Body, ForeColor = ThemeColors.InkSoft, AutoSize = true };
    private readonly Label preorderTitleLabel = new() { Text = "Preorden vinculada", Font = ThemeTypography.Strong, ForeColor = ThemeColors.Ink, AutoSize = true, Visible = false };
    private readonly DataGridView preorderGrid = new() { Visible = false };
    private readonly SigerButton receiveAndActivateButton = new("Recibir y activar preorden", SigerButtonVariant.Positive) { LeadingIcon = SigerIcon.Check, Height = 40, Visible = false };
    private readonly SigerButton receiveOnlyButton = new("Recibir cliente", SigerButtonVariant.Primary) { Height = 40, Visible = false };
    private readonly SigerButton openInOrdersButton = new("Ir a Órdenes", SigerButtonVariant.Secondary) { Height = 36, Visible = false };
    private readonly SigerButton editReservationButton = new("Editar reserva", SigerButtonVariant.Secondary) { Height = 36, Visible = false };
    private readonly SigerButton cancelReservationButton = new("Cancelar reserva", SigerButtonVariant.Danger) { Height = 36, Visible = false };
    private readonly SigerButton reconcileButton = new("Verificar recepción en servidor", SigerButtonVariant.Secondary) { Height = 36, Visible = false };

    private IReadOnlyList<TableDto> loadedTables = [];
    private IReadOnlyList<ReservationDto> currentReservations = [];
    private ReservationDto? selectedReservation;
    private OrderDto? selectedReservationOrder;
    private long? uncertainReceptionId;
    private int currentPage = 1;
    private int totalPages = 1;
    private int totalCount;
    private readonly bool newestFirst;
    private bool initialized;
    private bool suppressSelectionChanged;
    private bool suppressFilterReload;
    private CancellationTokenSource? pendingOperation;

    internal event EventHandler<ReservationOrdersNavigationArgs>? OpenOrdersModuleRequested;

    internal ReservationsForm(ReservationApiService reservations, TableApiService tables, long currentActorUserId, bool newestFirst)
    {
        this.reservations = reservations;
        this.tables = tables;
        this.currentActorUserId = Math.Max(1L, currentActorUserId);
        this.newestFirst = newestFirst;

        Dock = DockStyle.Fill;
        BackColor = ThemeColors.Canvas;
        Font = ThemeTypography.Body;
        Margin = Padding.Empty;
        DoubleBuffered = true;

        var statusItems = new List<object> { new StatusFilterItem(null, "Todos los estados") };
        foreach (var st in Enum.GetValues<ReservationStatus>())
            statusItems.Add(new StatusFilterItem(st, ReservationApiService.FormatStatus(st)));
        statusFilterSelect.SetItems(statusItems, 0);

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

        root.Controls.Add(BuildSplitLayout(), 0, 2);
        Controls.Add(root);

        refreshButton.Click += async (_, _) => await LoadReservationsAsync(currentPage, selectedReservation?.Id, reloadTables: true);
        statusFilterSelect.SelectedIndexChanged += async (_, _) => { if (initialized && !suppressFilterReload) await LoadReservationsAsync(1, null); };
        tableFilterSelect.SelectedIndexChanged += async (_, _) => { if (initialized && !suppressFilterReload) await LoadReservationsAsync(1, null); };
        prevPageButton.Click += async (_, _) => { if (currentPage > 1) await LoadReservationsAsync(currentPage - 1, null); };
        nextPageButton.Click += async (_, _) => { if (currentPage < totalPages) await LoadReservationsAsync(currentPage + 1, null); };
        newButton.Click += async (_, _) => await OpenReservationDialogAsync(null);
        editReservationButton.Click += async (_, _) => { if (selectedReservation is not null) await OpenReservationDialogAsync(selectedReservation); };
        receiveAndActivateButton.Click += async (_, _) => await ReceiveSelectedAsync(activatePreOrder: true);
        receiveOnlyButton.Click += async (_, _) => await ReceiveSelectedAsync(activatePreOrder: false);
        cancelReservationButton.Click += async (_, _) => await CancelSelectedReservationAsync();
        reconcileButton.Click += async (_, _) => await LoadReservationsAsync(currentPage, uncertainReceptionId);
        openInOrdersButton.Click += (_, _) =>
        {
            if (selectedReservation is { } res)
                OpenOrdersModuleRequested?.Invoke(this, new ReservationOrdersNavigationArgs(res, selectedReservationOrder));
        };

        grid.SelectionChanged += async (_, _) =>
        {
            if (suppressSelectionChanged) return;
            if (grid.CurrentRow?.Tag is ReservationDto res)
                await SelectReservationAsync(res);
        };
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

    internal async Task EnsureLoadedAsync() => await LoadReservationsAsync(currentPage, selectedReservation?.Id, reloadTables: !initialized);

    internal async Task SynchronizeAsync(CancellationToken token)
    {
        if (pendingOperation is not null) return;
        var tableId = (tableFilterSelect.SelectedItem as TableFilterItem)?.TableId;
        var status = (statusFilterSelect.SelectedItem as StatusFilterItem)?.Status;
        var page = await reservations.GetPagedAsync(currentPage, DefaultPageSize, null, tableId, status, token, newestFirst: newestFirst);
        if (token.IsCancellationRequested || IsDisposed) return;
        var next = page.Items.ToArray();
        var samePage = initialized && page.TotalCount == totalCount &&
            currentReservations.Select(r => (r.Id, r.UpdatedAt, r.TableNumber, r.Status))
                .SequenceEqual(next.Select(r => (r.Id, r.UpdatedAt, r.TableNumber, r.Status)));

        var old = selectedReservation;
        var selected = next.FirstOrDefault(r => r.Id == old?.Id) ?? next.FirstOrDefault();
        var selectionChanged = selected?.Id != old?.Id || selected?.UpdatedAt != old?.UpdatedAt;
        var linked = selectedReservationOrder;
        var mayHaveNewPreOrder = linked is null && selected is { Status: ReservationStatus.Pending or ReservationStatus.Confirmed } &&
            selected.ReservationDateTime > DateTimeOffset.UtcNow;
        if (selectionChanged || mayHaveNewPreOrder)
            linked = selected is null ? null : await reservations.TryGetPreOrderAsync(selected.Id, token);
        if (token.IsCancellationRequested || IsDisposed) return;

        if (samePage)
        {
            if (linked is not null && selectedReservationOrder is null)
            {
                selectedReservationOrder = linked;
                UpdateDetailPanel();
            }
            return;
        }

        currentReservations = next;
        currentPage = page.PageNumber;
        totalPages = Math.Max(1, page.TotalPages);
        totalCount = page.TotalCount;
        initialized = true;
        selectedReservationOrder = linked;
        BindGrid(selected?.Id);
        UpdateDetailPanel();
    }

    private async Task LoadReservationsAsync(int pageNumber, long? preferredId, bool reloadTables = false)
    {
        if (pendingOperation is not null) return;
        Form1.CancelOperationalRead(this);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Form1.GetModuleReadToken(this));
        pendingOperation = cts;
        SetBusy(true);
        feedback.Clear();
        if (!initialized && grid.Parent is { } host)
            SigerSkeletonOverlay.ToggleOverlay(host, grid, gridSkeleton, true);

        try
        {
            if (reloadTables || loadedTables.Count == 0)
            {
                var tableList = await tables.GetAllAsync(cts.Token);
                if (cts.IsCancellationRequested || IsDisposed) return;
                loadedTables = tableList;
                BindTableFilter();
            }

            var tableId = (tableFilterSelect.SelectedItem as TableFilterItem)?.TableId;
            var status = (statusFilterSelect.SelectedItem as StatusFilterItem)?.Status;
            var page = await reservations.GetPagedAsync(pageNumber, DefaultPageSize, null, tableId, status, cts.Token, newestFirst: newestFirst);
            if (cts.IsCancellationRequested || IsDisposed) return;

            currentReservations = page.Items.ToArray();
            currentPage = page.PageNumber;
            totalPages = Math.Max(1, page.TotalPages);
            totalCount = page.TotalCount;
            initialized = true;
            if (grid.Parent is { } h) SigerSkeletonOverlay.ToggleOverlay(h, grid, gridSkeleton, false);
            uncertainReceptionId = null;
            reconcileButton.Visible = false;

            BindGrid(preferredId);
            if (selectedReservation is not null)
                await LoadLinkedOrderCoreAsync(selectedReservation, cts.Token);
            else
                UpdateDetailPanel();
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            if (!IsDisposed && !initialized && grid.Parent is { } h) SigerSkeletonOverlay.ToggleOverlay(h, grid, gridSkeleton, false);
        }
        catch (ApiException ex)
        {
            if (!cts.IsCancellationRequested && !IsDisposed)
            {
                if (!initialized && grid.Parent is { } h) SigerSkeletonOverlay.ToggleOverlay(h, grid, gridSkeleton, false);
                feedback.ShowMessage(ex.Message, SigerBannerTone.Error);
            }
        }
        finally
        {
            pendingOperation = null;
            if (!IsDisposed) SetBusy(false);
        }
    }

    private async Task SelectReservationAsync(ReservationDto res)
    {
        selectedReservation = res;
        selectedReservationOrder = null;
        UpdateDetailPanel();

        if (pendingOperation is not null) return;
        Form1.CancelOperationalRead(this);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Form1.GetModuleReadToken(this));
        pendingOperation = cts;
        UpdatePager();
        try
        {
            await LoadLinkedOrderCoreAsync(res, cts.Token);
        }
        catch { }
        finally
        {
            pendingOperation = null;
            if (!IsDisposed) UpdatePager();
        }
    }

    private async Task LoadLinkedOrderCoreAsync(ReservationDto res, CancellationToken token)
    {
        var linked = await reservations.TryGetPreOrderAsync(res.Id, token);
        if (token.IsCancellationRequested || IsDisposed || selectedReservation?.Id != res.Id) return;
        selectedReservationOrder = linked;
        UpdateDetailPanel();
    }

    private async Task ReceiveSelectedAsync(bool activatePreOrder)
    {
        if (pendingOperation is not null || selectedReservation is not { } res) return;
        Form1.CancelOperationalRead(this);
        using var cts = new CancellationTokenSource();
        pendingOperation = cts;
        SetBusy(true);
        feedback.Clear();

        try
        {
            if (activatePreOrder)
            {
                var order = await reservations.ActivatePreOrderAsync(res.Id, cts.Token);
                if (cts.IsCancellationRequested || IsDisposed) return;
                selectedReservationOrder = order;
                feedback.ShowMessage($"Reserva #{res.Id} recibida y preorden #{order.Id} enviada a cocina.", SigerBannerTone.Success);
            }
            else
            {
                await reservations.ReceiveAsync(res.Id, cts.Token);
                if (cts.IsCancellationRequested || IsDisposed) return;
                feedback.ShowMessage($"Cliente de reserva #{res.Id} recibido en mesa.", SigerBannerTone.Success);
            }

            uncertainReceptionId = null;
            reconcileButton.Visible = false;
            pendingOperation = null;
            await LoadReservationsAsync(currentPage, res.Id);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested) { }
        catch (ApiException ex)
        {
            if (cts.IsCancellationRequested || IsDisposed) return;
            if (ex.StatusCode is null)
            {
                uncertainReceptionId = res.Id;
                reconcileButton.Visible = true;
                feedback.ShowMessage("No se confirmó la recepción por red. Pulsa «Verificar recepción en servidor».", SigerBannerTone.Warning);
            }
            else
            {
                feedback.ShowMessage(ex.Message, SigerBannerTone.Error);
            }
        }
        finally
        {
            pendingOperation = null;
            if (!IsDisposed) SetBusy(false);
        }
    }

    private async Task CancelSelectedReservationAsync()
    {
        if (pendingOperation is not null || selectedReservation is not { } res) return;
        var confirm = MessageBox.Show($"¿Cancelar la reservación #{res.Id}?", "Confirmar cancelación", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
        if (confirm != DialogResult.Yes) return;

        Form1.CancelOperationalRead(this);
        using var cts = new CancellationTokenSource();
        pendingOperation = cts;
        SetBusy(true);
        feedback.Clear();
        try
        {
            await reservations.ChangeStatusAsync(res.Id, ReservationStatus.Cancelled, cts.Token);
            if (cts.IsCancellationRequested || IsDisposed) return;
            pendingOperation = null;
            await LoadReservationsAsync(currentPage, res.Id);
            feedback.ShowMessage($"Reservación #{res.Id} cancelada.", SigerBannerTone.Info);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested) { }
        catch (ApiException ex)
        {
            if (!cts.IsCancellationRequested && !IsDisposed)
                feedback.ShowMessage(ex.Message, SigerBannerTone.Error);
        }
        finally
        {
            pendingOperation = null;
            if (!IsDisposed) SetBusy(false);
        }
    }

    private async Task OpenReservationDialogAsync(ReservationDto? existing)
    {
        var isCreate = existing is null;
        using var dialog = new SigerDialog(isCreate ? "Nueva reservación" : $"Editar reserva #{existing!.Id}", 460, 400);

        var tableSelect = new SigerSelect { Dock = DockStyle.Top, AccessibleName = "Mesa" };
        var tItems = new List<object>();
        var tIdx = 0;
        for (var i = 0; i < loadedTables.Count; i++)
        {
            tItems.Add(new TableItem(loadedTables[i], $"Mesa {loadedTables[i].Number:00} ({loadedTables[i].Capacity} pers.)"));
            if (existing is not null && loadedTables[i].Id == existing.TableId) tIdx = i;
        }
        tableSelect.SetItems(tItems, tItems.Count > 0 ? tIdx : -1);

        var dtPicker = new SigerDatePicker
        {
            ShowTime = true,
            Value = existing?.ReservationDateTime.ToLocalTime().DateTime ?? DateTime.Now.Date.AddDays(1).AddHours(13),
            Dock = DockStyle.Top,
            AccessibleName = "Fecha y hora"
        };
        var people = new SigerNumberInput { Minimum = 1, Maximum = 50, Value = existing?.NumberOfPeople ?? 2, Dock = DockStyle.Top, AccessibleName = "Personas" };
        var notes = new SigerTextBox { MaxLength = 300, PlaceholderText = "Notas (opcional)", Text = existing?.Notes ?? "", Height = 38, MinimumSize = new Size(100, 38) };

        var stack = DesktopTheme.Stack();
        stack.Dock = DockStyle.Top;
        stack.BackColor = ThemeColors.Surface;
        stack.Controls.Add(Field("Mesa", tableSelect, 10));
        stack.Controls.Add(Field("Fecha y hora", dtPicker, 10));
        stack.Controls.Add(Field("Personas", people, 10));
        stack.Controls.Add(Field("Notas (opcional)", notes, 4));
        dialog.SetBody(stack);

        var cancelBtn = new SigerButton("Cancelar", SigerButtonVariant.Secondary) { DialogResult = DialogResult.Cancel };
        var saveBtn = new SigerButton(isCreate ? "Crear reserva" : "Guardar cambios", SigerButtonVariant.Primary);
        dialog.AddFooterButton(saveBtn);
        dialog.AddFooterButton(cancelBtn);
        dialog.CancelButton = cancelBtn;

        saveBtn.Click += async (_, _) =>
        {
            if (tableSelect.SelectedItem is not TableItem chosenTable) return;
            saveBtn.Enabled = false;
            saveBtn.IsLoading = true;
            try
            {
                var dtUtc = new DateTimeOffset(dtPicker.Value, DateTimeOffset.Now.Offset).ToUniversalTime();
                if (isCreate)
                {
                    await reservations.CreateAsync(new CreateReservationRequestDto
                    {
                        UserId = currentActorUserId,
                        TableId = chosenTable.Table.Id,
                        ReservationDateTime = dtUtc,
                        NumberOfPeople = (int)people.Value,
                        Notes = string.IsNullOrWhiteSpace(notes.Text) ? null : notes.Text.Trim()
                    }, CancellationToken.None);
                }
                else
                {
                    await reservations.UpdateAsync(existing!.Id, new UpdateReservationRequestDto
                    {
                        TableId = chosenTable.Table.Id,
                        ReservationDateTime = dtUtc,
                        NumberOfPeople = (int)people.Value,
                        Notes = string.IsNullOrWhiteSpace(notes.Text) ? null : notes.Text.Trim()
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
            await LoadReservationsAsync(currentPage, existing?.Id);
            feedback.ShowMessage("Reservación guardada correctamente.", SigerBannerTone.Success);
        }
    }

    private void UpdateDetailPanel()
    {
        preorderGrid.Rows.Clear();
        if (selectedReservation is null)
        {
            detailTitleLabel.Text = "Selecciona una reservación";
            detailMetaLabel.Text = "";
            detailContactLabel.Text = "";
            preorderTitleLabel.Visible = preorderGrid.Visible = false;
            receiveAndActivateButton.Visible = receiveOnlyButton.Visible = openInOrdersButton.Visible = editReservationButton.Visible = cancelReservationButton.Visible = false;
            return;
        }

        var tableLabel = selectedReservation.TableNumber.HasValue ? $"Mesa {selectedReservation.TableNumber.Value:00}" : $"Mesa {selectedReservation.TableId}";
        detailTitleLabel.Text = $"Reserva #{selectedReservation.Id} · {tableLabel}";
        detailMetaLabel.Text = $"{ReservationApiService.FormatStatus(selectedReservation.Status)} · {DesktopFormat.DateTimeShort(selectedReservation.ReservationDateTime)} · {selectedReservation.NumberOfPeople} pers.";
        detailContactLabel.Text = !string.IsNullOrWhiteSpace(selectedReservation.ContactName)
            ? $"{selectedReservation.ContactName} · {selectedReservation.ContactPhone ?? "Sin teléfono"}"
            : "Reserva interna";

        var hasPreOrder = selectedReservationOrder is { Status: OrderStatus.PreOrdered };
        preorderTitleLabel.Visible = preorderGrid.Visible = selectedReservationOrder is not null;
        if (selectedReservationOrder is not null)
        {
            preorderTitleLabel.Text = hasPreOrder
                ? $"Preorden #{selectedReservationOrder.Id} ({DesktopFormat.Money(selectedReservationOrder.Total)})"
                : $"Orden vinculada #{selectedReservationOrder.Id} ({OrderApiService.FormatStatus(selectedReservationOrder.Status)})";
            foreach (var d in selectedReservationOrder.Details)
                preorderGrid.Rows.Add(d.Quantity, d.ProductName, DesktopFormat.Money(d.Subtotal));
        }

        var canReceive = selectedReservation.Status is ReservationStatus.Pending or ReservationStatus.Confirmed;
        receiveAndActivateButton.Visible = canReceive && hasPreOrder;
        receiveOnlyButton.Visible = canReceive && !hasPreOrder;
        openInOrdersButton.Visible = selectedReservation.Status == ReservationStatus.Completed || selectedReservationOrder is { Status: not OrderStatus.PreOrdered };
        editReservationButton.Visible = canReceive;
        cancelReservationButton.Visible = canReceive;
    }

    private void BindTableFilter()
    {
        suppressFilterReload = true;
        try
        {
            var items = new List<object> { new TableFilterItem(null, "Todas las mesas") };
            foreach (var t in loadedTables)
                items.Add(new TableFilterItem(t.Id, $"Mesa {t.Number:00}"));
            tableFilterSelect.SetItems(items, 0);
        }
        finally
        {
            suppressFilterReload = false;
        }
    }

    private void BindGrid(long? preferredId)
    {
        suppressSelectionChanged = true;
        try
        {
            grid.Rows.Clear();
            var sel = -1;
            for (var i = 0; i < currentReservations.Count; i++)
            {
                var r = currentReservations[i];
                var tableText = r.TableNumber.HasValue ? $"Mesa {r.TableNumber.Value:00}" : $"Mesa {r.TableId}";
                var guest = !string.IsNullOrWhiteSpace(r.ContactName) ? r.ContactName : "Interna";
                var idx = grid.Rows.Add($"#{r.Id}", DesktopFormat.DateTimeShort(r.ReservationDateTime), tableText, r.NumberOfPeople, ReservationApiService.FormatStatus(r.Status), guest);
                grid.Rows[idx].Tag = r;
                if (preferredId.HasValue && r.Id == preferredId.Value) sel = idx;
            }
            if (sel >= 0) { grid.Rows[sel].Selected = true; selectedReservation = currentReservations[sel]; }
            else if (currentReservations.Count > 0) { grid.Rows[0].Selected = true; selectedReservation = currentReservations[0]; }
            else selectedReservation = null;
        }
        finally
        {
            suppressSelectionChanged = false;
        }

        pageStatusLabel.Text = $"Página {currentPage} de {totalPages} · {totalCount} reservas";
        UpdatePager();
    }

    private void UpdatePager()
    {
        prevPageButton.Enabled = pendingOperation is null && currentPage > 1;
        nextPageButton.Enabled = pendingOperation is null && currentPage < totalPages;
    }

    private Control BuildToolbar()
    {
        var bar = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, RowCount = 1, AutoSize = true, BackColor = ThemeColors.Canvas, Margin = new Padding(0, 0, 0, 12) };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var left = new FlowLayoutPanel { AutoSize = true, WrapContents = true, BackColor = ThemeColors.Canvas };
        statusFilterSelect.Margin = new Padding(0, 0, 10, 4);
        tableFilterSelect.Margin = new Padding(0, 0, 10, 4);
        refreshButton.Margin = new Padding(0, 0, 8, 4);
        left.Controls.Add(statusFilterSelect);
        left.Controls.Add(tableFilterSelect);
        left.Controls.Add(refreshButton);

        bar.Controls.Add(left, 0, 0);
        bar.Controls.Add(newButton, 1, 0);
        return bar;
    }

    private Control BuildSplitLayout()
    {
        var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = ThemeColors.Canvas, Margin = Padding.Empty };
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
        split.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var listCard = new SigerCard { Dock = DockStyle.Fill, CornerRadius = ThemeMetrics.RadiusMd, Padding = new Padding(14), Margin = new Padding(0, 0, 14, 0) };
        var listLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = ThemeColors.Surface, Margin = Padding.Empty };
        listLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        listLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        listLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        DesktopTheme.ConfigureFillGrid(grid, "Listado de reservaciones");
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Id", HeaderText = "Reserva", FillWeight = 13 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Date", HeaderText = "Fecha y hora", FillWeight = 24 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Table", HeaderText = "Mesa", FillWeight = 14 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "People", HeaderText = "Pers.", FillWeight = 9 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Status", HeaderText = "Estado", FillWeight = 18 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Guest", HeaderText = "Cliente", FillWeight = 22 });
        listLayout.Controls.Add(grid, 0, 0);

        var pager = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, BackColor = ThemeColors.Surface, Margin = new Padding(0, 10, 0, 0) };
        prevPageButton.Margin = new Padding(0, 0, 6, 0);
        nextPageButton.Margin = new Padding(0, 0, 12, 0);
        pageStatusLabel.Margin = new Padding(0, 7, 0, 0);
        pager.Controls.Add(prevPageButton);
        pager.Controls.Add(nextPageButton);
        pager.Controls.Add(pageStatusLabel);
        listLayout.Controls.Add(pager, 0, 1);
        listCard.Controls.Add(listLayout);

        var detailCard = new SigerCard { Dock = DockStyle.Fill, CornerRadius = ThemeMetrics.RadiusMd, Padding = new Padding(18) };
        var dLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = ThemeColors.Surface, Margin = Padding.Empty };
        dLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        dLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        dLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        dLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var headStack = DesktopTheme.Stack();
        headStack.Dock = DockStyle.Top;
        headStack.BackColor = ThemeColors.Surface;
        headStack.Controls.Add(detailTitleLabel);
        detailMetaLabel.Margin = new Padding(0, 3, 0, 6);
        headStack.Controls.Add(detailMetaLabel);
        detailContactLabel.Margin = new Padding(0, 0, 0, 10);
        headStack.Controls.Add(detailContactLabel);
        preorderTitleLabel.Margin = new Padding(0, 0, 0, 6);
        headStack.Controls.Add(preorderTitleLabel);
        dLayout.Controls.Add(headStack, 0, 0);

        DesktopTheme.ConfigureFillGrid(preorderGrid, "Preorden vinculada");
        preorderGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Qty", HeaderText = "Cant.", FillWeight = 18 });
        preorderGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Product", HeaderText = "Producto", FillWeight = 54 });
        preorderGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Sub", HeaderText = "Subtotal", FillWeight = 28 });
        dLayout.Controls.Add(preorderGrid, 0, 1);

        var actStack = DesktopTheme.Stack();
        actStack.Dock = DockStyle.Bottom;
        actStack.BackColor = ThemeColors.Surface;
        receiveAndActivateButton.Dock = DockStyle.Top; receiveAndActivateButton.Margin = new Padding(0, 10, 0, 6);
        receiveOnlyButton.Dock = DockStyle.Top; receiveOnlyButton.Margin = new Padding(0, 10, 0, 6);
        openInOrdersButton.Dock = DockStyle.Top; openInOrdersButton.Margin = new Padding(0, 6, 0, 6);
        reconcileButton.Dock = DockStyle.Top; reconcileButton.Margin = new Padding(0, 6, 0, 6);
        actStack.Controls.Add(receiveAndActivateButton);
        actStack.Controls.Add(receiveOnlyButton);
        actStack.Controls.Add(openInOrdersButton);
        actStack.Controls.Add(reconcileButton);

        var secondary = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, BackColor = ThemeColors.Surface, Margin = new Padding(0, 6, 0, 0) };
        editReservationButton.Margin = new Padding(0, 0, 8, 0);
        secondary.Controls.Add(editReservationButton);
        secondary.Controls.Add(cancelReservationButton);
        actStack.Controls.Add(secondary);
        dLayout.Controls.Add(actStack, 0, 2);

        detailCard.Controls.Add(dLayout);

        split.Controls.Add(listCard, 0, 0);
        split.Controls.Add(detailCard, 1, 0);
        return split;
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
        statusFilterSelect.Enabled = tableFilterSelect.Enabled = refreshButton.Enabled = newButton.Enabled = grid.Enabled = !busy;
        receiveAndActivateButton.Enabled = receiveOnlyButton.Enabled = editReservationButton.Enabled = cancelReservationButton.Enabled = !busy;
        UpdatePager();
        UseWaitCursor = busy;
    }

    private sealed record StatusFilterItem(ReservationStatus? Status, string Label) { public override string ToString() => Label; }
    private sealed record TableFilterItem(long? TableId, string Label) { public override string ToString() => Label; }
    private sealed record TableItem(TableDto Table, string Label) { public override string ToString() => Label; }
}
