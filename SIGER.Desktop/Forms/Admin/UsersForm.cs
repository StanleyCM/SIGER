using SIGER.Application.DTOs.Roles;
using SIGER.Application.DTOs.Users;
using SIGER.Desktop.Controls;
using SIGER.Desktop.DesignSystem;
using SIGER.Desktop.Services;

namespace SIGER.Desktop.Forms.Admin;

/// <summary>
/// Gestión de Equipo (Usuarios): listado limpio a ancho completo con creación/edición en modal bajo demanda.
/// </summary>
internal sealed class UsersForm : UserControl
{
    private const int DefaultPageSize = 20;
    private readonly UserApiService users;

    private readonly SigerTextBox searchInput = new()
    {
        AccessibleName = "Buscar empleado por nombre o correo",
        MaxLength = 100,
        PlaceholderText = "Buscar por nombre o correo…",
        LeadingIcon = SigerIcon.Search,
        Width = 260,
        Height = 38,
        MinimumSize = new Size(200, 38)
    };
    private readonly SigerSelect activeFilterSelect = new() { AccessibleName = "Filtrar por estado", Width = 148, Height = 38 };
    private readonly SigerButton searchButton = new("&Buscar", SigerButtonVariant.Secondary) { LeadingIcon = SigerIcon.Search, Height = 38, MinimumSize = new Size(104, 38) };
    private readonly SigerButton editButton = new("Editar", SigerButtonVariant.Secondary) { Height = 38, MinimumSize = new Size(88, 38), Enabled = false };
    private readonly SigerButton toggleStatusButton = new("Desactivar", SigerButtonVariant.Secondary) { Height = 38, MinimumSize = new Size(106, 38), Enabled = false };
    private readonly SigerButton newButton = new("Nuevo empleado", SigerButtonVariant.Primary) { LeadingIcon = SigerIcon.Plus, Height = 38, MinimumSize = new Size(156, 38) };

    private readonly SigerBanner feedback = new();
    private readonly DataGridView grid = new();
    private readonly SigerSkeletonOverlay gridSkeleton = new(SigerSkeletonLayout.TableGrid, rowCount: 7);
    private bool hasLoaded;
    private readonly SigerButton prevPageButton = new("Anterior", SigerButtonVariant.Secondary) { ButtonSize = SigerButtonSize.Compact, MinimumSize = new Size(84, 32) };
    private readonly SigerButton nextPageButton = new("Siguiente", SigerButtonVariant.Secondary) { ButtonSize = SigerButtonSize.Compact, MinimumSize = new Size(84, 32) };
    private readonly Label pageStatusLabel = new() { Text = "Página 1 de 1", Font = ThemeTypography.Small, ForeColor = ThemeColors.Muted, AutoSize = true };

    private IReadOnlyList<RoleDto> availableRoles = [];
    private IReadOnlyList<UserDto> currentUsers = [];
    private UserDto? selectedUser;
    private int currentPage = 1;
    private int totalPages = 1;
    private int totalCount;
    private bool suppressSelectionChanged;
    private CancellationTokenSource? pendingOperation;

    internal UsersForm(UserApiService users)
    {
        this.users = users;
        Dock = DockStyle.Fill;
        BackColor = ThemeColors.Canvas;
        Font = ThemeTypography.Body;
        Margin = Padding.Empty;
        DoubleBuffered = true;

        activeFilterSelect.SetItems(new object[]
        {
            new ActiveFilterItem(null, "Todos"),
            new ActiveFilterItem(true, "Activos"),
            new ActiveFilterItem(false, "Inactivos")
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

        searchButton.Click += async (_, _) => await LoadUsersAsync(1, selectedUser?.Id);
        activeFilterSelect.SelectedIndexChanged += async (_, _) => { if (IsHandleCreated) await LoadUsersAsync(1, null); };
        prevPageButton.Click += async (_, _) => { if (currentPage > 1) await LoadUsersAsync(currentPage - 1, null); };
        nextPageButton.Click += async (_, _) => { if (currentPage < totalPages) await LoadUsersAsync(currentPage + 1, null); };
        newButton.Click += async (_, _) => await OpenUserDialogAsync(null);
        editButton.Click += async (_, _) => { if (selectedUser is not null) await OpenUserDialogAsync(selectedUser); };
        toggleStatusButton.Click += async (_, _) => await ToggleSelectedUserStatusAsync();

        grid.SelectionChanged += (_, _) =>
        {
            if (suppressSelectionChanged) return;
            selectedUser = grid.CurrentRow?.Tag as UserDto;
            UpdateSelectionButtons();
        };
        grid.CellDoubleClick += async (_, _) => { if (selectedUser is not null) await OpenUserDialogAsync(selectedUser); };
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

    internal async Task EnsureLoadedAsync() => await LoadUsersAsync(currentPage, selectedUser?.Id);

    private async Task LoadUsersAsync(int pageNumber, long? preferredUserId)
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
            if (availableRoles.Count == 0)
            {
                var roles = await users.GetRolesAsync(cts.Token);
                if (cts.IsCancellationRequested || IsDisposed) return;
                availableRoles = roles.OrderBy(r => r.Name).ToArray();
            }

            var isActive = (activeFilterSelect.SelectedItem as ActiveFilterItem)?.IsActive;
            var page = await users.GetPagedAsync(pageNumber, DefaultPageSize, searchInput.Text, isActive, cts.Token);
            if (cts.IsCancellationRequested || IsDisposed) return;

            hasLoaded = true;
            if (grid.Parent is { } h) SigerSkeletonOverlay.ToggleOverlay(h, grid, gridSkeleton, false);
            currentUsers = page.Items.ToArray();
            currentPage = page.PageNumber;
            totalPages = Math.Max(1, page.TotalPages);
            totalCount = page.TotalCount;

            BindGrid(preferredUserId);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            if (!IsDisposed && !hasLoaded && grid.Parent is { } h) SigerSkeletonOverlay.ToggleOverlay(h, grid, gridSkeleton, false);
        }
        catch (ApiException error)
        {
            if (!cts.IsCancellationRequested && !IsDisposed)
            {
                if (!hasLoaded && grid.Parent is { } h) SigerSkeletonOverlay.ToggleOverlay(h, grid, gridSkeleton, false);
                feedback.ShowMessage(error.Message, SigerBannerTone.Error);
            }
        }
        finally
        {
            pendingOperation = null;
            if (!IsDisposed) SetBusy(false);
        }
    }

    private async Task OpenUserDialogAsync(UserDto? existing)
    {
        var isCreate = existing is null;
        using var dialog = new SigerDialog(isCreate ? "Nuevo empleado" : $"Editar — {existing!.FirstName} {existing.LastName}", 500, isCreate ? 470 : 400);

        var firstName = new SigerTextBox { MaxLength = 100, PlaceholderText = "Nombre", Text = existing?.FirstName ?? "", Height = 38, MinimumSize = new Size(100, 38) };
        var lastName = new SigerTextBox { MaxLength = 100, PlaceholderText = "Apellido", Text = existing?.LastName ?? "", Height = 38, MinimumSize = new Size(100, 38) };
        var email = new SigerTextBox { MaxLength = 150, PlaceholderText = "correo@restaurante.com", Text = existing?.Email ?? "", Height = 38, MinimumSize = new Size(100, 38) };
        var phone = new SigerTextBox { MaxLength = 30, PlaceholderText = "Opcional", Text = existing?.Phone ?? "", Height = 38, MinimumSize = new Size(100, 38) };
        var password = new SigerTextBox(passwordField: true) { MaxLength = 128, PlaceholderText = "Contraseña inicial", Height = 38, MinimumSize = new Size(100, 38) };
        var roleSelect = new SigerSelect { Dock = DockStyle.Top, AccessibleName = "Rol" };
        var roleItems = new List<object>();
        var selectedRoleIdx = 0;
        for (var i = 0; i < availableRoles.Count; i++)
        {
            roleItems.Add(new RoleComboItem(availableRoles[i], availableRoles[i].Name));
            if (existing is not null && availableRoles[i].Id == existing.RoleId) selectedRoleIdx = i;
        }
        roleSelect.SetItems(roleItems, roleItems.Count > 0 ? selectedRoleIdx : -1);

        var form = DesktopTheme.Stack();
        form.Dock = DockStyle.Top;
        form.BackColor = ThemeColors.Surface;

        form.Controls.Add(TwoCol(Field("Nombre", firstName), Field("Apellido", lastName)));
        form.Controls.Add(Field("Correo electrónico", email, 12));
        form.Controls.Add(TwoCol(Field("Rol", roleSelect), Field("Teléfono (opcional)", phone)));
        if (isCreate)
            form.Controls.Add(Field("Contraseña inicial", password, 6));

        dialog.SetBody(form);

        var cancelBtn = new SigerButton("Cancelar", SigerButtonVariant.Secondary) { DialogResult = DialogResult.Cancel };
        var saveBtn = new SigerButton(isCreate ? "Crear empleado" : "Guardar cambios", SigerButtonVariant.Primary);
        dialog.AddFooterButton(saveBtn);
        dialog.AddFooterButton(cancelBtn);
        dialog.CancelButton = cancelBtn;

        UserDto? savedUser = null;
        saveBtn.Click += async (_, _) =>
        {
            if (roleSelect.SelectedItem is not RoleComboItem { Role: var role })
            {
                dialog.Banner.ShowMessage("Selecciona un rol válido.", SigerBannerTone.Error);
                return;
            }
            saveBtn.Enabled = false;
            saveBtn.IsLoading = true;
            try
            {
                if (isCreate)
                {
                    savedUser = await users.CreateAsync(new CreateUserRequestDto
                    {
                        RoleId = role.Id,
                        FirstName = firstName.Text,
                        LastName = lastName.Text,
                        Email = email.Text.Trim(),
                        Phone = phone.Text,
                        Password = password.Text
                    }, CancellationToken.None);
                }
                else
                {
                    savedUser = await users.UpdateAsync(existing!.Id, new UpdateUserRequestDto
                    {
                        RoleId = role.Id,
                        FirstName = firstName.Text,
                        LastName = lastName.Text,
                        Email = email.Text.Trim(),
                        Phone = phone.Text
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

        if (dialog.ShowDialog(FindForm()) == DialogResult.OK && savedUser is not null)
        {
            await LoadUsersAsync(currentPage, savedUser.Id);
            feedback.ShowMessage($"Empleado {savedUser.FirstName} {savedUser.LastName} guardado correctamente.", SigerBannerTone.Success);
        }
    }

    private async Task ToggleSelectedUserStatusAsync()
    {
        if (pendingOperation is not null || selectedUser is not { } current) return;
        var actionText = current.IsActive ? "desactivar" : "activar";
        var confirm = MessageBox.Show(
            $"¿Deseas {actionText} la cuenta de {current.FirstName} {current.LastName}?",
            "Confirmar cambio de estado",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);
        if (confirm != DialogResult.Yes) return;

        using var cts = new CancellationTokenSource();
        pendingOperation = cts;
        SetBusy(true);
        feedback.Clear();

        try
        {
            await users.UpdateStatusAsync(current.Id, !current.IsActive, cts.Token);
            if (cts.IsCancellationRequested || IsDisposed) return;
            await LoadUsersAsync(currentPage, current.Id);
            feedback.ShowMessage($"Cuenta {(current.IsActive ? "desactivada" : "activada")} correctamente.", SigerBannerTone.Success);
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

    private void BindGrid(long? preferredId)
    {
        suppressSelectionChanged = true;
        try
        {
            grid.Rows.Clear();
            var selIdx = -1;
            for (var i = 0; i < currentUsers.Count; i++)
            {
                var u = currentUsers[i];
                var idx = grid.Rows.Add(
                    $"{u.FirstName} {u.LastName}".Trim(),
                    u.Email,
                    u.RoleName,
                    string.IsNullOrWhiteSpace(u.Phone) ? "—" : u.Phone,
                    u.IsActive ? "Activo" : "Inactivo");
                grid.Rows[idx].Tag = u;
                if (preferredId.HasValue && u.Id == preferredId.Value) selIdx = idx;
            }

            if (selIdx >= 0)
            {
                grid.ClearSelection();
                grid.Rows[selIdx].Selected = true;
                grid.CurrentCell = grid.Rows[selIdx].Cells[0];
                selectedUser = currentUsers[selIdx];
            }
            else if (currentUsers.Count > 0)
            {
                grid.Rows[0].Selected = true;
                selectedUser = currentUsers[0];
            }
            else
            {
                selectedUser = null;
            }
        }
        finally
        {
            suppressSelectionChanged = false;
        }

        pageStatusLabel.Text = $"Página {currentPage} de {totalPages} · {totalCount} empleados";
        prevPageButton.Enabled = pendingOperation is null && currentPage > 1;
        nextPageButton.Enabled = pendingOperation is null && currentPage < totalPages;
        UpdateSelectionButtons();
    }

    private void UpdateSelectionButtons()
    {
        var has = selectedUser is not null && pendingOperation is null;
        editButton.Enabled = has;
        toggleStatusButton.Enabled = has;
        if (selectedUser is not null)
            toggleStatusButton.Text = selectedUser.IsActive ? "Desactivar" : "Activar";
    }

    private Control BuildToolbar()
    {
        var bar = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, RowCount = 1, AutoSize = true, BackColor = ThemeColors.Canvas, Margin = new Padding(0, 0, 0, 12) };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var left = new FlowLayoutPanel { AutoSize = true, WrapContents = true, BackColor = ThemeColors.Canvas, Margin = Padding.Empty };
        searchInput.Margin = new Padding(0, 0, 10, 4);
        activeFilterSelect.Margin = new Padding(0, 0, 10, 4);
        searchButton.Margin = new Padding(0, 0, 8, 4);
        left.Controls.Add(searchInput);
        left.Controls.Add(activeFilterSelect);
        left.Controls.Add(searchButton);

        var right = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = ThemeColors.Canvas, Margin = Padding.Empty };
        editButton.Margin = new Padding(0, 0, 8, 0);
        toggleStatusButton.Margin = new Padding(0, 0, 8, 0);
        right.Controls.Add(editButton);
        right.Controls.Add(toggleStatusButton);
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

        DesktopTheme.ConfigureFillGrid(grid, "Listado de empleados");
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Name", HeaderText = "Nombre", FillWeight = 26 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Email", HeaderText = "Correo", FillWeight = 30 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Role", HeaderText = "Rol", FillWeight = 18 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Phone", HeaderText = "Teléfono", FillWeight = 14 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Status", HeaderText = "Estado", FillWeight = 12 });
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
        var row = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, RowCount = 1, AutoSize = true, BackColor = ThemeColors.Surface, Margin = new Padding(0, 0, 0, 12) };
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
        searchInput.Enabled = activeFilterSelect.Enabled = searchButton.Enabled = newButton.Enabled = grid.Enabled = !busy;
        UpdateSelectionButtons();
        UseWaitCursor = busy;
    }

    private sealed record ActiveFilterItem(bool? IsActive, string Label) { public override string ToString() => Label; }
    private sealed record RoleComboItem(RoleDto Role, string Label) { public override string ToString() => Label; }
}
