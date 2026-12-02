using SIGER.Application.DTOs.Orders;
using SIGER.Application.DTOs.Payments;
using SIGER.Desktop.Controls;
using SIGER.Desktop.DesignSystem;
using SIGER.Desktop.Helpers;
using SIGER.Desktop.Services;
using SIGER.Domain.Enums;

namespace SIGER.Desktop.Forms.Cashier;

/// <summary>
/// Historial de pagos y estado de cobro de órdenes (usado en Finanzas del Admin y pestaña Historial del Cajero).
/// </summary>
internal sealed class PaymentsForm : UserControl
{
    private const int DefaultPageSize = 20;
    private readonly OrderApiService orders;
    private readonly PaymentApiService payments;

    private readonly SigerSelect statusFilterSelect = new() { AccessibleName = "Filtrar por estado", Width = 190, Height = 38 };
    private readonly SigerButton refreshButton = new("&Actualizar", SigerButtonVariant.Secondary) { LeadingIcon = SigerIcon.Refresh, Height = 38, MinimumSize = new Size(118, 38) };
    private readonly SigerButton inspectPaymentButton = new("Ver detalle de pago", SigerButtonVariant.Secondary) { Height = 38, MinimumSize = new Size(154, 38), Enabled = false };
    private readonly SigerButton openCheckoutButton = new("Ir a cobrar", SigerButtonVariant.Primary) { Height = 38, MinimumSize = new Size(116, 38), Visible = false };

    private readonly SigerBanner feedback = new();
    private readonly DataGridView grid = new();
    private readonly SigerSkeletonOverlay gridSkeleton = new(SigerSkeletonLayout.TableGrid, rowCount: 6);
    private bool hasLoaded;
    private readonly SigerButton prevPageButton = new("Anterior", SigerButtonVariant.Secondary) { ButtonSize = SigerButtonSize.Compact, MinimumSize = new Size(84, 32) };
    private readonly SigerButton nextPageButton = new("Siguiente", SigerButtonVariant.Secondary) { ButtonSize = SigerButtonSize.Compact, MinimumSize = new Size(84, 32) };
    private readonly Label pageStatusLabel = new() { Text = "Página 1 de 1", Font = ThemeTypography.Small, ForeColor = ThemeColors.Muted, AutoSize = true };

    private readonly Dictionary<long, PaymentDto?> knownPayments = [];
    private IReadOnlyList<OrderDto> currentOrders = [];
    private OrderDto? selectedOrder;
    private int currentPage = 1;
    private int totalPages = 1;
    private int totalCount;
    private bool suppressSelectionChanged;
    private CancellationTokenSource? pendingOperation;

    internal event EventHandler<OrderDto>? OpenCheckoutRequested;

    internal PaymentsForm(OrderApiService orders, PaymentApiService payments)
    {
        this.orders = orders;
        this.payments = payments;

        Dock = DockStyle.Fill;
        BackColor = ThemeColors.Canvas;
        Font = ThemeTypography.Body;
        Margin = Padding.Empty;
        DoubleBuffered = true;

        statusFilterSelect.SetItems(new object[]
        {
            new StatusFilterItem(null, "Todos los estados"),
            new StatusFilterItem(OrderStatus.Paid, "Pagadas"),
            new StatusFilterItem(OrderStatus.Served, "Servidas"),
            new StatusFilterItem(OrderStatus.Ready, "Listas")
        }, 0);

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

        refreshButton.Click += async (_, _) => await RefreshOrdersAsync(1, selectedOrder?.Id);
        statusFilterSelect.SelectedIndexChanged += async (_, _) => { if (IsHandleCreated) await RefreshOrdersAsync(1, null); };
        prevPageButton.Click += async (_, _) => { if (currentPage > 1) await RefreshOrdersAsync(currentPage - 1, null); };
        nextPageButton.Click += async (_, _) => { if (currentPage < totalPages) await RefreshOrdersAsync(currentPage + 1, null); };
        inspectPaymentButton.Click += async (_, _) => await InspectSelectedPaymentAsync();
        openCheckoutButton.Click += (_, _) =>
        {
            if (selectedOrder is { } order)
                OpenCheckoutRequested?.Invoke(this, order);
        };

        grid.SelectionChanged += (_, _) =>
        {
            if (suppressSelectionChanged) return;
            selectedOrder = grid.CurrentRow?.Tag as OrderDto;
            UpdateButtons();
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

    internal void RecordKnownPayment(OrderDto order, PaymentDto payment)
    {
        knownPayments[order.Id] = payment;
        _ = RefreshOrdersAsync(currentPage, order.Id);
    }

    internal async Task RefreshOrdersAsync(int pageNumber, long? preferredOrderId = null)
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
            var status = (statusFilterSelect.SelectedItem as StatusFilterItem)?.Status;
            var page = await orders.GetPagedAsync(new OrderQueryFilter(pageNumber, DefaultPageSize, Status: status), cts.Token);
            if (cts.IsCancellationRequested || IsDisposed) return;

            hasLoaded = true;
            if (grid.Parent is { } h) SigerSkeletonOverlay.ToggleOverlay(h, grid, gridSkeleton, false);
            currentOrders = page.Items.ToArray();
            currentPage = page.PageNumber;
            totalPages = Math.Max(1, page.TotalPages);
            totalCount = page.TotalCount;

            BindGrid(preferredOrderId);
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

    private async Task InspectSelectedPaymentAsync()
    {
        if (pendingOperation is not null || selectedOrder is not { } order) return;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Form1.GetModuleReadToken(this));
        pendingOperation = cts;
        SetBusy(true);
        feedback.Clear();

        try
        {
            var payment = await payments.TryGetByOrderIdAsync(order.Id, cts.Token);
            if (cts.IsCancellationRequested || IsDisposed) return;
            knownPayments[order.Id] = payment;

            if (payment is null)
            {
                feedback.ShowMessage($"La orden #{order.Id} aún no tiene un pago registrado.", SigerBannerTone.Info);
            }
            else
            {
                var refText = string.IsNullOrWhiteSpace(payment.Reference) ? "" : $" · Ref: {payment.Reference}";
                feedback.ShowMessage(
                    $"Pago #{payment.Id} · {DesktopFormat.Money(payment.Amount)} · {PaymentApiService.FormatMethod(payment.Method)} · {DesktopFormat.DateTimeShort(payment.PaymentDate)}{refText}",
                    SigerBannerTone.Success);
            }
            UpdateButtons();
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

    private void BindGrid(long? preferredOrderId)
    {
        suppressSelectionChanged = true;
        try
        {
            grid.Rows.Clear();
            var sel = -1;
            for (var i = 0; i < currentOrders.Count; i++)
            {
                var o = currentOrders[i];
                var dest = o.Type == OrderType.TakeAway ? "Para llevar" : o.TableNumber.HasValue ? $"Mesa {o.TableNumber.Value:00}" : "Salón";
                var methodText = knownPayments.TryGetValue(o.Id, out var pay) && pay is not null
                    ? PaymentApiService.FormatMethod(pay.Method)
                    : o.Status == OrderStatus.Paid ? "Pagada" : "—";

                var idx = grid.Rows.Add(
                    $"#{o.Id}",
                    dest,
                    OrderApiService.FormatStatus(o.Status),
                    DesktopFormat.Money(o.Total),
                    methodText,
                    DesktopFormat.DateTimeShort(o.OrderDateTime));
                grid.Rows[idx].Tag = o;
                if (preferredOrderId.HasValue && o.Id == preferredOrderId.Value) sel = idx;
            }
            if (sel >= 0) { grid.Rows[sel].Selected = true; selectedOrder = currentOrders[sel]; }
            else if (currentOrders.Count > 0) { grid.Rows[0].Selected = true; selectedOrder = currentOrders[0]; }
            else selectedOrder = null;
        }
        finally
        {
            suppressSelectionChanged = false;
        }

        pageStatusLabel.Text = $"Página {currentPage} de {totalPages} · {totalCount} órdenes";
        prevPageButton.Enabled = pendingOperation is null && currentPage > 1;
        nextPageButton.Enabled = pendingOperation is null && currentPage < totalPages;
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        var has = selectedOrder is not null && pendingOperation is null;
        inspectPaymentButton.Enabled = has;

        var knownPayment = selectedOrder is not null && knownPayments.TryGetValue(selectedOrder.Id, out var p) ? p : null;
        var canOpenCheckout = has
            && OpenCheckoutRequested is not null
            && PaymentApiService.CanProcessPayment(selectedOrder!, knownPayment);
        openCheckoutButton.Visible = canOpenCheckout;
    }

    private Control BuildToolbar()
    {
        var bar = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, RowCount = 1, AutoSize = true, BackColor = ThemeColors.Canvas, Margin = new Padding(0, 0, 0, 12) };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var left = new FlowLayoutPanel { AutoSize = true, WrapContents = true, BackColor = ThemeColors.Canvas };
        statusFilterSelect.Margin = new Padding(0, 0, 10, 4);
        refreshButton.Margin = new Padding(0, 0, 8, 4);
        left.Controls.Add(statusFilterSelect);
        left.Controls.Add(refreshButton);

        var right = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = ThemeColors.Canvas };
        inspectPaymentButton.Margin = new Padding(0, 0, 8, 0);
        right.Controls.Add(inspectPaymentButton);
        right.Controls.Add(openCheckoutButton);

        bar.Controls.Add(left, 0, 0);
        bar.Controls.Add(right, 1, 0);
        return bar;
    }

    private Control BuildGridCard()
    {
        var card = new SigerCard { Dock = DockStyle.Fill, CornerRadius = ThemeMetrics.RadiusMd, Padding = new Padding(16, 14, 16, 14) };
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = ThemeColors.Surface, Margin = Padding.Empty };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        DesktopTheme.ConfigureFillGrid(grid, "Historial de órdenes y pagos");
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Id", HeaderText = "Orden", FillWeight = 12 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Dest", HeaderText = "Mesa / Tipo", FillWeight = 18 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Status", HeaderText = "Estado", FillWeight = 18 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Total", HeaderText = "Total", FillWeight = 18 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Method", HeaderText = "Pago", FillWeight = 14 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Date", HeaderText = "Fecha", FillWeight = 20 });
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
        statusFilterSelect.Enabled = refreshButton.Enabled = grid.Enabled = !busy;
        UpdateButtons();
        UseWaitCursor = busy;
    }

    private sealed record StatusFilterItem(OrderStatus? Status, string Label) { public override string ToString() => Label; }
}
