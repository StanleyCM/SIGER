using System.ComponentModel;
using SIGER.Desktop.DesignSystem;

namespace SIGER.Desktop.Controls;

/// <summary>
/// Contenedor vertical desplazable con barra editorial personalizada (SigerScrollBar),
/// sin barras clásicas de Windows y sin artefactos de ScrollWindowEx.
/// Soporta rueda del ratón en cualquier hijo, arrastre del pulgar y teclado.
/// </summary>
internal sealed class SigerScrollPanel : Panel, IMessageFilter
{
    private const int WmMouseWheel = 0x020A;

    private readonly Panel viewport = new() { Dock = DockStyle.Fill, Margin = Padding.Empty };
    private readonly Panel contentHost = new() { Location = Point.Empty, Margin = Padding.Empty };
    private readonly SigerScrollBar scrollBar = new() { Dock = DockStyle.Right };
    private bool filterInstalled;
    private int contentUpdateDepth;
    private bool measuring;
    private bool measureQueued;
    private bool resetQueued;

    internal SigerScrollPanel()
    {
        SetStyle(
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
        DoubleBuffered = true;
        BackColor = ThemeColors.Canvas;
        Margin = Padding.Empty;
        Padding = Padding.Empty;
        TabStop = true;

        viewport.BackColor = ThemeColors.Canvas;
        contentHost.BackColor = ThemeColors.Canvas;
        scrollBar.TrackBackColor = ThemeColors.Canvas;

        viewport.Controls.Add(contentHost);
        Controls.Add(viewport);
        Controls.Add(scrollBar);

        scrollBar.ValueChanged += (_, _) => ApplyScrollOffset(scrollBar.Value);
        viewport.SizeChanged += (_, _) => QueueScrollLayout();
        contentHost.Layout += (_, _) => QueueScrollLayout();
    }

    internal ControlCollection ContentControls => contentHost.Controls;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public override Color BackColor
    {
        get => base.BackColor;
        set
        {
            base.BackColor = value;
            viewport.BackColor = value;
            contentHost.BackColor = value;
            scrollBar.TrackBackColor = value;
        }
    }

    internal void BeginContentUpdate()
    {
        contentUpdateDepth++;
        contentHost.SuspendLayout();
    }

    internal void EndContentUpdate(bool resetScroll = false)
    {
        contentHost.ResumeLayout(true);
        contentUpdateDepth--;
        resetQueued |= resetScroll;
        QueueScrollLayout();
    }

    internal void QueueScrollLayout()
    {
        if (!IsHandleCreated || !Visible || contentUpdateDepth > 0 || measuring || measureQueued) return;
        measureQueued = true;
        BeginInvoke(() =>
        {
            measureQueued = false;
            RefreshScrollLayout();
        });
    }

    private void RefreshScrollLayout()
    {
        if (IsDisposed || !Visible || contentUpdateDepth > 0 || measuring) return;
        var fullWidth = ClientSize.Width - Padding.Horizontal;
        var viewH = Math.Max(0, viewport.ClientSize.Height);
        if (fullWidth <= 0) return;

        measuring = true;
        try
        {
            var barW = ThemeMetrics.Scale(12, DeviceDpi);
            if (scrollBar.Width != barW) scrollBar.Width = barW;
            var viewW = scrollBar.Visible ? Math.Max(1, fullWidth - barW) : fullWidth;
            if (contentHost.Width != viewW) contentHost.Width = viewW;
            var contentH = MeasureContentHeight();
            var needsBar = contentH > viewH + 1;
            if (scrollBar.Visible != needsBar)
            {
                scrollBar.Visible = needsBar;
                viewW = needsBar ? Math.Max(1, fullWidth - barW) : fullWidth;
                contentHost.Width = viewW;
                contentH = MeasureContentHeight();
            }
            var size = new Size(viewW, Math.Max(viewH, contentH));
            if (contentHost.Size != size) contentHost.Size = size;
            scrollBar.UpdateMetrics(contentH, viewH);
            if (resetQueued)
            {
                resetQueued = false;
                scrollBar.Value = 0;
            }
            ApplyScrollOffset(scrollBar.Value);
            ShimmerEngine.UpdateSurfaceVisibility();
        }
        finally { measuring = false; }
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        SyncWheelFilter();
        if (Visible) QueueScrollLayout();
    }

    private int MeasureContentHeight()
    {
        var maxBottom = 0;
        foreach (Control child in contentHost.Controls)
        {
            if (!child.Visible) continue;
            maxBottom = Math.Max(maxBottom, child.Bottom + child.Margin.Bottom);
        }
        return maxBottom + contentHost.Padding.Vertical;
    }

    private void ApplyScrollOffset(int offset)
    {
        var clamped = Math.Clamp(offset, 0, scrollBar.MaxScroll);
        if (contentHost.Top != -clamped)
        {
            contentHost.Top = -clamped;
            viewport.Invalidate();
            if (!measuring) ShimmerEngine.UpdateSurfaceVisibility();
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        SyncWheelFilter();
        QueueScrollLayout();
    }

    private void SyncWheelFilter()
    {
        if (!Visible || !IsHandleCreated)
        {
            RemoveWheelFilter();
            return;
        }
        if (!filterInstalled)
        {
            System.Windows.Forms.Application.AddMessageFilter(this);
            filterInstalled = true;
        }
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        measureQueued = false;
        RemoveWheelFilter();
        base.OnHandleDestroyed(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) RemoveWheelFilter();
        base.Dispose(disposing);
    }

    private void RemoveWheelFilter()
    {
        if (!filterInstalled) return;
        System.Windows.Forms.Application.RemoveMessageFilter(this);
        filterInstalled = false;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (scrollBar.MaxScroll > 0 && FindForm()?.ActiveControl is not TextBoxBase)
        {
            var smallStep = ThemeMetrics.Scale(56, DeviceDpi);
            var pageStep = Math.Max(smallStep, (int)(viewport.ClientSize.Height * 0.85f));
            switch (keyData)
            {
                case Keys.Down:
                    scrollBar.ScrollBy(smallStep);
                    return true;
                case Keys.Up:
                    scrollBar.ScrollBy(-smallStep);
                    return true;
                case Keys.PageDown:
                    scrollBar.ScrollBy(pageStep);
                    return true;
                case Keys.PageUp:
                    scrollBar.ScrollBy(-pageStep);
                    return true;
                case Keys.Home:
                    scrollBar.Value = 0;
                    return true;
                case Keys.End:
                    scrollBar.Value = scrollBar.MaxScroll;
                    return true;
            }
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    public bool PreFilterMessage(ref Message m)
    {
        if (m.Msg != WmMouseWheel || IsDisposed || !Visible || scrollBar.MaxScroll <= 0)
            return false;

        var form = FindForm();
        if (form is null || !form.Visible || Form.ActiveForm != form)
            return false;

        var cursorScreen = Cursor.Position;
        var clientPt = PointToClient(cursorScreen);
        if (!ClientRectangle.Contains(clientPt))
            return false;

        // No robar la rueda si el puntero está sobre un DataGridView o un SigerScrollFlowPanel interno.
        var target = FromHandle(m.HWnd);
        while (target is not null && !ReferenceEquals(target, this))
        {
            if (target is DataGridView or SigerScrollFlowPanel or SigerScrollPanel or ListBox or ComboBox)
                return false;
            target = target.Parent;
        }

        var delta = (short)((long)m.WParam >> 16);
        var step = ThemeMetrics.Scale(72, DeviceDpi);
        scrollBar.ScrollBy(-(delta / 120) * step);
        return true;
    }

}
