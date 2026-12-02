using System.Drawing.Drawing2D;
using SIGER.Application.DTOs.Orders;
using SIGER.Application.DTOs.Products;
using SIGER.Application.DTOs.Tables;
using SIGER.Desktop.Controls;
using SIGER.Desktop.DesignSystem;
using SIGER.Desktop.Helpers;
using SIGER.Desktop.Services;
using SIGER.Domain.Enums;

namespace SIGER.Desktop.Forms.Waiter;

/// <summary>
/// Gestión de Órdenes con experiencia POS de pantalla completa:
/// - Órdenes activas: tabla de altura dinámica + ticket de detalle con acciones rápidas.
/// - Nueva orden (POS): catálogo con scroll independiente + ticket de pedido anclado a la derecha.
/// </summary>
internal sealed class OrdersForm : UserControl
{
    private const int DefaultPageSize = 20;

    private readonly TableApiService tables;
    private readonly ProductApiService products;
    private readonly OrderApiService orders;

    private readonly SigerTabBar modeTabs = new();
    private readonly SigerBanner feedback = new();

    private readonly Panel activeOrdersPane = new() { Dock = DockStyle.Fill, BackColor = ThemeColors.Canvas };
    private readonly Panel newOrderPane = new() { Dock = DockStyle.Fill, BackColor = ThemeColors.Canvas, Visible = false };

    // --- Pestaña 1: Órdenes activas ---
    private readonly SigerSelect tableFilterSelect = new() { AccessibleName = "Filtrar por mesa", Width = 176, Height = 38 };
    private readonly SigerSelect statusFilterSelect = new() { AccessibleName = "Filtrar por estado", Width = 186, Height = 38 };
    private readonly SigerButton refreshOrdersButton = new("&Actualizar", SigerButtonVariant.Secondary) { LeadingIcon = SigerIcon.Refresh, Height = 38, MinimumSize = new Size(118, 38) };
    private readonly SigerButton goToNewOrderButton = new("Nueva orden", SigerButtonVariant.Primary) { LeadingIcon = SigerIcon.Plus, Height = 38, MinimumSize = new Size(138, 38) };
    private readonly DataGridView ordersGrid = new();
    private readonly SigerSkeletonOverlay ordersGridSkeleton = new(SigerSkeletonLayout.TableGrid, rowCount: 6);
    private readonly SigerButton prevPageButton = new("Anterior", SigerButtonVariant.Secondary) { ButtonSize = SigerButtonSize.Compact, MinimumSize = new Size(88, 32) };
    private readonly SigerButton nextPageButton = new("Siguiente", SigerButtonVariant.Secondary) { ButtonSize = SigerButtonSize.Compact, MinimumSize = new Size(88, 32) };
    private readonly Label pageStatusLabel = new() { Text = "Página 1 de 1", Font = ThemeTypography.Small, ForeColor = ThemeColors.Muted, AutoSize = true };

    private readonly Label detailTitleLabel = new() { Text = "Selecciona una orden", Font = ThemeTypography.SectionTitle, ForeColor = ThemeColors.Ink, AutoSize = true };
    private readonly Label detailMetaLabel = new() { Text = "", Font = ThemeTypography.Small, ForeColor = ThemeColors.Muted, AutoSize = true };
    private readonly Label detailTotalLabel = new() { Text = DesktopFormat.Money(0m), Font = ThemeTypography.KpiValue, ForeColor = ThemeColors.Ink, AutoSize = true };
    private readonly DataGridView detailItemsGrid = new();
    private readonly SigerButton markServedButton = new("Marcar servida", SigerButtonVariant.Positive) { LeadingIcon = SigerIcon.Check, Height = 36, MinimumSize = new Size(134, 36), Visible = false };
    private readonly SigerButton requestAccountButton = new("Solicitar cuenta", SigerButtonVariant.Primary) { Height = 36, MinimumSize = new Size(138, 36), Visible = false };
    private readonly SigerButton addProductToOrderButton = new("Agregar producto", SigerButtonVariant.Secondary) { LeadingIcon = SigerIcon.Plus, Height = 36, MinimumSize = new Size(152, 36), Visible = false };
    private readonly SigerButton cancelOrderButton = new("Cancelar orden", SigerButtonVariant.Danger) { Height = 36, MinimumSize = new Size(128, 36), Visible = false };

    // --- Pestaña 2: Nueva orden (POS) ---
    private readonly SigerTextBox productSearchInput = new()
    {
        AccessibleName = "Buscar producto",
        PlaceholderText = "Buscar plato o bebida…",
        LeadingIcon = SigerIcon.Search,
        Height = 38,
        MinimumSize = new Size(200, 38)
    };
    private readonly FlowLayoutPanel categoryBar = new()
    {
        Dock = DockStyle.Top,
        AutoSize = true,
        WrapContents = true,
        BackColor = ThemeColors.Canvas,
        Margin = new Padding(0, 0, 0, 8)
    };
    private readonly SigerScrollFlowPanel productCardsGrid = new()
    {
        MinCardWidth = 172,
        MaxCardWidth = 232,
        CardGap = 12
    };

    private readonly SigerToggle takeAwayToggle = new("Para llevar", false) { Font = ThemeTypography.Strong };
    private readonly SigerSelect newOrderTableSelect = new() { AccessibleName = "Mesa para la orden", Height = 38, PlaceholderText = "Selecciona una mesa" };
    private readonly Label reservationContextLabel = new() { Text = "", Font = ThemeTypography.Small, ForeColor = ThemeColors.Terracotta, AutoSize = true, Visible = false };
    private readonly SigerScrollPanel cartScrollHost = new()
    {
        Dock = DockStyle.Fill,
        BackColor = ThemeColors.Surface,
        Margin = new Padding(0, 6, 0, 6)
    };
    private readonly TableLayoutPanel cartListPanel = new()
    {
        Dock = DockStyle.Top,
        ColumnCount = 1,
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        BackColor = ThemeColors.Surface,
        Margin = Padding.Empty
    };
    private readonly Label cartEmptyLabel = new()
    {
        Text = "Toca un producto de la izquierda para agregarlo al pedido.",
        Font = ThemeTypography.Small,
        ForeColor = ThemeColors.Muted,
        AutoSize = true,
        MaximumSize = new Size(300, 0),
        Margin = new Padding(2, 14, 2, 14)
    };
    private readonly SigerTextBox newOrderNotes = new()
    {
        AccessibleName = "Notas de la orden",
        MaxLength = 300,
        PlaceholderText = "Notas para cocina (opcional)",
        Height = 38,
        MinimumSize = new Size(160, 38)
    };
    private readonly Label cartCountLabel = new() { Text = "0 artículos", Font = ThemeTypography.Small, ForeColor = ThemeColors.Muted, AutoSize = true };
    private readonly Label cartTotalLabel = new() { Text = DesktopFormat.Money(0m), Font = ThemeTypography.KpiValue, ForeColor = ThemeColors.Ink, AutoSize = true };
    private readonly SigerButton submitOrderButton = new("Enviar orden", SigerButtonVariant.Positive) { LeadingIcon = SigerIcon.Check, Height = 42, MinimumSize = new Size(124, 42) };
    private readonly SigerButton clearCartButton = new("Vaciar", SigerButtonVariant.Secondary) { Height = 42, MinimumSize = new Size(72, 42) };
    private readonly SigerButton verifyUncertainButton = new("Verificar órdenes recientes", SigerButtonVariant.Secondary) { Height = 36, Visible = false };

    private readonly List<DraftLine> draftItems = [];
    private readonly Dictionary<long, (ProductDto Product, SigerCard Card, SigerAsyncImageBox Thumb)> tileVisuals = [];
    private IReadOnlyList<TableDto> allTables = [];
    private IReadOnlyList<TableDto> availableTables = [];
    private IReadOnlyList<ProductDto> availableProducts = [];
    private IReadOnlyList<OrderDto> currentOrders = [];
    private OrderDto? selectedOrder;
    private string? activeCategoryFilter;
    private long? draftReservationId;
    private long? draftReservationTableId;
    private long? uncertainSubmissionTableId;
    private bool uncertainTakeAwaySubmission;
    private int currentPage = 1;
    private int totalPages = 1;
    private int totalOrdersCount;
    private bool initialized;
    private bool suppressOrdersSelection;
    private bool suppressFilterReload;
    private CancellationTokenSource? pendingOperation;
    private CancellationTokenSource? imageLoadCts;
    private bool searchPending;
    private readonly System.Windows.Forms.Timer searchDebounceTimer = new() { Interval = 160 };

    internal OrdersForm(TableApiService tables, ProductApiService products, OrderApiService orders)
    {
        this.tables = tables;
        this.products = products;
        this.orders = orders;

        Dock = DockStyle.Fill;
        BackColor = ThemeColors.Canvas;
        Font = ThemeTypography.Body;
        Margin = Padding.Empty;
        DoubleBuffered = true;

        PopulateStatusFilter();

        modeTabs.SetTabs("Órdenes activas", "Nueva orden (POS)");
        modeTabs.SelectedIndexChanged += (_, idx) =>
        {
            Form1.CancelOperationalRead(this);
            activeOrdersPane.Visible = idx == 0;
            newOrderPane.Visible = idx == 1;
            if (idx == 1 && !initialized && pendingOperation is not null) ShowPosSkeletons();
            ShimmerEngine.UpdateSurfaceVisibility();
        };

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = ThemeColors.Canvas,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        root.Controls.Add(modeTabs, 0, 0);

        feedback.Dock = DockStyle.Top;
        feedback.Margin = new Padding(0, 0, 0, 10);
        root.Controls.Add(feedback, 0, 1);

        BuildActiveOrdersPane();
        BuildNewOrderPane();

        var paneHost = new Panel { Dock = DockStyle.Fill, BackColor = ThemeColors.Canvas, Margin = Padding.Empty };
        paneHost.Controls.Add(activeOrdersPane);
        paneHost.Controls.Add(newOrderPane);
        root.Controls.Add(paneHost, 0, 2);
        Controls.Add(root);

        // Eventos pestaña 1
        refreshOrdersButton.Click += async (_, _) => await LoadWorkspaceAsync(null, GetSelectedTableFilterId(), selectedOrder?.Id);
        goToNewOrderButton.Click += (_, _) => modeTabs.SelectedIndex = 1;
        tableFilterSelect.SelectedIndexChanged += async (_, _) => { if (initialized && !suppressFilterReload) await LoadOrdersPageOnlyAsync(1, null); };
        statusFilterSelect.SelectedIndexChanged += async (_, _) => { if (initialized && !suppressFilterReload) await LoadOrdersPageOnlyAsync(1, null); };
        prevPageButton.Click += async (_, _) => { if (currentPage > 1) await LoadOrdersPageOnlyAsync(currentPage - 1, null); };
        nextPageButton.Click += async (_, _) => { if (currentPage < totalPages) await LoadOrdersPageOnlyAsync(currentPage + 1, null); };

        ordersGrid.SelectionChanged += (_, _) =>
        {
            if (suppressOrdersSelection) return;
            selectedOrder = ordersGrid.CurrentRow?.Tag as OrderDto;
            UpdateSelectedOrderPanel();
        };

        markServedButton.Click += async (_, _) => await RunOrderActionAsync(o => orders.ChangeStatusAsync(o.Id, OrderStatus.Served, o.Version, CancellationToken.None), "Orden marcada como servida.");
        requestAccountButton.Click += async (_, _) => await RunOrderActionAsync(o => orders.RequestAccountAsync(o.Id, o.Version, true, CancellationToken.None), "Cuenta solicitada para caja.");
        cancelOrderButton.Click += async (_, _) => await CancelSelectedOrderAsync();
        addProductToOrderButton.Click += async (_, _) => await ShowAddProductDialogAsync();

        // Eventos pestaña 2 (POS)
        searchDebounceTimer.Tick += (_, _) =>
        {
            searchDebounceTimer.Stop();
            if (!Visible || IsDisposed) return;
            searchPending = false;
            if (initialized) RenderProductCards();
        };
        productSearchInput.TextChanged += (_, _) =>
        {
            searchPending = true;
            searchDebounceTimer.Stop();
            if (Visible) searchDebounceTimer.Start();
        };
        takeAwayToggle.CheckedChanged += (_, _) =>
        {
            if (takeAwayToggle.Checked) ClearReservationContext();
            newOrderTableSelect.Enabled = !takeAwayToggle.Checked && !draftReservationId.HasValue && pendingOperation is null;
        };
        clearCartButton.Click += (_, _) =>
        {
            var affected = draftItems.Select(d => d.Product.Id).ToArray();
            draftItems.Clear();
            newOrderNotes.Clear();
            RenderCart();
            foreach (var id in affected) RefreshTileBadge(id);
        };
        submitOrderButton.Click += async (_, _) => await SubmitNewOrderAsync();
        verifyUncertainButton.Click += async (_, _) => await VerifyUncertainSubmissionAsync();

        RenderCart();
        UpdateSelectedOrderPanel();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (!Visible)
            searchDebounceTimer?.Stop();
        else if (searchPending)
            searchDebounceTimer.Start();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            searchDebounceTimer.Stop();
            searchDebounceTimer.Dispose();
            imageLoadCts?.Cancel();
            imageLoadCts?.Dispose();
            imageLoadCts = null;
            pendingOperation?.Cancel();
            pendingOperation?.Dispose();
        }
        base.Dispose(disposing);
    }

    internal async Task EnsureLoadedAsync()
    {
        if (!initialized)
            await LoadWorkspaceAsync(null, null, null);
        else if (modeTabs.SelectedIndex == 0)
            await LoadOrdersPageOnlyAsync(currentPage, selectedOrder?.Id);
    }

    internal async Task SynchronizeAsync(CancellationToken token)
    {
        if (pendingOperation is not null) return;
        if (!initialized)
        {
            await LoadWorkspaceAsync(null, GetSelectedTableFilterId(), selectedOrder?.Id, token);
            return;
        }

        if (modeTabs.SelectedIndex == 0)
        {
            await LoadOrdersPageCoreAsync(currentPage, selectedOrder?.Id, token, forceRender: false);
            return;
        }

        var tablesTask = LoadDraftTablesAsync(token);
        var productsTask = products.GetAvailableAsync(null, token);
        await Task.WhenAll(tablesTask, productsTask);
        if (token.IsCancellationRequested || IsDisposed || modeTabs.SelectedIndex != 1) return;
        var nextTables = tablesTask.Result.OrderBy(t => t.Number).ToArray();
        if (!TableApiService.SameTables(availableTables, nextTables))
        {
            var selected = (newOrderTableSelect.SelectedItem as TableItem)?.Table;
            availableTables = nextTables;
            BindDraftTables(selected?.Id, selected);
        }

        var nextProducts = productsTask.Result.OrderBy(p => p.CategoryName).ThenBy(p => p.Name).ToArray();
        if (availableProducts.Select(p => (p.Id, p.Version, p.Price, p.Name, p.CategoryName, p.ImageUrl))
            .SequenceEqual(nextProducts.Select(p => (p.Id, p.Version, p.Price, p.Name, p.CategoryName, p.ImageUrl)))) return;
        availableProducts = nextProducts;
        BuildCategoryButtons();
        RenderProductCards(resetScroll: false);
    }

    internal async Task PrepareNewOrderForTableAsync(TableDto table)
    {
        ClearReservationContext();
        takeAwayToggle.Checked = false;
        modeTabs.SelectedIndex = 1;
        await LoadWorkspaceAsync(table.Id, null, null);
    }

    internal async Task PrepareNewOrderForReservationAsync(long reservationId, long tableId, int? tableNumber)
    {
        draftReservationId = reservationId;
        draftReservationTableId = tableId;
        takeAwayToggle.Checked = false;
        reservationContextLabel.Text = tableNumber.HasValue
            ? $"Reserva #{reservationId}  ·  Mesa {tableNumber.Value:00}"
            : $"Reserva #{reservationId}";
        reservationContextLabel.Visible = true;
        modeTabs.SelectedIndex = 1;
        await LoadWorkspaceAsync(tableId, null, null);
    }

    internal async Task FilterByTableAsync(TableDto table)
    {
        modeTabs.SelectedIndex = 0;
        await LoadWorkspaceAsync(null, table.Id, null);
    }

    internal async Task OpenOrderAsync(long orderId, long? tableId)
    {
        modeTabs.SelectedIndex = 0;
        await LoadWorkspaceAsync(null, tableId, orderId);
    }

    private void ClearReservationContext()
    {
        draftReservationId = null;
        draftReservationTableId = null;
        reservationContextLabel.Visible = false;
    }

    private async Task LoadWorkspaceAsync(long? preferredTableId, long? filterTableId, long? selectOrderId,
        CancellationToken cancellationToken = default)
    {
        if (pendingOperation is not null) return;
        if (!cancellationToken.CanBeCanceled) Form1.CancelOperationalRead(this);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, Form1.GetModuleReadToken(this));
        pendingOperation = cts;
        SetBusy(true);
        feedback.Clear();
        if (!initialized)
        {
            if (ordersGrid.Parent is { } host)
                SigerSkeletonOverlay.ToggleOverlay(host, ordersGrid, ordersGridSkeleton, true);
            if (modeTabs.SelectedIndex == 1) ShowPosSkeletons();
        }

        try
        {
            var allTablesTask = tables.GetAllAsync(cts.Token);
            var availableTablesTask = LoadDraftTablesAsync(cts.Token);
            var availableProductsTask = products.GetAvailableAsync(null, cts.Token);
            await Task.WhenAll(allTablesTask, availableTablesTask, availableProductsTask);
            if (cts.IsCancellationRequested || IsDisposed) return;

            allTables = allTablesTask.Result;
            availableTables = availableTablesTask.Result.OrderBy(t => t.Number).ToArray();
            availableProducts = availableProductsTask.Result.OrderBy(p => p.CategoryName).ThenBy(p => p.Name).ToArray();

            BindTableSelects(preferredTableId, filterTableId);
            BuildCategoryButtons();
            RenderProductCards();

            await LoadOrdersPageCoreAsync(1, selectOrderId, cts.Token);
            if (cts.IsCancellationRequested || IsDisposed) return;
            initialized = true;
            if (ordersGrid.Parent is { } h)
                SigerSkeletonOverlay.ToggleOverlay(h, ordersGrid, ordersGridSkeleton, false);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            if (!IsDisposed && !initialized) HideInitialSkeletons();
        }
        catch (ApiException error) when (!cancellationToken.CanBeCanceled)
        {
            if (!cts.IsCancellationRequested && !IsDisposed)
            {
                if (!initialized) HideInitialSkeletons();
                feedback.ShowMessage(error.Message, SigerBannerTone.Error);
            }
        }
        finally
        {
            pendingOperation = null;
            if (!IsDisposed) SetBusy(false);
        }
    }

    private void ShowPosSkeletons()
    {
        if (IsDisposed || productCardsGrid.CardControls.Count > 0) return;
        var cardW = productCardsGrid.ComputeCardWidth();
        var cardH = ThemeMetrics.Scale(204, DeviceDpi);
        productCardsGrid.BeginUpdate();
        try
        {
            for (var i = 0; i < 8; i++)
                productCardsGrid.CardControls.Add(new ProductSkeletonCard(cardW, cardH, SigerCardSkeletonVariant.PosTile));
        }
        finally
        {
            productCardsGrid.EndUpdate(resetScroll: true);
        }
    }

    private void HideInitialSkeletons()
    {
        if (ordersGrid.Parent is { } h)
            SigerSkeletonOverlay.ToggleOverlay(h, ordersGrid, ordersGridSkeleton, false);
        productCardsGrid.BeginUpdate();
        try
        {
            RemovePosSkeletons();
        }
        finally
        {
            productCardsGrid.EndUpdate(resetScroll: false);
        }
    }

    private void RemovePosSkeletons()
    {
        foreach (var skeleton in productCardsGrid.CardControls.OfType<ProductSkeletonCard>().ToArray())
            skeleton.Dispose();
    }

    private async Task LoadOrdersPageOnlyAsync(int pageNumber, long? selectOrderId)
    {
        if (pendingOperation is not null) return;
        Form1.CancelOperationalRead(this);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Form1.GetModuleReadToken(this));
        pendingOperation = cts;
        SetBusy(true);
        feedback.Clear();

        try
        {
            await LoadOrdersPageCoreAsync(pageNumber, selectOrderId, cts.Token);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested) { }
        catch (ApiException error)
        {
            if (!cts.IsCancellationRequested && !IsDisposed)
                feedback.ShowMessage(error.Message, SigerBannerTone.Error);
        }
        finally
        {
            pendingOperation = null;
            if (!IsDisposed) SetBusy(false);
        }
    }

    private async Task LoadOrdersPageCoreAsync(int pageNumber, long? selectOrderId, CancellationToken token, bool forceRender = true)
    {
        var tableId = GetSelectedTableFilterId();
        var status = (statusFilterSelect.SelectedItem as StatusFilterItem)?.Status;
        var page = await orders.GetPagedAsync(new OrderQueryFilter(pageNumber, DefaultPageSize, tableId, status), token);
        if (token.IsCancellationRequested || IsDisposed) return;
        if (!forceRender && (modeTabs.SelectedIndex != 0 ||
            page.TotalCount == totalOrdersCount && OrderApiService.SameOrders(currentOrders, page.Items))) return;

        currentOrders = page.Items.ToArray();
        currentPage = page.PageNumber;
        totalPages = Math.Max(1, page.TotalPages);
        totalOrdersCount = page.TotalCount;

        BindOrdersGrid(selectOrderId);
    }

    private async Task<IReadOnlyCollection<TableDto>> LoadDraftTablesAsync(CancellationToken token)
    {
        if (draftReservationTableId is not { } receivedTableId)
            return await tables.GetAvailableAsync(token);

        var table = await tables.GetByIdAsync(receivedTableId, token);
        return [table];
    }

    private async Task SubmitNewOrderAsync()
    {
        if (pendingOperation is not null) return;
        if (draftItems.Count == 0)
        {
            feedback.ShowMessage("Agrega al menos un producto antes de enviar la orden.", SigerBannerTone.Warning);
            return;
        }

        var isTakeAway = takeAwayToggle.Checked;
        long? tableId = null;
        if (!isTakeAway)
        {
            if (newOrderTableSelect.SelectedItem is not TableItem selectedTable)
            {
                feedback.ShowMessage("Selecciona una mesa disponible o activa «Para llevar».", SigerBannerTone.Warning);
                return;
            }
            tableId = selectedTable.Table.Id;
            if (!availableTables.Any(table => table.Id == tableId))
            {
                feedback.ShowMessage("La mesa seleccionada ya no está disponible. Elige otra mesa para enviar la orden.", SigerBannerTone.Warning);
                return;
            }
        }

        if ((isTakeAway && uncertainTakeAwaySubmission) || (!isTakeAway && uncertainSubmissionTableId == tableId))
        {
            feedback.ShowMessage("El envío anterior quedó incierto. Pulsa «Verificar órdenes recientes» antes de reintentar.", SigerBannerTone.Warning);
            return;
        }

        Form1.CancelOperationalRead(this);
        using var cts = new CancellationTokenSource();
        pendingOperation = cts;
        SetBusy(true);
        feedback.Clear();

        try
        {
            var items = draftItems.Select(d => new CreateOrderDetailRequestDto
            {
                ProductId = d.Product.Id,
                Quantity = d.Quantity,
                Note = string.IsNullOrWhiteSpace(d.Note) ? null : d.Note.Trim()
            }).ToList();
            var notesText = string.IsNullOrWhiteSpace(newOrderNotes.Text) ? null : newOrderNotes.Text.Trim();

            var created = isTakeAway
                ? await orders.CreateTakeAwayOrderAsync(items, notesText, cts.Token)
                : await orders.CreateTableOrderAsync(tableId!.Value, items, notesText, draftReservationId, cts.Token);

            if (cts.IsCancellationRequested || IsDisposed) return;

            var affectedIds = draftItems.Select(d => d.Product.Id).ToArray();
            draftItems.Clear();
            newOrderNotes.Clear();
            ClearReservationContext();
            uncertainSubmissionTableId = null;
            uncertainTakeAwaySubmission = false;
            verifyUncertainButton.Visible = false;
            RenderCart();
            foreach (var id in affectedIds) RefreshTileBadge(id);

            modeTabs.SelectedIndex = 0;
            await LoadOrdersPageCoreAsync(1, created.Id, cts.Token);
            feedback.ShowMessage($"Orden #{created.Id} enviada a cocina.", SigerBannerTone.Success);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested) { }
        catch (ApiException error)
        {
            if (cts.IsCancellationRequested || IsDisposed) return;
            if (error.StatusCode is null)
            {
                uncertainTakeAwaySubmission = isTakeAway;
                uncertainSubmissionTableId = tableId;
                verifyUncertainButton.Visible = true;
                feedback.ShowMessage("No se recibió confirmación del servidor. Verifica las órdenes recientes antes de reenviar.", SigerBannerTone.Warning);
            }
            else
            {
                feedback.ShowMessage(error.Message, SigerBannerTone.Error);
            }
        }
        finally
        {
            pendingOperation = null;
            if (!IsDisposed) SetBusy(false);
        }
    }

    private async Task VerifyUncertainSubmissionAsync()
    {
        uncertainSubmissionTableId = null;
        uncertainTakeAwaySubmission = false;
        verifyUncertainButton.Visible = false;
        modeTabs.SelectedIndex = 0;
        await LoadOrdersPageOnlyAsync(1, null);
    }

    private async Task RunOrderActionAsync(Func<OrderDto, Task<OrderDto>> action, string successMessage)
    {
        if (pendingOperation is not null || selectedOrder is not { } current) return;
        Form1.CancelOperationalRead(this);
        using var cts = new CancellationTokenSource();
        pendingOperation = cts;
        SetBusy(true);
        feedback.Clear();

        try
        {
            var updated = await action(current);
            if (cts.IsCancellationRequested || IsDisposed) return;
            await LoadOrdersPageCoreAsync(currentPage, updated.Id, cts.Token);
            feedback.ShowMessage(successMessage, SigerBannerTone.Success);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested) { }
        catch (ApiException error)
        {
            if (!cts.IsCancellationRequested && !IsDisposed)
                feedback.ShowMessage(error.Message, SigerBannerTone.Error);
        }
        finally
        {
            pendingOperation = null;
            if (!IsDisposed) SetBusy(false);
        }
    }

    private async Task CancelSelectedOrderAsync()
    {
        if (pendingOperation is not null || selectedOrder is not { } current) return;
        var confirm = MessageBox.Show(
            $"¿Seguro que deseas cancelar la orden #{current.Id}?",
            "Confirmar cancelación",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning);
        if (confirm != DialogResult.Yes) return;

        await RunOrderActionAsync(o => orders.ChangeStatusAsync(o.Id, OrderStatus.Cancelled, o.Version, CancellationToken.None), $"Orden #{current.Id} cancelada.");
    }

    private async Task ShowAddProductDialogAsync()
    {
        if (pendingOperation is not null || selectedOrder is not { } current) return;
        if (availableProducts.Count == 0) return;

        using var dialog = new SigerDialog($"Agregar producto — Orden #{current.Id}", 460, 350);
        var stack = DesktopTheme.Stack();
        stack.Dock = DockStyle.Top;
        stack.BackColor = ThemeColors.Surface;

        var prodSelect = new SigerSelect { Dock = DockStyle.Top, AccessibleName = "Producto" };
        var prodItems = availableProducts.Select(p => (object)new ProductComboItem(p, $"{p.Name}  —  {DesktopFormat.Money(p.Price)}")).ToList();
        prodSelect.SetItems(prodItems, prodItems.Count > 0 ? 0 : -1);

        var qtyInput = new SigerNumberInput { Minimum = 1, Maximum = 50, Value = 1, Width = 140, AccessibleName = "Cantidad" };
        var noteInput = new SigerTextBox { PlaceholderText = "Nota opcional", Height = 38, MinimumSize = new Size(160, 38), Dock = DockStyle.Top };

        stack.Controls.Add(new Label { Text = "Producto", Font = ThemeTypography.Small, ForeColor = ThemeColors.InkSoft, AutoSize = true, Margin = new Padding(0, 0, 0, 4) });
        stack.Controls.Add(prodSelect);
        stack.Controls.Add(new Label { Text = "Cantidad", Font = ThemeTypography.Small, ForeColor = ThemeColors.InkSoft, AutoSize = true, Margin = new Padding(0, 12, 0, 4) });
        stack.Controls.Add(qtyInput);
        stack.Controls.Add(new Label { Text = "Nota (opcional)", Font = ThemeTypography.Small, ForeColor = ThemeColors.InkSoft, AutoSize = true, Margin = new Padding(0, 12, 0, 4) });
        stack.Controls.Add(noteInput);

        dialog.SetBody(stack);

        var cancelBtn = new SigerButton("Cancelar", SigerButtonVariant.Secondary) { DialogResult = DialogResult.Cancel };
        var addBtn = new SigerButton("Agregar", SigerButtonVariant.Primary);
        dialog.AddFooterButton(addBtn);
        dialog.AddFooterButton(cancelBtn);
        dialog.CancelButton = cancelBtn;

        addBtn.Click += async (_, _) =>
        {
            if (prodSelect.SelectedItem is not ProductComboItem chosen) return;
            addBtn.Enabled = false;
            try
            {
                var updated = await orders.AddItemAsync(
                    current.Id,
                    chosen.Product.Id,
                    (int)qtyInput.Value,
                    string.IsNullOrWhiteSpace(noteInput.Text) ? null : noteInput.Text.Trim(),
                    CancellationToken.None);
                dialog.DialogResult = DialogResult.OK;
                dialog.Close();
                await LoadOrdersPageOnlyAsync(currentPage, updated.Id);
                feedback.ShowMessage($"Producto agregado a la orden #{current.Id}.", SigerBannerTone.Success);
            }
            catch (ApiException ex)
            {
                dialog.Banner.ShowMessage(ex.Message, SigerBannerTone.Error);
                addBtn.Enabled = true;
            }
        };

        dialog.ShowDialog(FindForm());
    }

    private void PopulateStatusFilter()
    {
        suppressFilterReload = true;
        try
        {
            var items = new List<object> { new StatusFilterItem(null, "Todos los estados") };
            foreach (var st in Enum.GetValues<OrderStatus>())
                items.Add(new StatusFilterItem(st, OrderApiService.FormatStatus(st)));
            statusFilterSelect.SetItems(items, 0);
        }
        finally
        {
            suppressFilterReload = false;
        }
    }

    private void BindTableSelects(long? preferredDraftTableId, long? filterTableId)
    {
        suppressFilterReload = true;
        try
        {
            BindDraftTables(preferredDraftTableId);

            var filterItemsList = new List<object> { new TableFilterItem(null, "Todas las mesas") };
            var filterIdx = 0;
            for (var i = 0; i < allTables.Count; i++)
            {
                var t = allTables[i];
                filterItemsList.Add(new TableFilterItem(t.Id, $"Mesa {t.Number:00}"));
                if (filterTableId.HasValue && t.Id == filterTableId.Value) filterIdx = i + 1;
            }
            tableFilterSelect.SetItems(filterItemsList, filterIdx);
        }
        finally
        {
            suppressFilterReload = false;
        }
    }

    private void BindDraftTables(long? preferredId, TableDto? previous = null)
    {
        var items = availableTables.Select(t => new TableItem(t, $"Mesa {t.Number:00} ({t.Capacity} pers.)")).ToList();
        var selected = items.FindIndex(item => item.Table.Id == preferredId);
        if (selected < 0 && previous is not null)
        {
            selected = items.Count;
            items.Add(new TableItem(previous, $"Mesa {previous.Number:00} (no disponible)"));
        }
        newOrderTableSelect.SetItems(items, selected >= 0 ? selected : items.Count > 0 ? 0 : -1);
    }

    private long? GetSelectedTableFilterId() =>
        (tableFilterSelect.SelectedItem as TableFilterItem)?.TableId;

    private void BuildCategoryButtons()
    {
        categoryBar.SuspendLayout();
        try
        {
            while (categoryBar.Controls.Count > 0)
                categoryBar.Controls[categoryBar.Controls.Count - 1].Dispose();

            var categories = availableProducts
                .Select(p => p.CategoryName)
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(c => c)
                .ToArray();

            AddCategoryPill("Todas", null);
            foreach (var cat in categories)
                AddCategoryPill(cat, cat);
        }
        finally
        {
            categoryBar.ResumeLayout(true);
        }
    }

    private void AddCategoryPill(string label, string? categoryKey)
    {
        var isSelected = string.Equals(activeCategoryFilter, categoryKey, StringComparison.OrdinalIgnoreCase);
        var btn = new SigerButton(label, isSelected ? SigerButtonVariant.Primary : SigerButtonVariant.Secondary)
        {
            ButtonSize = SigerButtonSize.Compact,
            MinimumSize = new Size(64, 32),
            Margin = new Padding(0, 0, 6, 6)
        };
        btn.Click += (_, _) =>
        {
            activeCategoryFilter = categoryKey;
            BuildCategoryButtons();
            RenderProductCards();
        };
        categoryBar.Controls.Add(btn);
    }

    private void RenderProductCards(bool resetScroll = true)
    {
        var loadToken = (imageLoadCts ??= new CancellationTokenSource()).Token;
        var cardWidth = productCardsGrid.ComputeCardWidth();
        var query = productSearchInput.Text.Trim();
        var filtered = availableProducts.Where(p =>
            (activeCategoryFilter is null || string.Equals(p.CategoryName, activeCategoryFilter, StringComparison.OrdinalIgnoreCase)) &&
            (query.Length == 0 || p.Name.Contains(query, StringComparison.OrdinalIgnoreCase))).ToArray();
        var visible = filtered.ToDictionary(product => product.Id);

        productCardsGrid.BeginUpdate();
        try
        {
            RemovePosSkeletons();
            foreach (var (id, old) in tileVisuals.ToArray())
            {
                if (visible.TryGetValue(id, out var next) &&
                    (old.Product.Version, old.Product.Name, old.Product.Price, old.Product.ImageUrl) ==
                    (next.Version, next.Name, next.Price, next.ImageUrl)) continue;
                tileVisuals.Remove(id);
                old.Card.Dispose();
            }
            for (var i = 0; i < filtered.Length; i++)
            {
                var product = filtered[i];
                if (!tileVisuals.ContainsKey(product.Id))
                {
                    var tile = BuildProductTile(product, loadToken);
                    tile.Width = cardWidth;
                    productCardsGrid.CardControls.Add(tile);
                }
                var card = tileVisuals[product.Id].Card;
                if (productCardsGrid.CardControls.GetChildIndex(card) != i)
                    productCardsGrid.CardControls.SetChildIndex(card, i);
            }
        }
        finally
        {
            productCardsGrid.EndUpdate(resetScroll);
        }
    }

    private void RefreshTileBadge(long productId)
    {
        if (!tileVisuals.TryGetValue(productId, out var pair)) return;
        if (pair.Card.IsDisposed || pair.Thumb.IsDisposed) return;
        var qty = draftItems.FirstOrDefault(d => d.Product.Id == productId)?.Quantity ?? 0;
        pair.Card.BorderColor = qty > 0 ? ThemeColors.Espresso : ThemeColors.Line;
        if (qty > 0)
            pair.Thumb.SetBadge($"×{qty}", ThemeColors.Espresso, ThemeColors.Surface);
        else
            pair.Thumb.ClearBadge();
    }

    private Control BuildProductTile(ProductDto product, CancellationToken loadToken)
    {
        var initialQty = draftItems.FirstOrDefault(d => d.Product.Id == product.Id)?.Quantity ?? 0;
        var card = new SigerCard
        {
            Width = 188,
            Height = ThemeMetrics.Scale(204, DeviceDpi),
            CornerRadius = ThemeMetrics.RadiusMd,
            Interactive = true,
            BorderColor = initialQty > 0 ? ThemeColors.Espresso : ThemeColors.Line,
            Padding = new Padding(1, 1, 1, 10),
            Margin = new Padding(0, 0, 12, 12),
            Cursor = Cursors.Hand
        };

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = ThemeColors.Surface,
            Margin = Padding.Empty
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, ThemeMetrics.Scale(114, DeviceDpi)));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, ThemeMetrics.Scale(24, DeviceDpi)));

        var thumb = new SigerAsyncImageBox
        {
            Dock = DockStyle.Fill,
            TopCornerRadius = ThemeMetrics.RadiusMd - 1,
            Cursor = Cursors.Hand,
            Margin = new Padding(0, 0, 0, 8)
        };
        if (initialQty > 0)
            thumb.SetBadge($"×{initialQty}", ThemeColors.Espresso, ThemeColors.Surface);
        thumb.SetImageUrl(product.ImageUrl, ProductImageLoader.CatalogThumbSize, loadToken);

        tileVisuals[product.Id] = (product, card, thumb);

        var nameLbl = new Label
        {
            Text = product.Name,
            Font = ThemeTypography.Strong,
            ForeColor = ThemeColors.Ink,
            AutoSize = false,
            AutoEllipsis = true,
            Dock = DockStyle.Fill,
            Margin = new Padding(10, 0, 10, 0),
            Cursor = Cursors.Hand
        };

        var priceLbl = new Label
        {
            Text = DesktopFormat.Money(product.Price),
            Font = ThemeTypography.Strong,
            ForeColor = ThemeColors.Terracotta,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(10, 0, 10, 0),
            Cursor = Cursors.Hand
        };

        void OnAdd(object? _, EventArgs __) => AddProductToDraft(product);
        void OnEnter(object? _, EventArgs __) => card.SetHoverState(true);
        void OnLeave(object? _, EventArgs __)
        {
            if (!card.IsDisposed && !card.ClientRectangle.Contains(card.PointToClient(Cursor.Position)))
                card.SetHoverState(false);
        }

        card.Click += OnAdd;
        thumb.Click += OnAdd; thumb.MouseEnter += OnEnter; thumb.MouseLeave += OnLeave;
        nameLbl.Click += OnAdd; nameLbl.MouseEnter += OnEnter; nameLbl.MouseLeave += OnLeave;
        priceLbl.Click += OnAdd; priceLbl.MouseEnter += OnEnter; priceLbl.MouseLeave += OnLeave;

        layout.Controls.Add(thumb, 0, 0);
        layout.Controls.Add(nameLbl, 0, 1);
        layout.Controls.Add(priceLbl, 0, 2);
        card.Controls.Add(layout);
        return card;
    }

    private void AddProductToDraft(ProductDto product)
    {
        var existing = draftItems.FirstOrDefault(d => d.Product.Id == product.Id);
        if (existing is not null)
            existing.Quantity++;
        else
            draftItems.Add(new DraftLine(product, 1, ""));
        RenderCart();
        RefreshTileBadge(product.Id);
    }

    private void RenderCart()
    {
        cartListPanel.SuspendLayout();
        try
        {
            while (cartListPanel.Controls.Count > 0)
                cartListPanel.Controls[cartListPanel.Controls.Count - 1].Dispose();

            cartEmptyLabel.Visible = draftItems.Count == 0;
            decimal total = 0m;
            var totalItems = 0;

            foreach (var line in draftItems.ToArray())
            {
                total += line.Product.Price * line.Quantity;
                totalItems += line.Quantity;

                var row = new TableLayoutPanel
                {
                    Dock = DockStyle.Top,
                    ColumnCount = 2,
                    RowCount = 1,
                    AutoSize = true,
                    BackColor = ThemeColors.Surface,
                    Padding = new Padding(0, 6, 4, 6),
                    Margin = Padding.Empty
                };
                row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

                var infoStack = DesktopTheme.Stack();
                infoStack.Dock = DockStyle.Fill;
                infoStack.BackColor = ThemeColors.Surface;
                infoStack.Controls.Add(new Label
                {
                    Text = line.Product.Name,
                    Font = ThemeTypography.Strong,
                    ForeColor = ThemeColors.Ink,
                    AutoSize = true,
                    MaximumSize = new Size(190, 0)
                });
                infoStack.Controls.Add(new Label
                {
                    Text = DesktopFormat.Money(line.Product.Price * line.Quantity),
                    Font = ThemeTypography.Small,
                    ForeColor = ThemeColors.Terracotta,
                    AutoSize = true
                });

                var qtyControls = new FlowLayoutPanel
                {
                    AutoSize = true,
                    WrapContents = false,
                    BackColor = ThemeColors.Surface,
                    Anchor = AnchorStyles.Right,
                    Margin = Padding.Empty
                };
                var minusBtn = new SigerButton("−", SigerButtonVariant.Secondary) { Size = new Size(30, 30), MinimumSize = new Size(30, 30), Padding = Padding.Empty };
                var qtyLbl = new Label { Text = line.Quantity.ToString(), Font = ThemeTypography.Strong, ForeColor = ThemeColors.Ink, AutoSize = true, Margin = new Padding(8, 6, 8, 0) };
                var plusBtn = new SigerButton("+", SigerButtonVariant.Secondary) { Size = new Size(30, 30), MinimumSize = new Size(30, 30), Padding = Padding.Empty };

                minusBtn.Click += (_, _) =>
                {
                    line.Quantity--;
                    if (line.Quantity <= 0) draftItems.Remove(line);
                    RenderCart();
                    RefreshTileBadge(line.Product.Id);
                };
                plusBtn.Click += (_, _) =>
                {
                    line.Quantity++;
                    RenderCart();
                    RefreshTileBadge(line.Product.Id);
                };

                qtyControls.Controls.Add(minusBtn);
                qtyControls.Controls.Add(qtyLbl);
                qtyControls.Controls.Add(plusBtn);

                row.Controls.Add(infoStack, 0, 0);
                row.Controls.Add(qtyControls, 1, 0);
                cartListPanel.Controls.Add(row);

                cartListPanel.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 1, BackColor = ThemeColors.Line, Margin = Padding.Empty });
            }

            cartCountLabel.Text = totalItems == 1 ? "1 artículo" : $"{totalItems} artículos";
            cartTotalLabel.Text = DesktopFormat.Money(total);
            submitOrderButton.Enabled = pendingOperation is null && draftItems.Count > 0;
        }
        finally
        {
            cartListPanel.ResumeLayout(true);
        }
        cartScrollHost.QueueScrollLayout();
    }

    private void BindOrdersGrid(long? selectOrderId)
    {
        suppressOrdersSelection = true;
        try
        {
            ordersGrid.Rows.Clear();
            var selectedIdx = -1;
            for (var i = 0; i < currentOrders.Count; i++)
            {
                var o = currentOrders[i];
                var dest = o.Type == OrderType.TakeAway ? "Para llevar" : o.TableNumber.HasValue ? $"Mesa {o.TableNumber.Value:00}" : "Salón";
                var idx = ordersGrid.Rows.Add($"#{o.Id}", dest, OrderApiService.FormatStatus(o.Status), DesktopFormat.Money(o.Total), DesktopFormat.TimeShort(o.OrderDateTime));
                ordersGrid.Rows[idx].Tag = o;
                if (selectOrderId.HasValue && o.Id == selectOrderId.Value) selectedIdx = idx;
            }

            if (selectedIdx >= 0)
            {
                ordersGrid.ClearSelection();
                ordersGrid.Rows[selectedIdx].Selected = true;
                ordersGrid.CurrentCell = ordersGrid.Rows[selectedIdx].Cells[0];
                selectedOrder = currentOrders[selectedIdx];
            }
            else if (currentOrders.Count > 0)
            {
                ordersGrid.Rows[0].Selected = true;
                selectedOrder = currentOrders[0];
            }
            else
            {
                selectedOrder = null;
            }
        }
        finally
        {
            suppressOrdersSelection = false;
        }

        pageStatusLabel.Text = $"Página {currentPage} de {totalPages}  ·  {totalOrdersCount} órdenes";
        prevPageButton.Enabled = pendingOperation is null && currentPage > 1;
        nextPageButton.Enabled = pendingOperation is null && currentPage < totalPages;
        UpdateSelectedOrderPanel();
    }

    private void UpdateSelectedOrderPanel()
    {
        detailItemsGrid.Rows.Clear();
        if (selectedOrder is null)
        {
            detailTitleLabel.Text = "Selecciona una orden";
            detailMetaLabel.Text = "Elige una orden de la lista para ver sus productos y acciones.";
            detailTotalLabel.Text = DesktopFormat.Money(0m);
            markServedButton.Visible = requestAccountButton.Visible = addProductToOrderButton.Visible = cancelOrderButton.Visible = false;
            return;
        }

        var dest = selectedOrder.Type == OrderType.TakeAway ? "Para llevar" : selectedOrder.TableNumber.HasValue ? $"Mesa {selectedOrder.TableNumber.Value:00}" : "Salón";
        detailTitleLabel.Text = $"{dest}  ·  Orden #{selectedOrder.Id}";
        detailMetaLabel.Text = $"{OrderApiService.FormatStatus(selectedOrder.Status)}  ·  {DesktopFormat.DateTimeShort(selectedOrder.OrderDateTime)}";
        detailTotalLabel.Text = DesktopFormat.Money(selectedOrder.Total);

        foreach (var d in selectedOrder.Details)
            detailItemsGrid.Rows.Add(d.Quantity, d.ProductName, DesktopFormat.Money(d.Subtotal));

        markServedButton.Visible = selectedOrder.Type == OrderType.Table && OrderApiService.CanMarkServed(selectedOrder.Status);
        requestAccountButton.Visible = selectedOrder.Type == OrderType.Table && OrderApiService.CanRequestAccount(selectedOrder);
        addProductToOrderButton.Visible = OrderApiService.CanEditItems(selectedOrder.Status);
        cancelOrderButton.Visible = OrderApiService.CanCancel(selectedOrder.Status);
    }

    private void BuildActiveOrdersPane()
    {
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = ThemeColors.Canvas,
            Margin = Padding.Empty
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // Barra superior
        var bar = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 2,
            RowCount = 1,
            AutoSize = true,
            BackColor = ThemeColors.Canvas,
            Margin = new Padding(0, 0, 0, 12)
        };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var left = new FlowLayoutPanel { AutoSize = true, WrapContents = true, BackColor = ThemeColors.Canvas, Margin = Padding.Empty };
        tableFilterSelect.Margin = new Padding(0, 0, 10, 4);
        statusFilterSelect.Margin = new Padding(0, 0, 10, 4);
        refreshOrdersButton.Margin = new Padding(0, 0, 8, 4);
        left.Controls.Add(tableFilterSelect);
        left.Controls.Add(statusFilterSelect);
        left.Controls.Add(refreshOrdersButton);

        goToNewOrderButton.Anchor = AnchorStyles.Right | AnchorStyles.Top;
        bar.Controls.Add(left, 0, 0);
        bar.Controls.Add(goToNewOrderButton, 1, 0);
        layout.Controls.Add(bar, 0, 0);

        // Maestro-detalle de altura completa
        var split = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = ThemeColors.Canvas,
            Margin = Padding.Empty
        };
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56));
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44));
        split.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // Izquierda: Lista de órdenes
        var listCard = new SigerCard { Dock = DockStyle.Fill, CornerRadius = ThemeMetrics.RadiusMd, Padding = new Padding(14), Margin = new Padding(0, 0, 14, 0) };
        var listLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = ThemeColors.Surface, Margin = Padding.Empty };
        listLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        listLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        listLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        DesktopTheme.ConfigureFillGrid(ordersGrid, "Listado de órdenes");
        ordersGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Id", HeaderText = "Orden", FillWeight = 15 });
        ordersGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Dest", HeaderText = "Mesa / Tipo", FillWeight = 24 });
        ordersGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Status", HeaderText = "Estado", FillWeight = 23 });
        ordersGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Total", HeaderText = "Total", FillWeight = 22 });
        ordersGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Time", HeaderText = "Hora", FillWeight = 16 });
        FitOrderGridHeaders(ordersGrid);
        listLayout.Controls.Add(ordersGrid, 0, 0);

        var pager = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, BackColor = ThemeColors.Surface, Margin = new Padding(0, 10, 0, 0) };
        prevPageButton.Margin = new Padding(0, 0, 6, 0);
        nextPageButton.Margin = new Padding(0, 0, 12, 0);
        pageStatusLabel.Margin = new Padding(0, 8, 0, 0);
        pager.Controls.Add(prevPageButton);
        pager.Controls.Add(nextPageButton);
        pager.Controls.Add(pageStatusLabel);
        listLayout.Controls.Add(pager, 0, 1);
        listCard.Controls.Add(listLayout);

        // Derecha: Detalle de orden
        var detailCard = new SigerCard { Dock = DockStyle.Fill, CornerRadius = ThemeMetrics.RadiusMd, Padding = new Padding(18) };
        var detailLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, BackColor = ThemeColors.Surface, Margin = Padding.Empty };
        detailLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        detailLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        detailLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        detailLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        detailLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var detailHeader = DesktopTheme.Stack();
        detailHeader.Dock = DockStyle.Top;
        detailHeader.BackColor = ThemeColors.Surface;
        detailHeader.Margin = new Padding(0, 0, 0, 10);
        detailHeader.Controls.Add(detailTitleLabel);
        detailMetaLabel.Margin = new Padding(0, 2, 0, 0);
        detailHeader.Controls.Add(detailMetaLabel);
        detailLayout.Controls.Add(detailHeader, 0, 0);

        DesktopTheme.ConfigureFillGrid(detailItemsGrid, "Productos de la orden");
        detailItemsGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Qty", HeaderText = "Cant.", FillWeight = 16 });
        detailItemsGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Product", HeaderText = "Producto", FillWeight = 56 });
        detailItemsGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Sub", HeaderText = "Subtotal", FillWeight = 28 });
        FitOrderGridHeaders(detailItemsGrid);
        detailLayout.Controls.Add(detailItemsGrid, 0, 1);

        var totalBand = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 2,
            RowCount = 1,
            AutoSize = true,
            BackColor = ThemeColors.SurfaceAlt,
            Padding = new Padding(12, 10, 12, 10),
            Margin = new Padding(0, 12, 0, 12)
        };
        totalBand.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        totalBand.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        totalBand.Controls.Add(new Label { Text = "Total de la orden", Font = ThemeTypography.Strong, ForeColor = ThemeColors.InkSoft, AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        detailTotalLabel.Anchor = AnchorStyles.Right;
        totalBand.Controls.Add(detailTotalLabel, 1, 0);
        detailLayout.Controls.Add(totalBand, 0, 2);

        var actions = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, BackColor = ThemeColors.Surface, Margin = Padding.Empty };
        markServedButton.Margin = new Padding(0, 0, 8, 6);
        requestAccountButton.Margin = new Padding(0, 0, 8, 6);
        addProductToOrderButton.Margin = new Padding(0, 0, 8, 6);
        cancelOrderButton.Margin = new Padding(0, 0, 8, 6);
        actions.Controls.Add(markServedButton);
        actions.Controls.Add(requestAccountButton);
        actions.Controls.Add(addProductToOrderButton);
        actions.Controls.Add(cancelOrderButton);
        detailLayout.Controls.Add(actions, 0, 3);

        detailCard.Controls.Add(detailLayout);

        split.Controls.Add(listCard, 0, 0);
        split.Controls.Add(detailCard, 1, 0);
        layout.Controls.Add(split, 0, 1);
        activeOrdersPane.Controls.Add(layout);
    }

    private void BuildNewOrderPane()
    {
        var split = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = ThemeColors.Canvas,
            Margin = Padding.Empty
        };
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 356));
        split.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        split.SizeChanged += (_, _) =>
        {
            var desiredRight = split.ClientSize.Width < 760 ? 308 : 356;
            if (Math.Abs(split.ColumnStyles[1].Width - desiredRight) > 1f)
                split.ColumnStyles[1].Width = desiredRight;
        };

        // Izquierda: Buscador + Categorías + Cuadrícula POS con scroll independiente
        var catalogSide = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = ThemeColors.Canvas,
            Margin = new Padding(0, 0, 14, 0)
        };
        catalogSide.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        catalogSide.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        catalogSide.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        catalogSide.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        productSearchInput.Dock = DockStyle.Top;
        productSearchInput.Margin = new Padding(0, 0, 0, 10);
        catalogSide.Controls.Add(productSearchInput, 0, 0);
        catalogSide.Controls.Add(categoryBar, 0, 1);
        catalogSide.Controls.Add(productCardsGrid, 0, 2);

        // Derecha: Ticket del pedido anclado a altura completa con lista scrolleable
        var cartCard = new SigerCard { Dock = DockStyle.Fill, CornerRadius = ThemeMetrics.RadiusMd, Padding = new Padding(16) };
        var cartLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = ThemeColors.Surface,
            Margin = Padding.Empty
        };
        cartLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        cartLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        cartLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        cartLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        // Header del ticket
        var cartTop = DesktopTheme.Stack();
        cartTop.Dock = DockStyle.Top;
        cartTop.BackColor = ThemeColors.Surface;

        var titleRow = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, RowCount = 1, AutoSize = true, BackColor = ThemeColors.Surface, Margin = new Padding(0, 0, 0, 10) };
        titleRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        titleRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        titleRow.Controls.Add(new Label { Text = "Resumen del pedido", Font = ThemeTypography.SectionTitle, ForeColor = ThemeColors.Ink, AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        cartCountLabel.Anchor = AnchorStyles.Right;
        titleRow.Controls.Add(cartCountLabel, 1, 0);
        cartTop.Controls.Add(titleRow);

        takeAwayToggle.Margin = new Padding(0, 0, 0, 8);
        cartTop.Controls.Add(takeAwayToggle);
        reservationContextLabel.Margin = new Padding(0, 0, 0, 6);
        cartTop.Controls.Add(reservationContextLabel);
        newOrderTableSelect.Dock = DockStyle.Top;
        newOrderTableSelect.Margin = new Padding(0, 0, 0, 10);
        cartTop.Controls.Add(newOrderTableSelect);
        cartTop.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 1, BackColor = ThemeColors.Line, Margin = Padding.Empty });
        cartLayout.Controls.Add(cartTop, 0, 0);

        // Lista de artículos con scroll independiente
        cartListPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        cartScrollHost.SizeChanged += (_, _) =>
        {
            var maxW = Math.Max(140, cartScrollHost.ClientSize.Width - 20);
            cartEmptyLabel.MaximumSize = new Size(maxW, 0);
        };
        cartScrollHost.ContentControls.Add(cartListPanel);
        cartScrollHost.ContentControls.Add(cartEmptyLabel);
        cartLayout.Controls.Add(cartScrollHost, 0, 1);

        // Footer fijo: Notas + Total + CTA
        var cartFooter = DesktopTheme.Stack();
        cartFooter.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        cartFooter.Dock = DockStyle.Fill;
        cartFooter.BackColor = ThemeColors.Surface;

        cartFooter.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 1, BackColor = ThemeColors.Line, Margin = new Padding(0, 4, 0, 10) });
        newOrderNotes.Dock = DockStyle.Top;
        newOrderNotes.Margin = new Padding(0, 0, 0, 10);
        cartFooter.Controls.Add(newOrderNotes);

        var totalBand = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 2,
            RowCount = 1,
            AutoSize = true,
            BackColor = ThemeColors.SurfaceAlt,
            Padding = new Padding(12, 10, 12, 10),
            Margin = new Padding(0, 0, 0, 12)
        };
        totalBand.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
        totalBand.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
        totalBand.Controls.Add(new Label { Text = "Total", Font = ThemeTypography.Strong, ForeColor = ThemeColors.InkSoft, AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        cartTotalLabel.Anchor = AnchorStyles.Right;
        totalBand.Controls.Add(cartTotalLabel, 1, 0);
        cartFooter.Controls.Add(totalBand);

        var cartActions = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, RowCount = 1, AutoSize = true, BackColor = ThemeColors.Surface, Margin = Padding.Empty };
        cartActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        cartActions.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        submitOrderButton.Dock = DockStyle.Fill;
        submitOrderButton.Margin = new Padding(0, 0, 8, 0);
        clearCartButton.Margin = Padding.Empty;
        cartActions.Controls.Add(submitOrderButton, 0, 0);
        cartActions.Controls.Add(clearCartButton, 1, 0);
        cartFooter.Controls.Add(cartActions);

        verifyUncertainButton.Dock = DockStyle.Top;
        verifyUncertainButton.Margin = new Padding(0, 8, 0, 0);
        cartFooter.Controls.Add(verifyUncertainButton);

        cartLayout.Controls.Add(cartFooter, 0, 2);
        cartCard.Controls.Add(cartLayout);

        split.Controls.Add(catalogSide, 0, 0);
        split.Controls.Add(cartCard, 1, 0);
        newOrderPane.Controls.Add(split);
    }

    private void SetBusy(bool busy)
    {
        refreshOrdersButton.Enabled = goToNewOrderButton.Enabled = ordersGrid.Enabled =
            tableFilterSelect.Enabled = statusFilterSelect.Enabled =
            submitOrderButton.Enabled = clearCartButton.Enabled = !busy;
        newOrderTableSelect.Enabled = !busy && !takeAwayToggle.Checked && !draftReservationId.HasValue;
        UseWaitCursor = busy;
    }

    private static void FitOrderGridHeaders(DataGridView grid)
    {
        var header = grid.ColumnHeadersDefaultCellStyle;
        header.Padding = new Padding(6);
        foreach (DataGridViewColumn column in grid.Columns)
        {
            var textWidth = TextRenderer.MeasureText(column.HeaderText, header.Font, Size.Empty, TextFormatFlags.NoPadding).Width;
            // Keep space for the border and native sort glyph as columns shrink.
            column.MinimumWidth = textWidth + ThemeMetrics.Scale(30, grid.DeviceDpi);
        }
    }

    private sealed class DraftLine(ProductDto product, int quantity, string note)
    {
        internal ProductDto Product { get; } = product;
        internal int Quantity { get; set; } = quantity;
        internal string Note { get; set; } = note;
    }

    private sealed record StatusFilterItem(OrderStatus? Status, string Label) { public override string ToString() => Label; }
    private sealed record TableFilterItem(long? TableId, string Label) { public override string ToString() => Label; }
    private sealed record TableItem(TableDto Table, string Label) { public override string ToString() => Label; }
    private sealed record ProductComboItem(ProductDto Product, string Label) { public override string ToString() => Label; }
}
