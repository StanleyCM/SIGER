using SIGER.Application.DTOs.Products;
using SIGER.Application.DTOs.Promotions;
using SIGER.Desktop.Controls;
using SIGER.Desktop.DesignSystem;
using SIGER.Desktop.Helpers;
using SIGER.Desktop.Services;

namespace SIGER.Desktop.Forms.Admin;

/// <summary>
/// Promociones del Catálogo: listado limpio + edición y productos asociados bajo demanda en modal.
/// </summary>
internal sealed class PromotionsForm : UserControl
{
    private const int DefaultPageSize = 20;
    private readonly PromotionApiService promotions;
    private readonly ProductApiService products;

    private readonly SigerToggle onlyActiveToggle = new("Solo vigentes", false);
    private readonly SigerButton refreshButton = new("&Actualizar", SigerButtonVariant.Secondary) { LeadingIcon = SigerIcon.Refresh, Height = 38, MinimumSize = new Size(118, 38) };
    private readonly SigerButton editButton = new("Editar", SigerButtonVariant.Secondary) { Height = 38, MinimumSize = new Size(86, 38), Enabled = false };
    private readonly SigerButton productsButton = new("Productos", SigerButtonVariant.Secondary) { Height = 38, MinimumSize = new Size(102, 38), Enabled = false };
    private readonly SigerButton toggleButton = new("Desactivar", SigerButtonVariant.Secondary) { Height = 38, MinimumSize = new Size(106, 38), Enabled = false };
    private readonly SigerButton newButton = new("Nueva promoción", SigerButtonVariant.Primary) { LeadingIcon = SigerIcon.Plus, Height = 38, MinimumSize = new Size(160, 38) };

    private readonly SigerBanner feedback = new();
    private readonly DataGridView grid = new();
    private readonly SigerSkeletonOverlay gridSkeleton = new(SigerSkeletonLayout.TableGrid, rowCount: 6);
    private bool hasLoaded;
    private readonly SigerButton prevPageButton = new("Anterior", SigerButtonVariant.Secondary) { ButtonSize = SigerButtonSize.Compact, MinimumSize = new Size(84, 32) };
    private readonly SigerButton nextPageButton = new("Siguiente", SigerButtonVariant.Secondary) { ButtonSize = SigerButtonSize.Compact, MinimumSize = new Size(84, 32) };
    private readonly Label pageStatusLabel = new() { Text = "Página 1 de 1", Font = ThemeTypography.Small, ForeColor = ThemeColors.Muted, AutoSize = true };

    private IReadOnlyList<PromotionDto> currentPromotions = [];
    private IReadOnlyList<ProductDto> catalogProducts = [];
    private PromotionDto? selectedPromotion;
    private int currentPage = 1;
    private int totalPages = 1;
    private int totalCount;
    private bool suppressSelectionChanged;
    private CancellationTokenSource? pendingOperation;

    internal PromotionsForm(PromotionApiService promotions, ProductApiService products)
    {
        this.promotions = promotions;
        this.products = products;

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

        onlyActiveToggle.CheckedChanged += async (_, _) => await LoadPromotionsAsync(1, null);
        refreshButton.Click += async (_, _) => await LoadPromotionsAsync(currentPage, selectedPromotion?.Id);
        newButton.Click += async (_, _) => await OpenPromotionDialogAsync(null);
        editButton.Click += async (_, _) => { if (selectedPromotion is not null) await OpenPromotionDialogAsync(selectedPromotion); };
        productsButton.Click += async (_, _) => { if (selectedPromotion is not null) await OpenProductsDialogAsync(selectedPromotion); };
        toggleButton.Click += async (_, _) => await ToggleSelectedAsync();
        prevPageButton.Click += async (_, _) => { if (currentPage > 1) await LoadPromotionsAsync(currentPage - 1, null); };
        nextPageButton.Click += async (_, _) => { if (currentPage < totalPages) await LoadPromotionsAsync(currentPage + 1, null); };

        grid.SelectionChanged += (_, _) =>
        {
            if (suppressSelectionChanged) return;
            selectedPromotion = grid.CurrentRow?.Tag as PromotionDto;
            UpdateButtons();
        };
        grid.CellDoubleClick += async (_, _) => { if (selectedPromotion is not null) await OpenPromotionDialogAsync(selectedPromotion); };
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

    internal async Task EnsureLoadedAsync() => await LoadPromotionsAsync(currentPage, selectedPromotion?.Id);

    private async Task LoadPromotionsAsync(int pageNumber, long? preferredId)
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
            if (catalogProducts.Count == 0)
            {
                var pPage = await products.GetPagedAsync(1, 200, null, cts.Token);
                if (!cts.IsCancellationRequested && !IsDisposed)
                    catalogProducts = pPage.Items.OrderBy(p => p.Name).ToArray();
            }

            if (onlyActiveToggle.Checked)
            {
                var active = await promotions.GetActiveAsync(null, cts.Token);
                if (cts.IsCancellationRequested || IsDisposed) return;
                currentPromotions = active.ToArray();
                currentPage = 1;
                totalPages = 1;
                totalCount = currentPromotions.Count;
            }
            else
            {
                var page = await promotions.GetPagedAsync(pageNumber, DefaultPageSize, cts.Token);
                if (cts.IsCancellationRequested || IsDisposed) return;
                currentPromotions = page.Items.ToArray();
                currentPage = page.PageNumber;
                totalPages = Math.Max(1, page.TotalPages);
                totalCount = page.TotalCount;
            }

            hasLoaded = true;
            if (grid.Parent is { } h) SigerSkeletonOverlay.ToggleOverlay(h, grid, gridSkeleton, false);
            BindGrid(preferredId);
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

    private async Task OpenPromotionDialogAsync(PromotionDto? existing)
    {
        var isCreate = existing is null;
        using var dialog = new SigerDialog(isCreate ? "Nueva promoción" : $"Editar — {existing!.Name}", 480, 440);

        var name = new SigerTextBox { MaxLength = 120, PlaceholderText = "Nombre de la promoción", Text = existing?.Name ?? "", Height = 38, MinimumSize = new Size(100, 38) };
        var discount = new SigerNumberInput { DecimalPlaces = 2, Minimum = 0.01m, Maximum = 100m, Increment = 5m, Value = existing?.DiscountPercentage ?? 10m, Dock = DockStyle.Top, AccessibleName = "Descuento" };
        var startPicker = new SigerDatePicker { Value = existing?.StartDate.ToLocalTime().Date ?? DateTime.Now.Date, Dock = DockStyle.Top, AccessibleName = "Fecha inicio" };
        var endPicker = new SigerDatePicker { Value = existing?.EndDate.ToLocalTime().Date ?? DateTime.Now.Date.AddDays(7), Dock = DockStyle.Top, AccessibleName = "Fecha fin" };
        var desc = new SigerTextBox { MaxLength = 300, PlaceholderText = "Descripción (opcional)", Text = existing?.Description ?? "", Height = 38, MinimumSize = new Size(100, 38) };
        var activeToggle = new SigerToggle("Activa al crear", true) { Visible = isCreate, Margin = new Padding(0, 4, 0, 0) };

        var stack = DesktopTheme.Stack();
        stack.Dock = DockStyle.Top;
        stack.BackColor = ThemeColors.Surface;
        stack.Controls.Add(Field("Nombre", name, 10));
        stack.Controls.Add(Field("Descuento (%)", discount, 10));
        stack.Controls.Add(TwoCol(Field("Inicio", startPicker), Field("Fin", endPicker)));
        stack.Controls.Add(Field("Descripción (opcional)", desc, 10));
        if (isCreate) stack.Controls.Add(activeToggle);
        dialog.SetBody(stack);

        var cancelBtn = new SigerButton("Cancelar", SigerButtonVariant.Secondary) { DialogResult = DialogResult.Cancel };
        var saveBtn = new SigerButton(isCreate ? "Crear promoción" : "Guardar cambios", SigerButtonVariant.Primary);
        dialog.AddFooterButton(saveBtn);
        dialog.AddFooterButton(cancelBtn);
        dialog.CancelButton = cancelBtn;

        saveBtn.Click += async (_, _) =>
        {
            saveBtn.Enabled = false;
            saveBtn.IsLoading = true;
            try
            {
                var startUtc = new DateTimeOffset(startPicker.Value.Date, DateTimeOffset.Now.Offset).ToUniversalTime();
                var endUtc = new DateTimeOffset(endPicker.Value.Date.AddDays(1).AddSeconds(-1), DateTimeOffset.Now.Offset).ToUniversalTime();
                if (isCreate)
                {
                    await promotions.CreateAsync(new CreatePromotionRequestDto
                    {
                        Name = name.Text.Trim(),
                        Description = string.IsNullOrWhiteSpace(desc.Text) ? null : desc.Text.Trim(),
                        DiscountPercentage = discount.Value,
                        StartDate = startUtc,
                        EndDate = endUtc,
                        IsActive = activeToggle.Checked
                    }, CancellationToken.None);
                }
                else
                {
                    await promotions.UpdateAsync(existing!.Id, new UpdatePromotionRequestDto
                    {
                        Name = name.Text.Trim(),
                        Description = string.IsNullOrWhiteSpace(desc.Text) ? null : desc.Text.Trim(),
                        DiscountPercentage = discount.Value,
                        StartDate = startUtc,
                        EndDate = endUtc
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
            await LoadPromotionsAsync(currentPage, existing?.Id);
            feedback.ShowMessage("Promoción guardada correctamente.", SigerBannerTone.Success);
        }
    }

    private async Task OpenProductsDialogAsync(PromotionDto promo)
    {
        using var dialog = new SigerDialog($"Productos en «{promo.Name}»", 520, 420);
        var assocGrid = new DataGridView();
        DesktopTheme.ConfigureGrid(assocGrid, "Productos asociados", 200);
        assocGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Product", HeaderText = "Producto", FillWeight = 100 });

        void RefreshAssoc(PromotionDto latest)
        {
            assocGrid.Rows.Clear();
            foreach (var p in latest.Products)
            {
                var idx = assocGrid.Rows.Add(p.ProductName);
                assocGrid.Rows[idx].Tag = p;
            }
        }
        RefreshAssoc(promo);

        var select = new SigerSelect { Width = 310, Height = 38, AccessibleName = "Producto a asociar" };
        var prodItems = catalogProducts.Select(p => (object)new ProductItem(p, $"{p.Name} ({DesktopFormat.Money(p.Price)})")).ToList();
        select.SetItems(prodItems, prodItems.Count > 0 ? 0 : -1);

        var addBtn = new SigerButton("Asociar", SigerButtonVariant.Primary) { Height = 38, MinimumSize = new Size(92, 38) };
        var removeBtn = new SigerButton("Quitar seleccionado", SigerButtonVariant.Danger) { Height = 36, MinimumSize = new Size(146, 36) };

        addBtn.Click += async (_, _) =>
        {
            if (select.SelectedItem is not ProductItem chosen) return;
            addBtn.Enabled = false;
            try
            {
                await promotions.AddProductAsync(promo.Id, chosen.Product.Id, CancellationToken.None);
                var updated = await promotions.GetByIdAsync(promo.Id, CancellationToken.None);
                RefreshAssoc(updated);
                dialog.Banner.ShowMessage($"«{chosen.Product.Name}» asociado.", SigerBannerTone.Success);
            }
            catch (ApiException ex) { dialog.Banner.ShowMessage(ex.Message, SigerBannerTone.Error); }
            finally { addBtn.Enabled = true; }
        };

        removeBtn.Click += async (_, _) =>
        {
            if (assocGrid.CurrentRow?.Tag is not PromotionProductDto chosen) return;
            removeBtn.Enabled = false;
            try
            {
                await promotions.RemoveProductAsync(promo.Id, chosen.ProductId, CancellationToken.None);
                var updated = await promotions.GetByIdAsync(promo.Id, CancellationToken.None);
                RefreshAssoc(updated);
                dialog.Banner.ShowMessage($"«{chosen.ProductName}» quitado.", SigerBannerTone.Info);
            }
            catch (ApiException ex) { dialog.Banner.ShowMessage(ex.Message, SigerBannerTone.Error); }
            finally { removeBtn.Enabled = true; }
        };

        var stack = DesktopTheme.Stack();
        stack.Dock = DockStyle.Top;
        stack.BackColor = ThemeColors.Surface;

        var addRow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, BackColor = ThemeColors.Surface, Margin = new Padding(0, 0, 0, 10) };
        select.Margin = new Padding(0, 0, 8, 0);
        addRow.Controls.Add(select);
        addRow.Controls.Add(addBtn);
        stack.Controls.Add(addRow);
        stack.Controls.Add(assocGrid);
        removeBtn.Margin = new Padding(0, 10, 0, 0);
        stack.Controls.Add(removeBtn);

        dialog.SetBody(stack);
        var closeBtn = new SigerButton("Cerrar", SigerButtonVariant.Secondary) { DialogResult = DialogResult.OK };
        dialog.AddFooterButton(closeBtn);
        dialog.CancelButton = closeBtn;
        dialog.ShowDialog(FindForm());

        await LoadPromotionsAsync(currentPage, promo.Id);
    }

    private async Task ToggleSelectedAsync()
    {
        if (pendingOperation is not null || selectedPromotion is not { } current) return;
        using var cts = new CancellationTokenSource();
        pendingOperation = cts;
        SetBusy(true);
        feedback.Clear();
        try
        {
            await promotions.SetActiveAsync(current.Id, !current.IsActive, cts.Token);
            if (cts.IsCancellationRequested || IsDisposed) return;
            await LoadPromotionsAsync(currentPage, current.Id);
            feedback.ShowMessage($"Promoción {(current.IsActive ? "desactivada" : "activada")}.", SigerBannerTone.Success);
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

    private void BindGrid(long? preferredId)
    {
        suppressSelectionChanged = true;
        try
        {
            grid.Rows.Clear();
            var sel = -1;
            for (var i = 0; i < currentPromotions.Count; i++)
            {
                var p = currentPromotions[i];
                var period = $"{DesktopFormat.DateShort(DateOnly.FromDateTime(p.StartDate.ToLocalTime().Date))} – {DesktopFormat.DateShort(DateOnly.FromDateTime(p.EndDate.ToLocalTime().Date))}";
                var idx = grid.Rows.Add(p.Name, $"{p.DiscountPercentage:0.##}%", period, $"{p.Products.Count}", p.IsActive ? "Activa" : "Inactiva");
                grid.Rows[idx].Tag = p;
                if (preferredId.HasValue && p.Id == preferredId.Value) sel = idx;
            }
            if (sel >= 0) { grid.Rows[sel].Selected = true; selectedPromotion = currentPromotions[sel]; }
            else if (currentPromotions.Count > 0) { grid.Rows[0].Selected = true; selectedPromotion = currentPromotions[0]; }
            else selectedPromotion = null;
        }
        finally
        {
            suppressSelectionChanged = false;
        }

        pageStatusLabel.Text = $"Página {currentPage} de {totalPages} · {totalCount} promociones";
        prevPageButton.Enabled = pendingOperation is null && currentPage > 1;
        nextPageButton.Enabled = pendingOperation is null && currentPage < totalPages;
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        var has = selectedPromotion is not null && pendingOperation is null;
        editButton.Enabled = productsButton.Enabled = toggleButton.Enabled = has;
        if (selectedPromotion is not null)
            toggleButton.Text = selectedPromotion.IsActive ? "Desactivar" : "Activar";
    }

    private Control BuildToolbar()
    {
        var bar = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, RowCount = 1, AutoSize = true, BackColor = ThemeColors.Canvas, Margin = new Padding(0, 0, 0, 12) };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var left = new FlowLayoutPanel { AutoSize = true, WrapContents = true, BackColor = ThemeColors.Canvas };
        onlyActiveToggle.Margin = new Padding(0, 2, 12, 0);
        left.Controls.Add(onlyActiveToggle);
        left.Controls.Add(refreshButton);

        var right = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = ThemeColors.Canvas };
        editButton.Margin = new Padding(0, 0, 6, 0);
        productsButton.Margin = new Padding(0, 0, 6, 0);
        toggleButton.Margin = new Padding(0, 0, 6, 0);
        right.Controls.Add(editButton);
        right.Controls.Add(productsButton);
        right.Controls.Add(toggleButton);
        right.Controls.Add(newButton);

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

        DesktopTheme.ConfigureFillGrid(grid, "Promociones");
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Name", HeaderText = "Promoción", FillWeight = 32 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Discount", HeaderText = "Descuento", FillWeight = 14 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Period", HeaderText = "Vigencia", FillWeight = 28 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Count", HeaderText = "Productos", FillWeight = 12 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Status", HeaderText = "Estado", FillWeight = 14 });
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

    private static Control TwoCol(Control left, Control right)
    {
        var row = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, RowCount = 1, AutoSize = true, BackColor = ThemeColors.Surface, Margin = new Padding(0, 0, 0, 10) };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        left.Dock = DockStyle.Fill; left.Margin = new Padding(0, 0, 6, 0);
        right.Dock = DockStyle.Fill; right.Margin = new Padding(6, 0, 0, 0);
        row.Controls.Add(left, 0, 0);
        row.Controls.Add(right, 1, 0);
        return row;
    }

    private static Control Field(string caption, Control input, int bottomMargin = 0)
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
        onlyActiveToggle.Enabled = refreshButton.Enabled = newButton.Enabled = grid.Enabled = !busy;
        UpdateButtons();
        UseWaitCursor = busy;
    }

    private sealed record ProductItem(ProductDto Product, string Label) { public override string ToString() => Label; }
}
