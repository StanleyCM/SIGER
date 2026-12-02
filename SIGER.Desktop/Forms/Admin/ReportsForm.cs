using System.Globalization;
using SIGER.Desktop.Controls;
using SIGER.Desktop.DesignSystem;
using SIGER.Desktop.Helpers;
using SIGER.Desktop.Services;

namespace SIGER.Desktop.Forms.Admin;

/// <summary>
/// Reportes financieros simplificados: rango de fechas, 2 KPIs en RD$ y tabla de productos más vendidos.
/// </summary>
internal sealed class ReportsForm : UserControl
{
    private readonly ReportApiService reports;

    private readonly SigerDatePicker startDatePicker = new() { Width = 142, AccessibleName = "Fecha inicial" };
    private readonly SigerDatePicker endDatePicker = new() { Width = 142, AccessibleName = "Fecha final" };
    private readonly SigerNumberInput limitInput = new() { Minimum = 1, Maximum = 100, Value = 10, Width = 112, AccessibleName = "Límite de productos" };
    private readonly SigerButton queryButton = new("&Consultar", SigerButtonVariant.Primary) { Height = 38, MinimumSize = new Size(112, 38) };

    private readonly SigerBanner feedback = new();
    private readonly SigerKpiCard revenueCard = new("Ingresos del período", icon: SigerIcon.Payments);
    private readonly SigerKpiCard ordersCard = new("Pagos completados", icon: SigerIcon.Orders);
    private readonly DataGridView topProductsGrid = new();
    private readonly SigerSkeletonOverlay gridSkeleton = new(SigerSkeletonLayout.TableGrid, rowCount: 6);
    private bool hasLoaded;
    private CancellationTokenSource? pendingOperation;

    internal ReportsForm(ReportApiService reports)
    {
        this.reports = reports;
        Dock = DockStyle.Fill;
        BackColor = ThemeColors.Canvas;
        Font = ThemeTypography.Body;
        Margin = Padding.Empty;
        DoubleBuffered = true;

        var today = ReportApiService.RestaurantDate(DateTimeOffset.UtcNow);
        startDatePicker.Value = today.AddDays(-7).ToDateTime(TimeOnly.MinValue);
        endDatePicker.Value = today.ToDateTime(TimeOnly.MinValue);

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

        root.Controls.Add(BuildToolbar(), 0, 0);

        feedback.Dock = DockStyle.Top;
        feedback.Margin = new Padding(0, 0, 0, 10);
        root.Controls.Add(feedback, 0, 1);

        root.Controls.Add(BuildKpiRow(), 0, 2);
        root.Controls.Add(BuildTopProductsCard(), 0, 3);
        Controls.Add(root);

        queryButton.Click += async (_, _) => await RunReportQueryAsync();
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

    internal async Task RunReportQueryAsync()
    {
        if (pendingOperation is not null) return;

        var localStart = DateOnly.FromDateTime(startDatePicker.Value);
        var localEnd = DateOnly.FromDateTime(endDatePicker.Value);
        if (localEnd < localStart)
        {
            feedback.ShowMessage("La fecha final no puede ser anterior a la inicial.", SigerBannerTone.Error);
            return;
        }

        var (startDto, endDto) = ReportApiService.RestaurantDateRange(localStart, localEnd);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Form1.GetModuleReadToken(this));
        pendingOperation = cts;
        SetBusy(true);
        feedback.Clear();
        if (!hasLoaded)
        {
            revenueCard.SetLoading(true);
            ordersCard.SetLoading(true);
            if (topProductsGrid.Parent is { } host)
                SigerSkeletonOverlay.ToggleOverlay(host, topProductsGrid, gridSkeleton, true);
        }

        try
        {
            var sales = await reports.GetSalesReportAsync(startDto, endDto, cts.Token, (int)limitInput.Value);
            if (cts.IsCancellationRequested || IsDisposed) return;

            hasLoaded = true;
            if (topProductsGrid.Parent is { } host)
                SigerSkeletonOverlay.ToggleOverlay(host, topProductsGrid, gridSkeleton, false);

            var rangeText = $"{DesktopFormat.DateShort(localStart)} – {DesktopFormat.DateShort(localEnd)}";
            revenueCard.SetData(DesktopFormat.Money(sales.TotalRevenue), rangeText, ThemeColors.Olive);
            ordersCard.SetData(sales.TotalOrders.ToString(CultureInfo.InvariantCulture), "Pagos confirmados en el período");

            topProductsGrid.Rows.Clear();
            var rank = 1;
            foreach (var p in sales.TopSellingProducts)
            {
                topProductsGrid.Rows.Add(
                    rank++,
                    p.ProductName,
                    p.QuantitySold.ToString(CultureInfo.InvariantCulture),
                    DesktopFormat.Money(p.Revenue));
            }
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            if (!IsDisposed && !hasLoaded) HideInitialSkeletons();
        }
        catch (ApiException ex)
        {
            if (!cts.IsCancellationRequested && !IsDisposed)
            {
                if (!hasLoaded) HideInitialSkeletons();
                feedback.ShowMessage(ex.Message, SigerBannerTone.Error);
            }
        }
        finally
        {
            pendingOperation = null;
            if (!IsDisposed) SetBusy(false);
        }
    }

    private void HideInitialSkeletons()
    {
        revenueCard.SetLoading(false);
        ordersCard.SetLoading(false);
        if (topProductsGrid.Parent is { } host)
            SigerSkeletonOverlay.ToggleOverlay(host, topProductsGrid, gridSkeleton, false);
    }

    private Control BuildToolbar()
    {
        var bar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            WrapContents = true,
            BackColor = ThemeColors.Canvas,
            Margin = new Padding(0, 0, 0, 12)
        };
        bar.Controls.Add(new Label { Text = "Desde", Font = ThemeTypography.Small, ForeColor = ThemeColors.Muted, AutoSize = true, Margin = new Padding(0, 10, 6, 0) });
        startDatePicker.Margin = new Padding(0, 0, 14, 4);
        bar.Controls.Add(startDatePicker);
        bar.Controls.Add(new Label { Text = "Hasta", Font = ThemeTypography.Small, ForeColor = ThemeColors.Muted, AutoSize = true, Margin = new Padding(0, 10, 6, 0) });
        endDatePicker.Margin = new Padding(0, 0, 14, 4);
        bar.Controls.Add(endDatePicker);
        bar.Controls.Add(new Label { Text = "Top", Font = ThemeTypography.Small, ForeColor = ThemeColors.Muted, AutoSize = true, Margin = new Padding(0, 10, 6, 0) });
        limitInput.Margin = new Padding(0, 0, 14, 4);
        bar.Controls.Add(limitInput);
        bar.Controls.Add(queryButton);
        return bar;
    }

    private Control BuildKpiRow()
    {
        var row = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 2,
            RowCount = 1,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = ThemeColors.Canvas,
            Margin = new Padding(0, 0, 0, 14)
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

        revenueCard.Dock = DockStyle.Fill; revenueCard.Margin = new Padding(0, 0, 12, 0);
        ordersCard.Dock = DockStyle.Fill; ordersCard.Margin = Padding.Empty;
        row.Controls.Add(revenueCard, 0, 0);
        row.Controls.Add(ordersCard, 1, 0);
        return row;
    }

    private Control BuildTopProductsCard()
    {
        var card = new SigerCard { Dock = DockStyle.Fill, CornerRadius = ThemeMetrics.RadiusMd, Padding = new Padding(18, 16, 18, 16) };
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = ThemeColors.Surface, Margin = Padding.Empty };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        layout.Controls.Add(new Label { Text = "Productos más vendidos", Font = ThemeTypography.Strong, ForeColor = ThemeColors.Ink, AutoSize = true, Margin = new Padding(0, 0, 0, 10) }, 0, 0);

        DesktopTheme.ConfigureFillGrid(topProductsGrid, "Productos más vendidos");
        topProductsGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Rank", HeaderText = "#", FillWeight = 10 });
        topProductsGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Product", HeaderText = "Producto", FillWeight = 50 });
        topProductsGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Qty", HeaderText = "Unidades", FillWeight = 18 });
        topProductsGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Revenue", HeaderText = "Total vendido", FillWeight = 22 });
        var gridHost = new Panel { Dock = DockStyle.Fill, BackColor = ThemeColors.Surface, Margin = Padding.Empty };
        gridHost.Controls.Add(topProductsGrid);
        layout.Controls.Add(gridHost, 0, 1);
        card.Controls.Add(layout);
        return card;
    }

    private void SetBusy(bool busy)
    {
        startDatePicker.Enabled = endDatePicker.Enabled = limitInput.Enabled = queryButton.Enabled = !busy;
        queryButton.IsLoading = busy;
        UseWaitCursor = busy;
    }
}
