using System.Drawing.Drawing2D;

namespace SIGER.Desktop.DesignSystem;

internal enum SigerIcon
{
    None,
    Dashboard,
    Users,
    Categories,
    Products,
    Tables,
    Reservations,
    Orders,
    Payments,
    Checkout,
    Promotions,
    Reports,
    Audit,
    Kitchen,
    SignOut,
    Eye,
    EyeOff,
    ArrowRight,
    Check,
    Alert,
    Info,
    User,
    Empty,
    ChevronDown,
    ChevronLeft,
    ChevronRight,
    Calendar,
    Plus,
    Minus,
    Search,
    Refresh
}

/// <summary>
/// Iconografía vectorial monocromática renderizada con GDI+ para nitidez perfecta en cualquier DPI (100%–200%).
/// </summary>
internal static class ThemeIcons
{
    internal static SigerIcon ForModuleTitle(string moduleTitle) => moduleTitle switch
    {
        "Inicio" or "Dashboard" => SigerIcon.Dashboard,
        "Equipo" or "Usuarios" => SigerIcon.Users,
        "Categorías" => SigerIcon.Categories,
        "Catálogo" or "Productos" => SigerIcon.Products,
        "Salón" or "Salón y reservas" or "Mesas" => SigerIcon.Tables,
        "Reservaciones" => SigerIcon.Reservations,
        "Órdenes" => SigerIcon.Orders,
        "Finanzas" or "Pagos" => SigerIcon.Payments,
        "Caja" or "Cobros" => SigerIcon.Checkout,
        "Promociones" => SigerIcon.Promotions,
        "Reportes" => SigerIcon.Reports,
        "Auditoría" => SigerIcon.Audit,
        "Cocina" or "Órdenes de cocina" => SigerIcon.Kitchen,
        _ => SigerIcon.Info
    };

    internal static void Draw(Graphics g, SigerIcon icon, RectangleF rect, Color color, float strokeWidth = 1.6f)
    {
        if (icon == SigerIcon.None) return;

        var state = g.Save();
        try
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            using var pen = new Pen(color, strokeWidth)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round
            };
            using var brush = new SolidBrush(color);

            var x = rect.X;
            var y = rect.Y;
            var w = rect.Width;
            var h = rect.Height;

            switch (icon)
            {
                case SigerIcon.Dashboard:
                    DrawRoundedBox(g, pen, x + w * 0.08f, y + h * 0.08f, w * 0.36f, h * 0.42f, 2f);
                    DrawRoundedBox(g, pen, x + w * 0.56f, y + h * 0.08f, w * 0.36f, h * 0.28f, 2f);
                    DrawRoundedBox(g, pen, x + w * 0.08f, y + h * 0.62f, w * 0.36f, h * 0.30f, 2f);
                    DrawRoundedBox(g, pen, x + w * 0.56f, y + h * 0.48f, w * 0.36f, h * 0.44f, 2f);
                    break;

                case SigerIcon.Users:
                case SigerIcon.User:
                    g.DrawEllipse(pen, x + w * 0.30f, y + h * 0.12f, w * 0.40f, h * 0.40f);
                    g.DrawArc(pen, x + w * 0.14f, y + h * 0.58f, w * 0.72f, h * 0.54f, 195f, 150f);
                    break;

                case SigerIcon.Categories:
                    DrawRoundedBox(g, pen, x + w * 0.10f, y + h * 0.14f, w * 0.80f, h * 0.24f, 2.5f);
                    DrawRoundedBox(g, pen, x + w * 0.10f, y + h * 0.56f, w * 0.80f, h * 0.28f, 2.5f);
                    break;

                case SigerIcon.Products:
                    // Plato / campana gastronómica (cloche)
                    g.DrawArc(pen, x + w * 0.14f, y + h * 0.26f, w * 0.72f, h * 0.78f, 180f, 180f);
                    g.DrawLine(pen, x + w * 0.08f, y + h * 0.72f, x + w * 0.92f, y + h * 0.72f);
                    g.DrawEllipse(pen, x + w * 0.44f, y + h * 0.14f, w * 0.12f, h * 0.12f);
                    break;

                case SigerIcon.Tables:
                    g.DrawLine(pen, x + w * 0.10f, y + h * 0.34f, x + w * 0.90f, y + h * 0.34f);
                    g.DrawLine(pen, x + w * 0.22f, y + h * 0.34f, x + w * 0.22f, y + h * 0.84f);
                    g.DrawLine(pen, x + w * 0.78f, y + h * 0.34f, x + w * 0.78f, y + h * 0.84f);
                    g.DrawLine(pen, x + w * 0.22f, y + h * 0.56f, x + w * 0.78f, y + h * 0.56f);
                    break;

                case SigerIcon.Reservations:
                    DrawRoundedBox(g, pen, x + w * 0.12f, y + h * 0.20f, w * 0.76f, h * 0.68f, 2.5f);
                    g.DrawLine(pen, x + w * 0.12f, y + h * 0.42f, x + w * 0.88f, y + h * 0.42f);
                    g.DrawLine(pen, x + w * 0.32f, y + h * 0.10f, x + w * 0.32f, y + h * 0.26f);
                    g.DrawLine(pen, x + w * 0.68f, y + h * 0.10f, x + w * 0.68f, y + h * 0.26f);
                    break;

                case SigerIcon.Orders:
                    DrawRoundedBox(g, pen, x + w * 0.18f, y + h * 0.10f, w * 0.64f, h * 0.80f, 2.5f);
                    g.DrawLine(pen, x + w * 0.32f, y + h * 0.34f, x + w * 0.68f, y + h * 0.34f);
                    g.DrawLine(pen, x + w * 0.32f, y + h * 0.52f, x + w * 0.68f, y + h * 0.52f);
                    g.DrawLine(pen, x + w * 0.32f, y + h * 0.70f, x + w * 0.54f, y + h * 0.70f);
                    break;

                case SigerIcon.Payments:
                case SigerIcon.Checkout:
                    DrawRoundedBox(g, pen, x + w * 0.08f, y + h * 0.22f, w * 0.84f, h * 0.56f, 2.5f);
                    g.DrawLine(pen, x + w * 0.08f, y + h * 0.42f, x + w * 0.92f, y + h * 0.42f);
                    g.DrawLine(pen, x + w * 0.22f, y + h * 0.62f, x + w * 0.44f, y + h * 0.62f);
                    break;

                case SigerIcon.Promotions:
                    var pts = new[]
                    {
                        new PointF(x + w * 0.16f, y + h * 0.16f),
                        new PointF(x + w * 0.52f, y + h * 0.16f),
                        new PointF(x + w * 0.86f, y + h * 0.50f),
                        new PointF(x + w * 0.50f, y + h * 0.86f),
                        new PointF(x + w * 0.16f, y + h * 0.52f)
                    };
                    g.DrawPolygon(pen, pts);
                    g.FillEllipse(brush, x + w * 0.30f, y + h * 0.30f, w * 0.10f, h * 0.10f);
                    break;

                case SigerIcon.Reports:
                    g.DrawLine(pen, x + w * 0.14f, y + h * 0.84f, x + w * 0.88f, y + h * 0.84f);
                    g.DrawLine(pen, x + w * 0.26f, y + h * 0.84f, x + w * 0.26f, y + h * 0.52f);
                    g.DrawLine(pen, x + w * 0.50f, y + h * 0.84f, x + w * 0.50f, y + h * 0.28f);
                    g.DrawLine(pen, x + w * 0.74f, y + h * 0.84f, x + w * 0.74f, y + h * 0.40f);
                    break;

                case SigerIcon.Audit:
                    g.DrawEllipse(pen, x + w * 0.14f, y + h * 0.14f, w * 0.72f, h * 0.72f);
                    g.DrawLine(pen, x + w * 0.50f, y + h * 0.28f, x + w * 0.50f, y + h * 0.52f);
                    g.DrawLine(pen, x + w * 0.50f, y + h * 0.52f, x + w * 0.68f, y + h * 0.62f);
                    break;

                case SigerIcon.Kitchen:
                    // Llama / calor de cocina
                    g.DrawArc(pen, x + w * 0.20f, y + h * 0.34f, w * 0.60f, h * 0.54f, 0f, 180f);
                    g.DrawBezier(pen,
                        new PointF(x + w * 0.20f, y + h * 0.60f),
                        new PointF(x + w * 0.20f, y + h * 0.36f),
                        new PointF(x + w * 0.42f, y + h * 0.24f),
                        new PointF(x + w * 0.50f, y + h * 0.12f));
                    g.DrawBezier(pen,
                        new PointF(x + w * 0.50f, y + h * 0.12f),
                        new PointF(x + w * 0.66f, y + h * 0.28f),
                        new PointF(x + w * 0.80f, y + h * 0.42f),
                        new PointF(x + w * 0.80f, y + h * 0.60f));
                    break;

                case SigerIcon.SignOut:
                    g.DrawLines(pen, new[]
                    {
                        new PointF(x + w * 0.48f, y + h * 0.16f),
                        new PointF(x + w * 0.18f, y + h * 0.16f),
                        new PointF(x + w * 0.18f, y + h * 0.84f),
                        new PointF(x + w * 0.48f, y + h * 0.84f)
                    });
                    g.DrawLine(pen, x + w * 0.42f, y + h * 0.50f, x + w * 0.86f, y + h * 0.50f);
                    g.DrawLines(pen, new[]
                    {
                        new PointF(x + w * 0.68f, y + h * 0.32f),
                        new PointF(x + w * 0.86f, y + h * 0.50f),
                        new PointF(x + w * 0.68f, y + h * 0.68f)
                    });
                    break;

                case SigerIcon.ArrowRight:
                    g.DrawLine(pen, x + w * 0.18f, y + h * 0.50f, x + w * 0.82f, y + h * 0.50f);
                    g.DrawLines(pen, new[]
                    {
                        new PointF(x + w * 0.58f, y + h * 0.26f),
                        new PointF(x + w * 0.82f, y + h * 0.50f),
                        new PointF(x + w * 0.58f, y + h * 0.74f)
                    });
                    break;

                case SigerIcon.Check:
                    g.DrawLines(pen, new[]
                    {
                        new PointF(x + w * 0.18f, y + h * 0.52f),
                        new PointF(x + w * 0.42f, y + h * 0.76f),
                        new PointF(x + w * 0.84f, y + h * 0.26f)
                    });
                    break;

                case SigerIcon.Alert:
                    g.DrawPolygon(pen, new[]
                    {
                        new PointF(x + w * 0.50f, y + h * 0.14f),
                        new PointF(x + w * 0.88f, y + h * 0.84f),
                        new PointF(x + w * 0.12f, y + h * 0.84f)
                    });
                    g.DrawLine(pen, x + w * 0.50f, y + h * 0.40f, x + w * 0.50f, y + h * 0.60f);
                    g.FillEllipse(brush, x + w * 0.46f, y + h * 0.68f, w * 0.08f, h * 0.08f);
                    break;

                case SigerIcon.Info:
                    g.DrawEllipse(pen, x + w * 0.14f, y + h * 0.14f, w * 0.72f, h * 0.72f);
                    g.DrawLine(pen, x + w * 0.50f, y + h * 0.46f, x + w * 0.50f, y + h * 0.70f);
                    g.FillEllipse(brush, x + w * 0.46f, y + h * 0.30f, w * 0.08f, h * 0.08f);
                    break;

                case SigerIcon.Eye:
                    g.DrawArc(pen, x + w * 0.10f, y + h * 0.24f, w * 0.80f, h * 0.52f, 180f, 180f);
                    g.DrawArc(pen, x + w * 0.10f, y + h * 0.24f, w * 0.80f, h * 0.52f, 0f, 180f);
                    g.DrawEllipse(pen, x + w * 0.40f, y + h * 0.40f, w * 0.20f, h * 0.20f);
                    break;

                case SigerIcon.EyeOff:
                    g.DrawArc(pen, x + w * 0.10f, y + h * 0.24f, w * 0.80f, h * 0.52f, 180f, 180f);
                    g.DrawArc(pen, x + w * 0.10f, y + h * 0.24f, w * 0.80f, h * 0.52f, 0f, 180f);
                    g.DrawLine(pen, x + w * 0.16f, y + h * 0.84f, x + w * 0.84f, y + h * 0.16f);
                    break;

                case SigerIcon.Empty:
                    DrawRoundedBox(g, pen, x + w * 0.16f, y + h * 0.20f, w * 0.68f, h * 0.60f, 3f);
                    g.DrawLine(pen, x + w * 0.30f, y + h * 0.50f, x + w * 0.70f, y + h * 0.50f);
                    break;

                case SigerIcon.ChevronDown:
                    g.DrawLines(pen, new[]
                    {
                        new PointF(x + w * 0.22f, y + h * 0.36f),
                        new PointF(x + w * 0.50f, y + h * 0.66f),
                        new PointF(x + w * 0.78f, y + h * 0.36f)
                    });
                    break;

                case SigerIcon.ChevronLeft:
                    g.DrawLines(pen, new[]
                    {
                        new PointF(x + w * 0.64f, y + h * 0.22f),
                        new PointF(x + w * 0.34f, y + h * 0.50f),
                        new PointF(x + w * 0.64f, y + h * 0.78f)
                    });
                    break;

                case SigerIcon.ChevronRight:
                    g.DrawLines(pen, new[]
                    {
                        new PointF(x + w * 0.36f, y + h * 0.22f),
                        new PointF(x + w * 0.66f, y + h * 0.50f),
                        new PointF(x + w * 0.36f, y + h * 0.78f)
                    });
                    break;

                case SigerIcon.Calendar:
                    DrawRoundedBox(g, pen, x + w * 0.14f, y + h * 0.22f, w * 0.72f, h * 0.64f, 2.5f);
                    g.DrawLine(pen, x + w * 0.14f, y + h * 0.44f, x + w * 0.86f, y + h * 0.44f);
                    g.DrawLine(pen, x + w * 0.34f, y + h * 0.12f, x + w * 0.34f, y + h * 0.28f);
                    g.DrawLine(pen, x + w * 0.66f, y + h * 0.12f, x + w * 0.66f, y + h * 0.28f);
                    break;

                case SigerIcon.Plus:
                    g.DrawLine(pen, x + w * 0.50f, y + h * 0.20f, x + w * 0.50f, y + h * 0.80f);
                    g.DrawLine(pen, x + w * 0.20f, y + h * 0.50f, x + w * 0.80f, y + h * 0.50f);
                    break;

                case SigerIcon.Minus:
                    g.DrawLine(pen, x + w * 0.20f, y + h * 0.50f, x + w * 0.80f, y + h * 0.50f);
                    break;

                case SigerIcon.Search:
                    g.DrawEllipse(pen, x + w * 0.16f, y + h * 0.16f, w * 0.52f, h * 0.52f);
                    g.DrawLine(pen, x + w * 0.61f, y + h * 0.61f, x + w * 0.84f, y + h * 0.84f);
                    break;

                case SigerIcon.Refresh:
                    g.DrawArc(pen, x + w * 0.18f, y + h * 0.18f, w * 0.64f, h * 0.64f, 35f, 290f);
                    g.DrawLines(pen, new[]
                    {
                        new PointF(x + w * 0.68f, y + h * 0.16f),
                        new PointF(x + w * 0.84f, y + h * 0.28f),
                        new PointF(x + w * 0.66f, y + h * 0.38f)
                    });
                    break;
            }
        }
        finally
        {
            g.Restore(state);
        }
    }

    private static void DrawRoundedBox(Graphics g, Pen pen, float x, float y, float w, float h, float radius)
    {
        using var path = ThemeMetrics.CreateRoundedRect(new RectangleF(x, y, w, h), radius);
        g.DrawPath(pen, path);
    }
}
