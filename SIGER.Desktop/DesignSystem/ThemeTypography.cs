using System.Drawing.Text;
using System.Reflection;
using System.Runtime.InteropServices;

namespace SIGER.Desktop.DesignSystem;

/// <summary>
/// Carga las tipografías estáticas incrustadas (Instrument Serif y DM Sans) tanto en GDI+ (PrivateFontCollection)
/// como en Win32 GDI (AddFontMemResourceEx) para que controles nativos (TextBox, Label, DataGridView) y controles
/// personalizados rendericen las fuentes reales sin requerir instalación manual en Windows.
/// </summary>
internal static class ThemeTypography
{
    private const string EmbeddedDisplayFamilyName = "Instrument Serif";
    private const string EmbeddedSansFamilyName = "DM Sans";

    private static readonly object Sync = new();
    private static readonly List<IntPtr> GdiHandles = [];
    private static readonly List<IntPtr> PinnedBuffers = [];
    private static readonly List<Font> CachedFonts = [];
    private static PrivateFontCollection? privateFonts;
    private static bool initialized;

    private static FontFamily? displayFamily;
    private static FontFamily? sansFamily;

    [DllImport("gdi32.dll", ExactSpelling = true)]
    private static extern IntPtr AddFontMemResourceEx(IntPtr pbFont, uint cbFont, IntPtr pdv, ref uint pcFonts);

    [DllImport("gdi32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RemoveFontMemResourceEx(IntPtr fh);

    internal static bool IsUsingEmbeddedDisplayFont { get; private set; }
    internal static bool IsUsingEmbeddedSansFont { get; private set; }
    internal static string ActiveDisplayFamilyName => displayFamily?.Name ?? "Georgia";
    internal static string ActiveSansFamilyName => sansFamily?.Name ?? "Segoe UI";

    // Escala tipográfica editorial-operativa: Instrument Serif para marca y títulos de sección; DM Sans para operación
    internal static Font HeroTitle => GetOrCreate(ref heroTitle, () => CreateDisplay(30f));
    internal static Font BrandWordmark => GetOrCreate(ref brandWordmark, () => CreateDisplay(22f));
    internal static Font PageTitle => GetOrCreate(ref pageTitle, () => CreateDisplay(21f));
    internal static Font SectionTitle => GetOrCreate(ref sectionTitle, () => CreateSans(12.5f, FontStyle.Bold));
    internal static Font KpiValue => GetOrCreate(ref kpiValue, () => CreateSans(23f, FontStyle.Bold));
    internal static Font KpiValueCompact => GetOrCreate(ref kpiValueCompact, () => CreateSans(17.5f, FontStyle.Bold));
    internal static Font MoneyLarge => GetOrCreate(ref moneyLarge, () => CreateSans(22f, FontStyle.Bold));
    internal static Font KdsTitle => GetOrCreate(ref kdsTitle, () => CreateSans(13.5f, FontStyle.Bold));
    internal static Font KdsItem => GetOrCreate(ref kdsItem, () => CreateSans(11.5f, FontStyle.Bold));
    internal static Font BrandSubtitle => GetOrCreate(ref brandSubtitle, () => CreateSans(8.5f, FontStyle.Bold));

    internal static Font Body => GetOrCreate(ref body, () => CreateSans(9.75f, FontStyle.Regular));
    internal static Font BodyLarge => GetOrCreate(ref bodyLarge, () => CreateSans(10.5f, FontStyle.Regular));
    internal static Font Strong => GetOrCreate(ref strong, () => CreateSans(9.75f, FontStyle.Bold));
    internal static Font Small => GetOrCreate(ref small, () => CreateSans(8.75f, FontStyle.Regular));
    internal static Font Caption => GetOrCreate(ref caption, () => CreateSans(8f, FontStyle.Bold));
    internal static Font Button => GetOrCreate(ref button, () => CreateSans(9.5f, FontStyle.Bold));
    internal static Font ButtonCompact => GetOrCreate(ref buttonCompact, () => CreateSans(8.75f, FontStyle.Bold));
    internal static Font NavItem => GetOrCreate(ref navItem, () => CreateSans(9.5f, FontStyle.Regular));
    internal static Font NavItemActive => GetOrCreate(ref navItemActive, () => CreateSans(9.5f, FontStyle.Bold));
    internal static Font Badge => GetOrCreate(ref badge, () => CreateSans(8.25f, FontStyle.Bold));

    private static Font? heroTitle;
    private static Font? pageTitle;
    private static Font? sectionTitle;
    private static Font? kpiValue;
    private static Font? kpiValueCompact;
    private static Font? moneyLarge;
    private static Font? kdsTitle;
    private static Font? kdsItem;
    private static Font? brandWordmark;
    private static Font? brandSubtitle;
    private static Font? body;
    private static Font? bodyLarge;
    private static Font? strong;
    private static Font? small;
    private static Font? caption;
    private static Font? button;
    private static Font? buttonCompact;
    private static Font? navItem;
    private static Font? navItemActive;
    private static Font? badge;

    internal static void Initialize()
    {
        if (initialized) return;
        lock (Sync)
        {
            if (initialized) return;
            privateFonts = new PrivateFontCollection();

            var assembly = Assembly.GetExecutingAssembly();
            var fontResources = assembly.GetManifestResourceNames()
                .Where(name => name.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase))
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase);

            foreach (var resourceName in fontResources)
            {
                using var stream = assembly.GetManifestResourceStream(resourceName);
                if (stream is null) continue;

                var bytes = new byte[stream.Length];
                var read = 0;
                while (read < bytes.Length)
                {
                    var chunk = stream.Read(bytes, read, bytes.Length - read);
                    if (chunk == 0) break;
                    read += chunk;
                }

                if (read == 0) continue;

                var buffer = Marshal.AllocCoTaskMem(read);
                Marshal.Copy(bytes, 0, buffer, read);
                PinnedBuffers.Add(buffer);

                // 1) Registrar en GDI+ (Graphics.DrawString)
                privateFonts.AddMemoryFont(buffer, read);

                // 2) Registrar en Win32 GDI (TextRenderer, TextBox, Label, ComboBox, DataGridView)
                uint installedCount = 0;
                var gdiHandle = AddFontMemResourceEx(buffer, (uint)read, IntPtr.Zero, ref installedCount);
                if (gdiHandle != IntPtr.Zero)
                    GdiHandles.Add(gdiHandle);
            }

            displayFamily = privateFonts.Families.FirstOrDefault(f =>
                string.Equals(f.Name, EmbeddedDisplayFamilyName, StringComparison.OrdinalIgnoreCase));
            sansFamily = privateFonts.Families.FirstOrDefault(f =>
                string.Equals(f.Name, EmbeddedSansFamilyName, StringComparison.OrdinalIgnoreCase));

            IsUsingEmbeddedDisplayFont = displayFamily is not null;
            IsUsingEmbeddedSansFont = sansFamily is not null;

            AppDomain.CurrentDomain.ProcessExit += (_, _) => Shutdown();
            initialized = true;
        }
    }

    internal static Font CreateDisplay(float sizePt, FontStyle style = FontStyle.Regular)
    {
        Initialize();
        if (displayFamily is not null)
        {
            var resolvedStyle = displayFamily.IsStyleAvailable(style) ? style : FontStyle.Regular;
            return new Font(displayFamily, sizePt, resolvedStyle, GraphicsUnit.Point);
        }
        return new Font("Georgia", sizePt, style, GraphicsUnit.Point);
    }

    internal static Font CreateSans(float sizePt, FontStyle style = FontStyle.Regular)
    {
        Initialize();
        if (sansFamily is not null)
        {
            var resolvedStyle = sansFamily.IsStyleAvailable(style) ? style : FontStyle.Regular;
            return new Font(sansFamily, sizePt, resolvedStyle, GraphicsUnit.Point);
        }
        return new Font("Segoe UI", sizePt, style, GraphicsUnit.Point);
    }

    private static Font GetOrCreate(ref Font? slot, Func<Font> factory)
    {
        if (slot is not null) return slot;
        lock (Sync)
        {
            if (slot is not null) return slot;
            slot = factory();
            CachedFonts.Add(slot);
            return slot;
        }
    }

    internal static void Shutdown()
    {
        lock (Sync)
        {
            if (!initialized) return;

            foreach (var font in CachedFonts)
                font.Dispose();
            CachedFonts.Clear();

            heroTitle = pageTitle = sectionTitle = kpiValue = kpiValueCompact = moneyLarge = kdsTitle = kdsItem = brandWordmark = brandSubtitle = null;
            body = bodyLarge = strong = small = caption = button = buttonCompact = navItem = navItemActive = badge = null;

            privateFonts?.Dispose();
            privateFonts = null;
            displayFamily = null;
            sansFamily = null;

            foreach (var handle in GdiHandles)
                RemoveFontMemResourceEx(handle);
            GdiHandles.Clear();

            foreach (var ptr in PinnedBuffers)
                Marshal.FreeCoTaskMem(ptr);
            PinnedBuffers.Clear();

            initialized = false;
        }
    }
}
