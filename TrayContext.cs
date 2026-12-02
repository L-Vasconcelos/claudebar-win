using ClaudeBarWin.Data;
using ClaudeBarWin.Infra;
using ClaudeBarWin.Tray;
using Microsoft.Win32;

namespace ClaudeBarWin;

/// <summary>
/// Liga tudo: lê o uso a cada 5 min, desenha os anéis ao lado da bandeja, abre o painel no
/// clique e o menu no botão direito. Se a barra de tarefas não puder ser usada (vertical, não
/// encontrada), cai para um ícone comum da bandeja com os mesmos anéis.
/// </summary>
internal sealed class TrayContext : ApplicationContext
{
    private readonly UsageService _service;
    private readonly TaskbarStrip _strip = new();
    private readonly UsageFlyout _flyout = new();
    private readonly ContextMenuStrip _menu = new();
    private readonly ToolStripMenuItem _startupItem;
    private readonly ToolTip _tooltip = new() { InitialDelay = 300, ShowAlways = true };
    private readonly NotifyIcon _notify = new();
    private readonly System.Windows.Forms.Timer _pollTimer = new();
    private readonly System.Windows.Forms.Timer _placeTimer = new() { Interval = 250 };
    private readonly System.Windows.Forms.Timer _tickTimer = new() { Interval = 30_000 };
    private readonly System.Windows.Forms.Timer _balloonHide = new() { Interval = 12_000 };
    private readonly System.Windows.Forms.Timer _raiseAgain = new() { Interval = 15 };
    private int _raisesLeft;
    private readonly Native.WinEventProc _onForeground;
    private readonly IntPtr _foregroundHook;

    private Palette _palette = Palette.FromSystem();
    private TaskbarSpot? _spot;
    private Rectangle _stripBounds;
    private bool _stripShown;
    private bool _fallbackMode;
    private bool _refreshing;
    private string _tooltipText = "";
    private Icon? _notifyIcon;

    public TrayContext()
    {
        _service = new UsageService(new ClaudeAccount(), new UsageApiClient(), new DesktopUsageReader(), new StateStore());

        _menu.Items.Add("Atualizar agora", null, (_, _) => _ = RefreshAsync());
        _startupItem = new ToolStripMenuItem("Iniciar com o Windows", null, (_, _) =>
        {
            StartupManager.Toggle();
            _startupItem!.Checked = StartupManager.IsEnabled();
        });
        _menu.Items.Add(_startupItem);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add("Sair", null, (_, _) => ExitThread());
        _menu.Opening += (_, _) => _startupItem.Checked = StartupManager.IsEnabled();
        MenuTheme.Apply(_menu, _palette);

        _strip.Size = new Size(1, 1);
        _strip.MouseUp += OnStripMouseUp;
        _flyout.RefreshRequested += (_, _) => _ = RefreshAsync();

        _notify.Text = "ClaudeBar";
        _notify.ContextMenuStrip = _menu;
        _notify.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ToggleFlyout(); };
        _balloonHide.Tick += (_, _) => { _balloonHide.Stop(); if (!_fallbackMode) _notify.Visible = false; };

        _pollTimer.Interval = (int)Limits.PollInterval.TotalMilliseconds;
        _pollTimer.Tick += (_, _) => _ = RefreshAsync();
        _placeTimer.Tick += (_, _) => Place();
        _tickTimer.Tick += (_, _) => Render();
        _raiseAgain.Tick += (_, _) =>
        {
            if (--_raisesLeft <= 0) _raiseAgain.Stop();
            RaiseOverTaskbar();
        };

        // Quando a barra de tarefas ganha o foco (um clique nela, nos anéis ou nas baterias) ela
        // passa por cima de tudo que está desenhado nela, às vezes alguns ms depois do aviso.
        // Voltar na hora e de novo a cada ~15 ms por um instante, e não no próximo ciclo de
        // 250 ms, é o que evita a piscada.
        _onForeground = (_, _, _, _, _, _, _) =>
        {
            RaiseOverTaskbar();
            _raisesLeft = 6;
            _raiseAgain.Stop();
            _raiseAgain.Start();
        };
        _foregroundHook = Native.SetWinEventHook(Native.EVENT_SYSTEM_FOREGROUND, Native.EVENT_SYSTEM_FOREGROUND,
            IntPtr.Zero, _onForeground, 0, 0, Native.WINEVENT_OUTOFCONTEXT);

        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;

        Render();
        Place();
        _pollTimer.Start();
        _placeTimer.Start();
        _tickTimer.Start();
        _ = RefreshAsync();
    }

    // ---------- dados ----------

    private async Task RefreshAsync()
    {
        if (_refreshing) return;
        _refreshing = true;
        _flyout.SetStatus(_service.Current, refreshing: true);
        try
        {
            await _service.RefreshAsync();
            foreach (var alert in _service.PendingAlerts) ShowAlert(alert);
        }
        catch
        {
            // RefreshAsync já trata as falhas conhecidas; nada aqui pode derrubar a bandeja.
        }
        finally
        {
            _refreshing = false;
            Render();
        }
    }

    // ---------- desenho e posição ----------

    private void Render()
    {
        var st = _service.Current;
        var now = DateTimeOffset.Now;
        _tooltipText = UsageFormat.Tooltip(st, now);
        _flyout.SetStatus(st, _refreshing);

        if (_fallbackMode)
        {
            var old = _notifyIcon;
            _notifyIcon = RingRenderer.RenderIcon(SystemInformation.SmallIconSize.Width, st.Snapshot, st.Stale, _palette);
            _notify.Icon = _notifyIcon;
            _notify.Text = _tooltipText.Length > 127 ? _tooltipText[..127] : _tooltipText;
            old?.Dispose();
            return;
        }

        if (_spot is null) return;
        _tooltip.SetToolTip(_strip, _tooltipText);
        float f = Dpi.FactorFor(_spot.Dpi);
        using var bmp = RingRenderer.RenderSlot(f, st.Snapshot, st.Stale, _palette);
        _strip.Present(bmp, _stripBounds.Location);
    }

    /// <summary>Roda a cada 250 ms: segue a bandeja, some em tela cheia e se mantém por cima.</summary>
    private void Place()
    {
        var spot = TaskbarLocator.Find(_strip.IsHandleCreated ? _strip.Handle : IntPtr.Zero);
        if (spot is null)
        {
            EnterFallback();
            return;
        }
        if (_fallbackMode) LeaveFallback();

        if (spot.Hidden)
        {
            if (_stripShown) { _strip.Hide(); _stripShown = false; }
            _spot = spot;
            return;
        }

        float f = Dpi.FactorFor(spot.Dpi);
        int size = Dpi.Scale(RingRenderer.SlotSize, f);
        var bounds = new Rectangle(
            spot.AnchorLeft - size - Dpi.Scale(2, f),
            spot.Bar.Top + (spot.Bar.Height - size) / 2,
            size, size);

        bool changed = bounds != _stripBounds || _spot?.Dpi != spot.Dpi;
        _spot = spot;
        _stripBounds = bounds;

        if (!_stripShown)
        {
            _strip.Show();
            _stripShown = true;
            changed = true;
        }
        if (changed) Render();
        // Com o menu aberto não briga pela ordem das janelas (ele abre colado aos anéis).
        if (!_menu.Visible) _strip.KeepOnTop();
    }

    /// <summary>
    /// Põe os anéis e os widgets vizinhos (as baterias) de volta acima da barra de tarefas.
    /// Os vizinhos fazem o mesmo sozinhos, mas só no próximo ciclo deles; até lá ficariam escondidos.
    /// </summary>
    private void RaiseOverTaskbar()
    {
        if (_fallbackMode || _spot is not { Hidden: false } spot) return;
        foreach (var h in spot.Neighbors)
            if (Native.IsWindowVisible(h))
                Native.SetWindowPos(h, Native.HWND_TOPMOST, 0, 0, 0, 0,
                    Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        if (_stripShown && !_menu.Visible) _strip.KeepOnTop();
    }

    private void EnterFallback()
    {
        if (_fallbackMode) return;
        _fallbackMode = true;
        if (_stripShown) { _strip.Hide(); _stripShown = false; }
        _spot = null;
        _notify.Visible = true;
        Render();
    }

    private void LeaveFallback()
    {
        _fallbackMode = false;
        _notify.Visible = false;
    }

    // ---------- interação ----------

    private void OnStripMouseUp(object? sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            ToggleFlyout();
        }
        else if (e.Button == MouseButtons.Right)
        {
            _flyout.HidePanel();
            Native.SetForegroundWindow(_strip.Handle);
            _menu.Show(Cursor.Position);
        }
    }

    private void ToggleFlyout()
    {
        if (_flyout.Visible)
        {
            _flyout.HidePanel();
            return;
        }
        if (_flyout.JustClosed) return;

        _flyout.SetStatus(_service.Current, _refreshing);
        if (_spot is { } spot && !_fallbackMode)
        {
            _flyout.ShowAt(spot.Bar, _stripBounds.Right, spot.AtTop, spot.Dpi, _palette);
        }
        else
        {
            // Modo ícone nativo: abre perto do cursor, do lado da barra.
            var screen = Screen.FromPoint(Cursor.Position);
            var work = screen.WorkingArea;
            bool barAtTop = work.Top > screen.Bounds.Top;
            var bar = barAtTop
                ? Rectangle.FromLTRB(screen.Bounds.Left, screen.Bounds.Top, screen.Bounds.Right, work.Top)
                : Rectangle.FromLTRB(screen.Bounds.Left, work.Bottom, screen.Bounds.Right, screen.Bounds.Bottom);
            int dpi = (int)Native.GetDpiForWindow(_flyout.Handle);
            _flyout.ShowAt(bar, Cursor.Position.X + Dpi.Scale(8, Dpi.FactorFor(dpi)), barAtTop, dpi, _palette);
        }
    }

    private void ShowAlert(UsageAlert alert)
    {
        var st = _service.Current;
        if (!_fallbackMode)
        {
            var old = _notifyIcon;
            _notifyIcon = RingRenderer.RenderIcon(SystemInformation.SmallIconSize.Width, st.Snapshot, st.Stale, _palette);
            _notify.Icon = _notifyIcon;
            old?.Dispose();
            _notify.Visible = true;
            _balloonHide.Stop();
            _balloonHide.Start();
        }
        _notify.ShowBalloonTip(8000, alert.Title, alert.Body, ToolTipIcon.None);
    }

    private void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category is not (UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.VisualStyle))
            return;
        var p = Palette.FromSystem();
        if (p == _palette) return;
        _palette = p;
        MenuTheme.Apply(_menu, _palette);
        Render();
    }

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        // Volta do sono: a leitura de antes de dormir provavelmente está velha.
        if (e.Mode == PowerModes.Resume) _ = RefreshAsync();
    }

    protected override void ExitThreadCore()
    {
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        if (_foregroundHook != IntPtr.Zero) Native.UnhookWinEvent(_foregroundHook);
        _raiseAgain.Stop();
        _pollTimer.Stop();
        _placeTimer.Stop();
        _tickTimer.Stop();
        _notify.Visible = false;
        base.ExitThreadCore();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _pollTimer.Dispose();
            _placeTimer.Dispose();
            _tickTimer.Dispose();
            _balloonHide.Dispose();
            _raiseAgain.Dispose();
            _notify.Dispose();
            _notifyIcon?.Dispose();
            _tooltip.Dispose();
            _menu.Dispose();
            _flyout.Dispose();
            _strip.Dispose();
        }
        base.Dispose(disposing);
    }
}
