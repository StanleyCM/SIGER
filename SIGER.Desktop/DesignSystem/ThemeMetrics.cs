using System.Drawing.Drawing2D;

namespace SIGER.Desktop.DesignSystem;

/// <summary>
/// Métricas, radios moderados, espaciados y utilidades de escalado DPI para SIGER.Desktop.
/// </summary>
internal static class ThemeMetrics
{
    // Radios equilibrados y contemporáneos
    internal const int RadiusSm = 8;
    internal const int RadiusMd = 12;
    internal const int RadiusLg = 16;

    // Escala de espaciado (base 96 DPI)
    internal const int SpaceXs = 4;
    internal const int SpaceSm = 8;
    internal const int SpaceMd = 12;
    internal const int SpaceLg = 16;
    internal const int SpaceXl = 24;
    internal const int Space2Xl = 32;

    // Grosores
    internal const float BorderThin = 1f;
    internal const float FocusBorder = 1.75f;

    internal static float DpiFactor(int deviceDpi) => deviceDpi <= 0 ? 1f : deviceDpi / 96f;

    internal static int Scale(int logicalPx, int deviceDpi) =>
        (int)MathF.Round(logicalPx * DpiFactor(deviceDpi));

    internal static float ScaleF(float logicalPx, int deviceDpi) =>
        logicalPx * DpiFactor(deviceDpi);

    internal static GraphicsPath CreateRoundedRect(RectangleF bounds, float radius)
    {
        var path = new GraphicsPath();
        if (bounds.Width <= 0f || bounds.Height <= 0f)
            return path;

        var maxRadius = MathF.Max(0f, MathF.Min(bounds.Width, bounds.Height) / 2f - 0.1f);
        var r = MathF.Min(MathF.Max(0f, radius), maxRadius);
        if (r <= 0.5f)
        {
            path.AddRectangle(bounds);
            return path;
        }

        var d = r * 2f;
        path.AddArc(bounds.X, bounds.Y, d, d, 180f, 90f);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270f, 90f);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0f, 90f);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90f, 90f);
        path.CloseFigure();
        return path;
    }

    internal static GraphicsPath CreateTopRoundedRect(RectangleF bounds, float radius)
    {
        var path = new GraphicsPath();
        if (bounds.Width <= 0f || bounds.Height <= 0f)
            return path;

        var maxRadius = MathF.Max(0f, MathF.Min(bounds.Width, bounds.Height) / 2f - 0.1f);
        var r = MathF.Min(MathF.Max(0f, radius), maxRadius);
        if (r <= 0.5f)
        {
            path.AddRectangle(bounds);
            return path;
        }

        var d = r * 2f;
        path.AddArc(bounds.X, bounds.Y, d, d, 180f, 90f);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270f, 90f);
        path.AddLine(bounds.Right, bounds.Bottom, bounds.X, bounds.Bottom);
        path.CloseFigure();
        return path;
    }
}
