using System.Drawing.Drawing2D;
using System.Drawing.Text;
using ClaudeBarWin.Data;
using ClaudeBarWin.Infra;

namespace ClaudeBarWin.Tray;

/// <summary>
/// Painel que abre no clique: 5h e 7d com reset, Opus/Sonnet, fonte e hora da leitura, e botão
/// de atualizar. Tudo desenhado à mão no estilo dos flyouts do Windows 11; medidas em px de
/// projeto passadas por <see cref="Dpi.Scale"/>.
/// <para>
/// Abre <b>sem roubar o foco</b>, como os flyouts do Windows. Ativar uma janela faz a barra de
/// tarefas se reorganizar, e os widgets desenhados sobre ela (os anéis e as baterias do
/// status_bateria) piscam até se reafirmarem por cima. Sem foco não existe "perdeu o foco",
/// então um timer leve, ligado só enquanto o painel está aberto, fecha ao clicar fora, apertar
/// Esc ou trocar de janela.
/// </para>
/// </summary>
internal sealed class UsageFlyout : Form
{
    private const int DesignWidth = 340;
    private const int Pad = 16;
    private const int Gap = 14;

    private UsageStatus _status = new(null, FetchProblem.None, null, true, null);
    private Palette _palette = Palette.Dark;
    private float _f = 1f;
    private bool _refreshing;
    private bool _hoverRefresh;
    private bool _opensUp;
    private Rectangle _refreshRect;
    private DateTime _hiddenAtUtc = DateTime.MinValue;
    private IntPtr _foregroundAtOpen;
    private readonly System.Windows.Forms.Timer _watch = new() { Interval = 50 };

    public event EventHandler? RefreshRequested;

    public UsageFlyout()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        DoubleBuffered = true;
        Text = "Uso do Claude";
        AccessibleName = "Uso do Claude";
        _watch.Tick += (_, _) => CheckDismiss();
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW;
            return cp;
        }
    }

    /// <summary>Fechou há menos de 400 ms: o clique que o fechou não deve reabri-lo.</summary>
    public bool JustClosed => (DateTime.UtcNow - _hiddenAtUtc).TotalMilliseconds < 400;

    public void SetStatus(UsageStatus status, bool refreshing)
    {
        _status = status;
        _refreshing = refreshing;
        if (Visible)
        {
            ApplyHeight();
            Invalidate();
        }
    }

    /// <summary>Abre ancorado à barra: abaixo dela se estiver no topo, acima se estiver embaixo.</summary>
    public void ShowAt(Rectangle bar, int anchorRight, bool barAtTop, int dpi, Palette palette)
    {
        _palette = palette;
        _f = Dpi.FactorFor(dpi);
        _opensUp = !barAtTop;
        BackColor = palette.Background;

        int w = S(DesignWidth);
        int h = MeasureHeight();
        var work = Screen.FromRectangle(bar).WorkingArea;
        int margin = S(8);
        int x = Math.Clamp(anchorRight - w, work.Left + margin, work.Right - w - margin);
        int y = barAtTop ? bar.Bottom + margin : bar.Top - h - margin;
        Bounds = new Rectangle(x, y, w, h);

        _foregroundAtOpen = Native.GetForegroundWindow();
        ResetInputState();
        Show();
        ApplyChrome();
        Invalidate();
        _watch.Start();
    }

    /// <summary>Fecha ao clicar fora, apertar Esc ou trocar de janela (Alt+Tab, Win…).</summary>
    private void CheckDismiss()
    {
        if (!Visible) { _watch.Stop(); return; }
        // Avalia as três teclas sempre (sem curto-circuito) para zerar o "apertado desde a última consulta" de todas.
        bool left = PressedSinceLastCheck(Native.VK_LBUTTON);
        bool right = PressedSinceLastCheck(Native.VK_RBUTTON);
        bool middle = PressedSinceLastCheck(Native.VK_MBUTTON);
        // O Windows dá o foco à barra de tarefas no próprio clique nos anéis: isso não fecha o painel.
        var fg = Native.GetForegroundWindow();
        if (((left || right || middle) && !Bounds.Contains(Cursor.Position))
            || PressedSinceLastCheck(Native.VK_ESCAPE)
            || (fg != _foregroundAtOpen && !Native.IsTaskbar(fg)))
            HidePanel();
    }

    /// <summary>
    /// Tecla/botão apertado agora ou desde a última consulta: pega cliques e toques mais curtos
    /// que o intervalo do timer.
    /// </summary>
    private static bool PressedSinceLastCheck(int vk) => (Native.GetAsyncKeyState(vk) & 0x8001) != 0;

    /// <summary>Zera o "apertado desde a última consulta", para o clique que abriu o painel não contar.</summary>
    private static void ResetInputState()
    {
        foreach (var vk in new[] { Native.VK_LBUTTON, Native.VK_RBUTTON, Native.VK_MBUTTON, Native.VK_ESCAPE })
            Native.GetAsyncKeyState(vk);
    }

    private void ApplyChrome()
    {
        int round = Native.DWMWCP_ROUND;
        Native.DwmSetWindowAttribute(Handle, Native.DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));
        int border = ColorTranslator.ToWin32(_palette.Border);
        Native.DwmSetWindowAttribute(Handle, Native.DWMWA_BORDER_COLOR, ref border, sizeof(int));
    }

    private void ApplyHeight()
    {
        int h = MeasureHeight();
        if (h == Height) return;
        // Mantém a borda colada à barra: se o painel abre para cima, cresce para cima.
        Bounds = _opensUp
            ? new Rectangle(Left, Bottom - h, Width, h)
            : new Rectangle(Left, Top, Width, h);
    }

    public void HidePanel()
    {
        _watch.Stop();
        if (!Visible) return;
        _hiddenAtUtc = DateTime.UtcNow;
        Hide();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _watch.Dispose();
        base.Dispose(disposing);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        bool hover = _refreshRect.Contains(e.Location);
        if (hover == _hoverRefresh) return;
        _hoverRefresh = hover;
        Cursor = hover ? Cursors.Hand : Cursors.Default;
        Invalidate(_refreshRect);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (!_hoverRefresh) return;
        _hoverRefresh = false;
        Invalidate(_refreshRect);
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button == MouseButtons.Left && _refreshRect.Contains(e.Location) && !_refreshing)
            RefreshRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Desenha o painel num bitmap, sem abrir janela (modo <c>--preview</c>).</summary>
    internal static Bitmap RenderPreview(UsageStatus status, Palette palette, int dpi)
    {
        using var f = new UsageFlyout { _status = status, _palette = palette, _f = Dpi.FactorFor(dpi) };
        int w = f.S(DesignWidth), h = f.MeasureHeight();
        // 24 bpp: o texto GDI (ClearType) zera o alfa dos pixels num bitmap ARGB.
        var bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
        using var g = Graphics.FromImage(bmp);
        g.Clear(palette.Background);
        f.Render(g, measureOnly: false);
        return bmp;
    }

    // ---------- layout e desenho ----------

    private int S(int px) => Dpi.Scale(px, _f);

    private Font F(float px, FontStyle style = FontStyle.Regular) =>
        new(FontFamilyName, Dpi.ScaleF(px, _f), style, GraphicsUnit.Pixel);

    private static readonly string FontFamilyName =
        FontFamily.Families.Any(f => f.Name == "Segoe UI Variable Text") ? "Segoe UI Variable Text" : "Segoe UI";

    private int MeasureHeight()
    {
        using var bmp = new Bitmap(1, 1);
        using var g = Graphics.FromImage(bmp);
        return Render(g, measureOnly: true);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(_palette.Background);
        Render(e.Graphics, measureOnly: false);
    }

    /// <summary>Desenha (ou só mede) o painel inteiro e devolve a altura usada.</summary>
    private int Render(Graphics g, bool measureOnly)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        var now = DateTimeOffset.Now;
        var p = _palette;
        var snap = _status.Snapshot;
        bool stale = _status.Stale;
        int left = S(Pad), right = S(DesignWidth - Pad), width = right - left;
        int y = S(Pad);

        using var title = F(14, FontStyle.Bold);
        using var body = F(13);
        using var pctFont = F(15, FontStyle.Bold);
        using var small = F(12);
        using var smallBold = F(12, FontStyle.Bold);
        using var chipFont = F(11);

        // Cabeçalho: título + plano
        if (!measureOnly)
        {
            Label(g, "Uso do Claude", title, p.Text, left, y, S(20));
            if (_status.PlanLabel is { } plan)
            {
                var sz = TextRenderer.MeasureText(g, plan, chipFont, Size.Empty, TextFormatFlags.NoPadding);
                var chip = new Rectangle(right - sz.Width - S(16), y, sz.Width + S(16), S(20));
                FillRound(g, chip, S(10), p.ChipBack);
                TextRenderer.DrawText(g, plan, chipFont, chip, p.Text,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }
        y += S(20) + S(Gap);

        // Aviso (token expirado, 429, sem leitura…)
        if (UsageFormat.Banner(_status, now) is { } banner)
        {
            bool info = snap is not null && !stale;
            int textLeft = left + S(12) + S(16) + S(10);
            int textWidth = right - S(12) - textLeft;
            var bodySize = TextRenderer.MeasureText(g, banner.Text, small, new Size(textWidth, int.MaxValue),
                TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
            int h = S(10) + S(16) + S(2) + bodySize.Height + S(10);
            if (!measureOnly)
            {
                var box = new Rectangle(left, y, width, h);
                FillRound(g, box, S(6), info ? p.InfoBack : p.NeutralBack);
                DrawInfoIcon(g, new Rectangle(left + S(12), y + S(11), S(16), S(16)), info ? p.InfoIcon : p.NeutralIcon);
                Label(g, banner.Title, smallBold, p.Text, textLeft, y + S(10), S(16));
                TextRenderer.DrawText(g, banner.Text, small,
                    new Rectangle(textLeft, y + S(10) + S(16) + S(2), textWidth, bodySize.Height), p.SubText,
                    TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
            }
            y += h + S(Gap);
        }

        // Janelas 5h e 7d
        y = WindowRow(g, measureOnly, "Sessão (5h)", snap?.FiveHour, snap is null, stale, now, left, right, y, body, pctFont, small);
        y += S(Gap);
        y = WindowRow(g, measureOnly, "Semana (7d)", snap?.SevenDay, snap is null, stale, now, left, right, y, body, pctFont, small);
        y += S(Gap);

        if (!measureOnly) FillRect(g, new Rectangle(left, y, width, Math.Max(1, S(1))), p.Divider);
        y += Math.Max(1, S(1)) + S(Gap);

        // Por modelo. A API só manda Opus/Sonnet quando o plano tem limite separado; sem eles a seção some.
        bool hasModels = snap is { Opus: not null } || snap is { Sonnet: not null };
        if (snap is { Source: UsageSource.Api } && !hasModels)
        {
            // nada a mostrar
        }
        else if (hasModels)
        {
            if (!measureOnly) Label(g, "Por modelo (semana)", small, p.SubText, left, y, S(16));
            y += S(16) + S(8);
            int colGap = S(16);
            int colW = (width - colGap) / 2;
            if (!measureOnly)
            {
                ModelCell(g, "Opus", snap!.Opus, stale, left, y, colW, small, smallBold);
                ModelCell(g, "Sonnet", snap.Sonnet, stale, left + colW + colGap, y, colW, small, smallBold);
            }
            y += S(16) + S(5) + S(3);
            y = Divider(g, measureOnly, left, width, y + S(Gap));
        }
        else
        {
            if (!measureOnly) Label(g, "Por modelo (semana)", small, p.SubText, left, y, S(16));
            y += S(16) + S(8);
            string msg = snap is null ? "Sem leitura ainda." : "Opus e Sonnet não vêm nesta fonte.";
            if (!measureOnly) Label(g, msg, small, p.Muted, left, y, S(16));
            y += S(16);
            y = Divider(g, measureOnly, left, width, y + S(Gap));
        }

        // Rodapé: fonte + hora + botão atualizar
        int btn = S(32);
        _refreshRect = new Rectangle(right - btn, y, btn, btn);
        if (!measureOnly)
        {
            string source = snap is null ? "Sem fonte disponível" : UsageFormat.SourceLabel(snap.Source);
            string when = _refreshing ? "Atualizando…"
                : snap is null ? "Aguardando a primeira leitura"
                : UsageFormat.UpdatedLine(snap, stale, now);
            Label(g, source, small, p.SubText, left, y, S(16));
            Label(g, when, small, p.Muted, left, y + S(16), S(16));
            FillRound(g, _refreshRect, S(4), _hoverRefresh ? p.ButtonHover : p.ButtonBack);
            DrawRefreshIcon(g, _refreshRect, _refreshing ? p.Muted : p.Text);
        }
        y += btn + S(Pad);
        return y;
    }

    private int WindowRow(Graphics g, bool measureOnly, string name, UsageWindow? w, bool noData, bool stale,
        DateTimeOffset now, int left, int right, int y, Font body, Font pctFont, Font small)
    {
        var p = _palette;
        if (!measureOnly)
        {
            Label(g, name, body, p.Text, left, y, S(20));
            string pct = w is null ? "—" : $"{UsageFormat.Pct(w.Pct)}%";
            var sz = TextRenderer.MeasureText(g, pct, pctFont, Size.Empty, TextFormatFlags.NoPadding);
            Label(g, pct, pctFont, stale ? p.SubText : p.Text, right - sz.Width, y, S(20));
        }
        y += S(20) + S(6);
        if (!measureOnly)
        {
            var track = new Rectangle(left, y, right - left, S(4));
            FillRound(g, track, S(2), p.BarTrack);
            if (w is { Pct: > 0 })
            {
                int fill = Math.Max(S(4), (int)Math.Round(track.Width * Math.Min(w.Pct, 100) / 100));
                FillRound(g, track with { Width = fill }, S(2), p.ForPct(w.Pct, stale));
            }
        }
        y += S(4) + S(6);
        if (!measureOnly)
        {
            string sub = w is not null ? UsageFormat.ResetLine(w, now)
                : noData ? "Sem leitura ainda" : "Não informado por esta fonte";
            Label(g, sub, small, p.SubText, left, y, S(16));
        }
        return y + S(16);
    }

    private void ModelCell(Graphics g, string name, UsageWindow? w, bool stale, int x, int y, int width, Font small, Font smallBold)
    {
        var p = _palette;
        Label(g, name, small, p.Text, x, y, S(16));
        string pct = w is null ? "—" : $"{UsageFormat.Pct(w.Pct)}%";
        var sz = TextRenderer.MeasureText(g, pct, smallBold, Size.Empty, TextFormatFlags.NoPadding);
        Label(g, pct, smallBold, p.Text, x + width - sz.Width, y, S(16));
        var track = new Rectangle(x, y + S(16) + S(5), width, S(3));
        FillRound(g, track, Math.Max(1, S(2)), p.BarTrack);
        if (w is { Pct: > 0 })
        {
            int fill = Math.Max(S(3), (int)Math.Round(width * Math.Min(w.Pct, 100) / 100));
            FillRound(g, track with { Width = fill }, Math.Max(1, S(2)), p.ForPct(w.Pct, stale));
        }
    }

    private static void Label(Graphics g, string s, Font font, Color color, int x, int y, int lineHeight) =>
        TextRenderer.DrawText(g, s, font, new Rectangle(x, y, 10_000, lineHeight), color,
            TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);

    /// <summary>Linha divisória em <paramref name="y"/>; devolve onde o próximo bloco começa.</summary>
    private int Divider(Graphics g, bool measureOnly, int left, int width, int y)
    {
        int thick = Math.Max(1, S(1));
        if (!measureOnly) FillRect(g, new Rectangle(left, y, width, thick), _palette.Divider);
        return y + thick + S(Gap);
    }

    private static void FillRect(Graphics g, Rectangle r, Color c)
    {
        using var b = new SolidBrush(c);
        g.FillRectangle(b, r);
    }

    private static void FillRound(Graphics g, Rectangle r, int radius, Color c)
    {
        if (r.Width <= 0 || r.Height <= 0) return;
        int d = Math.Min(2 * radius, Math.Min(r.Width, r.Height));
        using var path = new GraphicsPath();
        if (d <= 1)
        {
            path.AddRectangle(r);
        }
        else
        {
            path.AddArc(r.Left, r.Top, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
        }
        using var b = new SolidBrush(c);
        g.FillPath(b, path);
    }

    private void DrawInfoIcon(Graphics g, Rectangle r, Color c)
    {
        float k = r.Width / 16f;
        using var pen = new Pen(c, 1.3f * k);
        g.DrawEllipse(pen, r.X + 1.7f * k, r.Y + 1.7f * k, 12.6f * k, 12.6f * k);
        using var bold = new Pen(c, 1.5f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(bold, r.X + 8 * k, r.Y + 7.2f * k, r.X + 8 * k, r.Y + 11.2f * k);
        g.DrawLine(bold, r.X + 8 * k, r.Y + 4.9f * k, r.X + 8 * k, r.Y + 5f * k);
    }

    private void DrawRefreshIcon(Graphics g, Rectangle r, Color c)
    {
        float k = S(16) / 16f;
        float ox = r.X + (r.Width - S(16)) / 2f, oy = r.Y + (r.Height - S(16)) / 2f;
        using var pen = new Pen(c, 1.3f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        // Arco quase completo + seta no canto superior direito (mesmo desenho do mockup).
        g.DrawArc(pen, ox + 3 * k, oy + 3 * k, 10 * k, 10 * k, -45, 315 - 10);
        g.DrawLines(pen, new[]
        {
            new PointF(ox + 13 * k, oy + 2.5f * k),
            new PointF(ox + 13 * k, oy + 5.5f * k),
            new PointF(ox + 10 * k, oy + 5.5f * k)
        });
    }
}
