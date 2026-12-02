namespace SIGER.Desktop.DesignSystem;

/// <summary>
/// Paleta oficial de Superior Kitchen Essentials sincronizada con SIGER.Web/src/index.css.
/// </summary>
internal static class ThemeColors
{
    // Superficies claras (contraste editorial limpio entre lienzo y tarjetas)
    internal static readonly Color Canvas = Color.FromArgb(0xF2, 0xEC, 0xDF);      // #F2ECDF Crema cálido
    internal static readonly Color Surface = Color.FromArgb(0xFD, 0xFB, 0xF7);     // #FDFBF7 Marfil luminoso
    internal static readonly Color SurfaceAlt = Color.FromArgb(0xEA, 0xE2, 0xD2);  // #EAE2D2 Superficie alternativa
    internal static readonly Color Cream = Color.FromArgb(0xF6, 0xF1, 0xE5);       // #F6F1E5 Hover suave en filas

    // Superficies oscuras (Navegación / Marca / CTA primario)
    internal static readonly Color Espresso = Color.FromArgb(0x1E, 0x17, 0x12);        // #1E1712
    internal static readonly Color EspressoSoft = Color.FromArgb(0x2E, 0x24, 0x1D);    // #2E241D
    internal static readonly Color EspressoHover = Color.FromArgb(0x2A, 0x20, 0x1A);   // Hover discreto sobre Espresso
    internal static readonly Color EspressoActive = Color.FromArgb(0x38, 0x2B, 0x22);  // Elemento activo en sidebar
    internal static readonly Color EspressoPress = Color.FromArgb(0x14, 0x0F, 0x0C);   // Estado pressed en CTA Espresso

    // Acentos de marca
    internal static readonly Color Terracotta = Color.FromArgb(0x6E, 0x4B, 0x32);      // #6E4B32 Marrón principal
    internal static readonly Color TerracottaDeep = Color.FromArgb(0x5B, 0x3D, 0x28);  // #5B3D28 Marrón hover
    internal static readonly Color TerracottaPress = Color.FromArgb(0x4A, 0x30, 0x1F); // Marrón pressed
    internal static readonly Color WarmBrown = Color.FromArgb(0xA9, 0x84, 0x67);       // #A98467 Bronce
    internal static readonly Color DarkBrown = Color.FromArgb(0x56, 0x44, 0x38);       // #564438
    internal static readonly Color Olive = Color.FromArgb(0x68, 0x7E, 0x39);           // #687E39 Verde oliva
    internal static readonly Color OliveDeep = Color.FromArgb(0x54, 0x67, 0x2D);       // Hover verde oliva
    internal static readonly Color OliveBright = Color.FromArgb(0xAD, 0xC1, 0x78);     // #ADC178 Oliva claro
    internal static readonly Color LightGreen = Color.FromArgb(0xDD, 0xE5, 0xB6);      // #DDE5B6 Verde suave

    // Tipografía
    internal static readonly Color Ink = Espresso;                                     // #1E1712 Texto principal
    internal static readonly Color InkSoft = Color.FromArgb(0x4A, 0x3B, 0x31);         // #4A3B31 Texto secundario
    internal static readonly Color Muted = Color.FromArgb(0x66, 0x53, 0x47);           // #665347 Texto atenuado
    internal static readonly Color OnDark = Surface;                                   // #FCF9F2 Texto sobre Espresso
    internal static readonly Color OnDarkSoft = Color.FromArgb(0xD8, 0xCE, 0xBD);      // Texto secundario sobre Espresso
    internal static readonly Color OnDarkMuted = Color.FromArgb(0xA9, 0x99, 0x87);     // Etiquetas de grupo en sidebar

    // Bordes y separadores (más finos y limpios)
    internal static readonly Color Line = Color.FromArgb(0xE4, 0xDC, 0xCD);            // Separador sutil
    internal static readonly Color LineStrong = Color.FromArgb(0xCD, 0xC1, 0xAE);      // Borde de controles interactivos
    internal static readonly Color LineDark = Color.FromArgb(0x35, 0x2A, 0x22);        // Separador sutil sobre Espresso
    internal static readonly Color FocusRing = Terracotta;

    // Estados semánticos
    internal static readonly Color Error = Color.FromArgb(0x8B, 0x2E, 0x27);           // #8B2E27
    internal static readonly Color ErrorDeep = Color.FromArgb(0x73, 0x24, 0x1E);
    internal static readonly Color ErrorSurface = Color.FromArgb(0xF9, 0xE7, 0xE1);    // #F9E7E1
    internal static readonly Color ErrorLine = Color.FromArgb(0xDC, 0xB8, 0xB0);       // Borde cálido suave para acciones destructivas secundarias
    internal static readonly Color Success = Color.FromArgb(0x35, 0x58, 0x27);         // #355827
    internal static readonly Color SuccessSurface = Color.FromArgb(0xE4, 0xEF, 0xDC);  // #E4EFDC
    internal static readonly Color Warning = Color.FromArgb(0x8A, 0x56, 0x14);         // #8A5614
    internal static readonly Color WarningSurface = Color.FromArgb(0xF8, 0xEE, 0xDC);  // #F8EEDC

    // Selección en tablas (limpia, sin rayado cebra)
    internal static readonly Color GridSelection = Color.FromArgb(0xEC, 0xE4, 0xD3);
    internal static readonly Color GridAltRow = Surface;

    internal static Color Blend(Color from, Color to, float t)
    {
        var clamped = Math.Clamp(t, 0f, 1f);
        var a = (int)MathF.Round(from.A + (to.A - from.A) * clamped);
        var r = (int)MathF.Round(from.R + (to.R - from.R) * clamped);
        var g = (int)MathF.Round(from.G + (to.G - from.G) * clamped);
        var b = (int)MathF.Round(from.B + (to.B - from.B) * clamped);
        return Color.FromArgb(a, r, g, b);
    }
}
