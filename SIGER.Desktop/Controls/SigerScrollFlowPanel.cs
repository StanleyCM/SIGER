using System.ComponentModel;
using SIGER.Desktop.DesignSystem;

namespace SIGER.Desktop.Controls;

/// <summary>
/// Contenedor responsive de tarjetas con desplazamiento vertical propio (SigerScrollBar)
/// sin barras clásicas de Windows ni artefactos gráficos de ScrollWindowEx al arrastrar.
/// Posiciona las tarjetas en cuadrícula 2D fluida, soporta rueda del ratón, arrastre y teclado,
/// y nunca recarga imágenes ni reconstruye controles al desplazarse.
/// </summary>
internal sealed class SigerScrollFlowPanel : Panel, IMessageFilter
{
    private const int WmMouseWheel = 0x020A;

    private readonly Panel viewport = new() { Dock = DockStyle.Fill, Margin = Padding.Empty };
    private readonly Panel contentHost = new() { Location = Point.Empty, Margin = Padding.Empty };
    private readonly SigerScrollBar scrollBar = new() { Dock = DockStyle.Right };

    private int minCardWidth = 220;
    private int maxCardWidth = 320;
    private int cardGap = 14;
    private int scrollOffset;
    private bool layoutSuspended;
    private bool isArranging;
    private bool filterInstalled;
    private bool cardLayoutDirty = true;
    private (Size Viewport, int Dpi) arrangedFor;

    internal SigerScrollFlowPanel()
    {
        SetStyle(
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
        DoubleBuffered = true;
        Dock = DockStyle.Fill;
        BackColor = ThemeColors.Canvas;
        Margin = Padding.Empty;
        Padding = new Padding(0, 0, 2, 0);
        TabStop = true;

        viewport.BackColor = ThemeColors.Canvas;
        contentHost.BackColor = ThemeColors.Canvas;
        scrollBar.TrackBackColor = ThemeColors.Canvas;

        viewport.Controls.Add(contentHost);
        Controls.Add(viewport);
        Controls.Add(scrollBar);

        scrollBar.ValueChanged += (_, _) => ApplyScrollOffset(scrollBar.Value);
        viewport.SizeChanged += (_, _) => ArrangeCards();
    }

    /// <summary>Colección exclusiva de tarjetas (aislada de la barra de desplazamiento).</summary>
    internal ControlCollection CardControls => contentHost.Controls;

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

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal int MinCardWidth
    {
        get => minCardWidth;
        set { minCardWidth = Math.Max(120, value); InvalidateCardLayout(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal int MaxCardWidth
    {
        get => maxCardWidth;
        set { maxCardWidth = Math.Max(minCardWidth, value); InvalidateCardLayout(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal int CardGap
    {
        get => cardGap;
        set { cardGap = Math.Max(4, value); InvalidateCardLayout(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal int ScrollOffset
    {
        get => scrollOffset;
        set => scrollBar.Value = value;
    }

    internal int MaxScroll => scrollBar.MaxScroll;

    internal void BeginUpdate()
    {
        layoutSuspended = true;
        contentHost.SuspendLayout();
    }

    internal void EndUpdate(bool resetScroll = false)
    {
        contentHost.ResumeLayout(false);
        layoutSuspended = false;
        InvalidateCardLayout();
        if (resetScroll) scrollBar.Value = 0;
    }

    internal int ComputeCardWidth()
    {
        var barReserve = ThemeMetrics.Scale(16, DeviceDpi);
        var available = Math.Max(60, ClientSize.Width - Padding.Horizontal - barReserve);
        var scaledMin = ThemeMetrics.Scale(minCardWidth, DeviceDpi);
        var scaledMax = ThemeMetrics.Scale(maxCardWidth, DeviceDpi);
        var scaledGap = ThemeMetrics.Scale(cardGap, DeviceDpi);

        var cols = Math.Max(1, (available + scaledGap) / (scaledMin + scaledGap));
        return Math.Clamp((available - scaledGap * (cols - 1)) / cols, Math.Min(scaledMin, available), scaledMax);
    }

    internal void InvalidateCardLayout()
    {
        cardLayoutDirty = true;
        ArrangeCards();
    }

    private void ArrangeCards() => ArrangeCards(allowSecondPass: true);

    private void ArrangeCards(bool allowSecondPass)
    {
        if (isArranging || layoutSuspended || IsDisposed || !Visible) return;

        var barW = ThemeMetrics.Scale(12, DeviceDpi);
        if (scrollBar.Width != barW) scrollBar.Width = barW;

        var viewW = viewport.ClientSize.Width;
        var viewH = viewport.ClientSize.Height;
        if (viewW <= 40) return;

        var geometry = (viewport.ClientSize, DeviceDpi);
        if (!cardLayoutDirty && arrangedFor == geometry) return;
        cardLayoutDirty = false;
        arrangedFor = geometry;
        isArranging = true;
        contentHost.SuspendLayout();
        try
        {
            var scaledMin = ThemeMetrics.Scale(minCardWidth, DeviceDpi);
            var scaledMax = ThemeMetrics.Scale(maxCardWidth, DeviceDpi);
            var scaledGap = ThemeMetrics.Scale(cardGap, DeviceDpi);
            var rightGutter = ThemeMetrics.Scale(6, DeviceDpi);
            var bottomPad = ThemeMetrics.Scale(12, DeviceDpi);

            var usableW = Math.Max(60, viewW - rightGutter);
            var cols = Math.Max(1, (usableW + scaledGap) / (scaledMin + scaledGap));
            var cardW = Math.Clamp((usableW - scaledGap * (cols - 1)) / cols, Math.Min(scaledMin, usableW), scaledMax);

            var visibleCards = new List<Control>(contentHost.Controls.Count);
            foreach (Control c in contentHost.Controls)
                if (c.Visible) visibleCards.Add(c);

            var y = 0;
            for (var rowStart = 0; rowStart < visibleCards.Count; rowStart += cols)
            {
                var rowMaxH = 0;
                var rowEnd = Math.Min(visibleCards.Count, rowStart + cols);
                for (var i = rowStart; i < rowEnd; i++)
                {
                    var card = visibleCards[i];
                    var col = i - rowStart;
                    var x = col * (cardW + scaledGap);

                    if (card.AutoSize)
                    {
                        card.MinimumSize = new Size(cardW, card.MinimumSize.Height);
                        card.MaximumSize = new Size(cardW, 0);
                        var pref = card.GetPreferredSize(new Size(cardW, 0));
                        var h = Math.Max(card.MinimumSize.Height, pref.Height);
                        card.Bounds = new Rectangle(x, y, cardW, h);
                        rowMaxH = Math.Max(rowMaxH, h);
                    }
                    else
                    {
                        var h = card.Height;
                        if (card.Left != x || card.Top != y || card.Width != cardW)
                            card.Bounds = new Rectangle(x, y, cardW, h);
                        rowMaxH = Math.Max(rowMaxH, h);
                    }
                }
                y += rowMaxH + scaledGap;
            }

            var contentH = visibleCards.Count > 0 ? Math.Max(0, y - scaledGap + bottomPad) : 0;
            var hostH = Math.Max(viewH, contentH);
            if (contentHost.Width != viewW || contentHost.Height != hostH)
                contentHost.Size = new Size(viewW, hostH);

            scrollBar.UpdateMetrics(contentH, viewH);
            ApplyScrollOffset(scrollBar.Value);
            ShimmerEngine.UpdateSurfaceVisibility();
        }
        finally
        {
            contentHost.ResumeLayout(true);
            isArranging = false;
        }
        // The first pass may change the vertical scrollbar and hence the final column widths.
        if (allowSecondPass && viewW != viewport.ClientSize.Width)
            ArrangeCards(allowSecondPass: false);
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        SyncWheelFilter();
        if (Visible) ArrangeCards();
    }

    private void ApplyScrollOffset(int offset)
    {
        var clamped = Math.Clamp(offset, 0, scrollBar.MaxScroll);
        scrollOffset = clamped;
        if (contentHost.Top != -clamped)
        {
            contentHost.Top = -clamped;
            viewport.Invalidate();
            if (!isArranging) ShimmerEngine.UpdateSurfaceVisibility();
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        SyncWheelFilter();
        InvalidateCardLayout();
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
            var smallStep = ThemeMetrics.Scale(72, DeviceDpi);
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

        var clientPt = PointToClient(Cursor.Position);
        if (!ClientRectangle.Contains(clientPt))
            return false;

        var delta = (short)((long)m.WParam >> 16);
        var step = ThemeMetrics.Scale(84, DeviceDpi);
        scrollBar.ScrollBy(-(delta / 120) * step);
        return true;
    }

}
