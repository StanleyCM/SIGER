using System.Diagnostics;
using System.Runtime.InteropServices;

namespace SIGER.Desktop.DesignSystem;

/// <summary>
/// Motor ligero de animaciones en Windows Forms inspirado en el "Movimiento Gastronómico Pausado" de SIGER.Web.
/// Mantiene un único timer compartido en el hilo UI que se detiene automáticamente cuando no hay transiciones activas.
/// </summary>
internal static class ThemeMotion
{
    internal const int DurationMicroMs = 160;
    internal const int DurationFastMs = 200;
    internal const int DurationBaseMs = 220;

    private const uint SpiGetClientAreaAnimation = 0x1042;
    private static readonly List<ActiveAnimation> Active = [];
    private static System.Windows.Forms.Timer? sharedTimer;

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(uint uiAction, uint uiParam, [MarshalAs(UnmanagedType.Bool)] out bool pvParam, uint fWinIni);

    internal static bool ReduceMotion
    {
        get
        {
            if (!SystemInformation.UIEffectsEnabled) return true;
            try
            {
                if (SystemParametersInfo(SpiGetClientAreaAnimation, 0, out var enabled, 0))
                    return !enabled;
            }
            catch
            {
                // Si no se puede consultar el parámetro del sistema, respetar UIEffectsEnabled.
            }
            return false;
        }
    }

    internal static float EaseEditorial(float t)
    {
        var x = Math.Clamp(t, 0f, 1f);
        var inv = 1f - x;
        return 1f - (inv * inv * inv);
    }

    internal static void Animate(Control owner, object key, int durationMs, Action<float> onProgress, Action? onCompleted = null)
    {
        Cancel(key);

        if (!CanAnimate(owner) || ReduceMotion || durationMs <= 0)
        {
            onProgress(1f);
            onCompleted?.Invoke();
            return;
        }

        if (!Active.Any(animation => ReferenceEquals(animation.Owner, owner)))
            owner.VisibleChanged += OnOwnerVisibleChanged;
        var anim = new ActiveAnimation(owner, key, Stopwatch.GetTimestamp(), durationMs, onProgress, onCompleted);
        Active.Add(anim);
        EnsureTimerRunning();
    }

    internal static void Cancel(object key)
    {
        for (var i = Active.Count - 1; i >= 0; i--)
        {
            if (ReferenceEquals(Active[i].Key, key))
                Remove(Active[i]);
        }

        StopTimerIfIdle();
    }

    private static bool CanAnimate(Control owner) =>
        owner.Visible && owner.IsHandleCreated && !owner.IsDisposed &&
        owner.FindForm() is not { WindowState: FormWindowState.Minimized };

    private static void OnOwnerVisibleChanged(object? sender, EventArgs e)
    {
        if (sender is not Control { Visible: false } owner) return;
        foreach (var animation in Active.Where(animation => ReferenceEquals(animation.Owner, owner)).ToArray())
            Complete(animation);
        StopTimerIfIdle();
    }

    private static void Remove(ActiveAnimation animation)
    {
        Active.Remove(animation);
        var owner = animation.Owner;
        if (!Active.Any(other => ReferenceEquals(other.Owner, owner)))
            owner.VisibleChanged -= OnOwnerVisibleChanged;
    }

    private static void Complete(ActiveAnimation animation)
    {
        Remove(animation);
        if (animation.Owner.IsDisposed) return;
        animation.OnProgress(1f);
        animation.OnCompleted?.Invoke();
    }

    private static void EnsureTimerRunning()
    {
        if (sharedTimer is null)
        {
            sharedTimer = new System.Windows.Forms.Timer { Interval = 16 };
            sharedTimer.Tick += OnTick;
        }

        if (!sharedTimer.Enabled)
            sharedTimer.Start();
    }

    private static void StopTimerIfIdle()
    {
        if (Active.Count == 0 && sharedTimer is { Enabled: true })
            sharedTimer.Stop();
    }

    private static void OnTick(object? sender, EventArgs e)
    {
        if (Active.Count == 0)
        {
            StopTimerIfIdle();
            return;
        }

        var now = Stopwatch.GetTimestamp();
        var freq = (double)Stopwatch.Frequency;
        // Copiar snapshot para permitir que callbacks programen o cancelen animaciones con seguridad.
        var snapshot = Active.ToArray();

        foreach (var anim in snapshot)
        {
            if (!Active.Contains(anim)) continue;

            var elapsedMs = (now - anim.StartTimestamp) * 1000.0 / freq;
            var raw = (float)(elapsedMs / anim.DurationMs);
            if (raw >= 1f || !CanAnimate(anim.Owner))
                Complete(anim);
            else
            {
                anim.OnProgress(EaseEditorial(raw));
            }
        }

        StopTimerIfIdle();
    }

    internal static void Shutdown()
    {
        ShimmerEngine.Shutdown();
        foreach (var owner in Active.Select(animation => animation.Owner).Distinct())
            owner.VisibleChanged -= OnOwnerVisibleChanged;
        Active.Clear();
        if (sharedTimer is not null)
        {
            sharedTimer.Stop();
            sharedTimer.Tick -= OnTick;
            sharedTimer.Dispose();
            sharedTimer = null;
        }
    }

    private sealed record ActiveAnimation(
        Control Owner,
        object Key,
        long StartTimestamp,
        int DurationMs,
        Action<float> OnProgress,
        Action? OnCompleted);
}
