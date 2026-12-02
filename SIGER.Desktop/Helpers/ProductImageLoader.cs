using System.Collections.Concurrent;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SIGER.Desktop.DesignSystem;

namespace SIGER.Desktop.Helpers;

/// <summary>
/// Cargador asíncrono de miniaturas de productos (WebP, JPEG, PNG) con:
/// - Caché acotada con copias propiedad de cada tarjeta,
/// - Caché persistente en disco (%LocalAppData%\SIGER\Desktop\ImageCache) para arranques instantáneos,
/// - Concurrencia acotada (SemaphoreSlim) para no saturar red ni CPU,
/// - Detección directa de cabecera RIFF/WEBP (cero excepciones de primera oportunidad en GDI+) y
/// - Decodificación WIC gestionada (PresentationCore) sin P/Invoke manual.
/// </summary>
internal static class ProductImageLoader
{
    /// <summary>Tamaño unificado de miniatura compartido entre Catálogo y POS para evitar descargas duplicadas.</summary>
    internal const int CatalogThumbSize = 256;

    private const int MaxConcurrentDownloads = 6;
    private const int MaxMemoryEntries = 128;
    private const int MaxDiskEntries = 256;
    private const int MaxDownloadBytes = 8 * 1024 * 1024;
    private static readonly HttpClient Http = new(new SocketsHttpHandler
    {
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        MaxConnectionsPerServer = MaxConcurrentDownloads
    })
    {
        Timeout = TimeSpan.FromSeconds(12)
    };

    private static readonly SemaphoreSlim ConcurrencyGate = new(MaxConcurrentDownloads, MaxConcurrentDownloads);
    private static readonly object CacheLock = new();
    private static readonly object DiskCacheLock = new();
    private static readonly Dictionary<(string Url, int Size), (Bitmap Image, long LastUse)> Cache = new();
    private static readonly ConcurrentDictionary<(string Url, int Size), Lazy<Task>> InFlight = new();
    private static long cacheUse;
    private static readonly string DiskCacheDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SIGER",
        "Desktop",
        "ImageCache");

    internal static Bitmap? TryGetCached(string? url, int maxSide)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        var key = (url.Trim(), maxSide);
        lock (CacheLock)
        {
            if (!Cache.TryGetValue(key, out var entry)) return null;
            Cache[key] = (entry.Image, ++cacheUse);
            return new Bitmap(entry.Image);
        }
    }

    internal static async Task<Bitmap?> LoadThumbnailAsync(string? url, int maxSide, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(url) || cancellationToken.IsCancellationRequested) return null;
        var key = (url.Trim(), maxSide);
        if (TryGetCached(key.Item1, maxSide) is { } cached) return cached;

        try
        {
            // Lazy garantiza que solo se inicia la carga publicada; cada consumidor cancela su propia espera.
            await InFlight.GetOrAdd(key, k => new(() => LoadFromDiskOrNetworkAsync(k))).Value
                .WaitAsync(cancellationToken).ConfigureAwait(false);
            return TryGetCached(key.Item1, maxSide);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    private static async Task LoadFromDiskOrNetworkAsync((string Url, int Size) key)
    {
        try
        {
            if (!Uri.TryCreate(key.Url, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
                return;

            await ConcurrencyGate.WaitAsync().ConfigureAwait(false);
            try
            {
                lock (CacheLock)
                {
                    if (Cache.ContainsKey(key)) return;
                }
                var diskPath = GetDiskCachePath(key.Url, key.Size);
                var fromDisk = await Task.Run(() => TryLoadCachedPng(diskPath)).ConfigureAwait(false);
                if (fromDisk is not null)
                {
                    StoreInMemory(key, fromDisk);
                    return;
                }

                using var deadline = new CancellationTokenSource(Http.Timeout);
                using var response = await Http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode) return;
                await response.Content.LoadIntoBufferAsync(MaxDownloadBytes, deadline.Token).ConfigureAwait(false);
                var bytes = await response.Content.ReadAsByteArrayAsync(deadline.Token).ConfigureAwait(false);
                if (bytes.Length == 0) return;

                var decoded = await Task.Run(() => DecodeBytesToThumbnail(bytes, key.Size)).ConfigureAwait(false);
                if (decoded is null) return;
                TrySaveCachedPng(diskPath, decoded);
                StoreInMemory(key, decoded);
            }
            finally
            {
                ConcurrencyGate.Release();
            }
        }
        catch (Exception error) when (error is HttpRequestException or IOException or OperationCanceledException)
        {
            // Una miniatura inaccesible se representa con el marcador de posición.
        }
        finally
        {
            InFlight.TryRemove(key, out _);
        }
    }

    private static void StoreInMemory((string Url, int Size) key, Bitmap decoded)
    {
        lock (CacheLock)
        {
            if (Cache.Count >= MaxMemoryEntries)
            {
                var oldest = Cache.MinBy(entry => entry.Value.LastUse);
                Cache.Remove(oldest.Key);
                oldest.Value.Image.Dispose();
            }
            Cache[key] = (decoded, ++cacheUse);
        }
    }

    private static string GetDiskCachePath(string url, int maxSide)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{maxSide}|{url}"));
        return Path.Combine(DiskCacheDir, $"{Convert.ToHexString(hash)[..24]}.png");
    }

    private static Bitmap? TryLoadCachedPng(string path)
    {
        try
        {
            if (!File.Exists(path) || new FileInfo(path).Length > MaxDownloadBytes) return null;
            var bytes = File.ReadAllBytes(path);
            if (bytes.Length == 0) return null;
            using var ms = new MemoryStream(bytes, writable: false);
            using var img = Image.FromStream(ms, useEmbeddedColorManagement: false, validateImageData: false);
            return new Bitmap(img);
        }
        catch
        {
            return null;
        }
    }

    private static void TrySaveCachedPng(string path, Bitmap bmp)
    {
        lock (DiskCacheLock)
        {
            var tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                var directory = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                bmp.Save(tmp, ImageFormat.Png);
                File.Move(tmp, path, overwrite: true);
                foreach (var old in directory.EnumerateFiles("*.png").OrderByDescending(file => file.LastWriteTimeUtc).Skip(MaxDiskEntries))
                    File.Delete(old.FullName);
            }
            catch
            {
                // Un fallo de disco no interrumpe la carga ni deja archivos temporales propios.
                try { File.Delete(tmp); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }

    internal static void DrawCover(Graphics g, Image image, Rectangle target) =>
        DrawCover(g, image, target, 1f);

    internal static void DrawCover(Graphics g, Image image, Rectangle target, float opacity)
    {
        if (target.Width <= 0 || target.Height <= 0 || image.Width <= 0 || image.Height <= 0 || opacity <= 0.005f) return;
        var imgRatio = (float)image.Width / image.Height;
        var dstRatio = (float)target.Width / target.Height;
        Rectangle src;
        if (imgRatio > dstRatio)
        {
            var cropW = (int)MathF.Round(image.Height * dstRatio);
            src = new Rectangle((image.Width - cropW) / 2, 0, cropW, image.Height);
        }
        else
        {
            var cropH = (int)MathF.Round(image.Width / dstRatio);
            src = new Rectangle(0, (image.Height - cropH) / 2, image.Width, cropH);
        }

        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (opacity >= 0.995f)
        {
            g.DrawImage(image, target, src, GraphicsUnit.Pixel);
            return;
        }

        var matrix = new ColorMatrix { Matrix33 = Math.Clamp(opacity, 0f, 1f) };
        using var attrs = new ImageAttributes();
        attrs.SetColorMatrix(matrix, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
        g.DrawImage(image, target, src.X, src.Y, src.Width, src.Height, GraphicsUnit.Pixel, attrs);
    }

    internal static bool IsCachedInMemory(string? url, int maxSide)
    {
        if (string.IsNullOrWhiteSpace(url)) return false;
        var key = (url.Trim(), maxSide);
        lock (CacheLock)
            return Cache.ContainsKey(key);
    }

    internal static void DrawPlaceholder(Graphics g, Rectangle bounds)
    {
        using var bg = new SolidBrush(ThemeColors.SurfaceAlt);
        g.FillRectangle(bg, bounds);
        var size = MathF.Min(bounds.Width, bounds.Height) * 0.34f;
        var rect = new RectangleF(
            bounds.X + (bounds.Width - size) / 2f,
            bounds.Y + (bounds.Height - size) / 2f,
            size,
            size);
        ThemeIcons.Draw(g, SigerIcon.Products, rect, ThemeColors.WarmBrown, 1.5f);
    }

    internal static void ClearCache()
    {
        lock (CacheLock)
        {
            foreach (var entry in Cache.Values)
                entry.Image.Dispose();
            Cache.Clear();
        }
    }

    private static bool IsWebP(byte[] data) =>
        data.Length >= 12 &&
        data[0] == (byte)'R' && data[1] == (byte)'I' && data[2] == (byte)'F' && data[3] == (byte)'F' &&
        data[8] == (byte)'W' && data[9] == (byte)'E' && data[10] == (byte)'B' && data[11] == (byte)'P';

    private static Bitmap? DecodeBytesToThumbnail(byte[] data, int maxSide)
    {
        // Detectar WebP por firma mágica RIFF....WEBP para evitar excepciones innecesarias en GDI+
        if (IsWebP(data))
            return DecodeViaManagedWic(data, maxSide);

        try
        {
            using var ms = new MemoryStream(data, writable: false);
            using var raw = Image.FromStream(ms, useEmbeddedColorManagement: false, validateImageData: true);
            return ScaleBitmap(raw, maxSide);
        }
        catch
        {
            return DecodeViaManagedWic(data, maxSide);
        }
    }

    private static Bitmap? DecodeViaManagedWic(byte[] data, int maxSide)
    {
        try
        {
            using var ms = new MemoryStream(data, writable: false);
            var decoder = BitmapDecoder.Create(ms, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
            if (decoder.Frames.Count == 0) return null;

            BitmapSource frame = decoder.Frames[0];
            if (frame.PixelWidth <= 0 || frame.PixelHeight <= 0 || frame.PixelWidth > 8000 || frame.PixelHeight > 8000)
                return null;

            // Escalar directamente en WIC antes de copiar píxeles (reduce ~90% la asignación de memoria temporal)
            var scale = Math.Min(1.0, (double)maxSide / Math.Max(frame.PixelWidth, frame.PixelHeight));
            if (scale < 0.99)
            {
                var transformed = new TransformedBitmap(frame, new ScaleTransform(scale, scale));
                transformed.Freeze();
                frame = transformed;
            }

            if (frame.Format != PixelFormats.Bgra32)
            {
                var converted = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
                converted.Freeze();
                frame = converted;
            }

            var w = frame.PixelWidth;
            var h = frame.PixelHeight;
            var stride = w * 4;
            var pixels = new byte[stride * h];
            frame.CopyPixels(pixels, stride, 0);

            var bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            var lockData = bmp.LockBits(
                new Rectangle(0, 0, w, h),
                ImageLockMode.WriteOnly,
                System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            try
            {
                System.Runtime.InteropServices.Marshal.Copy(pixels, 0, lockData.Scan0, pixels.Length);
            }
            finally
            {
                bmp.UnlockBits(lockData);
            }

            return bmp;
        }
        catch
        {
            return null;
        }
    }

    private static Bitmap ScaleBitmap(Image source, int maxSide)
    {
        var scale = MathF.Min(1f, (float)maxSide / Math.Max(source.Width, source.Height));
        var w = Math.Max(1, (int)MathF.Round(source.Width * scale));
        var h = Math.Max(1, (int)MathF.Round(source.Height * scale));
        var target = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(target);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.DrawImage(source, 0, 0, w, h);
        return target;
    }
}
