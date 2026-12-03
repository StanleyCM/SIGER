using System.Runtime.InteropServices;
using SIGER.Desktop.Controls;
using SIGER.Desktop.DesignSystem;
using SIGER.Desktop.Forms.Admin;
using SIGER.Desktop.Forms.Cashier;
using SIGER.Desktop.Forms.Kitchen;
using SIGER.Desktop.Forms.Waiter;
using SIGER.Desktop.Models;
using SIGER.Desktop.Services;
using AdminTablesForm = SIGER.Desktop.Forms.Admin.TablesForm;
using WaiterTablesForm = SIGER.Desktop.Forms.Waiter.TablesForm;

namespace SIGER.Desktop;

internal partial class Form1 : Form
{
    private readonly RoleNavigation navigation;
    private readonly bool isAdmin;
    private readonly bool isWaiter;
    private readonly bool isKitchenOnly;
    private readonly bool isCashierOnly;

    private readonly List<WorkspaceSection> sections = [];
    private readonly Dictionary<string, WorkspaceSection> sectionsByKey = new(StringComparer.Ordinal);
    private WorkspaceSection? activeSection;
    private bool suppressTabChange;
    private readonly Dictionary<Control, Task> moduleLoads = [];
    private CancellationTokenSource? moduleRead;
    private readonly System.Windows.Forms.Timer operationalTimer = new();
    private Control? operationalView;
    private CancellationTokenSource? operationalRequest;
    private int operationalInterval;
    private bool foreground;

    private readonly Label headerTitle = new()
    {
        Text = "",
        Font = ThemeTypography.PageTitle,
        ForeColor = ThemeColors.Ink,
        AutoSize = true,
        Margin = Padding.Empty
    };
    private readonly Label headerSubtitle = new()
    {
        Text = "",
        Font = ThemeTypography.Small,
        ForeColor = ThemeColors.Muted,
        AutoSize = true,
        Margin = new Padding(0, 1, 0, 0)
    };
    private readonly SigerTabBar sectionTabBar = new() { Visible = false };

    private SigerNavigationRail? navigationRail;
    private WorkspaceSurface? workspaceSurface;
    private ModuleViewport? moduleViewport;

    private readonly DashboardForm? dashboardForm;
    private readonly UsersForm? usersForm;
    private readonly CategoriesForm? categoriesForm;
    private readonly ProductsForm? productsForm;
    private readonly AdminTablesForm? adminTablesForm;
    private readonly PromotionsForm? promotionsForm;
    private readonly ReservationsForm? reservationsForm;
    private readonly ReportsForm? reportsForm;
    private readonly AuditsForm? auditsForm;

    private readonly WaiterTablesForm? waiterTablesForm;
    private readonly OrdersForm? ordersForm;
    private readonly KitchenOrdersForm? kitchenOrdersForm;
    private readonly CheckoutForm? checkoutForm;
    private readonly PaymentsForm? paymentsForm;

    internal event EventHandler? SignOutRequested;

    internal Form1(
        SessionIdentity identity,
        RoleNavigation navigation,
        TableApiService tables,
        ProductApiService products,
        OrderApiService orders,
        KitchenApiService kitchen,
        PaymentApiService payments,
        UserApiService users,
        CategoryApiService categories,
        PromotionApiService promotions,
        ReservationApiService reservations,
        ReportApiService reports,
        AuditApiService audits)
    {
        this.navigation = navigation;
        isAdmin = string.Equals(identity.RoleName, "Administrador", StringComparison.Ordinal);
        isWaiter = string.Equals(identity.RoleName, "Mesero", StringComparison.Ordinal);
        isKitchenOnly = string.Equals(identity.RoleName, "Cocinero", StringComparison.Ordinal);
        isCashierOnly = string.Equals(identity.RoleName, "Cajero", StringComparison.Ordinal);

        if (isAdmin)
        {
            dashboardForm = new DashboardForm(reports) { Visible = false };
            dashboardForm.QuickNavigationRequested += (_, target) => TryOpenSection(target.SectionKey, target.TabIndex);
            usersForm = new UsersForm(users) { Visible = false };
            categoriesForm = new CategoriesForm(categories) { Visible = false };
            productsForm = new ProductsForm(products, categories) { Visible = false };
            adminTablesForm = new AdminTablesForm(tables) { Visible = false };
            promotionsForm = new PromotionsForm(promotions, products) { Visible = false };
            reportsForm = new ReportsForm(reports) { Visible = false };
            auditsForm = new AuditsForm(audits) { Visible = false };
        }

        if (isWaiter)
        {
            waiterTablesForm = new WaiterTablesForm(tables) { Visible = false };
            waiterTablesForm.CreateOrderRequested += async (_, table) =>
            {
                if (ordersForm is not null && TryOpenSection("orders", loadModule: false))
                    await ordersForm.PrepareNewOrderForTableAsync(table);
            };
            waiterTablesForm.ViewTableOrdersRequested += async (_, table) =>
            {
                if (ordersForm is not null && TryOpenSection("orders", loadModule: false))
                    await ordersForm.FilterByTableAsync(table);
            };
        }

        if (isWaiter || isAdmin)
        {
            ordersForm = new OrdersForm(tables, products, orders) { Visible = false };
            reservationsForm = new ReservationsForm(reservations, tables, identity.UserId, newestFirst: isWaiter) { Visible = false };
            reservationsForm.OpenOrdersModuleRequested += async (_, nav) =>
            {
                if (ordersForm is not null && TryOpenSection("orders", loadModule: false))
                {
                    if (nav.LinkedOrder is { } order && order.Status != SIGER.Domain.Enums.OrderStatus.PreOrdered)
                        await ordersForm.OpenOrderAsync(order.Id, order.TableId ?? nav.Reservation.TableId);
                    else
                        await ordersForm.PrepareNewOrderForReservationAsync(
                            nav.Reservation.Id,
                            nav.Reservation.TableId,
                            nav.Reservation.TableNumber);
                }
            };
        }

        if (AllowsModule("Órdenes de cocina"))
        {
            kitchenOrdersForm = new KitchenOrdersForm(kitchen) { Visible = false };
        }

        if (AllowsModule("Cobros"))
        {
            checkoutForm = new CheckoutForm(orders, payments) { Visible = false };
        }

        if (AllowsModule("Pagos"))
        {
            paymentsForm = new PaymentsForm(orders, payments) { Visible = false };
            paymentsForm.OpenCheckoutRequested += async (_, order) =>
            {
                if (checkoutForm is null) return;
                if (TryOpenSection("cashier", tabIndex: 0, loadModule: false))
                    await checkoutForm.RefreshCandidateOrdersAsync(order.Id);
            };
            if (checkoutForm is not null)
            {
                checkoutForm.PaymentCompleted += (_, completed) =>
                    paymentsForm.RecordKnownPayment(completed.Order, completed.Payment);
            }
        }

        BuildSectionsForRole();

        InitializeComponent();
        operationalTimer.Tick += RefreshOperationalView;
        DoubleBuffered = true;

        var showSidebar = !isKitchenOnly && !isCashierOnly && sections.Count > 1;
        if (showSidebar)
        {
            var layout = Grid(2, 1);
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 236));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.Controls.Add(BuildSidebar(), 0, 0);
            layout.Controls.Add(BuildWorkspace(identity.DisplayName, showHeaderBrandAndSignOut: false), 1, 0);
            Controls.Add(layout);
        }
        else
        {
            // Cocinero y Cajero: 100% del ancho para la operación, sin sidebar innecesario.
            Controls.Add(BuildWorkspace(identity.DisplayName, showHeaderBrandAndSignOut: true));
        }

        sectionTabBar.SelectedIndexChanged += (_, idx) =>
        {
            if (suppressTabChange || activeSection is null) return;
            ActivateSectionTab(activeSection, idx);
        };

        if (sections.Count > 0)
            OpenSection(sections[0], 0);
    }

    internal bool NavigateToSection(string sectionKey, int tabIndex = 0) =>
        TryOpenSection(sectionKey, tabIndex);

    private bool AllowsModule(string moduleTitle) =>
        navigation.Modules.Any(m => string.Equals(m.Title, moduleTitle, StringComparison.Ordinal));

    private void BuildSectionsForRole()
    {
        if (isAdmin)
        {
            AddSection("home", "Inicio", "Resumen del día y accesos rápidos.", SigerIcon.Dashboard,
                CreateTab("Inicio", "Dashboard", dashboardForm));

            AddSection("salon", "Salón y reservas", "Mesas y recepción de reservaciones.", SigerIcon.Tables,
                CreateTab("Mesas", "Mesas", adminTablesForm),
                CreateTab("Reservaciones", "Reservaciones", reservationsForm));

            AddSection("orders", "Órdenes", "Seguimiento y toma de pedidos.", SigerIcon.Orders,
                CreateTab("Órdenes", "Órdenes", ordersForm));

            AddSection("catalog", "Catálogo", "Productos, categorías y promociones.", SigerIcon.Products,
                CreateTab("Productos", "Productos", productsForm),
                CreateTab("Categorías", "Categorías", categoriesForm),
                CreateTab("Promociones", "Promociones", promotionsForm));

            // Finanzas para Admin: estrictamente Pagos y Reportes (sin Cobros).
            AddSection("finance", "Finanzas", "Pagos registrados y reportes de ventas.", SigerIcon.Payments,
                CreateTab("Reportes", "Reportes", reportsForm),
                CreateTab("Pagos", "Pagos", paymentsForm));

            AddSection("team", "Equipo", "Administración de empleados y roles.", SigerIcon.Users,
                CreateTab("Usuarios", "Usuarios", usersForm));

            AddSection("audit", "Auditoría", "Historial de cambios del sistema.", SigerIcon.Audit,
                CreateTab("Auditoría", "Auditoría", auditsForm));
            return;
        }

        if (isWaiter)
        {
            AddSection("salon", "Salón", "Disponibilidad de mesas y reservaciones.", SigerIcon.Tables,
                CreateTab("Mesas", "Mesas", waiterTablesForm),
                CreateTab("Reservaciones", "Reservaciones", reservationsForm));

            AddSection("orders", "Órdenes", "Órdenes activas y toma de pedidos.", SigerIcon.Orders,
                CreateTab("Órdenes", "Órdenes", ordersForm));
            return;
        }

        if (isKitchenOnly)
        {
            AddSection("kitchen", "Cocina", "Comandas activas en preparación.", SigerIcon.Kitchen,
                CreateTab("Cocina", "Órdenes de cocina", kitchenOrdersForm));
            return;
        }

        if (isCashierOnly)
        {
            AddSection("cashier", "Caja", "Cuentas por cobrar e historial de pagos.", SigerIcon.Checkout,
                CreateTab("Por cobrar", "Cobros", checkoutForm),
                CreateTab("Historial de pagos", "Pagos", paymentsForm));
        }
    }

    private SectionTab? CreateTab(string tabTitle, string moduleTitle, Control? view) =>
        AllowsModule(moduleTitle) && view is not null ? new SectionTab(tabTitle, view) : null;

    private void AddSection(string key, string title, string description, SigerIcon icon, params SectionTab?[] tabs)
    {
        var validTabs = tabs.Where(t => t is not null).Cast<SectionTab>().ToArray();
        if (validTabs.Length == 0) return;

        var section = new WorkspaceSection(key, title, description, icon, validTabs);
        sections.Add(section);
        sectionsByKey[key] = section;
    }

    private Control BuildSidebar()
    {
        var sidebar = Grid(1, 3);
        sidebar.BackColor = ThemeColors.Espresso;
        sidebar.Padding = new Padding(6, 14, 6, 12);
        sidebar.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        sidebar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        sidebar.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var brand = Stack();
        brand.Dock = DockStyle.Top;
        brand.Padding = new Padding(14, 6, 12, 16);
        brand.Controls.Add(new Label
        {
            Text = "Superior",
            Font = ThemeTypography.BrandWordmark,
            ForeColor = ThemeColors.OnDark,
            AutoSize = true,
            Margin = Padding.Empty
        });
        brand.Controls.Add(new Label
        {
            Text = "KITCHEN ESSENTIALS",
            Font = ThemeTypography.Caption,
            ForeColor = ThemeColors.WarmBrown,
            AutoSize = true,
            Margin = new Padding(0, 2, 0, 10)
        });
        brand.Controls.Add(new Panel
        {
            Dock = DockStyle.Top,
            Height = 1,
            BackColor = ThemeColors.LineDark,
            Margin = Padding.Empty
        });
        sidebar.Controls.Add(brand, 0, 0);

        var navItems = sections.Select(s => new NavSectionItem(s.Key, s.Title, s.Description, s.Icon)).ToArray();
        navigationRail = new SigerNavigationRail(navigation.RoleLabel, navItems);
        navigationRail.SectionSelected += (_, item) => TryOpenSection(item.Key);
        sidebar.Controls.Add(navigationRail, 0, 1);

        var footer = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 46,
            Padding = new Padding(8, 8, 8, 0),
            BackColor = ThemeColors.Espresso,
            Margin = Padding.Empty
        };
        var logout = new SigerButton("Cerrar sesión", SigerButtonVariant.SidebarAction)
        {
            LeadingIcon = SigerIcon.SignOut,
            Dock = DockStyle.Fill,
            Height = 36,
            MinimumSize = new Size(0, 36),
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(10, 4, 10, 4),
            AccessibleName = "Cerrar sesión"
        };
        logout.Click += (_, _) => SignOutRequested?.Invoke(this, EventArgs.Empty);
        footer.Controls.Add(logout);
        sidebar.Controls.Add(footer, 0, 2);

        return sidebar;
    }

    private Control BuildWorkspace(string displayName, bool showHeaderBrandAndSignOut)
    {
        var workspace = new WorkspaceSurface
        {
            ColumnCount = 1,
            RowCount = 2,
            Dock = DockStyle.Fill,
            Margin = Padding.Empty,
            BackColor = ThemeColors.Canvas
        };
        workspaceSurface = workspace;
        workspace.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        workspace.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var header = new HeaderBarPanel
        {
            Dock = DockStyle.Top,
            Height = 68,
            BackColor = ThemeColors.Surface,
            Padding = new Padding(26, 0, 26, 0),
            Margin = Padding.Empty
        };

        var headerGrid = Grid(2, 1);
        headerGrid.BackColor = ThemeColors.Surface;
        headerGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        headerGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var leftHost = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Anchor = AnchorStyles.Left,
            BackColor = ThemeColors.Surface,
            Margin = Padding.Empty
        };

        if (showHeaderBrandAndSignOut)
        {
            var brandTag = new Label
            {
                Text = "Superior",
                Font = ThemeTypography.BrandWordmark,
                ForeColor = ThemeColors.Terracotta,
                AutoSize = true,
                Margin = new Padding(0, 2, 14, 0)
            };
            leftHost.Controls.Add(brandTag);
        }

        var titleStack = Stack();
        titleStack.BackColor = ThemeColors.Surface;
        titleStack.Controls.Add(headerTitle);
        titleStack.Controls.Add(headerSubtitle);
        leftHost.Controls.Add(titleStack);
        headerGrid.Controls.Add(leftHost, 0, 0);

        var rightBar = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Anchor = AnchorStyles.Right,
            BackColor = ThemeColors.Surface,
            Margin = Padding.Empty
        };

        if (showHeaderBrandAndSignOut)
        {
            var headerLogout = new SigerButton("Cerrar sesión", SigerButtonVariant.Secondary)
            {
                LeadingIcon = SigerIcon.SignOut,
                Height = 34,
                MinimumSize = new Size(124, 34),
                Padding = new Padding(12, 2, 12, 2),
                Margin = new Padding(12, 0, 0, 0),
                AccessibleName = "Cerrar sesión"
            };
            headerLogout.Click += (_, _) => SignOutRequested?.Invoke(this, EventArgs.Empty);
            rightBar.Controls.Add(headerLogout);
        }

        var roleBadge = new SigerStatusBadge(navigation.RoleLabel, SigerBadgeTone.Accent)
        {
            Margin = new Padding(10, 6, 0, 0)
        };
        var userLabel = new Label
        {
            Text = displayName,
            Font = ThemeTypography.Strong,
            ForeColor = ThemeColors.Ink,
            UseMnemonic = false,
            AutoSize = true,
            Margin = new Padding(8, 9, 0, 0)
        };
        var avatar = new UserAvatarBadge(displayName)
        {
            Margin = new Padding(0, 3, 0, 0)
        };
        rightBar.Controls.Add(roleBadge);
        rightBar.Controls.Add(userLabel);
        rightBar.Controls.Add(avatar);
        headerGrid.Controls.Add(rightBar, 1, 0);

        header.Controls.Add(headerGrid);
        workspace.Controls.Add(header, 0, 0);

        var workspaceBody = Grid(1, 2);
        workspaceBody.BackColor = ThemeColors.Canvas;
        workspaceBody.Padding = new Padding(24, 16, 24, 18);
        workspaceBody.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        workspaceBody.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        workspaceBody.Controls.Add(sectionTabBar, 0, 0);

        moduleViewport = new ModuleViewport
        {
            Dock = DockStyle.Fill,
            BackColor = ThemeColors.Canvas,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };

        foreach (var view in AllViews())
        {
            view.Dock = DockStyle.None;
            view.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            view.AutoSize = false;
        }

        if (sections.Count == 0)
        {
            var pendingCard = new SigerEmptyState(
                "Sección no disponible",
                "Esta sección no está habilitada para tu perfil.",
                SigerIcon.Empty) { Dock = DockStyle.Top };
            moduleViewport.Controls.Add(pendingCard);
        }

        workspaceBody.Controls.Add(moduleViewport, 0, 1);
        workspace.Controls.Add(workspaceBody, 0, 1);
        return workspace;
    }

    private IEnumerable<Control> AllViews()
    {
        if (dashboardForm is not null) yield return dashboardForm;
        if (usersForm is not null) yield return usersForm;
        if (categoriesForm is not null) yield return categoriesForm;
        if (productsForm is not null) yield return productsForm;
        if (adminTablesForm is not null) yield return adminTablesForm;
        if (promotionsForm is not null) yield return promotionsForm;
        if (reservationsForm is not null) yield return reservationsForm;
        if (reportsForm is not null) yield return reportsForm;
        if (auditsForm is not null) yield return auditsForm;
        if (waiterTablesForm is not null) yield return waiterTablesForm;
        if (ordersForm is not null) yield return ordersForm;
        if (kitchenOrdersForm is not null) yield return kitchenOrdersForm;
        if (checkoutForm is not null) yield return checkoutForm;
        if (paymentsForm is not null) yield return paymentsForm;
    }

    private bool TryOpenSection(string sectionKey, int tabIndex = 0, bool loadModule = true)
    {
        if (!sectionsByKey.TryGetValue(sectionKey, out var section))
            return false;
        OpenSection(section, tabIndex, loadModule);
        return true;
    }

    private void OpenSection(WorkspaceSection section, int tabIndex, bool loadModule = true)
    {
        ActivateSectionTab(section, Math.Clamp(tabIndex, 0, section.Tabs.Length - 1), loadModule);
    }

    private void ActivateSectionTab(WorkspaceSection section, int tabIndex, bool loadModule = true)
    {
        if (tabIndex < 0 || tabIndex >= section.Tabs.Length || moduleViewport is not { } viewport) return;
        var tab = section.Tabs[tabIndex];

        if (ReferenceEquals(operationalView, tab.View)) return;
        StopOperationalRead();
        var previous = operationalView;
        operationalView = null;
        moduleRead?.Cancel();
        moduleRead?.Dispose();
        moduleRead = new CancellationTokenSource();

        // Retire the outgoing surface before changing the geometry for the incoming section.
        // Keep mounted controls and their handles so drafts and in-flight writes retain their state.
        var sectionLayout = viewport.Parent;
        workspaceSurface?.ComposeNavigationFrame();
        sectionLayout?.SuspendLayout();
        viewport.SuspendLayout();
        try
        {
            suppressTabChange = true;
            try
            {
                if (previous is not null)
                {
                    if (previous is DashboardForm dashboard) dashboard.CancelRead();
                    viewport.HideActiveView();
                }

                if (!ReferenceEquals(activeSection, section))
                {
                    activeSection = section;
                    headerTitle.Text = section.Title;
                    headerSubtitle.Text = section.Description;
                    headerSubtitle.Visible = !string.IsNullOrWhiteSpace(section.Description);
                    navigationRail?.SetActiveKey(section.Key);
                    if (section.Tabs.Length > 1)
                        sectionTabBar.SetTabs(section.Tabs.Select(t => t.Title).ToArray());
                    sectionTabBar.Visible = section.Tabs.Length > 1;
                }
                if (section.Tabs.Length > 1)
                    sectionTabBar.SelectedIndex = tabIndex;
            }
            finally
            {
                suppressTabChange = false;
                sectionLayout?.ResumeLayout(performLayout: true);
            }

            operationalView = tab.View;
            viewport.ShowView(tab.View);
        }
        finally
        {
            viewport.ResumeLayout(performLayout: true);
        }

        ShimmerEngine.UpdateSurfaceVisibility();
        ConfigureOperationalRefresh(tab.View);
        if (loadModule) _ = LoadActiveModuleAsync(tab.View, moduleRead.Token);
    }

    private void ConfigureOperationalRefresh(Control view)
    {
        operationalInterval = view switch
        {
            KitchenOrdersForm or CheckoutForm => 5_000,
            AdminTablesForm or WaiterTablesForm or OrdersForm => 8_000,
            ReservationsForm => 12_000,
            _ => 0
        };
        StartOperationalRefresh(operationalInterval);
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        foreground = true;
        StartOperationalRefresh(1_000);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (WindowState == FormWindowState.Minimized)
            StopOperationalRead();
        else if (foreground && !operationalTimer.Enabled)
            StartOperationalRefresh(1_000);
    }

    private void StartOperationalRefresh(int interval)
    {
        if (foreground && WindowState != FormWindowState.Minimized && operationalInterval > 0)
        {
            operationalTimer.Interval = interval;
            operationalTimer.Start();
        }
    }

    protected override void OnDeactivate(EventArgs e)
    {
        foreground = false;
        StopOperationalRead();
        base.OnDeactivate(e);
    }

    private void StopOperationalRead()
    {
        operationalTimer.Stop();
        var request = operationalRequest;
        operationalRequest = null;
        request?.Cancel();
    }

    internal static CancellationToken GetModuleReadToken(Control view) =>
        view.FindForm() is Form1 shell && ReferenceEquals(shell.operationalView, view) && shell.moduleRead is { } read
            ? read.Token
            : CancellationToken.None;

    internal static void CancelOperationalRead(Control view)
    {
        if (view.FindForm() is Form1 shell && ReferenceEquals(shell.operationalView, view))
            shell.operationalRequest?.Cancel();
    }

    private async void RefreshOperationalView(object? sender, EventArgs args)
    {
        if (!foreground || WindowState == FormWindowState.Minimized || operationalRequest is not null ||
            operationalView is not { Visible: true } view) return;

        using var cts = new CancellationTokenSource();
        operationalRequest = cts;
        var interval = operationalInterval;
        try
        {
            await (view switch
            {
                KitchenOrdersForm kitchen => kitchen.SynchronizeAsync(cts.Token),
                CheckoutForm checkout => checkout.SynchronizeAsync(cts.Token),
                AdminTablesForm adminTables => adminTables.SynchronizeAsync(cts.Token),
                WaiterTablesForm waiterTables => waiterTables.SynchronizeAsync(cts.Token),
                ReservationsForm reservations => reservations.SynchronizeAsync(cts.Token),
                OrdersForm orders => orders.SynchronizeAsync(cts.Token),
                _ => Task.CompletedTask
            });
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested) { }
        catch (ApiException)
        {
            interval = Math.Min(30_000, Math.Max(operationalTimer.Interval, operationalInterval) * 2);
        }
        finally
        {
            if (ReferenceEquals(operationalRequest, cts))
            {
                operationalRequest = null;
                if (!cts.IsCancellationRequested && !IsDisposed && interval > 0)
                    operationalTimer.Interval = interval;
            }
        }
    }

    private async Task LoadActiveModuleAsync(Control view, CancellationToken token)
    {
        try
        {
            if (moduleLoads.TryGetValue(view, out var previous))
                await previous.WaitAsync(token);
            token.ThrowIfCancellationRequested();

            var load = view switch
            {
                DashboardForm dashboard => dashboard.RefreshDashboardAsync(),
                UsersForm users => users.EnsureLoadedAsync(),
                CategoriesForm categories => categories.RefreshCategoriesAsync(),
                ProductsForm products => products.EnsureLoadedAsync(),
                AdminTablesForm tables => tables.RefreshTablesAsync(),
                WaiterTablesForm tables => tables.RefreshTablesAsync(),
                ReservationsForm reservations => reservations.EnsureLoadedAsync(),
                OrdersForm orders => orders.EnsureLoadedAsync(),
                PaymentsForm payments => payments.RefreshOrdersAsync(1),
                CheckoutForm checkout => checkout.EnsureLoadedAsync(),
                PromotionsForm promotions => promotions.EnsureLoadedAsync(),
                ReportsForm reports => reports.RunReportQueryAsync(),
                AuditsForm audits => audits.EnsureLoadedAsync(),
                KitchenOrdersForm kitchen => kitchen.RefreshOrdersAsync(),
                _ => Task.CompletedTask
            };
            moduleLoads[view] = load;
            try { await load; }
            finally
            {
                if (moduleLoads.TryGetValue(view, out var current) && ReferenceEquals(current, load))
                    moduleLoads.Remove(view);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    private sealed class WorkspaceSurface : TableLayoutPanel
    {
        private const int GwlExStyle = -20;
        private const int WsExComposited = 0x02000000;
        private bool composingNavigation;

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        private static extern int GetWindowLong(nint window, int index);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
        private static extern int SetWindowLong(nint window, int index, int value);

        internal void ComposeNavigationFrame()
        {
            if (composingNavigation || !IsHandleCreated || !Visible) return;
            var style = GetWindowLong(Handle, GwlExStyle);
            if ((style & WsExComposited) != 0) return;
            SetWindowLong(Handle, GwlExStyle, style | WsExComposited);
            composingNavigation = true;
            System.Windows.Forms.Application.Idle += FinishNavigationFrame;
        }

        // The message pump reaches Idle after it dispatches the queued paint messages.
        // Back-to-back navigation can share that paint pass. Shimmer and scrolling keep
        // their normal incremental painting once the workspace has been presented.
        private void FinishNavigationFrame(object? sender, EventArgs e)
        {
            StopComposingNavigation();
            if (IsHandleCreated)
                SetWindowLong(Handle, GwlExStyle, GetWindowLong(Handle, GwlExStyle) & ~WsExComposited);
        }

        private void StopComposingNavigation()
        {
            if (!composingNavigation) return;
            composingNavigation = false;
            System.Windows.Forms.Application.Idle -= FinishNavigationFrame;
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            StopComposingNavigation();
            base.OnHandleDestroyed(e);
        }
    }

    private sealed class ModuleViewport : Panel
    {
        private Control? activeView;

        internal ModuleViewport()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.ResizeRedraw, true);
        }

        internal void HideActiveView()
        {
            var view = activeView;
            activeView = null;
            view?.Hide();
        }

        internal void ShowView(Control view)
        {
            view.Bounds = ClientRectangle;
            if (view.Parent is null)
                Controls.Add(view);
            activeView = view;
            view.Show();
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            if (activeView is { } view && view.Bounds != ClientRectangle)
                view.Bounds = ClientRectangle;
        }
    }

    private static TableLayoutPanel Grid(int columns, int rows) =>
        new() { ColumnCount = columns, RowCount = rows, Dock = DockStyle.Fill, Margin = Padding.Empty };

    private static TableLayoutPanel Stack() =>
        new() { ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = Padding.Empty };

    private sealed record SectionTab(string Title, Control View);
    private sealed record WorkspaceSection(string Key, string Title, string Description, SigerIcon Icon, SectionTab[] Tabs);

    private sealed class HeaderBarPanel : Panel
    {
        internal HeaderBarPanel()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using var pen = new Pen(ThemeColors.Line, ThemeMetrics.BorderThin);
            e.Graphics.DrawLine(pen, 0, Height - 1, Width, Height - 1);
        }
    }

    private sealed class UserAvatarBadge : Control
    {
        private readonly string initials;

        internal UserAvatarBadge(string displayName)
        {
            var parts = (displayName ?? "")
                .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            initials = parts.Length >= 2
                ? $"{char.ToUpperInvariant(parts[0][0])}{char.ToUpperInvariant(parts[1][0])}"
                : parts.Length == 1 && parts[0].Length > 0
                    ? char.ToUpperInvariant(parts[0][0]).ToString()
                    : "S";

            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Size = new Size(30, 30);
            AccessibleName = displayName;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var clear = new SolidBrush(ThemeColors.Surface))
                g.FillRectangle(clear, ClientRectangle);

            var rect = new RectangleF(1f, 1f, Width - 2.5f, Height - 2.5f);
            using (var fill = new SolidBrush(ThemeColors.Espresso))
                g.FillEllipse(fill, rect);

            TextRenderer.DrawText(
                g,
                initials,
                ThemeTypography.Caption,
                ClientRectangle,
                ThemeColors.OnDark,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }
    }
}
