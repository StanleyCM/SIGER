using System.Globalization;
using SIGER.Application.DTOs.Reports;
using SIGER.Desktop.Controls;
using SIGER.Desktop.DesignSystem;
using SIGER.Desktop.Helpers;
using SIGER.Desktop.Services;

namespace SIGER.Desktop.Forms.Admin;

/// <summary>
/// Centro de control editorial del Administrador: operación en vivo (ventas de hoy, salón, cocina),
/// rendimiento comercial con selector de período claramente diferenciado (Hoy / 7 días / 30 días),
/// gráfico de productos más vendidos reales y próximas reservaciones compactas.
/// </summary>
internal sealed class DashboardForm : UserControl
{
    private enum SalesPeriod { Today, Last7Days, Last30Days }

    private readonly ReportApiService reports;
    private readonly TableLayoutPanel content;
    private IReadOnlyList<DashboardReservationDto>? lastUpcoming;
    private DateTime? lastUpdatedAt;

    private readonly SigerScrollPanel scrollHost = new()
    {
        Dock = DockStyle.Fill,
        BackColor = ThemeColors.Canvas
    };

    private readonly SigerButton refreshButton = new("&Actualizar", SigerButtonVariant.Secondary)
    {
        LeadingIcon = SigerIcon.Refresh,
        ButtonSize = SigerButtonSize.Compact,
        MinimumSize = new Size(112, 32)
    };
    private readonly Label updatedAtLabel = new()
    {
        Text = "Resumen pendiente",
        Font = ThemeTypography.Small,
        ForeColor = ThemeColors.Muted,
        AutoSize = true
    };
    private readonly SigerBanner feedback = new();

    // Fila 1: 4 KPIs en vivo del día
    private readonly SigerKpiCard salesTodayCard = new("Ventas de hoy", icon: SigerIcon.Payments);
    private readonly SigerKpiCard tablesCard = new("Salón en vivo", icon: SigerIcon.Tables);
    private readonly SigerKpiCard kitchenCard = new("Cocina activa", icon: SigerIcon.Kitchen);
    private readonly SigerKpiCard reservationsCard = new("Reservaciones", icon: SigerIcon.Reservations);

    // Fila 2 (Izquierda): Rendimiento comercial con período seleccionable
    private SalesPeriod selectedPeriod = SalesPeriod.Last7Days;
    private readonly SigerButton periodTodayBtn = new("Hoy", SigerButtonVariant.Secondary) { ButtonSize = SigerButtonSize.Compact, MinimumSize = new Size(56, 30) };
    private readonly SigerButton period7Btn = new("7 días", SigerButtonVariant.Primary) { ButtonSize = SigerButtonSize.Compact, MinimumSize = new Size(64, 30) };
    private readonly SigerButton period30Btn = new("30 días", SigerButtonVariant.Secondary) { ButtonSize = SigerButtonSize.Compact, MinimumSize = new Size(70, 30) };
    private readonly SigerStatusBadge periodScopeBadge = new("HISTÓRICO · 7 DÍAS", SigerBadgeTone.Accent);
    private readonly Label periodRevenueValue = new() { Text = "—", Font = ThemeTypography.SectionTitle, ForeColor = ThemeColors.Ink, AutoSize = true };
    private readonly Label periodOrdersValue = new() { Text = "—", Font = ThemeTypography.SectionTitle, ForeColor = ThemeColors.Ink, AutoSize = true };
    private readonly Label periodAvgTicketValue = new() { Text = "—", Font = ThemeTypography.SectionTitle, ForeColor = ThemeColors.Terracotta, AutoSize = true };
    private readonly DashboardRevenueChart revenueChart = new() { Dock = DockStyle.Top, Visible = false };
    private readonly SigerSkeletonOverlay revenueChartSkeleton = new(SigerSkeletonLayout.RevenueChart) { Dock = DockStyle.Top, Height = 236, Visible = false };

    // Fila 2 (Derecha): Operación en vivo (mesas + cocina)
    private readonly DashboardFloorPulse floorPulse = new() { Dock = DockStyle.Top, Visible = false };
    private readonly SigerSkeletonOverlay floorPulseSkeleton = new(SigerSkeletonLayout.FloorAndKitchen) { Dock = DockStyle.Top, Height = 240, Visible = false };
    private readonly Label payableOrdersHint = new()
    {
        Text = "Datos de operación pendientes.",
        Font = ThemeTypography.Small,
        ForeColor = ThemeColors.Muted,
        AutoSize = true
    };

    // Fila 3: Próximas reservaciones (compacta)
    private readonly SigerStatusBadge upcomingCountBadge = new("—", SigerBadgeTone.Neutral);
    private readonly DataGridView upcomingReservationsGrid = new();
    private readonly Panel emptyReservationsBox = new()
    {
        Dock = DockStyle.Top,
        Height = 56,
        BackColor = ThemeColors.Cream,
        Visible = false,
        Margin = Padding.Empty
    };
    private readonly Panel reservationsGridHost = new()
    {
        Dock = DockStyle.Top,
        Height = 140,
        Visible = false,
        BackColor = ThemeColors.Surface,
        Margin = Padding.Empty
    };
    private readonly SigerSkeletonOverlay reservationsSkeleton = new(SigerSkeletonLayout.TableGrid, rowCount: 3)
    {
        Dock = DockStyle.Top,
        Height = 172,
        Visible = false
    };

    private SalesReportDto? cachedTodayReport;
    private CancellationTokenSource? pendingOperation;
    private CancellationTokenSource? periodRequestCts;
    private bool initialSkeletonsVisible;

    internal event EventHandler<(string SectionKey, int TabIndex)>? QuickNavigationRequested;

    internal DashboardForm(ReportApiService reports)
    {
        this.reports = reports;

        Dock = DockStyle.Fill;
        BackColor = ThemeColors.Canvas;
        Font = ThemeTypography.Body;
        Margin = Padding.Empty;
        DoubleBuffered = true;

        content = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 1,
            RowCount = 4,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = ThemeColors.Canvas,
            Padding = new Padding(0, 0, 6, 12),
            Margin = Padding.Empty
        };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        feedback.Dock = DockStyle.Top;
        feedback.Margin = new Padding(0, 0, 0, 10);
        content.Controls.Add(feedback, 0, 0);

        content.Controls.Add(BuildKpiRow(), 0, 1);
        content.Controls.Add(BuildBentoMainRow(), 0, 2);
        content.Controls.Add(BuildUpcomingReservationsCard(), 0, 3);

        scrollHost.ContentControls.Add(content);
        // Normal docking keeps the toolbar and scrollable body adjacent on resize.
        scrollHost.ContentControls.Add(BuildTopStrip());
        Controls.Add(scrollHost);

        refreshButton.Click += async (_, _) => await RefreshDashboardAsync();
        periodTodayBtn.Click += async (_, _) => await SelectPeriodAsync(SalesPeriod.Today);
        period7Btn.Click += async (_, _) => await SelectPeriodAsync(SalesPeriod.Last7Days);
        period30Btn.Click += async (_, _) => await SelectPeriodAsync(SalesPeriod.Last30Days);
        SetBusy(false);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            periodRequestCts?.Cancel();
            periodRequestCts?.Dispose();
            pendingOperation?.Cancel();
            pendingOperation?.Dispose();
        }
        base.Dispose(disposing);
    }

    internal void CancelRead()
    {
        pendingOperation?.Cancel();
        periodRequestCts?.Cancel();
    }

    internal async Task RefreshDashboardAsync()
    {
        if (pendingOperation is { IsCancellationRequested: false }) return;
        periodRequestCts?.Cancel();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Form1.GetModuleReadToken(this));
        pendingOperation = cts;
        SetBusy(true);
        feedback.Clear();
        updatedAtLabel.Text = lastUpdatedAt.HasValue ? "Actualizando centro de control…" : "Cargando centro de control…";
        if (!lastUpdatedAt.HasValue)
            SetInitialSkeletons(true);

        try
        {
            var period = selectedPeriod;
            var summary = await reports.GetDashboardAsync(PeriodDays(period), cts.Token);
            if (cts.IsCancellationRequested || IsDisposed) return;
            cachedTodayReport = period == SalesPeriod.Today ? summary.Period : null;
            scrollHost.BeginContentUpdate();
            content.SuspendLayout();
            try
            {
                SetInitialSkeletons(false);
                ApplySummary(summary, period);
            }
            finally
            {
                content.ResumeLayout(performLayout: true);
                scrollHost.EndContentUpdate();
            }
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            if (ReferenceEquals(pendingOperation, cts) && !IsDisposed && Visible && !lastUpdatedAt.HasValue)
                SetInitialSkeletons(false);
        }
        catch (ApiException error)
        {
            if (!cts.IsCancellationRequested && !IsDisposed)
            {
                if (!lastUpdatedAt.HasValue) SetInitialSkeletons(false);
                updatedAtLabel.Text = lastUpdatedAt is { } last ? $"Sin actualizar · Datos de las {last:t}" : "Resumen no disponible";
                if (!lastUpdatedAt.HasValue) payableOrdersHint.Text = "Datos de operación no disponibles.";
                feedback.ShowMessage(error.Message, SigerBannerTone.Error);
            }
        }
        finally
        {
            if (ReferenceEquals(pendingOperation, cts))
            {
                pendingOperation = null;
                if (!IsDisposed)
                {
                    if (cts.IsCancellationRequested && Visible)
                        updatedAtLabel.Text = lastUpdatedAt is { } last ? $"Última actualización: {last:t}" : "Resumen pendiente";
                    SetBusy(false);
                }
            }
        }
    }

    private void ApplySummary(DashboardSummaryDto summary, SalesPeriod period)
    {
        var today = summary.Today;
        var todayDetail = today.TotalOrders > 0
            ? $"{today.TotalOrders} pagos hoy · Ticket prom. {DesktopFormat.Money(today.TotalRevenue / today.TotalOrders)}"
            : $"Sin pagos hoy ({DesktopFormat.DateShort(ReportApiService.RestaurantDate(today.StartDate))})";
        salesTodayCard.SetData(DesktopFormat.Money(today.TotalRevenue), todayDetail, ThemeColors.Olive);

        var floor = summary.Floor;
        tablesCard.SetData($"{floor.Available} / {floor.Total}", $"{floor.Occupied} ocupadas · {floor.Reserved} reservadas");

        var kitchen = summary.Kitchen;
        var activeOrders = kitchen.Pending + kitchen.InPreparation + kitchen.Ready;
        kitchenCard.SetData(activeOrders.ToString(CultureInfo.InvariantCulture),
            activeOrders == 0 ? "Cocina al día" : $"{kitchen.Pending} pend. · {kitchen.InPreparation} prep. · {kitchen.Ready} listas",
            activeOrders > 0 ? ThemeColors.Terracotta : ThemeColors.Olive);

        var reservations = summary.Reservations;
        reservationsCard.SetData((reservations.Pending + reservations.Confirmed).ToString(CultureInfo.InvariantCulture),
            $"{reservations.Today} hoy · {reservations.Pending} pend. · {reservations.Confirmed} conf.");

        ApplyPeriodReport(summary.Period, period);
        floorPulse.SetData(floor, kitchen);
        floorPulse.Visible = true;
        payableOrdersHint.Text = summary.PayableOrders switch
        {
            0 => "Sin cuentas pendientes de cobro",
            1 => "1 cuenta lista para cobrar en caja",
            _ => $"{summary.PayableOrders} cuentas listas para cobrar en caja"
        };
        BindUpcomingReservations(reservations.Upcoming);
        lastUpdatedAt = DateTime.Now;
        updatedAtLabel.Text = $"En vivo · Actualizado a las {lastUpdatedAt:t}";
    }

    private async Task SelectPeriodAsync(SalesPeriod period)
    {
        if (pendingOperation is not null || !lastUpdatedAt.HasValue) return;
        periodRequestCts?.Cancel();
        if (selectedPeriod == period) return;
        feedback.Clear();

        var localToday = ReportApiService.RestaurantDate(DateTimeOffset.UtcNow);
        var (start, end) = ResolvePeriodRange(localToday, period);
        if (period == SalesPeriod.Today && cachedTodayReport is { } cached && cached.StartDate == start)
        {
            ApplyPeriodReport(cached, period);
            selectedPeriod = period;
            UpdatePeriodButtons();
            return;
        }

        using var request = new CancellationTokenSource();
        periodRequestCts = request;
        try
        {
            var report = await reports.GetSalesReportAsync(start, end, request.Token, limit: 6);
            if (request.IsCancellationRequested || IsDisposed) return;
            if (period == SalesPeriod.Today) cachedTodayReport = report;
            ApplyPeriodReport(report, period);
            selectedPeriod = period;
            UpdatePeriodButtons();
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (ApiException error)
        {
            if (!request.IsCancellationRequested && !IsDisposed)
                feedback.ShowMessage(error.Message, SigerBannerTone.Error);
        }
        finally
        {
            if (ReferenceEquals(periodRequestCts, request)) periodRequestCts = null;
        }
    }

    private static int PeriodDays(SalesPeriod period) => period switch
    {
        SalesPeriod.Today => 1,
        SalesPeriod.Last7Days => 7,
        _ => 30
    };

    private void ApplyPeriodReport(SalesReportDto report, SalesPeriod period)
    {
        var (badgeText, badgeTone, emptyText) = period switch
        {
            SalesPeriod.Today => ("HOY", SigerBadgeTone.Success, "Sin ventas registradas en el día de hoy."),
            SalesPeriod.Last7Days => ("HISTÓRICO · 7 DÍAS", SigerBadgeTone.Accent, "Sin ventas registradas en los últimos 7 días."),
            _ => ("HISTÓRICO · 30 DÍAS", SigerBadgeTone.Accent, "Sin ventas registradas en los últimos 30 días.")
        };

        periodScopeBadge.Text = badgeText;
        periodScopeBadge.Tone = badgeTone;

        var avgTicket = report.TotalOrders > 0 ? report.TotalRevenue / report.TotalOrders : 0m;
        periodRevenueValue.Text = DesktopFormat.Money(report.TotalRevenue);
        periodOrdersValue.Text = report.TotalOrders.ToString(CultureInfo.InvariantCulture);
        periodAvgTicketValue.Text = DesktopFormat.Money(avgTicket);

        revenueChart.SetData(report.TopSellingProducts.ToArray(), emptyText);
        revenueChart.Visible = true;
    }

    private void BindUpcomingReservations(IReadOnlyList<DashboardReservationDto> upcoming)
    {
        if (lastUpcoming?.SequenceEqual(upcoming) == true && (upcoming.Count == 0 || reservationsGridHost.Visible)) return;
        lastUpcoming = upcoming;
        upcomingCountBadge.Text = upcoming.Count == 1 ? "1 próxima" : $"{upcoming.Count} próximas";
        upcomingCountBadge.Tone = upcoming.Count > 0 ? SigerBadgeTone.Accent : SigerBadgeTone.Neutral;

        upcomingReservationsGrid.Rows.Clear();
        foreach (var r in upcoming.Take(6))
        {
            var guest = !string.IsNullOrWhiteSpace(r.ContactName)
                ? r.ContactName
                : r.UserId.HasValue ? $"Cliente #{r.UserId.Value}" : "Sin contacto";
            var tableText = r.TableNumber.HasValue ? $"Mesa {r.TableNumber.Value:00}" : $"Mesa {r.TableId}";
            upcomingReservationsGrid.Rows.Add(
                $"#{r.Id}",
                DesktopFormat.DateTimeShort(r.ReservationDateTime),
                tableText,
                r.NumberOfPeople.ToString(CultureInfo.InvariantCulture),
                ReservationApiService.FormatStatus(r.Status),
                guest);
        }

        var hasRows = upcoming.Count > 0;
        emptyReservationsBox.Visible = !hasRows;
        reservationsGridHost.Visible = hasRows;
        if (hasRows)
        {
            var visibleRows = Math.Min(6, upcoming.Count);
            var headerH = ThemeMetrics.Scale(42, DeviceDpi);
            var rowH = ThemeMetrics.Scale(46, DeviceDpi);
            reservationsGridHost.Height = Math.Clamp(headerH + visibleRows * rowH + 6, 130, 320);
        }
    }

    private static (DateTimeOffset Start, DateTimeOffset End) ResolvePeriodRange(DateOnly localToday, SalesPeriod period) => period switch
    {
        SalesPeriod.Today => ReportApiService.RestaurantDateRange(localToday, localToday),
        SalesPeriod.Last7Days => ReportApiService.RestaurantDateRange(localToday.AddDays(-6), localToday),
        _ => ReportApiService.RestaurantDateRange(localToday.AddDays(-29), localToday)
    };

    private void UpdatePeriodButtons()
    {
        periodTodayBtn.Variant = selectedPeriod == SalesPeriod.Today ? SigerButtonVariant.Primary : SigerButtonVariant.Secondary;
        period7Btn.Variant = selectedPeriod == SalesPeriod.Last7Days ? SigerButtonVariant.Primary : SigerButtonVariant.Secondary;
        period30Btn.Variant = selectedPeriod == SalesPeriod.Last30Days ? SigerButtonVariant.Primary : SigerButtonVariant.Secondary;
    }

    private Control BuildTopStrip()
    {
        var bar = new Panel
        {
            Dock = DockStyle.Top,
            Height = refreshButton.MinimumSize.Height + 12,
            BackColor = ThemeColors.Canvas,
            Margin = Padding.Empty,
            Padding = new Padding(0, 0, 6, 12)
        };

        var left = new FlowLayoutPanel
        {
            WrapContents = true,
            BackColor = ThemeColors.Canvas,
            Margin = Padding.Empty
        };
        updatedAtLabel.Margin = new Padding(0, 8, 16, 4);
        left.Controls.Add(updatedAtLabel);
        AddQuickAction(left, "Órdenes", SigerIcon.Orders, "orders", 0);
        AddQuickAction(left, "Catálogo", SigerIcon.Products, "catalog", 0);
        AddQuickAction(left, "Reportes", SigerIcon.Reports, "finance", 0);
        AddQuickAction(left, "Reservaciones", SigerIcon.Reservations, "salon", 1);

        bar.Controls.Add(left);
        bar.Controls.Add(refreshButton);

        // Measure the wrapped actions at their actual available width, not at the preferred width
        // of an AutoSize row with mixed percentage and automatic columns.
        var arranging = false;
        bar.Layout += (_, _) =>
        {
            var width = bar.ClientSize.Width - refreshButton.Width - bar.Padding.Right;
            if (arranging || width <= 0) return;
            arranging = true;
            try
            {
                var height = Math.Max(refreshButton.Height, left.GetPreferredSize(new Size(width, 0)).Height);
                left.SetBounds(0, 0, width, height);
                refreshButton.Location = new Point(width, 0);
                var totalHeight = height + bar.Padding.Bottom;
                if (bar.Height != totalHeight) bar.Height = totalHeight;
            }
            finally { arranging = false; }
        };
        updatedAtLabel.TextChanged += (_, _) => bar.PerformLayout();
        return bar;
    }

    private void AddQuickAction(FlowLayoutPanel host, string text, SigerIcon icon, string sectionKey, int tabIndex)
    {
        var btn = new SigerButton(text, SigerButtonVariant.Secondary)
        {
            LeadingIcon = icon,
            ButtonSize = SigerButtonSize.Compact,
            Margin = new Padding(0, 0, 6, 4)
        };
        btn.Click += (_, _) => QuickNavigationRequested?.Invoke(this, (sectionKey, tabIndex));
        host.Controls.Add(btn);
    }

    private Control BuildKpiRow()
    {
        var row = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 4,
            RowCount = 1,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = ThemeColors.Canvas,
            Margin = new Padding(0, 0, 0, 14)
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));

        salesTodayCard.Dock = DockStyle.Fill; salesTodayCard.Margin = new Padding(0, 0, 12, 0);
        tablesCard.Dock = DockStyle.Fill; tablesCard.Margin = new Padding(0, 0, 12, 0);
        kitchenCard.Dock = DockStyle.Fill; kitchenCard.Margin = new Padding(0, 0, 12, 0);
        reservationsCard.Dock = DockStyle.Fill; reservationsCard.Margin = Padding.Empty;

        row.Controls.Add(salesTodayCard, 0, 0);
        row.Controls.Add(tablesCard, 1, 0);
        row.Controls.Add(kitchenCard, 2, 0);
        row.Controls.Add(reservationsCard, 3, 0);
        return row;
    }

    private Control BuildBentoMainRow()
    {
        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 2,
            RowCount = 1,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = ThemeColors.Canvas,
            Margin = new Padding(0, 0, 0, 14)
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));

        var salesCard = BuildCommercialPerformanceCard();
        salesCard.Margin = new Padding(0, 0, 14, 0);
        var opsCard = BuildLiveOperationsCard();

        grid.Controls.Add(salesCard, 0, 0);
        grid.Controls.Add(opsCard, 1, 0);
        return grid;
    }

    private Control BuildCommercialPerformanceCard()
    {
        var card = new SigerCard
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            CornerRadius = ThemeMetrics.RadiusMd,
            Padding = new Padding(20, 18, 20, 16)
        };

        var stack = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 1,
            RowCount = 4,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = ThemeColors.Surface,
            Margin = Padding.Empty
        };
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        // Cabecera con título + badge de alcance + selector de período
        var header = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 2,
            RowCount = 1,
            AutoSize = true,
            BackColor = ThemeColors.Surface,
            Margin = new Padding(0, 0, 0, 12)
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var titleWrap = new FlowLayoutPanel
        {
            AutoSize = true,
            WrapContents = true,
            BackColor = ThemeColors.Surface,
            Margin = Padding.Empty
        };
        titleWrap.Controls.Add(new Label
        {
            Text = "Rendimiento comercial",
            Font = ThemeTypography.SectionTitle,
            ForeColor = ThemeColors.Ink,
            AutoSize = true,
            Margin = new Padding(0, 3, 10, 0)
        });
        periodScopeBadge.Margin = new Padding(0, 3, 0, 0);
        titleWrap.Controls.Add(periodScopeBadge);

        var switcher = new FlowLayoutPanel
        {
            AutoSize = true,
            WrapContents = false,
            BackColor = ThemeColors.Surface,
            Margin = Padding.Empty
        };
        periodTodayBtn.Margin = new Padding(0, 0, 4, 0);
        period7Btn.Margin = new Padding(0, 0, 4, 0);
        period30Btn.Margin = Padding.Empty;
        switcher.Controls.Add(periodTodayBtn);
        switcher.Controls.Add(period7Btn);
        switcher.Controls.Add(period30Btn);

        header.Controls.Add(titleWrap, 0, 0);
        header.Controls.Add(switcher, 1, 0);
        stack.Controls.Add(header, 0, 0);

        // Franja de 3 métricas del período seleccionado
        var metrics = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 3,
            RowCount = 1,
            AutoSize = true,
            BackColor = ThemeColors.Cream,
            Padding = new Padding(14, 10, 14, 10),
            Margin = new Padding(0, 0, 0, 14)
        };
        metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
        metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 26));
        metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 34));
        metrics.Controls.Add(BuildMiniMetric("Ingresos del período", periodRevenueValue), 0, 0);
        metrics.Controls.Add(BuildMiniMetric("Pagos completados", periodOrdersValue), 1, 0);
        metrics.Controls.Add(BuildMiniMetric("Ticket promedio", periodAvgTicketValue), 2, 0);
        stack.Controls.Add(metrics, 0, 1);

        // Subtítulo + gráfico horizontal de productos más vendidos
        var chartBlock = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 1,
            RowCount = 2,
            AutoSize = true,
            BackColor = ThemeColors.Surface,
            Margin = new Padding(0, 0, 0, 10)
        };
        chartBlock.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        chartBlock.Controls.Add(new Label
        {
            Text = "Productos más vendidos por ingresos",
            Font = ThemeTypography.Small,
            ForeColor = ThemeColors.Muted,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 8)
        }, 0, 0);
        chartBlock.Controls.Add(revenueChart, 0, 1);
        chartBlock.RowCount = 3;
        chartBlock.Controls.Add(revenueChartSkeleton, 0, 2);
        stack.Controls.Add(chartBlock, 0, 2);

        // Pie de tarjeta con acceso a reportes
        var footer = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft,
            BackColor = ThemeColors.Surface,
            Margin = Padding.Empty
        };
        var openReportsBtn = new SigerButton("Ver reportes completos", SigerButtonVariant.Ghost)
        {
            ButtonSize = SigerButtonSize.Compact,
            TrailingIcon = SigerIcon.ChevronRight
        };
        openReportsBtn.Click += (_, _) => QuickNavigationRequested?.Invoke(this, ("finance", 0));
        footer.Controls.Add(openReportsBtn);
        stack.Controls.Add(footer, 0, 3);

        card.Controls.Add(stack);
        return card;
    }

    private static Control BuildMiniMetric(string caption, Label valueLabel)
    {
        var box = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            AutoSize = true,
            BackColor = ThemeColors.Cream,
            Margin = Padding.Empty
        };
        box.Controls.Add(new Label
        {
            Text = caption,
            Font = ThemeTypography.Small,
            ForeColor = ThemeColors.Muted,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 2)
        }, 0, 0);
        valueLabel.Margin = Padding.Empty;
        box.Controls.Add(valueLabel, 0, 1);
        return box;
    }

    private Control BuildLiveOperationsCard()
    {
        var card = new SigerCard
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            CornerRadius = ThemeMetrics.RadiusMd,
            Padding = new Padding(20, 18, 20, 16)
        };

        var stack = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 1,
            RowCount = 3,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = ThemeColors.Surface,
            Margin = Padding.Empty
        };
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var header = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            WrapContents = true,
            BackColor = ThemeColors.Surface,
            Margin = new Padding(0, 0, 0, 12)
        };
        header.Controls.Add(new Label
        {
            Text = "Operación en vivo",
            Font = ThemeTypography.SectionTitle,
            ForeColor = ThemeColors.Ink,
            AutoSize = true,
            Margin = new Padding(0, 2, 10, 0)
        });
        header.Controls.Add(new SigerStatusBadge("TIEMPO REAL", SigerBadgeTone.Success) { Margin = new Padding(0, 2, 0, 0) });
        stack.Controls.Add(header, 0, 0);

        floorPulse.Margin = new Padding(0, 0, 0, 10);
        floorPulseSkeleton.Margin = new Padding(0, 0, 0, 10);
        stack.RowCount = 4;
        stack.Controls.Add(floorPulse, 0, 1);
        stack.Controls.Add(floorPulseSkeleton, 0, 2);

        var footer = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 2,
            RowCount = 1,
            AutoSize = true,
            BackColor = ThemeColors.Surface,
            Margin = new Padding(0, 4, 0, 0)
        };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        payableOrdersHint.Anchor = AnchorStyles.Left;
        var openSalonBtn = new SigerButton("Abrir salón", SigerButtonVariant.Ghost)
        {
            ButtonSize = SigerButtonSize.Compact,
            TrailingIcon = SigerIcon.ChevronRight,
            Anchor = AnchorStyles.Right
        };
        openSalonBtn.Click += (_, _) => QuickNavigationRequested?.Invoke(this, ("salon", 0));

        footer.Controls.Add(payableOrdersHint, 0, 0);
        footer.Controls.Add(openSalonBtn, 1, 0);
        stack.Controls.Add(footer, 0, 3);

        card.Controls.Add(stack);
        return card;
    }

    private Control BuildUpcomingReservationsCard()
    {
        var card = new SigerCard
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            CornerRadius = ThemeMetrics.RadiusMd,
            Padding = new Padding(20, 16, 20, 16)
        };

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 1,
            RowCount = 3,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = ThemeColors.Surface,
            Margin = Padding.Empty
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var header = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 2,
            RowCount = 1,
            AutoSize = true,
            BackColor = ThemeColors.Surface,
            Margin = new Padding(0, 0, 0, 10)
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var leftTitle = new FlowLayoutPanel
        {
            AutoSize = true,
            WrapContents = true,
            BackColor = ThemeColors.Surface,
            Margin = Padding.Empty
        };
        leftTitle.Controls.Add(new Label
        {
            Text = "Próximas reservaciones",
            Font = ThemeTypography.SectionTitle,
            ForeColor = ThemeColors.Ink,
            AutoSize = true,
            Margin = new Padding(0, 2, 10, 0)
        });
        upcomingCountBadge.Margin = new Padding(0, 3, 0, 0);
        leftTitle.Controls.Add(upcomingCountBadge);

        var openResBtn = new SigerButton("Ver todas", SigerButtonVariant.Ghost)
        {
            ButtonSize = SigerButtonSize.Compact,
            TrailingIcon = SigerIcon.ChevronRight,
            Anchor = AnchorStyles.Right
        };
        openResBtn.Click += (_, _) => QuickNavigationRequested?.Invoke(this, ("salon", 1));

        header.Controls.Add(leftTitle, 0, 0);
        header.Controls.Add(openResBtn, 1, 0);
        layout.Controls.Add(header, 0, 0);

        DesktopTheme.ConfigureFillGrid(upcomingReservationsGrid, "Próximas reservaciones");
        upcomingReservationsGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Id", HeaderText = "Reserva", FillWeight = 11 });
        upcomingReservationsGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "DateTime", HeaderText = "Fecha y hora", FillWeight = 22 });
        upcomingReservationsGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Table", HeaderText = "Mesa", FillWeight = 14 });
        upcomingReservationsGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "People", HeaderText = "Personas", FillWeight = 11 });
        upcomingReservationsGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Status", HeaderText = "Estado", FillWeight = 16 });
        upcomingReservationsGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Contact", HeaderText = "Cliente", FillWeight = 26 });

        reservationsGridHost.Controls.Add(upcomingReservationsGrid);
        layout.Controls.Add(reservationsGridHost, 0, 1);

        var emptyLbl = new Label
        {
            Text = "No hay reservaciones próximas programadas para hoy ni los próximos días.",
            Font = ThemeTypography.Small,
            ForeColor = ThemeColors.Muted,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter
        };
        emptyReservationsBox.Controls.Add(emptyLbl);
        layout.RowCount = 4;
        layout.Controls.Add(emptyReservationsBox, 0, 2);
        layout.Controls.Add(reservationsSkeleton, 0, 3);

        card.Controls.Add(layout);
        return card;
    }

    private void SetInitialSkeletons(bool show)
    {
        if (initialSkeletonsVisible == show) return;
        initialSkeletonsVisible = show;
        scrollHost.BeginContentUpdate();
        content.SuspendLayout();
        try
        {
            salesTodayCard.SetLoading(show);
            tablesCard.SetLoading(show);
            kitchenCard.SetLoading(show);
            reservationsCard.SetLoading(show);

            revenueChartSkeleton.Visible = show;
            floorPulseSkeleton.Visible = show;
            reservationsSkeleton.Visible = show;
            if (show)
            {
                revenueChart.Visible = false;
                floorPulse.Visible = false;
                reservationsGridHost.Visible = false;
                emptyReservationsBox.Visible = false;
            }
        }
        finally
        {
            content.ResumeLayout(performLayout: true);
            scrollHost.EndContentUpdate();
        }
    }

    private void SetBusy(bool busy)
    {
        refreshButton.Enabled = !busy;
        periodTodayBtn.Enabled = period7Btn.Enabled = period30Btn.Enabled = upcomingReservationsGrid.Enabled =
            !busy && lastUpdatedAt.HasValue;
        refreshButton.IsLoading = busy;
        UseWaitCursor = busy;
    }
}
