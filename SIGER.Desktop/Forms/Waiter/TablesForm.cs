using SIGER.Application.DTOs.Tables;
using SIGER.Desktop.Controls;
using SIGER.Desktop.DesignSystem;
using SIGER.Desktop.Services;
using SIGER.Domain.Enums;

namespace SIGER.Desktop.Forms.Waiter;

/// <summary>
/// Salón del Mesero por tarjetas visuales de mesas con acciones contextuales directas.
/// </summary>
internal sealed class TablesForm : UserControl
{
    private readonly TableApiService tables;

    private readonly SigerTabBar filterTabs = new();
    private readonly SigerButton refreshButton = new("&Actualizar", SigerButtonVariant.Secondary)
    {
        LeadingIcon = SigerIcon.Refresh,
        Height = 38,
        MinimumSize = new Size(118, 38),
        Padding = new Padding(14, 4, 14, 4)
    };
    private readonly Label summaryLabel = new()
    {
        Text = "Cargando mesas…",
        Font = ThemeTypography.Small,
        ForeColor = ThemeColors.Muted,
        AutoSize = true
    };
    private readonly SigerBanner feedback = new();
    private readonly SigerScrollFlowPanel cardsBoard = new()
    {
        MinCardWidth = 225,
        MaxCardWidth = 310,
        CardGap = 14
    };
    private readonly SigerEmptyState emptyState = new(
        "No hay mesas en este filtro",
        "Cambia el filtro superior o actualiza para ver todas las mesas del salón.",
        SigerIcon.Tables)
    {
        Dock = DockStyle.Top,
        Visible = false
    };

    private IReadOnlyList<TableDto> currentTables = [];
    private TableStatus? statusFilter;
    private bool hasLoaded;
    private bool showingSkeletons;
    private CancellationTokenSource? pendingOperation;

    internal event EventHandler<TableDto>? CreateOrderRequested;
    internal event EventHandler<TableDto>? ViewTableOrdersRequested;

    internal TablesForm(TableApiService tables)
    {
        this.tables = tables;
        Dock = DockStyle.Fill;
        BackColor = ThemeColors.Canvas;
        Font = ThemeTypography.Body;
        Margin = Padding.Empty;
        DoubleBuffered = true;

        filterTabs.SetTabs("Todas", "Disponibles", "Ocupadas", "Reservadas");
        filterTabs.SelectedIndexChanged += (_, idx) =>
        {
            statusFilter = idx switch
            {
                1 => TableStatus.Available,
                2 => TableStatus.Occupied,
                3 => TableStatus.Reserved,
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

        refreshButton.Click += async (_, _) => await RefreshTablesAsync();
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

    internal async Task RefreshTablesAsync(long? preferredTableId = null)
    {
        if (pendingOperation is not null) return;
        Form1.CancelOperationalRead(this);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Form1.GetModuleReadToken(this));
        pendingOperation = cts;
        SetBusy(true);
        feedback.Clear();
        if (!hasLoaded && currentTables.Count == 0)
            ShowSkeletons();

        try
        {
            await LoadTablesAsync(cts.Token, forceRender: true);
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
        pendingOperation is null ? LoadTablesAsync(token, forceRender: false) : Task.CompletedTask;

    private async Task LoadTablesAsync(CancellationToken token, bool forceRender)
    {
        var next = await tables.GetAllAsync(token);
        if (token.IsCancellationRequested || IsDisposed || (hasLoaded && !forceRender && TableApiService.SameTables(currentTables, next))) return;
        hasLoaded = true;
        showingSkeletons = false;
        currentTables = next;
        UpdateCounters();
        RenderCards();
    }

    private void ShowSkeletons()
    {
        if (showingSkeletons || IsDisposed) return;
        showingSkeletons = true;
        var cardW = cardsBoard.ComputeCardWidth();
        var cardH = ThemeMetrics.Scale(166, DeviceDpi);
        cardsBoard.BeginUpdate();
        try
        {
            emptyState.Visible = false;
            cardsBoard.Visible = true;
            while (cardsBoard.CardControls.Count > 0)
                cardsBoard.CardControls[cardsBoard.CardControls.Count - 1].Dispose();
            for (var i = 0; i < 6; i++)
                cardsBoard.CardControls.Add(new ProductSkeletonCard(cardW, cardH, SigerCardSkeletonVariant.SalonTable));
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

    private void UpdateCounters()
    {
        var available = currentTables.Count(t => t.Status == TableStatus.Available);
        var occupied = currentTables.Count(t => t.Status == TableStatus.Occupied);
        var reserved = currentTables.Count(t => t.Status == TableStatus.Reserved);

        filterTabs.UpdateTabText(0, $"Todas ({currentTables.Count})");
        filterTabs.UpdateTabText(1, $"Disponibles ({available})");
        filterTabs.UpdateTabText(2, $"Ocupadas ({occupied})");
        filterTabs.UpdateTabText(3, $"Reservadas ({reserved})");
        summaryLabel.Text = $"{available} disponibles · {occupied} ocupadas · {reserved} reservadas";
    }

    private void RenderCards()
    {
        var cardWidth = cardsBoard.ComputeCardWidth();
        cardsBoard.BeginUpdate();
        try
        {
            while (cardsBoard.CardControls.Count > 0)
                cardsBoard.CardControls[cardsBoard.CardControls.Count - 1].Dispose();

            var visible = statusFilter is { } st
                ? currentTables.Where(t => t.Status == st).ToArray()
                : currentTables;

            emptyState.Visible = visible.Count == 0;
            cardsBoard.Visible = visible.Count > 0;

            foreach (var table in visible)
            {
                var card = BuildTableCard(table);
                card.Width = cardWidth;
                cardsBoard.CardControls.Add(card);
            }
        }
        finally
        {
            cardsBoard.EndUpdate(resetScroll: false);
        }
    }

    private Control BuildTableCard(TableDto table)
    {
        var (tone, borderColor) = table.Status switch
        {
            TableStatus.Available => (SigerBadgeTone.Success, ThemeColors.Olive),
            TableStatus.Occupied => (SigerBadgeTone.Warning, ThemeColors.Warning),
            TableStatus.Reserved => (SigerBadgeTone.Accent, ThemeColors.WarmBrown),
            _ => (SigerBadgeTone.Neutral, ThemeColors.LineStrong)
        };

        var card = new SigerCard
        {
            Width = 236,
            Height = 166,
            CornerRadius = ThemeMetrics.RadiusMd,
            BorderColor = borderColor,
            Padding = new Padding(16, 14, 16, 14),
            Margin = new Padding(0, 0, 14, 14)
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

        // Fila 1: Número de mesa + estado
        var head = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 2,
            RowCount = 1,
            AutoSize = true,
            BackColor = ThemeColors.Surface,
            Margin = new Padding(0, 0, 0, 6)
        };
        head.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        head.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        head.Controls.Add(new Label
        {
            Text = $"Mesa {table.Number:00}",
            Font = ThemeTypography.SectionTitle,
            ForeColor = ThemeColors.Ink,
            AutoSize = true,
            Anchor = AnchorStyles.Left
        }, 0, 0);

        head.Controls.Add(new SigerStatusBadge(TableApiService.FormatStatus(table.Status), tone)
        {
            Anchor = AnchorStyles.Right
        }, 1, 0);

        layout.Controls.Add(head, 0, 0);

        // Fila 2: Capacidad y ubicación
        var locationText = string.IsNullOrWhiteSpace(table.Location) ? "Salón principal" : table.Location;
        var details = new Label
        {
            Text = $"{table.Capacity} personas · {locationText}",
            Font = ThemeTypography.Small,
            ForeColor = ThemeColors.Muted,
            AutoSize = true,
            MaximumSize = new Size(200, 0),
            Margin = Padding.Empty
        };
        layout.Controls.Add(details, 0, 1);

        // Fila 3: Acción contextual única permitida por el estado actual
        if (table.Status == TableStatus.Available)
        {
            var newOrderBtn = new SigerButton("Nueva orden", SigerButtonVariant.Primary)
            {
                Dock = DockStyle.Fill,
                Height = 36,
                MinimumSize = new Size(0, 36)
            };
            newOrderBtn.Click += (_, _) => CreateOrderRequested?.Invoke(this, table);
            layout.Controls.Add(newOrderBtn, 0, 2);
        }
        else if (table.Status == TableStatus.Occupied)
        {
            var viewOrdersBtn = new SigerButton("Ver órdenes", SigerButtonVariant.Secondary)
            {
                Dock = DockStyle.Fill,
                Height = 36,
                MinimumSize = new Size(0, 36)
            };
            viewOrdersBtn.Click += (_, _) => ViewTableOrdersRequested?.Invoke(this, table);
            layout.Controls.Add(viewOrdersBtn, 0, 2);
        }
        else if (table.Status == TableStatus.Reserved)
        {
            var reservedHint = new Label
            {
                Text = "Recibe la reserva en la pestaña Reservaciones.",
                Font = ThemeTypography.Small,
                ForeColor = ThemeColors.Terracotta,
                AutoSize = true,
                MaximumSize = new Size(200, 0)
            };
            layout.Controls.Add(reservedHint, 0, 2);
        }
        else
        {
            var outLbl = new Label
            {
                Text = "No disponible para servicio.",
                Font = ThemeTypography.Small,
                ForeColor = ThemeColors.Muted,
                AutoSize = true
            };
            layout.Controls.Add(outLbl, 0, 2);
        }

        card.Controls.Add(layout);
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
        refreshButton.Anchor = AnchorStyles.Right;
        bar.Controls.Add(summaryLabel, 0, 0);
        bar.Controls.Add(refreshButton, 1, 0);
        return bar;
    }

    private void SetBusy(bool busy)
    {
        refreshButton.Enabled = !busy;
        cardsBoard.Enabled = !busy;
        UseWaitCursor = busy;
    }
}
