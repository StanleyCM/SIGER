using SIGER.Application.DTOs.Categories;
using SIGER.Application.DTOs.Products;
using SIGER.Desktop.Controls;
using SIGER.Desktop.DesignSystem;
using SIGER.Desktop.Helpers;
using SIGER.Desktop.Services;

namespace SIGER.Desktop.Forms.Admin;

/// <summary>
/// Catálogo visual de Productos: cuadrícula responsive con tarjetas reutilizables (pool),
/// skeletons discretos durante la carga inicial (cero pantallas blancas), imágenes con doble búfer
/// y aparición suave, y edición modal moderna.
/// </summary>
internal sealed class ProductsForm : UserControl
{
    private const int DefaultPageSize = 30;
    private const int InitialSkeletonCount = 8;

    private readonly ProductApiService products;
    private readonly CategoryApiService categories;

    private readonly SigerTextBox searchInput = new()
    {
        AccessibleName = "Buscar producto",
        PlaceholderText = "Buscar producto…",
        LeadingIcon = SigerIcon.Search,
        Width = 260,
        Height = 38,
        MinimumSize = new Size(190, 38)
    };
    private readonly SigerSelect categoryFilterSelect = new()
    {
        AccessibleName = "Filtrar por categoría",
        Width = 210,
        Height = 38,
        PlaceholderText = "Todas las categorías"
    };
    private readonly SigerButton refreshButton = new("&Actualizar", SigerButtonVariant.Secondary)
    {
        LeadingIcon = SigerIcon.Refresh,
        Height = 38,
        MinimumSize = new Size(118, 38)
    };
    private readonly SigerButton newButton = new("Nuevo producto", SigerButtonVariant.Primary)
    {
        LeadingIcon = SigerIcon.Plus,
        Height = 38,
        MinimumSize = new Size(154, 38)
    };

    private readonly SigerBanner feedback = new();
    private readonly SigerScrollFlowPanel cardsBoard = new()
    {
        MinCardWidth = 228,
        MaxCardWidth = 316,
        CardGap = 14
    };
    private readonly SigerEmptyState emptyState = new(
        "Sin productos para mostrar",
        "Prueba limpiando la búsqueda o cambia la categoría seleccionada.",
        SigerIcon.Products)
    {
        Dock = DockStyle.Top,
        Visible = false
    };

    private readonly SigerButton prevPageButton = new("Anterior", SigerButtonVariant.Secondary)
    {
        ButtonSize = SigerButtonSize.Compact,
        MinimumSize = new Size(88, 32)
    };
    private readonly SigerButton nextPageButton = new("Siguiente", SigerButtonVariant.Secondary)
    {
        ButtonSize = SigerButtonSize.Compact,
        MinimumSize = new Size(88, 32)
    };
    private readonly Label pageStatusLabel = new() { Text = "Cargando catálogo…", Font = ThemeTypography.Small, ForeColor = ThemeColors.Muted, AutoSize = true };

    private readonly List<ProductCatalogCard> cardPool = [];
    private readonly List<ProductSkeletonCard> skeletonCards = [];
    private bool showingSkeletons;

    private IReadOnlyList<CategoryDto> loadedCategories = [];
    private IReadOnlyList<ProductDto> currentProducts = [];
    private int currentPage = 1;
    private int totalPages = 1;
    private int totalCount;
    private bool initialized;
    private bool suppressFilterReload;
    private CancellationTokenSource? pendingOperation;
    private CancellationTokenSource? imageLoadCts;
    private bool searchPending;
    private readonly System.Windows.Forms.Timer searchDebounceTimer = new() { Interval = 180 };

    internal ProductsForm(ProductApiService products, CategoryApiService categories)
    {
        this.products = products;
        this.categories = categories;

        Dock = DockStyle.Fill;
        BackColor = ThemeColors.Canvas;
        Font = ThemeTypography.Body;
        Margin = Padding.Empty;
        DoubleBuffered = true;

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            BackColor = ThemeColors.Canvas,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        root.Controls.Add(BuildToolbar(), 0, 0);

        feedback.Dock = DockStyle.Top;
        feedback.Margin = new Padding(0, 0, 0, 10);
        root.Controls.Add(feedback, 0, 1);

        var boardHost = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = ThemeColors.Canvas,
            Margin = Padding.Empty
        };
        boardHost.Controls.Add(cardsBoard);
        boardHost.Controls.Add(emptyState);
        root.Controls.Add(boardHost, 0, 2);

        root.Controls.Add(BuildPager(), 0, 3);
        Controls.Add(root);

        searchDebounceTimer.Tick += (_, _) =>
        {
            searchDebounceTimer.Stop();
            if (!Visible || IsDisposed) return;
            searchPending = false;
            if (initialized) RenderProductCards();
        };
        searchInput.TextChanged += (_, _) =>
        {
            searchPending = true;
            searchDebounceTimer.Stop();
            if (Visible) searchDebounceTimer.Start();
        };
        categoryFilterSelect.SelectedIndexChanged += async (_, _) =>
        {
            if (initialized && !suppressFilterReload)
                await LoadProductsAsync(1);
        };
        refreshButton.Click += async (_, _) => await EnsureLoadedAsync();
        newButton.Click += async (_, _) => await OpenProductDialogAsync(null);
        prevPageButton.Click += async (_, _) => { if (currentPage > 1) await LoadProductsAsync(currentPage - 1); };
        nextPageButton.Click += async (_, _) => { if (currentPage < totalPages) await LoadProductsAsync(currentPage + 1); };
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
            pendingOperation?.Cancel();
            pendingOperation?.Dispose();
            foreach (var card in cardPool)
                if (!card.IsDisposed) card.Dispose();
            cardPool.Clear();
            foreach (var sk in skeletonCards)
                if (!sk.IsDisposed) sk.Dispose();
            skeletonCards.Clear();
        }
        base.Dispose(disposing);
    }

    internal async Task EnsureLoadedAsync() => await LoadProductsAsync(currentPage, reloadCategories: true);

    private async Task LoadProductsAsync(int pageNumber, bool reloadCategories = false)
    {
        if (pendingOperation is not null) return;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Form1.GetModuleReadToken(this));
        pendingOperation = cts;
        SetBusy(true);
        feedback.Clear();

        if (!initialized && currentProducts.Count == 0)
            ShowSkeletons();

        try
        {
            await LoadProductsPageAsync(pageNumber, reloadCategories, cts.Token);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested) { }
        catch (ApiException error)
        {
            if (!cts.IsCancellationRequested && !IsDisposed)
            {
                if (!initialized) HideSkeletons();
                feedback.ShowMessage(error.Message, SigerBannerTone.Error);
            }
        }
        finally
        {
            pendingOperation = null;
            if (!IsDisposed) SetBusy(false);
        }
    }

    private async Task LoadProductsPageAsync(int pageNumber, bool reloadCategories, CancellationToken token)
    {
        var categoryId = (categoryFilterSelect.SelectedItem as CategoryFilterItem)?.CategoryId;
        var needCategories = reloadCategories || loadedCategories.Count == 0;

        if (needCategories)
        {
            // Cargar categorías y productos en paralelo para minimizar el tiempo hasta el primer pintado.
            var catTask = categories.GetPagedAsync(1, 200, token);
            var prodTask = products.GetPagedAsync(pageNumber, DefaultPageSize, categoryId, token);
            await Task.WhenAll(catTask, prodTask);
            if (token.IsCancellationRequested || IsDisposed) return;

            loadedCategories = catTask.Result.Items.OrderBy(c => c.Name).ToArray();
            if (categoryId.HasValue && !loadedCategories.Any(category => category.Id == categoryId))
            {
                categoryId = null;
                pageNumber = 1;
                BindCategoryFilter(null);
                var fallbackPage = await products.GetPagedAsync(1, DefaultPageSize, null, token);
                if (token.IsCancellationRequested || IsDisposed) return;
                ApplyLoadedPage(fallbackPage);
                return;
            }

            BindCategoryFilter(categoryId);
            ApplyLoadedPage(prodTask.Result);
            return;
        }

        var page = await products.GetPagedAsync(pageNumber, DefaultPageSize, categoryId, token);
        if (token.IsCancellationRequested || IsDisposed) return;
        ApplyLoadedPage(page);
    }

    private void ApplyLoadedPage(SIGER.Application.Base.PaginatedResult<ProductDto> page)
    {
        currentProducts = page.Items.ToArray();
        currentPage = page.PageNumber;
        totalPages = Math.Max(1, page.TotalPages);
        totalCount = page.TotalCount;
        initialized = true;

        RenderProductCards();
        UpdatePager();
    }

    private void ShowSkeletons()
    {
        if (showingSkeletons || IsDisposed) return;
        showingSkeletons = true;

        var cardWidth = cardsBoard.ComputeCardWidth();
        var cardHeight = ProductCatalogCard.GetScaledHeight(DeviceDpi);

        cardsBoard.BeginUpdate();
        try
        {
            emptyState.Visible = false;
            cardsBoard.Visible = true;
            cardsBoard.CardControls.Clear();

            while (skeletonCards.Count < InitialSkeletonCount)
                skeletonCards.Add(new ProductSkeletonCard(cardWidth, cardHeight));

            foreach (var sk in skeletonCards)
            {
                sk.Width = cardWidth;
                sk.Height = cardHeight;
                sk.Visible = true;
                cardsBoard.CardControls.Add(sk);
            }
        }
        finally
        {
            cardsBoard.EndUpdate(resetScroll: true);
        }
    }

    private void HideSkeletons()
    {
        if (!showingSkeletons) return;
        showingSkeletons = false;
        foreach (var sk in skeletonCards)
            cardsBoard.CardControls.Remove(sk);
        cardsBoard.InvalidateCardLayout();
    }

    private void BindCategoryFilter(long? categoryId)
    {
        suppressFilterReload = true;
        try
        {
            var items = new List<object> { new CategoryFilterItem(null, "Todas las categorías") };
            foreach (var c in loadedCategories)
                items.Add(new CategoryFilterItem(c.Id, c.Name));
            categoryFilterSelect.SetItems(items, items.FindIndex(item => ((CategoryFilterItem)item).CategoryId == categoryId));
        }
        finally
        {
            suppressFilterReload = false;
        }
    }

    private void RenderProductCards()
    {
        imageLoadCts?.Cancel();
        imageLoadCts?.Dispose();
        imageLoadCts = new CancellationTokenSource();
        var loadToken = imageLoadCts.Token;

        var query = searchInput.Text.Trim();
        var visible = query.Length == 0
            ? currentProducts
            : currentProducts.Where(p =>
                p.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                p.CategoryName.Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();

        var cardWidth = cardsBoard.ComputeCardWidth();
        var cardHeight = ProductCatalogCard.GetScaledHeight(DeviceDpi);
        var actionsAllowed = pendingOperation is null;

        cardsBoard.BeginUpdate();
        try
        {
            if (showingSkeletons)
                HideSkeletons();

            emptyState.Visible = visible.Count == 0;
            cardsBoard.Visible = visible.Count > 0;

            while (cardPool.Count < visible.Count)
            {
                var created = new ProductCatalogCard
                {
                    Width = cardWidth,
                    Height = cardHeight
                };
                created.EditRequested += async (_, product) => await OpenProductDialogAsync(product);
                created.ToggleAvailabilityRequested += async (_, product) => await ToggleAvailabilityAsync(product);
                cardPool.Add(created);
            }

            // Reutilizar controles existentes sin destruir HWNDs ni provocar parpadeos.
            for (var i = 0; i < visible.Count; i++)
            {
                var card = cardPool[i];
                if (card.Width != cardWidth) card.Width = cardWidth;
                if (card.Height != cardHeight) card.Height = cardHeight;
                card.SetActionsEnabled(actionsAllowed);
                card.Bind(visible[i], loadToken);
                if (!cardsBoard.CardControls.Contains(card))
                    cardsBoard.CardControls.Add(card);
                if (!card.Visible) card.Visible = true;
                if (cardsBoard.CardControls.GetChildIndex(card) != i)
                    cardsBoard.CardControls.SetChildIndex(card, i);
            }

            for (var i = visible.Count; i < cardPool.Count; i++)
            {
                var unused = cardPool[i];
                if (unused.Visible) unused.Visible = false;
                if (cardsBoard.CardControls.Contains(unused))
                    cardsBoard.CardControls.Remove(unused);
            }
        }
        finally
        {
            cardsBoard.EndUpdate(resetScroll: true);
        }
    }

    private async Task ToggleAvailabilityAsync(ProductDto product)
    {
        if (pendingOperation is not null) return;
        using var cts = new CancellationTokenSource();
        pendingOperation = cts;
        SetBusy(true);
        feedback.Clear();
        var updated = false;

        try
        {
            await products.ChangeAvailabilityAsync(product.Id, !product.IsAvailable, product.Version, cts.Token);
            updated = true;
            if (cts.IsCancellationRequested || IsDisposed) return;
            await LoadProductsPageAsync(currentPage, reloadCategories: false, cts.Token);
            if (!cts.IsCancellationRequested && !IsDisposed)
                feedback.ShowMessage($"{product.Name}: {(product.IsAvailable ? "marcado como agotado" : "disponible")}.", SigerBannerTone.Success);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested) { }
        catch (ApiException ex)
        {
            if (!cts.IsCancellationRequested && !IsDisposed)
                feedback.ShowMessage(updated ? "El cambio se guardó. Actualiza el catálogo para verificar el estado." : ex.Message,
                    updated ? SigerBannerTone.Warning : SigerBannerTone.Error);
        }
        finally
        {
            pendingOperation = null;
            if (!IsDisposed) SetBusy(false);
        }
    }

    private async Task OpenProductDialogAsync(ProductDto? existing)
    {
        if (pendingOperation is not null) return;

        var isCreate = existing is null;
        using var dialog = new SigerDialog(isCreate ? "Nuevo producto" : $"Editar — {existing!.Name}", 520, 520);

        var catSelect = new SigerSelect { Dock = DockStyle.Top, AccessibleName = "Categoría" };
        var catItems = new List<object>();
        var catIdx = 0;
        for (var i = 0; i < loadedCategories.Count; i++)
        {
            catItems.Add(new CategoryItem(loadedCategories[i], loadedCategories[i].Name));
            if (existing is not null && loadedCategories[i].Id == existing.CategoryId) catIdx = i;
        }
        catSelect.SetItems(catItems, catItems.Count > 0 ? catIdx : -1);

        var name = new SigerTextBox { MaxLength = 120, PlaceholderText = "Nombre del producto", Text = existing?.Name ?? "", Height = 38, MinimumSize = new Size(100, 38) };
        var price = new SigerNumberInput { DecimalPlaces = 2, Minimum = 0m, Maximum = 999999.99m, Increment = 25m, Value = existing?.Price ?? 0m, Dock = DockStyle.Top, AccessibleName = "Precio" };
        var desc = new SigerTextBox { MaxLength = 300, PlaceholderText = "Descripción breve (opcional)", Text = existing?.Description ?? "", Height = 38, MinimumSize = new Size(100, 38) };
        var imageUrl = new SigerTextBox { MaxLength = 500, PlaceholderText = "URL de fotografía (opcional)", Text = existing?.ImageUrl ?? "", Height = 38, MinimumSize = new Size(100, 38) };
        var availableToggle = new SigerToggle("Disponible al crear", true) { Visible = isCreate, Margin = new Padding(0, 4, 0, 0) };

        var stack = DesktopTheme.Stack();
        stack.Dock = DockStyle.Top;
        stack.BackColor = ThemeColors.Surface;

        stack.Controls.Add(Field("Categoría", catSelect, 10));
        stack.Controls.Add(Field("Nombre", name, 10));
        stack.Controls.Add(Field("Precio (RD$)", price, 10));
        stack.Controls.Add(Field("Descripción (opcional)", desc, 10));
        stack.Controls.Add(Field("Fotografía (URL)", imageUrl, 10));
        if (isCreate) stack.Controls.Add(availableToggle);

        dialog.SetBody(stack);

        var cancelBtn = new SigerButton("Cancelar", SigerButtonVariant.Secondary) { DialogResult = DialogResult.Cancel };
        var saveBtn = new SigerButton(isCreate ? "Crear producto" : "Guardar cambios", SigerButtonVariant.Primary);
        dialog.AddFooterButton(saveBtn);
        dialog.AddFooterButton(cancelBtn);
        dialog.CancelButton = cancelBtn;

        saveBtn.Click += async (_, _) =>
        {
            if (catSelect.SelectedItem is not CategoryItem { Category: var cat })
            {
                dialog.Banner.ShowMessage("Selecciona una categoría válida.", SigerBannerTone.Error);
                return;
            }
            saveBtn.Enabled = false;
            saveBtn.IsLoading = true;
            try
            {
                if (isCreate)
                {
                    await products.CreateAsync(new CreateProductRequestDto
                    {
                        CategoryId = cat.Id,
                        Name = name.Text.Trim(),
                        Description = string.IsNullOrWhiteSpace(desc.Text) ? null : desc.Text.Trim(),
                        Price = price.Value,
                        ImageUrl = string.IsNullOrWhiteSpace(imageUrl.Text) ? null : imageUrl.Text.Trim(),
                        IsAvailable = availableToggle.Checked
                    }, CancellationToken.None);
                }
                else
                {
                    await products.UpdateAsync(existing!.Id, new UpdateProductRequestDto
                    {
                        CategoryId = cat.Id,
                        Name = name.Text.Trim(),
                        Description = string.IsNullOrWhiteSpace(desc.Text) ? null : desc.Text.Trim(),
                        Price = price.Value,
                        ImageUrl = string.IsNullOrWhiteSpace(imageUrl.Text) ? null : imageUrl.Text.Trim(),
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
            await LoadProductsAsync(currentPage);
            feedback.ShowMessage("Producto guardado correctamente.", SigerBannerTone.Success);
        }
    }

    private void UpdatePager()
    {
        pageStatusLabel.Text = initialized
            ? $"Página {currentPage} de {totalPages}  ·  {totalCount} productos"
            : "Cargando catálogo…";
        prevPageButton.Enabled = pendingOperation is null && currentPage > 1;
        nextPageButton.Enabled = pendingOperation is null && currentPage < totalPages;
    }

    private Control BuildToolbar()
    {
        var bar = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 0,
            ColumnCount = 2,
            RowCount = 1,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = ThemeColors.Canvas,
            Margin = new Padding(0, 0, 0, 12)
        };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var left = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            Height = 0,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            BackColor = ThemeColors.Canvas,
            Margin = Padding.Empty
        };
        searchInput.Margin = new Padding(0, 0, 10, 4);
        categoryFilterSelect.Margin = new Padding(0, 0, 10, 4);
        refreshButton.Margin = new Padding(0, 0, 8, 4);
        left.Controls.Add(searchInput);
        left.Controls.Add(categoryFilterSelect);
        left.Controls.Add(refreshButton);

        newButton.Anchor = AnchorStyles.Right | AnchorStyles.Top;
        bar.Controls.Add(left, 0, 0);
        bar.Controls.Add(newButton, 1, 0);
        return bar;
    }

    private Control BuildPager()
    {
        var bar = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            AutoSize = true,
            BackColor = ThemeColors.Canvas,
            Margin = new Padding(0, 10, 0, 0)
        };
        prevPageButton.Margin = new Padding(0, 0, 8, 0);
        nextPageButton.Margin = new Padding(0, 0, 14, 0);
        pageStatusLabel.Margin = new Padding(0, 7, 0, 0);
        bar.Controls.Add(prevPageButton);
        bar.Controls.Add(nextPageButton);
        bar.Controls.Add(pageStatusLabel);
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
        searchInput.Enabled = categoryFilterSelect.Enabled = refreshButton.Enabled = newButton.Enabled = !busy;
        refreshButton.IsLoading = busy && initialized;
        // Mantener visibles las tarjetas actuales durante una actualización, pero bloquear sus acciones
        // para impedir que el usuario ejecute acciones sobre datos en proceso de refresco.
        foreach (var card in cardPool)
            card.SetActionsEnabled(!busy);
        UpdatePager();
        UseWaitCursor = busy;
    }

    private sealed record CategoryFilterItem(long? CategoryId, string Label) { public override string ToString() => Label; }
    private sealed record CategoryItem(CategoryDto Category, string Label) { public override string ToString() => Label; }
}
