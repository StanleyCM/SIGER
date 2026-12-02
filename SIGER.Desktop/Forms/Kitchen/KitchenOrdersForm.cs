using System.Net;
using SIGER.Application.DTOs.Orders;
using SIGER.Desktop.Controls;
using SIGER.Desktop.DesignSystem;
using SIGER.Desktop.Helpers;
using SIGER.Desktop.Services;
using SIGER.Domain.Enums;

namespace SIGER.Desktop.Forms.Kitchen;

/// <summary>
/// Kitchen Display System (KDS) por tarjetas grandes, legible a distancia y con acciones directas en cada comanda.
/// </summary>
internal sealed class KitchenOrdersForm : UserControl
{
    private readonly KitchenApiService kitchen;

    private readonly SigerTabBar filterTabs = new();
    private readonly SigerButton refreshButton = new("&Actualizar", SigerButtonVariant.Secondary)
    {
        LeadingIcon = SigerIcon.Refresh,
        Height = 38,
        MinimumSize = new Size(118, 38),
        Padding = new Padding(14, 4, 14, 4)
    };
    private readonly SigerButton verifyUncertainButton = new("Verificar estado", SigerButtonVariant.Secondary)
    {
        Height = 38,
        MinimumSize = new Size(136, 38),
        Visible = false
    };
    private readonly Label summaryLabel = new()
    {
        Text = "Cargando comandas…",
        Font = ThemeTypography.Small,
        ForeColor = ThemeColors.Muted,
        AutoSize = true
    };
    private readonly SigerBanner feedback = new();
    private readonly SigerScrollFlowPanel cardsBoard = new()
    {
        MinCardWidth = 310,
        MaxCardWidth = 420,
        CardGap = 14
    };
    private readonly SigerEmptyState emptyState = new(
        "Sin comandas pendientes",
        "Las órdenes que envíe el salón aparecerán aquí automáticamente.",
        SigerIcon.Kitchen)
    {
        Dock = DockStyle.Top,
        Visible = false
    };

    private IReadOnlyList<OrderDto> allKitchenOrders = [];
    private OrderStatus? activeStatusFilter;
    private long? uncertainOrderId;
    private bool hasLoaded;
    private bool showingSkeletons;
    private CancellationTokenSource? pendingOperation;

    internal KitchenOrdersForm(KitchenApiService kitchen)
    {
        this.kitchen = kitchen;
        Dock = DockStyle.Fill;
        BackColor = ThemeColors.Canvas;
        Font = ThemeTypography.Body;
        Margin = Padding.Empty;
        DoubleBuffered = true;

        filterTabs.SetTabs("Todas", "Pendientes", "En preparación", "Listas");
        filterTabs.SelectedIndexChanged += (_, idx) =>
        {
            activeStatusFilter = idx switch
            {
                1 => OrderStatus.Pending,
                2 => OrderStatus.InPreparation,
                3 => OrderStatus.Ready,
                _ => null
            };
            RenderCards();
        };

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            BackColor = ThemeColors.Canvas,
            Margin = Padding.Empty
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        root.Controls.Add(BuildTopBar(), 0, 0);
        root.Controls.Add(filterTabs, 0, 1);

        feedback.Dock = DockStyle.Top;
        feedback.Margin = new Padding(0, 0, 0, 10);
        root.Controls.Add(feedback, 0, 2);

        var boardHost = new Panel { Dock = DockStyle.Fill, BackColor = ThemeColors.Canvas, Margin = Padding.Empty };
        boardHost.Controls.Add(cardsBoard);
        boardHost.Controls.Add(emptyState);
        root.Controls.Add(boardHost, 0, 3);
        Controls.Add(root);

        refreshButton.Click += async (_, _) => await RefreshOrdersAsync();
        verifyUncertainButton.Click += async (_, _) => await VerifyUncertainOrderAsync();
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

    internal async Task RefreshOrdersAsync(long? preferredOrderId = null)
    {
        if (pendingOperation is not null) return;
        Form1.CancelOperationalRead(this);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Form1.GetModuleReadToken(this));
        pendingOperation = cts;
        SetBusy(true);
        feedback.Clear();
        if (!hasLoaded && allKitchenOrders.Count == 0)
            ShowSkeletons();

        try
        {
            await LoadKitchenOrdersAsync(cts.Token, forceRender: true);
            if (cts.IsCancellationRequested || IsDisposed) return;
            uncertainOrderId = null;
            verifyUncertainButton.Visible = false;
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            if (!IsDisposed && showingSkeletons) ClearSkeletons();
        }
        catch (ApiException error)
        {
            if (!cts.IsCancellationRequested && !IsDisposed)
            {
                if (showingSkeletons) ClearSkeletons();
                feedback.ShowMessage(error.Message, SigerBannerTone.Error);
            }
        }
        finally
        {
            pendingOperation = null;
            if (!IsDisposed) SetBusy(false);
        }
    }

    internal Task SynchronizeAsync(CancellationToken token) =>
        pendingOperation is null ? LoadKitchenOrdersAsync(token, forceRender: false) : Task.CompletedTask;

    private async Task LoadKitchenOrdersAsync(CancellationToken token, bool forceRender)
    {
        var orders = await kitchen.GetOrdersAsync(token);
        if (token.IsCancellationRequested || IsDisposed) return;
        var next = orders.Where(o => o.Status is OrderStatus.Pending or OrderStatus.InPreparation or OrderStatus.Ready)
            .OrderBy(o => o.Status switch
            {
                OrderStatus.Pending => 0,
                OrderStatus.InPreparation => 1,
                _ => 2
            })
            .ThenBy(o => o.OrderDateTime).ThenBy(o => o.Id).ToArray();
        if (hasLoaded && !forceRender && OrderApiService.SameOrders(allKitchenOrders, next)) return;
        hasLoaded = true;
        showingSkeletons = false;
        allKitchenOrders = next;
        UpdateTabCounters();
        RenderCards();
    }

    private void ShowSkeletons()
    {
        if (showingSkeletons || IsDisposed) return;
        showingSkeletons = true;
        var cardW = cardsBoard.ComputeCardWidth();
        var cardH = ThemeMetrics.Scale(224, DeviceDpi);
        cardsBoard.BeginUpdate();
        try
        {
            emptyState.Visible = false;
            cardsBoard.Visible = true;
            while (cardsBoard.CardControls.Count > 0)
                cardsBoard.CardControls[cardsBoard.CardControls.Count - 1].Dispose();
            for (var i = 0; i < 4; i++)
                cardsBoard.CardControls.Add(new ProductSkeletonCard(cardW, cardH, SigerCardSkeletonVariant.KitchenTicket));
        }
        finally
        {
            cardsBoard.EndUpdate(resetScroll: true);
        }
    }

    private void ClearSkeletons()
    {
        showingSkeletons = false;
        cardsBoard.BeginUpdate();
        try
        {
            while (cardsBoard.CardControls.Count > 0)
                cardsBoard.CardControls[cardsBoard.CardControls.Count - 1].Dispose();
        }
        finally
        {
            cardsBoard.EndUpdate(resetScroll: false);
        }
    }

    private async Task TransitionOrderAsync(OrderDto order, OrderStatus targetStatus)
    {
        if (pendingOperation is not null) return;
        var allowed = targetStatus == OrderStatus.InPreparation
            ? KitchenApiService.CanStartPreparation(order.Status)
            : KitchenApiService.CanMarkReady(order.Status);
        if (!allowed) return;

        Form1.CancelOperationalRead(this);
        using var cts = new CancellationTokenSource();
        pendingOperation = cts;
        SetBusy(true);
        feedback.Clear();

        try
        {
            var updated = targetStatus == OrderStatus.InPreparation
                ? await kitchen.MarkInPreparationAsync(order.Id, order.Status, cts.Token)
                : await kitchen.MarkReadyAsync(order.Id, order.Status, cts.Token);

            if (cts.IsCancellationRequested || IsDisposed) return;

            uncertainOrderId = null;
            verifyUncertainButton.Visible = false;

            var refreshed = await kitchen.GetOrdersAsync(cts.Token);
            if (cts.IsCancellationRequested || IsDisposed) return;

            allKitchenOrders = refreshed
                .Where(o => o.Status is OrderStatus.Pending or OrderStatus.InPreparation or OrderStatus.Ready)
                .OrderBy(o => o.Status switch
                {
                    OrderStatus.Pending => 0,
                    OrderStatus.InPreparation => 1,
                    OrderStatus.Ready => 2,
                    _ => 3
                })
                .ThenBy(o => o.OrderDateTime)
                .ToArray();

            UpdateTabCounters();
            RenderCards();

            var msg = targetStatus == OrderStatus.InPreparation
                ? $"Orden #{updated.Id} en preparación."
                : $"Orden #{updated.Id} marcada como lista para servir.";
            feedback.ShowMessage(msg, SigerBannerTone.Success);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested) { }
        catch (ApiException error)
        {
            if (cts.IsCancellationRequested || IsDisposed) return;
            if (error.StatusCode is null)
            {
                uncertainOrderId = order.Id;
                verifyUncertainButton.Visible = true;
                feedback.ShowMessage($"No se confirmó el cambio de la orden #{order.Id}. Pulsa «Verificar estado».", SigerBannerTone.Warning);
            }
            else if (error.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.BadRequest)
            {
                feedback.ShowMessage(error.Message, SigerBannerTone.Warning);
                await ReloadAfterConflictAsync(cts.Token);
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

    private async Task VerifyUncertainOrderAsync()
    {
        if (pendingOperation is not null || !uncertainOrderId.HasValue) return;
        await RefreshOrdersAsync(uncertainOrderId.Value);
    }

    private async Task ReloadAfterConflictAsync(CancellationToken token)
    {
        try
        {
            var refreshed = await kitchen.GetOrdersAsync(token);
            if (token.IsCancellationRequested || IsDisposed) return;
            allKitchenOrders = refreshed
                .Where(o => o.Status is OrderStatus.Pending or OrderStatus.InPreparation or OrderStatus.Ready)
                .ToArray();
            UpdateTabCounters();
            RenderCards();
        }
        catch { }
    }

    private void UpdateTabCounters()
    {
        var pending = allKitchenOrders.Count(o => o.Status == OrderStatus.Pending);
        var inPrep = allKitchenOrders.Count(o => o.Status == OrderStatus.InPreparation);
        var ready = allKitchenOrders.Count(o => o.Status == OrderStatus.Ready);

        filterTabs.UpdateTabText(0, $"Todas ({allKitchenOrders.Count})");
        filterTabs.UpdateTabText(1, $"Pendientes ({pending})");
        filterTabs.UpdateTabText(2, $"En preparación ({inPrep})");
        filterTabs.UpdateTabText(3, $"Listas ({ready})");
        summaryLabel.Text = $"{pending} pendientes · {inPrep} en preparación · {ready} listas · Actualizado {DateTime.Now:t}";
    }

    private void RenderCards()
    {
        var cardWidth = cardsBoard.ComputeCardWidth();
        cardsBoard.BeginUpdate();
        try
        {
            while (cardsBoard.CardControls.Count > 0)
                cardsBoard.CardControls[cardsBoard.CardControls.Count - 1].Dispose();

            var visible = activeStatusFilter is { } status
                ? allKitchenOrders.Where(o => o.Status == status).ToArray()
                : allKitchenOrders;

            emptyState.Visible = visible.Count == 0;
            cardsBoard.Visible = visible.Count > 0;

            foreach (var order in visible)
            {
                var card = BuildTicketCard(order);
                card.Width = cardWidth;
                if (card.AutoSize && card.MaximumSize.Width > 0)
                {
                    card.MinimumSize = new Size(cardWidth, card.MinimumSize.Height);
                    card.MaximumSize = new Size(cardWidth, 0);
                }
                cardsBoard.CardControls.Add(card);
            }
        }
        finally
        {
            cardsBoard.EndUpdate(resetScroll: false);
        }
    }

    private Control BuildTicketCard(OrderDto order)
    {
        var (accentColor, badgeTone, statusLabel) = order.Status switch
        {
            OrderStatus.Pending => (ThemeColors.Warning, SigerBadgeTone.Warning, "Pendiente"),
            OrderStatus.InPreparation => (ThemeColors.Terracotta, SigerBadgeTone.Accent, "En preparación"),
            OrderStatus.Ready => (ThemeColors.Olive, SigerBadgeTone.Success, "Lista"),
            _ => (ThemeColors.Muted, SigerBadgeTone.Neutral, OrderApiService.FormatStatus(order.Status))
        };

        var card = new SigerCard
        {
            Width = 340,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(340, 220),
            MaximumSize = new Size(340, 0),
            CornerRadius = ThemeMetrics.RadiusMd,
            BorderColor = accentColor,
            Padding = new Padding(16, 14, 16, 14),
            Margin = new Padding(0, 0, 14, 14)
        };

        var stack = DesktopTheme.Stack();
        stack.Dock = DockStyle.Top;
        stack.BackColor = ThemeColors.Surface;

        // Barra superior de estado
        var topStrip = new Panel
        {
            Dock = DockStyle.Top,
            Height = 4,
            BackColor = accentColor,
            Margin = new Padding(0, 0, 0, 10)
        };
        stack.Controls.Add(topStrip);

        // Encabezado: Mesa / Para llevar + Badge
        var head = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 2,
            RowCount = 1,
            AutoSize = true,
            BackColor = ThemeColors.Surface,
            Margin = new Padding(0, 0, 0, 4)
        };
        head.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        head.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var destination = order.Type == OrderType.TakeAway
            ? "Para llevar"
            : order.TableNumber.HasValue ? $"Mesa {order.TableNumber.Value:00}" : "Salón";

        var titleLbl = new Label
        {
            Text = destination,
            Font = ThemeTypography.KdsTitle,
            ForeColor = ThemeColors.Ink,
            AutoSize = true,
            Anchor = AnchorStyles.Left
        };
        var badge = new SigerStatusBadge(statusLabel, badgeTone) { Anchor = AnchorStyles.Right };
        head.Controls.Add(titleLbl, 0, 0);
        head.Controls.Add(badge, 1, 0);
        stack.Controls.Add(head);

        // Metadatos: Orden # + hora / tiempo transcurrido
        var meta = new Label
        {
            Text = $"Orden #{order.Id}  ·  {DesktopFormat.TimeShort(order.OrderDateTime)}  ·  {DesktopFormat.ElapsedLabel(order.OrderDateTime)}",
            Font = ThemeTypography.Small,
            ForeColor = ThemeColors.Muted,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 10)
        };
        stack.Controls.Add(meta);

        // Separador sutil
        stack.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 1, BackColor = ThemeColors.Line, Margin = new Padding(0, 0, 0, 10) });

        // Todos los productos de la comanda (nunca truncar ni ocultar)
        foreach (var item in order.Details)
        {
            var itemLabel = new Label
            {
                Text = $"{item.Quantity}×  {item.ProductName}",
                Font = ThemeTypography.KdsItem,
                ForeColor = ThemeColors.Ink,
                AutoSize = true,
                MaximumSize = new Size(304, 0),
                Margin = new Padding(0, 0, 0, string.IsNullOrWhiteSpace(item.Note) ? 6 : 2)
            };
            stack.Controls.Add(itemLabel);

            if (!string.IsNullOrWhiteSpace(item.Note))
            {
                var noteBox = new Label
                {
                    Text = $"Nota: {item.Note.Trim()}",
                    Font = ThemeTypography.Small,
                    ForeColor = ThemeColors.Warning,
                    BackColor = ThemeColors.WarningSurface,
                    Padding = new Padding(6, 3, 6, 3),
                    AutoSize = true,
                    MaximumSize = new Size(304, 0),
                    Margin = new Padding(14, 0, 0, 8)
                };
                stack.Controls.Add(noteBox);
            }
        }

        if (!string.IsNullOrWhiteSpace(order.Notes))
        {
            var generalNote = new Label
            {
                Text = $"Observación general: {order.Notes.Trim()}",
                Font = ThemeTypography.Small,
                ForeColor = ThemeColors.Warning,
                BackColor = ThemeColors.WarningSurface,
                Padding = new Padding(8, 5, 8, 5),
                AutoSize = true,
                MaximumSize = new Size(304, 0),
                Margin = new Padding(0, 4, 0, 10)
            };
            stack.Controls.Add(generalNote);
        }

        // Botón de acción directa según transición permitida
        if (order.Status == OrderStatus.Pending)
        {
            var startBtn = new SigerButton("Iniciar preparación", SigerButtonVariant.Primary)
            {
                Dock = DockStyle.Top,
                Height = 42,
                MinimumSize = new Size(0, 42),
                Margin = new Padding(0, 10, 0, 0)
            };
            startBtn.Click += async (_, _) => await TransitionOrderAsync(order, OrderStatus.InPreparation);
            stack.Controls.Add(startBtn);
        }
        else if (order.Status == OrderStatus.InPreparation)
        {
            var readyBtn = new SigerButton("Marcar como lista", SigerButtonVariant.Positive)
            {
                LeadingIcon = SigerIcon.Check,
                Dock = DockStyle.Top,
                Height = 42,
                MinimumSize = new Size(0, 42),
                Margin = new Padding(0, 10, 0, 0)
            };
            readyBtn.Click += async (_, _) => await TransitionOrderAsync(order, OrderStatus.Ready);
            stack.Controls.Add(readyBtn);
        }
        else if (order.Status == OrderStatus.Ready)
        {
            var readyHint = new Label
            {
                Text = "Lista para que el mesero la sirva.",
                Font = ThemeTypography.Small,
                ForeColor = ThemeColors.Success,
                AutoSize = true,
                Margin = new Padding(0, 10, 0, 0)
            };
            stack.Controls.Add(readyHint);
        }

        card.Controls.Add(stack);
        return card;
    }

    private Control BuildTopBar()
    {
        var bar = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 2,
            RowCount = 1,
            AutoSize = true,
            BackColor = ThemeColors.Canvas,
            Margin = new Padding(0, 0, 0, 10)
        };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        summaryLabel.Anchor = AnchorStyles.Left;

        var actions = new FlowLayoutPanel
        {
            AutoSize = true,
            WrapContents = false,
            BackColor = ThemeColors.Canvas,
            Margin = Padding.Empty
        };
        verifyUncertainButton.Margin = new Padding(0, 0, 8, 0);
        actions.Controls.Add(verifyUncertainButton);
        actions.Controls.Add(refreshButton);

        bar.Controls.Add(summaryLabel, 0, 0);
        bar.Controls.Add(actions, 1, 0);
        return bar;
    }

    private void SetBusy(bool busy)
    {
        refreshButton.Enabled = !busy;
        verifyUncertainButton.Enabled = !busy;
        cardsBoard.Enabled = !busy;
        UseWaitCursor = busy;
    }
}
