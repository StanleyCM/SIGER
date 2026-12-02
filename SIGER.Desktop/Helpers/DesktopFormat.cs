using System.Globalization;

namespace SIGER.Desktop.Helpers;

/// <summary>
/// Formateo consistente en español (moneda RD$ y fechas sin ambigüedad) para la capa visual.
/// No altera los valores enviados al servidor.
/// </summary>
internal static class DesktopFormat
{
    private static readonly CultureInfo EsDo = CultureInfo.GetCultureInfo("es-DO");

    internal static string Money(decimal amount) =>
        $"RD$ {amount.ToString("N2", EsDo)}";

    internal static string DateTimeShort(DateTimeOffset utcOrOffset) =>
        utcOrOffset.ToLocalTime().ToString("dd/MM/yyyy HH:mm", EsDo);

    internal static string DateShort(DateOnly date) =>
        date.ToString("dd/MM/yyyy", EsDo);

    internal static string TimeShort(DateTimeOffset utcOrOffset) =>
        utcOrOffset.ToLocalTime().ToString("HH:mm", EsDo);

    internal static string ElapsedLabel(DateTimeOffset createdAt)
    {
        var elapsed = DateTimeOffset.UtcNow - createdAt;
        if (elapsed.TotalMinutes < 1) return "Hace <1 min";
        if (elapsed.TotalHours < 1) return $"Hace {(int)elapsed.TotalMinutes} min";
        var h = (int)elapsed.TotalHours;
        var m = elapsed.Minutes;
        return m > 0 ? $"Hace {h}h {m}m" : $"Hace {h}h";
    }
}
