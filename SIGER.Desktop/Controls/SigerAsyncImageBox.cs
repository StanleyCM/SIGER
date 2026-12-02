using System.ComponentModel;
using System.Drawing.Drawing2D;
using SIGER.Desktop.DesignSystem;
using SIGER.Desktop.Helpers;

namespace SIGER.Desktop.Controls;

/// <summary>
/// Visor de miniaturas de productos con doble búfer real (cero parpadeos WM_ERASEBKGND),
/// placeholder editorial inmediato, aparición suave (fade-in) al llegar de disco/red,
/// protección contra carreras al reutilizar tarjetas y badge superpuesto opcional.
/// </summary>
internal sealed class SigerAsyncImageBox : Control
{
    private readonly object fadeAnimKey = new();
    private CancellationTokenSource? imageRequest;
    private Bitmap? currentBitmap;
    private string? currentUrl;
    private int currentMaxSide = ProductImageLoader.CatalogThumbSize;
    private int loadGeneration;
    private float imageOpacity = 1f;
    private int topCornerRadius = ThemeMetrics.RadiusMd - 1;
    private bool isLoadingImage;
    private bool shimmerRegistered;

    private string? badgeText;
    private Color badgeBackColor = Color.Transparent;
    private Color badgeForeColor = ThemeColors.Surface;
    private bool badgeShowDot;

    internal SigerAsyncImageBox()
    {
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
        DoubleBuffered = true;
        BackColor = ThemeColors.Surface;
        TabStop = false;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal int TopCornerRadius
    {
        get => topCornerRadius;
        set { topCornerRadius = Math.Max(0, value); Invalidate(); }
    }

    internal void SetBadge(string? text, Color backColor, Color foreColor, bool showDot = false)
    {
        if (string.Equals(badgeText, text, StringComparison.Ordinal) &&
            badgeBackColor == backColor &&
            badgeForeColor == foreColor &&
            badgeShowDot == showDot)
            return;

        badgeText = text;
        badgeBackColor = backColor;
        badgeForeColor = foreColor;
        badgeShowDot = showDot;
        Invalidate();
    }

    internal void ClearBadge() => SetBadge(null, Color.Transparent, ThemeColors.Surface, false);

    internal void SetImageUrl(string? url, int maxSide, CancellationToken token)
    {
        var normalized = string.IsNullOrWhiteSpace(url) ? null : url.Trim();

        // Si ya tenemos exactamente esta imagen cargada, evitar recarga y parpadeo.
        if (string.Equals(currentUrl, normalized, StringComparison.Ordinal) &&
            currentMaxSide == maxSide &&
            (normalized is null || currentBitmap is not null || imageRequest is { IsCancellationRequested: false }))
        {
            return;
        }

        imageRequest?.Cancel();
        currentUrl = normalized;
        currentMaxSide = maxSide;
        var generation = ++loadGeneration;
        ThemeMotion.Cancel(fadeAnimKey);

        if (normalized is null)
        {
            SetLoadingState(false);
            ReplaceBitmap(null);
            imageOpacity = 1f;
            Invalidate();
            return;
        }

        var cached = ProductImageLoader.TryGetCached(normalized, maxSide);
        if (cached is not null)
        {
            SetLoadingState(false);
            ReplaceBitmap(cached);
            imageOpacity = 1f;
            Invalidate();
            return;
        }

        // Mostrar placeholder con shimmer suave mientras descarga sin bloquear la UI.
        ReplaceBitmap(null);
        imageOpacity = 0f;
        SetLoadingState(true);
        Invalidate();

        var request = CancellationTokenSource.CreateLinkedTokenSource(token);
        imageRequest = request;
        _ = LoadAsync(normalized, maxSide, generation, request);
    }

    private async Task LoadAsync(string url, int maxSide, int generation, CancellationTokenSource request)
    {
        using var lifetime = request;
        var token = request.Token;
        Bitmap? bitmap = null;
        try
        {
            bitmap = await ProductImageLoader.LoadThumbnailAsync(url, maxSide, token);
            if (token.IsCancellationRequested || IsDisposed || generation != loadGeneration)
            {
                bitmap?.Dispose();
                return;
            }

            SetLoadingState(false);
            if (bitmap is null)
            {
                Invalidate();
                return;
            }

            ReplaceBitmap(bitmap);
            bitmap = null; // propiedad transferida a currentBitmap

            if (ThemeMotion.ReduceMotion)
            {
                imageOpacity = 1f;
                Invalidate();
            }
            else
            {
                imageOpacity = 0f;
                ThemeMotion.Animate(this, fadeAnimKey, ThemeMotion.DurationMicroMs, p =>
                {
                    if (IsDisposed || generation != loadGeneration) return;
                    imageOpacity = p;
                    Invalidate();
                });
            }
        }
        catch (OperationCanceledException)
        {
            bitmap?.Dispose();
        }
        catch (ObjectDisposedException)
        {
            bitmap?.Dispose();
        }
        finally
        {
            if (ReferenceEquals(imageRequest, request))
            {
                imageRequest = null;
                if (!IsDisposed && isLoadingImage)
                {
                    SetLoadingState(false);
                    if (Visible) Invalidate();
                }
            }
        }
    }

    private void SetLoadingState(bool loading)
    {
        if (isLoadingImage == loading) return;
        isLoadingImage = loading;
        SyncShimmer();
    }

    private void SyncShimmer()
    {
        if (isLoadingImage && !IsDisposed && Visible && IsHandleCreated)
        {
            if (!shimmerRegistered)
            {
                ShimmerEngine.Register(this);
                shimmerRegistered = true;
            }
        }
        else
            UnregisterShimmer();
    }

    private void UnregisterShimmer()
    {
        if (shimmerRegistered)
        {
            ShimmerEngine.Unregister(this);
            shimmerRegistered = false;
        }
    }

    protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); SyncShimmer(); }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); SyncShimmer(); }
    protected override void OnHandleDestroyed(EventArgs e) { UnregisterShimmer(); base.OnHandleDestroyed(e); }

    private void ReplaceBitmap(Bitmap? next)
    {
        var previous = currentBitmap;
        currentBitmap = next;
        previous?.Dispose();
    }

    protected override void OnPaintBackground(PaintEventArgs pevent)
    {
        // Pintado completo en OnPaint con doble búfer: evita parpadeos blancos WM_ERASEBKGND.
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width <= 0 || Height <= 0) return;

        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        var rect = new Rectangle(0, 0, Width, Height);
        using (var bg = new SolidBrush(ThemeColors.Surface))
            g.FillRectangle(bg, e.ClipRectangle);

        using var clipPath = ThemeMetrics.CreateTopRoundedRect(rect, ThemeMetrics.ScaleF(topCornerRadius, DeviceDpi));
        var state = g.Save();
        g.SetClip(clipPath, CombineMode.Intersect);

        if (currentBitmap is null || imageOpacity < 0.995f)
        {
            if (isLoadingImage)
            {
                ShimmerEngine.DrawBlock(g, new RectangleF(rect.X, rect.Y, rect.Width, rect.Height), 0f, Width);
                var iconSize = MathF.Min(rect.Width, rect.Height) * 0.30f;
                var iconRect = new RectangleF((rect.Width - iconSize) / 2f, (rect.Height - iconSize) / 2f, iconSize, iconSize);
                ThemeIcons.Draw(g, SigerIcon.Products, iconRect, Color.FromArgb(140, ThemeColors.WarmBrown), 1.4f);
            }
            else
            {
                ProductImageLoader.DrawPlaceholder(g, rect);
            }
        }

        if (currentBitmap is not null && imageOpacity > 0.01f)
            ProductImageLoader.DrawCover(g, currentBitmap, rect, imageOpacity);

        g.Restore(state);

        if (!string.IsNullOrWhiteSpace(badgeText) && badgeBackColor.A > 0)
            DrawBadge(g, rect);
    }

    private void DrawBadge(Graphics g, Rectangle rect)
    {
        var text = badgeText!;
        var measured = TextRenderer.MeasureText(g, text, ThemeTypography.Badge, Size.Empty, TextFormatFlags.NoPadding);
        var padH = ThemeMetrics.Scale(badgeShowDot ? 10 : 9, DeviceDpi);
        var dotSize = ThemeMetrics.ScaleF(6f, DeviceDpi);
        var dotGap = badgeShowDot ? dotSize + ThemeMetrics.ScaleF(6f, DeviceDpi) : 0f;
        var pillH = ThemeMetrics.Scale(24, DeviceDpi);
        var pillW = Math.Max(pillH, (int)MathF.Ceiling(measured.Width + padH * 2 + dotGap));
        var inset = ThemeMetrics.Scale(9, DeviceDpi);

        var pillRect = new RectangleF(rect.Right - pillW - inset, rect.Y + inset, pillW, pillH);
        using var pillPath = ThemeMetrics.CreateRoundedRect(pillRect, pillH / 2f);
        using var pillBrush = new SolidBrush(badgeBackColor);
        g.FillPath(pillBrush, pillPath);

        if (badgeShowDot)
        {
            using var dotBrush = new SolidBrush(badgeForeColor);
            g.FillEllipse(dotBrush, pillRect.X + padH - 1f, pillRect.Y + (pillH - dotSize) / 2f, dotSize, dotSize);
            var textRect = new Rectangle(
                (int)MathF.Round(pillRect.X + padH + dotGap - 1f),
                (int)MathF.Round(pillRect.Y),
                Math.Max(8, (int)MathF.Ceiling(pillRect.Width - padH - dotGap)),
                pillH);
            TextRenderer.DrawText(g, text, ThemeTypography.Badge, textRect, badgeForeColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        }
        else
        {
            TextRenderer.DrawText(g, text, ThemeTypography.Badge, Rectangle.Round(pillRect), badgeForeColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            loadGeneration++;
            SetLoadingState(false);
            imageRequest?.Cancel();
            ThemeMotion.Cancel(fadeAnimKey);
            ReplaceBitmap(null);
        }
        base.Dispose(disposing);
    }
}
