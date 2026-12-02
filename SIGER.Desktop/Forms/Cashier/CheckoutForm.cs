using System.Net;
using SIGER.Application.DTOs.Orders;
using SIGER.Application.DTOs.Payments;
using SIGER.Desktop.Controls;
using SIGER.Desktop.DesignSystem;
using SIGER.Desktop.Helpers;
using SIGER.Desktop.Services;
using SIGER.Domain.Enums;

namespace SIGER.Desktop.Forms.Cashier;

internal sealed record PaymentCompletedEventArgs(OrderDto Order, PaymentDto Payment);

/// <summary>
/// Experiencia POS de Caja en dos columnas: cuentas por cobrar a la izquierda, ticket y cobro a la derecha.
/// </summary>
internal sealed class CheckoutForm : UserControl
{
    private readonly OrderApiService orders;
    private readonly PaymentApiService payments;

    // Izquierda: buscador + lista de cuentas cobrables
    private readonly SigerTextBox searchInput = new()
    {
        AccessibleName = "Buscar cuenta por mesa o número de orden",
        PlaceholderText = "Buscar mesa o # orden…",
        LeadingIcon = SigerIcon.Search,
        Height = 38,
        MinimumSize = new Size(160, 38)
    };
    private readonly SigerButton refreshButton = new("&Actualizar", SigerButtonVariant.Secondary)
    {
        LeadingIcon = SigerIcon.Refresh,
        Height = 38,
        MinimumSize = new Size(118, 38),
        Padding = new Padding(12, 4, 12, 4)
    };
    private readonly DataGridView accountsGrid = new();
    private readonly SigerSkeletonOverlay checkoutSkeleton = new(SigerSkeletonLayout.CheckoutPos) { SurfaceBackColor = ThemeColors.Canvas };
    private Panel? splitHost;
    private Control? splitContent;
    private readonly Label listCountLabel = new()
    {
        Text = "Cargando cuentas…",
        Font = ThemeTypography.Small,
        ForeColor = ThemeColors.Muted,
        AutoSize = true
    };

    // Derecha: ticket y cobro
    private readonly SigerBanner feedback = new();
    private readonly Label orderTitleLabel = new()
    {
        Text = "Selecciona una cuenta",
        Font = ThemeTypography.PageTitle,
        ForeColor = ThemeColors.Ink,
        AutoSize = true
    };
    private readonly Label orderMetaLabel = new()
    {
        Text = "Elige una orden de la lista para ver el desglose y cobrar.",
        Font = ThemeTypography.Small,
        ForeColor = ThemeColors.Muted,
        AutoSize = true,
        Margin = new Padding(0, 2, 0, 12)
    };
    private readonly DataGridView detailsGrid = new();
    private readonly Label totalAmountLabel = new()
    {
        Text = DesktopFormat.Money(0m),
        Font = ThemeTypography.MoneyLarge,
        ForeColor = ThemeColors.Ink,
        AutoSize = true
    };

    private readonly Dictionary<PaymentMethod, SigerButton> methodButtons = [];
    private PaymentMethod selectedMethod = PaymentMethod.Cash;

    private readonly SigerTextBox referenceInput = new()
    {
        AccessibleName = "Referencia o comprobante opcional",
        MaxLength = ProcessPaymentRequestDto.MaxReferenceLength,
        PlaceholderText = "Referencia o comprobante (opcional)",
        Height = 38,
        MinimumSize = new Size(180, 38)
    };
    private readonly SigerButton confirmPaymentButton = new("&Confirmar cobro", SigerButtonVariant.Positive)
    {
        LeadingIcon = SigerIcon.Check,
        Height = 46,
        MinimumSize = new Size(180, 46)
    };
    private readonly SigerButton reconcileButton = new("Verificar pago en servidor", SigerButtonVariant.Secondary)
    {
        Height = 38,
        MinimumSize = new Size(190, 38),
        Visible = false
    };

    private IReadOnlyList<OrderDto> candidateOrders = [];
    private OrderDto? currentOrder;
    private PaymentDto? currentPayment;
    private long? uncertainPaymentOrderId;
    private bool initialized;
    private bool suppressGridSelection;
    private CancellationTokenSource? pendingOperation;

    internal event EventHandler<PaymentCompletedEventArgs>? PaymentCompleted;

    internal CheckoutForm(OrderApiService orders, PaymentApiService payments)
    {
        this.orders = orders;
        this.payments = payments;

        Dock = DockStyle.Fill;
        BackColor = ThemeColors.Canvas;
        Font = ThemeTypography.Body;
        Margin = Padding.Empty;
        DoubleBuffered = true;

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = ThemeColors.Canvas,
            Margin = Padding.Empty
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        feedback.Dock = DockStyle.Top;
        feedback.Margin = new Padding(0, 0, 0, 10);
        root.Controls.Add(feedback, 0, 0);

        var split = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = ThemeColors.Canvas,
            Margin = Padding.Empty
        };
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44));
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56));
        split.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var leftCard = BuildAccountsListCard();
        leftCard.Dock = DockStyle.Fill;
        leftCard.Margin = new Padding(0, 0, 16, 0);

        var rightCard = BuildCheckoutTicketCard();
        rightCard.Dock = DockStyle.Fill;
        rightCard.Margin = Padding.Empty;

        split.Controls.Add(leftCard, 0, 0);
        split.Controls.Add(rightCard, 1, 0);
        splitContent = split;
        splitHost = new Panel { Dock = DockStyle.Fill, BackColor = ThemeColors.Canvas, Margin = Padding.Empty };
        splitHost.Controls.Add(split);
        root.Controls.Add(splitHost, 0, 1);
        Controls.Add(root);

        searchInput.TextChanged += (_, _) => BindAccountsGrid(currentOrder?.Id);
        refreshButton.Click += async (_, _) => await RefreshCandidateOrdersAsync(currentOrder?.Id);
        confirmPaymentButton.Click += async (_, _) => await ConfirmPaymentAsync();
        reconcileButton.Click += async (_, _) => await ReconcileUncertainPaymentAsync();

        accountsGrid.SelectionChanged += async (_, _) =>
        {
            if (suppressGridSelection) return;
            if (accountsGrid.CurrentRow?.Tag is OrderDto selected && selected.Id != currentOrder?.Id)
                await LoadOrderForCheckoutAsync(selected.Id);
        };

        SelectPaymentMethod(PaymentMethod.Cash);
        UpdateCheckoutState();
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

    internal async Task EnsureLoadedAsync()
    {
        if (initialized)
        {
            await RefreshCandidateOrdersAsync(currentOrder?.Id);
            return;
        }
        await RefreshCandidateOrdersAsync(null);
    }

    internal async Task RefreshCandidateOrdersAsync(long? preferredOrderId = null)
    {
        if (pendingOperation is not null) return;
        Form1.CancelOperationalRead(this);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Form1.GetModuleReadToken(this));
        pendingOperation = cts;
        SetBusy(true);
        feedback.Clear();
        if (!initialized && splitHost is not null && splitContent is not null)
            SigerSkeletonOverlay.ToggleOverlay(splitHost, splitContent, checkoutSkeleton, true);

        try
        {
            var candidates = await orders.GetPayableOrdersAsync(cts.Token);
            if (cts.IsCancellationRequested || IsDisposed) return;

            candidateOrders = candidates;
            initialized = true;
            if (splitHost is not null && splitContent is not null)
                SigerSkeletonOverlay.ToggleOverlay(splitHost, splitContent, checkoutSkeleton, false);

            BindAccountsGrid(preferredOrderId);

            if (preferredOrderId.HasValue)
            {
                await LoadOrderCoreAsync(preferredOrderId.Value, cts.Token);
            }
            else if (candidateOrders.Count > 0)
            {
                await LoadOrderCoreAsync(candidateOrders[0].Id, cts.Token);
            }
            else
            {
                currentOrder = null;
                currentPayment = null;
                UpdateCheckoutState();
            }
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            if (!IsDisposed && !initialized && splitHost is not null && splitContent is not null)
                SigerSkeletonOverlay.ToggleOverlay(splitHost, splitContent, checkoutSkeleton, false);
        }
        catch (ApiException error)
        {
            if (!cts.IsCancellationRequested && !IsDisposed)
            {
                if (!initialized && splitHost is not null && splitContent is not null)
                    SigerSkeletonOverlay.ToggleOverlay(splitHost, splitContent, checkoutSkeleton, false);
                feedback.ShowMessage(error.Message, SigerBannerTone.Error);
            }
        }
        finally
        {
            pendingOperation = null;
            if (!IsDisposed) SetBusy(false);
        }
    }

    internal async Task SynchronizeAsync(CancellationToken token)
    {
        if (pendingOperation is not null) return;
        var candidates = await orders.GetPayableOrdersAsync(token);
        if (token.IsCancellationRequested || IsDisposed || OrderApiService.SameOrders(candidateOrders, candidates)) return;

        var previous = currentOrder;
        var selected = previous is null ? candidates.FirstOrDefault() : candidates.FirstOrDefault(o => o.Id == previous.Id);
        if (previous is not null && selected is null && candidateOrders.Any(o => o.Id == previous.Id))
        {
            // Reconcile a selected account that left the eligible list after a change in another session.
            await LoadOrderCoreAsync(previous.Id, token);
            if (token.IsCancellationRequested || IsDisposed) return;
        }
        else if (selected is not null && (previous is null || !OrderApiService.SameOrder(previous, selected)))
        {
            currentOrder = selected;
            currentPayment = null;
            UpdateCheckoutState();
        }

        candidateOrders = candidates;
        BindAccountsGrid(currentOrder?.Id);
    }

    internal async Task LoadOrderForCheckoutAsync(long orderId)
    {
        if (pendingOperation is not null) return;
        Form1.CancelOperationalRead(this);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Form1.GetModuleReadToken(this));
        pendingOperation = cts;
        SetBusy(true);
        feedback.Clear();

        try
        {
            await LoadOrderCoreAsync(orderId, cts.Token);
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

    private async Task LoadOrderCoreAsync(long orderId, CancellationToken token)
    {
        var orderTask = orders.GetByIdAsync(orderId, token);
        var paymentTask = payments.TryGetByOrderIdAsync(orderId, token);
        await Task.WhenAll(orderTask, paymentTask);
        if (token.IsCancellationRequested || IsDisposed) return;

        currentOrder = orderTask.Result;
        currentPayment = paymentTask.Result;

        if (uncertainPaymentOrderId == orderId)
        {
            uncertainPaymentOrderId = null;
            reconcileButton.Visible = false;
        }

        UpdateCheckoutState();
    }

    private async Task ConfirmPaymentAsync()
    {
        if (pendingOperation is not null || currentOrder is not { } order) return;

        if (uncertainPaymentOrderId == order.Id)
        {
            feedback.ShowMessage("Verifica primero el pago anterior antes de reintentar.", SigerBannerTone.Warning);
            return;
        }

        if (!PaymentApiService.CanProcessPayment(order, currentPayment))
        {
            feedback.ShowMessage("Esta orden no está disponible para cobro.", SigerBannerTone.Warning);
            return;
        }

        Form1.CancelOperationalRead(this);
        using var cts = new CancellationTokenSource();
        pendingOperation = cts;
        SetBusy(true);
        feedback.Clear();

        PaymentDto? registeredPayment = null;
        try
        {
            var payment = registeredPayment = await payments.ProcessPaymentAsync(
                order.Id,
                order.Total,
                selectedMethod,
                string.IsNullOrWhiteSpace(referenceInput.Text) ? null : referenceInput.Text.Trim(),
                order,
                cts.Token);

            if (cts.IsCancellationRequested || IsDisposed) return;

            var updatedOrder = await orders.GetByIdAsync(order.Id, cts.Token);
            if (cts.IsCancellationRequested || IsDisposed) return;

            currentOrder = updatedOrder;
            currentPayment = payment;
            referenceInput.Clear();
            uncertainPaymentOrderId = null;
            reconcileButton.Visible = false;

            PaymentCompleted?.Invoke(this, new PaymentCompletedEventArgs(updatedOrder, payment));

            // Actualizar la lista de cuentas pendientes
            var candidates = await orders.GetPayableOrdersAsync(cts.Token);
            if (!cts.IsCancellationRequested && !IsDisposed)
            {
                candidateOrders = candidates;
                BindAccountsGrid(null);
            }

            UpdateCheckoutState();
            feedback.ShowMessage($"Cobro registrado: {DesktopFormat.Money(payment.Amount)} ({PaymentApiService.FormatMethod(payment.Method)}).", SigerBannerTone.Success);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested) { }
        catch (ApiException error)
        {
            if (cts.IsCancellationRequested || IsDisposed) return;
            if (registeredPayment is not null)
            {
                currentPayment = registeredPayment;
                referenceInput.Clear();
                uncertainPaymentOrderId = null;
                reconcileButton.Visible = false;
                candidateOrders = candidateOrders.Where(candidate => candidate.Id != order.Id).ToArray();
                BindAccountsGrid(null);
                UpdateCheckoutState();
                feedback.ShowMessage("Cobro registrado. Actualiza para volver a consultar las cuentas.", SigerBannerTone.Warning);
            }
            else if (error.StatusCode is null)
            {
                uncertainPaymentOrderId = order.Id;
                reconcileButton.Visible = true;
                feedback.ShowMessage("No se recibió confirmación del cobro. Pulsa «Verificar pago en servidor» antes de reintentar.", SigerBannerTone.Warning);
            }
            else if (error.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.BadRequest)
            {
                feedback.ShowMessage(error.Message, SigerBannerTone.Warning);
                try { await LoadOrderCoreAsync(order.Id, cts.Token); } catch { }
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

    private async Task ReconcileUncertainPaymentAsync()
    {
        if (pendingOperation is not null || !uncertainPaymentOrderId.HasValue) return;
        await LoadOrderForCheckoutAsync(uncertainPaymentOrderId.Value);
    }

    private void BindAccountsGrid(long? selectOrderId)
    {
        suppressGridSelection = true;
        try
        {
            accountsGrid.Rows.Clear();
            var query = searchInput.Text.Trim();
            var filtered = string.IsNullOrEmpty(query)
                ? candidateOrders
                : candidateOrders.Where(o =>
                    o.Id.ToString().Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    (o.TableNumber.HasValue && $"Mesa {o.TableNumber.Value:00}".Contains(query, StringComparison.OrdinalIgnoreCase)) ||
                    (o.Type == OrderType.TakeAway && "Para llevar".Contains(query, StringComparison.OrdinalIgnoreCase))).ToArray();

            var selectedRow = -1;
            for (var i = 0; i < filtered.Count; i++)
            {
                var o = filtered[i];
                var dest = o.Type == OrderType.TakeAway ? "Para llevar" : o.TableNumber.HasValue ? $"Mesa {o.TableNumber.Value:00}" : "Salón";
                var idx = accountsGrid.Rows.Add($"#{o.Id}", dest, OrderApiService.FormatStatus(o.Status), DesktopFormat.Money(o.Total));
                accountsGrid.Rows[idx].Tag = o;
                if (selectOrderId.HasValue && o.Id == selectOrderId.Value)
                    selectedRow = idx;
            }

            if (selectedRow >= 0)
            {
                accountsGrid.ClearSelection();
                accountsGrid.Rows[selectedRow].Selected = true;
                accountsGrid.CurrentCell = accountsGrid.Rows[selectedRow].Cells[0];
            }

            listCountLabel.Text = filtered.Count == 0
                ? "No hay cuentas pendientes de cobro."
                : $"{filtered.Count} cuenta(s) lista(s) para cobrar";
        }
        finally
        {
            suppressGridSelection = false;
        }
    }

    private void UpdateCheckoutState()
    {
        detailsGrid.Rows.Clear();

        if (currentOrder is null)
        {
            orderTitleLabel.Text = "Selecciona una cuenta";
            orderMetaLabel.Text = "Elige una cuenta de la lista izquierda para revisar su detalle y registrar el pago.";
            totalAmountLabel.Text = DesktopFormat.Money(0m);
            confirmPaymentButton.Enabled = false;
            return;
        }

        var dest = currentOrder.Type == OrderType.TakeAway
            ? "Para llevar"
            : currentOrder.TableNumber.HasValue ? $"Mesa {currentOrder.TableNumber.Value:00}" : "Salón";

        orderTitleLabel.Text = $"{dest}  ·  Orden #{currentOrder.Id}";
        orderMetaLabel.Text = $"Estado: {OrderApiService.FormatStatus(currentOrder.Status)}  ·  {DesktopFormat.DateTimeShort(currentOrder.OrderDateTime)}";
        totalAmountLabel.Text = DesktopFormat.Money(currentOrder.Total);

        foreach (var line in currentOrder.Details)
        {
            detailsGrid.Rows.Add(
                line.Quantity,
                line.ProductName,
                DesktopFormat.Money(line.UnitPrice),
                DesktopFormat.Money(line.Subtotal));
        }

        var canPay = pendingOperation is null
            && uncertainPaymentOrderId != currentOrder.Id
            && PaymentApiService.CanProcessPayment(currentOrder, currentPayment);

        confirmPaymentButton.Enabled = canPay;
        confirmPaymentButton.Text = canPay
            ? $"Confirmar cobro ({DesktopFormat.Money(currentOrder.Total)})"
            : currentPayment is not null ? "Cuenta ya pagada" : "No disponible para cobro";
    }

    private void SelectPaymentMethod(PaymentMethod method)
    {
        selectedMethod = method;
        foreach (var (m, btn) in methodButtons)
            btn.Variant = m == method ? SigerButtonVariant.Primary : SigerButtonVariant.Secondary;
    }

    private Control BuildAccountsListCard()
    {
        var card = new SigerCard
        {
            CornerRadius = ThemeMetrics.RadiusMd,
            Padding = new Padding(16, 14, 16, 14)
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
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var top = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 2,
            RowCount = 1,
            AutoSize = true,
            BackColor = ThemeColors.Surface,
            Margin = new Padding(0, 0, 0, 10)
        };
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        searchInput.Dock = DockStyle.Fill;
        searchInput.Margin = new Padding(0, 0, 8, 0);
        top.Controls.Add(searchInput, 0, 0);
        top.Controls.Add(refreshButton, 1, 0);
        layout.Controls.Add(top, 0, 0);

        listCountLabel.Margin = new Padding(0, 0, 0, 8);
        layout.Controls.Add(listCountLabel, 0, 1);

        DesktopTheme.ConfigureFillGrid(accountsGrid, "Cuentas disponibles para cobrar");
        accountsGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Id", HeaderText = "Orden", FillWeight = 18 });
        accountsGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Dest", HeaderText = "Mesa / Tipo", FillWeight = 30 });
        accountsGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Status", HeaderText = "Estado", FillWeight = 24 });
        accountsGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Total", HeaderText = "Total", FillWeight = 28 });
        layout.Controls.Add(accountsGrid, 0, 2);

        card.Controls.Add(layout);
        return card;
    }

    private Control BuildCheckoutTicketCard()
    {
        var card = new SigerCard
        {
            CornerRadius = ThemeMetrics.RadiusMd,
            Padding = new Padding(20, 18, 20, 18)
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
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var headStack = DesktopTheme.Stack();
        headStack.Dock = DockStyle.Top;
        headStack.BackColor = ThemeColors.Surface;
        headStack.Controls.Add(orderTitleLabel);
        headStack.Controls.Add(orderMetaLabel);
        layout.Controls.Add(headStack, 0, 0);

        DesktopTheme.ConfigureFillGrid(detailsGrid, "Detalle de consumo");
        detailsGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Qty", HeaderText = "Cant.", FillWeight = 12 });
        detailsGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Product", HeaderText = "Producto", FillWeight = 44 });
        detailsGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Price", HeaderText = "Precio", FillWeight = 22 });
        detailsGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Sub", HeaderText = "Subtotal", FillWeight = 22 });
        layout.Controls.Add(detailsGrid, 0, 1);

        var footerStack = DesktopTheme.Stack();
        footerStack.Dock = DockStyle.Bottom;
        footerStack.BackColor = ThemeColors.Surface;

        // Total destacado
        var totalRow = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 2,
            RowCount = 1,
            AutoSize = true,
            BackColor = ThemeColors.SurfaceAlt,
            Padding = new Padding(14, 12, 14, 12),
            Margin = new Padding(0, 12, 0, 12)
        };
        totalRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        totalRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        totalRow.Controls.Add(new Label
        {
            Text = "Total a pagar",
            Font = ThemeTypography.Strong,
            ForeColor = ThemeColors.InkSoft,
            AutoSize = true,
            Anchor = AnchorStyles.Left
        }, 0, 0);
        totalAmountLabel.Anchor = AnchorStyles.Right;
        totalRow.Controls.Add(totalAmountLabel, 1, 0);
        footerStack.Controls.Add(totalRow);

        // Selector de método de pago por botones
        footerStack.Controls.Add(new Label
        {
            Text = "Método de pago",
            Font = ThemeTypography.Small,
            ForeColor = ThemeColors.InkSoft,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 6)
        });

        var methodsFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            WrapContents = true,
            BackColor = ThemeColors.Surface,
            Margin = new Padding(0, 0, 0, 10)
        };
        foreach (var method in Enum.GetValues<PaymentMethod>())
        {
            var m = method;
            var btn = new SigerButton(PaymentApiService.FormatMethod(m), SigerButtonVariant.Secondary)
            {
                Height = 38,
                MinimumSize = new Size(106, 38),
                Margin = new Padding(0, 0, 8, 6)
            };
            btn.Click += (_, _) => SelectPaymentMethod(m);
            methodButtons[m] = btn;
            methodsFlow.Controls.Add(btn);
        }
        footerStack.Controls.Add(methodsFlow);

        referenceInput.Dock = DockStyle.Top;
        referenceInput.Margin = new Padding(0, 0, 0, 12);
        footerStack.Controls.Add(referenceInput);

        confirmPaymentButton.Dock = DockStyle.Top;
        footerStack.Controls.Add(confirmPaymentButton);

        reconcileButton.Dock = DockStyle.Top;
        reconcileButton.Margin = new Padding(0, 8, 0, 0);
        footerStack.Controls.Add(reconcileButton);

        layout.Controls.Add(footerStack, 0, 2);
        card.Controls.Add(layout);
        return card;
    }

    private void SetBusy(bool busy)
    {
        searchInput.Enabled = refreshButton.Enabled = accountsGrid.Enabled = referenceInput.Enabled = !busy;
        foreach (var btn in methodButtons.Values)
            btn.Enabled = !busy;
        reconcileButton.Enabled = !busy;
        UpdateCheckoutState();
        UseWaitCursor = busy;
    }
}
