using SIGER.Application.DTOs.Products;
using SIGER.Desktop.DesignSystem;
using SIGER.Desktop.Helpers;

namespace SIGER.Desktop.Controls;

/// <summary>
/// Tarjeta reutilizable del catálogo de productos: solo 3 controles hijos (imagen con doble búfer + 2 botones),
/// tipografía pintada directamente en doble búfer, geometría escalada por DPI y protección contra cierres obsoletos.
/// </summary>
internal sealed class ProductCatalogCard : SigerCard
{
    internal const int BaseCardHeight = 296;

    private readonly SigerAsyncImageBox thumb = new()
    {
        TopCornerRadius = ThemeMetrics.RadiusMd - 1
    };
    private readonly SigerButton editBtn = new("Editar", SigerButtonVariant.Secondary)
    {
        ButtonSize = SigerButtonSize.Compact,
        AutoSize = false
    };
    private readonly SigerButton toggleBtn = new("Agotar", SigerButtonVariant.SubtleDanger)
    {
        ButtonSize = SigerButtonSize.Compact,
        AutoSize = false
    };

    private ProductDto? boundProduct;
    private bool actionsEnabled = true;

    internal event EventHandler<ProductDto>? EditRequested;
    internal event EventHandler<ProductDto>? ToggleAvailabilityRequested;

    internal ProductCatalogCard()
    {
        CornerRadius = ThemeMetrics.RadiusMd;
        Interactive = true;
        Padding = Padding.Empty;
        Margin = new Padding(0, 0, 14, 14);
        Width = 252;
        Height = BaseCardHeight;

        Controls.Add(thumb);
        Controls.Add(editBtn);
        Controls.Add(toggleBtn);

        editBtn.Click += (_, _) =>
        {
            if (actionsEnabled && boundProduct is { } current)
                EditRequested?.Invoke(this, current);
        };
        toggleBtn.Click += (_, _) =>
        {
            if (actionsEnabled && boundProduct is { } current)
                ToggleAvailabilityRequested?.Invoke(this, current);
        };

        thumb.MouseEnter += (_, _) => SetHoverState(true);
        thumb.MouseLeave += (_, _) => HandleChildMouseLeave();
        editBtn.MouseEnter += (_, _) => SetHoverState(true);
        editBtn.MouseLeave += (_, _) => HandleChildMouseLeave();
        toggleBtn.MouseEnter += (_, _) => SetHoverState(true);
        toggleBtn.MouseLeave += (_, _) => HandleChildMouseLeave();
    }

    internal static int GetScaledHeight(int deviceDpi) => ThemeMetrics.Scale(BaseCardHeight, deviceDpi);

    internal ProductDto? BoundProduct => boundProduct;

    internal void Bind(ProductDto product, CancellationToken loadToken)
    {
        boundProduct = product;

        var pillText = product.IsAvailable ? "Disponible" : "Agotado";
        var pillBg = product.IsAvailable ? Color.FromArgb(242, 228, 239, 220) : Color.FromArgb(242, 249, 231, 225);
        var pillFg = product.IsAvailable ? ThemeColors.Success : ThemeColors.Error;
        thumb.SetBadge(pillText, pillBg, pillFg, showDot: true);
        thumb.SetImageUrl(product.ImageUrl, ProductImageLoader.CatalogThumbSize, loadToken);

        toggleBtn.Text = product.IsAvailable ? "Agotar" : "Activar";
        toggleBtn.Variant = product.IsAvailable ? SigerButtonVariant.SubtleDanger : SigerButtonVariant.Positive;

        Invalidate();
    }

    internal void SetActionsEnabled(bool enabled)
    {
        actionsEnabled = enabled;
        editBtn.Enabled = enabled;
        toggleBtn.Enabled = enabled;
    }

    private void HandleChildMouseLeave()
    {
        if (!IsDisposed && !ClientRectangle.Contains(PointToClient(Cursor.Position)))
            SetHoverState(false);
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        if (Width <= 8 || Height <= 8) return;

        var borderInset = Math.Max(1, ThemeMetrics.Scale(1, DeviceDpi));
        var imgH = ThemeMetrics.Scale(146, DeviceDpi);
        var padX = ThemeMetrics.Scale(12, DeviceDpi);
        var bottomPad = ThemeMetrics.Scale(12, DeviceDpi);
        var btnH = ThemeMetrics.Scale(32, DeviceDpi);
        var btnGap = ThemeMetrics.Scale(8, DeviceDpi);

        thumb.Bounds = new Rectangle(
            borderInset,
            borderInset,
            Math.Max(16, Width - borderInset * 2 - 1),
            Math.Min(imgH, Math.Max(64, Height - ThemeMetrics.Scale(138, DeviceDpi))));

        var btnY = Math.Max(thumb.Bottom + ThemeMetrics.Scale(58, DeviceDpi), Height - bottomPad - btnH);
        var innerW = Math.Max(40, Width - padX * 2);
        var leftW = (innerW - btnGap) / 2;
        var rightW = innerW - btnGap - leftW;

        editBtn.Bounds = new Rectangle(padX, btnY, leftW, btnH);
        toggleBtn.Bounds = new Rectangle(padX + leftW + btnGap, btnY, rightW, btnH);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (boundProduct is null || Width <= 24 || Height <= 80) return;

        var g = e.Graphics;
        var padX = ThemeMetrics.Scale(12, DeviceDpi);
        var contentW = Math.Max(20, Width - padX * 2);
        var topY = thumb.Bottom + ThemeMetrics.Scale(10, DeviceDpi);
        var nameH = ThemeMetrics.Scale(22, DeviceDpi);
        var metaY = topY + nameH + ThemeMetrics.Scale(4, DeviceDpi);
        var metaH = ThemeMetrics.Scale(22, DeviceDpi);

        var nameRect = new Rectangle(padX, topY, contentW, nameH);
        TextRenderer.DrawText(
            g,
            boundProduct.Name,
            ThemeTypography.Strong,
            nameRect,
            ThemeColors.Ink,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        var priceText = DesktopFormat.Money(boundProduct.Price);
        var priceMeasured = TextRenderer.MeasureText(g, priceText, ThemeTypography.Strong, Size.Empty, TextFormatFlags.NoPadding);
        var priceW = Math.Min(contentW / 2 + ThemeMetrics.Scale(12, DeviceDpi), priceMeasured.Width + ThemeMetrics.Scale(6, DeviceDpi));
        var catW = Math.Max(16, contentW - priceW - ThemeMetrics.Scale(6, DeviceDpi));

        var catRect = new Rectangle(padX, metaY, catW, metaH);
        var priceRect = new Rectangle(padX + contentW - priceW, metaY, priceW, metaH);

        TextRenderer.DrawText(
            g,
            boundProduct.CategoryName,
            ThemeTypography.Small,
            catRect,
            ThemeColors.Muted,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        TextRenderer.DrawText(
            g,
            priceText,
            ThemeTypography.Strong,
            priceRect,
            ThemeColors.Terracotta,
            TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
    }
}
