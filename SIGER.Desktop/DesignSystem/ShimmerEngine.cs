using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace SIGER.Desktop.DesignSystem;

/// <summary>
/// Motor centralizado y ligero de efecto shimmer para toda SIGER.Desktop.
/// Utiliza un único temporizador compartido (~30 FPS) que solo corre cuando existe al menos
/// un control visible suscrito y ReduceMotion está desactivado. Se detiene automáticamente
/// al quedar sin suscriptores activos y libera cualquier referencia dispuesta sin fugas.
/// </summary>
internal static class ShimmerEngine
{
    private const double CycleDurationMs = 1550.0;
    private const int FrameIntervalMs = 33;

    private static readonly Dictionary<Control, Form?> Subscribers = [];
    private static System.Windows.Forms.Timer? sharedTimer;
    private static long originTimestamp;
    private static readonly Color NormalBase = ThemeColors.Blend(ThemeColors.Cream, ThemeColors.SurfaceAlt, 0.62f);
    private static readonly Color SoftBase = ThemeColors.Blend(ThemeColors.Cream, ThemeColors.SurfaceAlt, 0.28f);
    private static ColorBlend? normalBlend;
    private static ColorBlend? softBlend;

    internal static int ActiveSubscriberCount => Subscribers.Count(IsShowing);

    internal static bool IsRunning => sharedTimer is { Enabled: true };

    internal static void Register(Control control)
    {
        if (control.IsDisposed || Subscribers.ContainsKey(control)) return;
        var window = control.FindForm();
        if (window is not null && !Subscribers.ContainsValue(window))
            window.Resize += OnWindowResize;
        Subscribers.Add(control, window);

        UpdateSurfaceVisibility();
    }

    internal static void Unregister(Control control)
    {
        if (!Subscribers.Remove(control, out var window)) return;
        if (window is not null && !Subscribers.ContainsValue(window))
            window.Resize -= OnWindowResize;
        UpdateSurfaceVisibility();
    }

    internal static void Shutdown()
    {
        foreach (var window in Subscribers.Values.OfType<Form>().Distinct())
            window.Resize -= OnWindowResize;
        Subscribers.Clear();
        if (sharedTimer is not null)
        {
            sharedTimer.Stop();
            sharedTimer.Tick -= OnTick;
            sharedTimer.Dispose();
            sharedTimer = null;
        }
    }

    /// <summary>
    /// Dibuja un bloque skeleton redondeado con barrido shimmer cálido coherente con Superior Kitchen Essentials.
    /// Respeta ReduceMotion (bloque estático cálido sin animación).
    /// </summary>
    internal static void DrawBlock(Graphics g, RectangleF rect, float radius, int controlWidth, bool soft = false)
    {
        if (rect.Width <= 1f || rect.Height <= 1f) return;

        var baseColor = soft ? SoftBase : NormalBase;
        var blend = soft ? softBlend : normalBlend;
        if (!g.ClipBounds.IntersectsWith(rect)) return;
        using var path = ThemeMetrics.CreateRoundedRect(rect, radius);

        if (!IsRunning || blend is null || controlWidth <= 8)
        {
            using var staticBrush = new SolidBrush(baseColor);
            g.FillPath(staticBrush, path);
            return;
        }

        var spanW = MathF.Max(controlWidth, rect.Right + 1f);
        var fullRect = new RectangleF(0f, rect.Y, MathF.Max(2f, spanW), MathF.Max(2f, rect.Height));
        using var brush = new LinearGradientBrush(fullRect, baseColor, baseColor, LinearGradientMode.Horizontal);
        brush.InterpolationColors = blend;
        g.FillPath(brush, path);
    }

    private static ColorBlend? CreateBlend(float phase, Color baseColor, float strength)
    {
        var center = -0.22f + 1.44f * phase;
        var left = Math.Clamp(center - 0.20f, 0f, 1f);
        var mid = Math.Clamp(center, 0f, 1f);
        var right = Math.Clamp(center + 0.20f, 0f, 1f);

        if (right <= left + 0.01f) return null;

        var positions = new List<float>(5);
        var colors = new List<Color>(5);
        if (left > 0.001f)
        {
            positions.Add(0f);
            colors.Add(baseColor);
        }
        positions.Add(left);
        colors.Add(baseColor);
        if (mid > left + 0.005f && mid < right - 0.005f)
        {
            positions.Add(mid);
            colors.Add(ThemeColors.Blend(baseColor, ThemeColors.Surface, strength));
        }
        positions.Add(right);
        colors.Add(baseColor);
        if (right < 0.999f)
        {
            positions.Add(1f);
            colors.Add(baseColor);
        }
        else
        {
            positions[^1] = 1f;
        }
        positions[0] = 0f;

        return new ColorBlend
        {
            Colors = colors.ToArray(),
            Positions = positions.ToArray()
        };
    }

    internal static void UpdateSurfaceVisibility()
    {
        if (!Subscribers.Any(IsShowing) || ThemeMotion.ReduceMotion)
        {
            if (sharedTimer is { Enabled: true })
                sharedTimer.Stop();
            return;
        }

        if (sharedTimer is null)
        {
            sharedTimer = new System.Windows.Forms.Timer { Interval = FrameIntervalMs };
            sharedTimer.Tick += OnTick;
        }

        if (!sharedTimer.Enabled)
        {
            originTimestamp = Stopwatch.GetTimestamp();
            normalBlend = softBlend = null;
            sharedTimer.Start();
        }
    }

    private static void OnWindowResize(object? sender, EventArgs e) => UpdateSurfaceVisibility();

    private static bool CanDrawInWindow(Form? window) =>
        window is null || (window.Visible && window.WindowState != FormWindowState.Minimized);

    // Deeply nested WinForms controls may keep their registration after an ancestor is hidden.
    // Effective visibility is the source of truth for painting and keeping the timer alive.
    private static bool IsShowing(KeyValuePair<Control, Form?> subscriber) =>
        CanDraw(subscriber.Key, subscriber.Value) && !GetPaintBounds(subscriber.Key).IsEmpty;

    private static bool CanDraw(Control control, Form? window) =>
        !control.IsDisposed && control.IsHandleCreated && control.Visible && CanDrawInWindow(window);

    // Work in the control's client coordinates. A card may be Visible but below its scroll viewport.
    private static Rectangle GetPaintBounds(Control control)
    {
        var visible = control.ClientRectangle;
        var offset = Point.Empty;
        for (var child = control; child.Parent is { } parent; child = parent)
        {
            offset.Offset(child.Left, child.Top);
            visible.Offset(child.Left, child.Top);
            visible.Intersect(parent.ClientRectangle);
            if (visible.Width <= 0 || visible.Height <= 0) return Rectangle.Empty;
        }
        visible.Offset(-offset.X, -offset.Y);
        return visible;
    }

    private static void OnTick(object? sender, EventArgs e)
    {
        if (ThemeMotion.ReduceMotion)
        {
            sharedTimer?.Stop();
            return;
        }

        var elapsedMs = (Stopwatch.GetTimestamp() - originTimestamp) * 1000.0 / Stopwatch.Frequency;
        var phase = (float)((elapsedMs % CycleDurationMs) / CycleDurationMs);
        normalBlend = CreateBlend(phase, NormalBase, 0.68f);
        softBlend = CreateBlend(phase, SoftBase, 0.55f);

        var anyShowing = false;
        var snapshot = Subscribers.ToArray();
        foreach (var (ctrl, window) in snapshot)
        {
            if (!CanDraw(ctrl, window))
                continue;

            var bounds = GetPaintBounds(ctrl);
            if (bounds.IsEmpty) continue;
            anyShowing = true;
            ctrl.Invalidate(bounds);
        }
        if (!anyShowing) sharedTimer?.Stop();
    }
}
