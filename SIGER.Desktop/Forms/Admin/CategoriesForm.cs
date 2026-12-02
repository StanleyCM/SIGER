using SIGER.Application.DTOs.Categories;
using SIGER.Desktop.Controls;
using SIGER.Desktop.DesignSystem;
using SIGER.Desktop.Services;

namespace SIGER.Desktop.Forms.Admin;

/// <summary>
/// Categorías del Catálogo: listado limpio + modal bajo demanda.
/// </summary>
internal sealed class CategoriesForm : UserControl
{
    private readonly CategoryApiService categories;

    private readonly SigerButton refreshButton = new("&Actualizar", SigerButtonVariant.Secondary) { LeadingIcon = SigerIcon.Refresh, Height = 38, MinimumSize = new Size(118, 38) };
    private readonly SigerButton editButton = new("Editar", SigerButtonVariant.Secondary) { Height = 38, MinimumSize = new Size(88, 38), Enabled = false };
    private readonly SigerButton toggleButton = new("Desactivar", SigerButtonVariant.Secondary) { Height = 38, MinimumSize = new Size(106, 38), Enabled = false };
    private readonly SigerButton newButton = new("Nueva categoría", SigerButtonVariant.Primary) { LeadingIcon = SigerIcon.Plus, Height = 38, MinimumSize = new Size(156, 38) };

    private readonly SigerBanner feedback = new();
    private readonly DataGridView grid = new();
    private readonly SigerSkeletonOverlay gridSkeleton = new(SigerSkeletonLayout.TableGrid, rowCount: 6);
    private bool hasLoaded;

    private IReadOnlyList<CategoryDto> currentCategories = [];
    private CategoryDto? selectedCategory;
    private bool suppressSelectionChanged;
    private CancellationTokenSource? pendingOperation;

    internal CategoriesForm(CategoryApiService categories)
    {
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

        var card = new SigerCard { Dock = DockStyle.Fill, CornerRadius = ThemeMetrics.RadiusMd, Padding = new Padding(16, 14, 16, 14) };
        DesktopTheme.ConfigureFillGrid(grid, "Listado de categorías");
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Name", HeaderText = "Categoría", FillWeight = 32 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Description", HeaderText = "Descripción", FillWeight = 52 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Status", HeaderText = "Estado", FillWeight = 16 });
        card.Controls.Add(grid);
        root.Controls.Add(card, 0, 2);
        Controls.Add(root);

        refreshButton.Click += async (_, _) => await RefreshCategoriesAsync(selectedCategory?.Id);
        newButton.Click += async (_, _) => await OpenCategoryDialogAsync(null);
        editButton.Click += async (_, _) => { if (selectedCategory is not null) await OpenCategoryDialogAsync(selectedCategory); };
        toggleButton.Click += async (_, _) => await ToggleSelectedAsync();
        grid.SelectionChanged += (_, _) =>
        {
            if (suppressSelectionChanged) return;
            selectedCategory = grid.CurrentRow?.Tag as CategoryDto;
            UpdateButtons();
        };
        grid.CellDoubleClick += async (_, _) => { if (selectedCategory is not null) await OpenCategoryDialogAsync(selectedCategory); };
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

    internal async Task RefreshCategoriesAsync(long? preferredId = null)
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
            var page = await categories.GetPagedAsync(1, 200, cts.Token);
            if (cts.IsCancellationRequested || IsDisposed) return;

            hasLoaded = true;
            if (grid.Parent is { } h) SigerSkeletonOverlay.ToggleOverlay(h, grid, gridSkeleton, false);
            currentCategories = page.Items.OrderBy(c => c.Name).ToArray();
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

    private async Task OpenCategoryDialogAsync(CategoryDto? existing)
    {
        var isCreate = existing is null;
        using var dialog = new SigerDialog(isCreate ? "Nueva categoría" : $"Editar — {existing!.Name}", 460, 310);

        var name = new SigerTextBox { MaxLength = 100, PlaceholderText = "Nombre de categoría", Text = existing?.Name ?? "", Height = 38, MinimumSize = new Size(100, 38) };
        var desc = new SigerTextBox { MaxLength = 250, PlaceholderText = "Descripción (opcional)", Text = existing?.Description ?? "", Height = 38, MinimumSize = new Size(100, 38) };

        var stack = DesktopTheme.Stack();
        stack.Dock = DockStyle.Top;
        stack.BackColor = ThemeColors.Surface;
        stack.Controls.Add(Field("Nombre", name, 12));
        stack.Controls.Add(Field("Descripción (opcional)", desc, 4));
        dialog.SetBody(stack);

        var cancelBtn = new SigerButton("Cancelar", SigerButtonVariant.Secondary) { DialogResult = DialogResult.Cancel };
        var saveBtn = new SigerButton(isCreate ? "Crear categoría" : "Guardar cambios", SigerButtonVariant.Primary);
        dialog.AddFooterButton(saveBtn);
        dialog.AddFooterButton(cancelBtn);
        dialog.CancelButton = cancelBtn;

        saveBtn.Click += async (_, _) =>
        {
            saveBtn.Enabled = false;
            saveBtn.IsLoading = true;
            try
            {
                if (isCreate)
                {
                    await categories.CreateAsync(
                        name.Text.Trim(),
                        string.IsNullOrWhiteSpace(desc.Text) ? null : desc.Text.Trim(),
                        CancellationToken.None);
                }
                else
                {
                    await categories.UpdateAsync(
                        existing!.Id,
                        name.Text.Trim(),
                        string.IsNullOrWhiteSpace(desc.Text) ? null : desc.Text.Trim(),
                        CancellationToken.None);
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
            await RefreshCategoriesAsync(existing?.Id);
            feedback.ShowMessage("Categoría guardada correctamente.", SigerBannerTone.Success);
        }
    }

    private async Task ToggleSelectedAsync()
    {
        if (pendingOperation is not null || selectedCategory is not { } current) return;
        using var cts = new CancellationTokenSource();
        pendingOperation = cts;
        SetBusy(true);
        feedback.Clear();
        try
        {
            await categories.SetActiveAsync(current.Id, !current.IsActive, cts.Token);
            if (cts.IsCancellationRequested || IsDisposed) return;
            await RefreshCategoriesAsync(current.Id);
            feedback.ShowMessage($"Categoría {(current.IsActive ? "desactivada" : "activada")}.", SigerBannerTone.Success);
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
            for (var i = 0; i < currentCategories.Count; i++)
            {
                var c = currentCategories[i];
                var idx = grid.Rows.Add(c.Name, string.IsNullOrWhiteSpace(c.Description) ? "—" : c.Description, c.IsActive ? "Activa" : "Inactiva");
                grid.Rows[idx].Tag = c;
                if (preferredId.HasValue && c.Id == preferredId.Value) sel = idx;
            }
            if (sel >= 0) { grid.Rows[sel].Selected = true; selectedCategory = currentCategories[sel]; }
            else if (currentCategories.Count > 0) { grid.Rows[0].Selected = true; selectedCategory = currentCategories[0]; }
            else selectedCategory = null;
        }
        finally
        {
            suppressSelectionChanged = false;
        }
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        var has = selectedCategory is not null && pendingOperation is null;
        editButton.Enabled = toggleButton.Enabled = has;
        if (selectedCategory is not null)
            toggleButton.Text = selectedCategory.IsActive ? "Desactivar" : "Activar";
    }

    private Control BuildToolbar()
    {
        var bar = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, RowCount = 1, AutoSize = true, BackColor = ThemeColors.Canvas, Margin = new Padding(0, 0, 0, 12) };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.Controls.Add(refreshButton, 0, 0);

        var right = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = ThemeColors.Canvas };
        editButton.Margin = new Padding(0, 0, 8, 0);
        toggleButton.Margin = new Padding(0, 0, 8, 0);
        right.Controls.Add(editButton);
        right.Controls.Add(toggleButton);
        right.Controls.Add(newButton);
        bar.Controls.Add(right, 1, 0);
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
        refreshButton.Enabled = newButton.Enabled = grid.Enabled = !busy;
        UpdateButtons();
        UseWaitCursor = busy;
    }
}
