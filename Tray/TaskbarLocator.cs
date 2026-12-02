namespace ClaudeBarWin.Tray;

/// <summary>Onde desenhar: a barra principal e a borda esquerda livre ao lado da bandeja.</summary>
/// <param name="Neighbors">Widgets de outros apps desenhados na barra ao lado (ex.: as baterias).</param>
internal sealed record TaskbarSpot(Rectangle Bar, int AnchorLeft, int Dpi, bool AtTop, bool Hidden,
    IReadOnlyList<IntPtr> Neighbors);

/// <summary>
/// Acha a barra de tarefas principal e o ponto à esquerda da bandeja (seta "^"). Se outros
/// widgets em camadas já estiverem ali (ex.: as baterias do status_bateria), encosta à esquerda
/// deles para não sobrepor. Barra vertical ou não encontrada ⇒ null (o app usa o ícone nativo).
/// </summary>
internal static class TaskbarLocator
{
    /// <summary>Até quantos px à esquerda da bandeja procurar widgets vizinhos.</summary>
    private const int NeighborScan = 400;

    private static readonly uint OwnPid = (uint)Environment.ProcessId;

    public static TaskbarSpot? Find(IntPtr self)
    {
        var tray = Native.FindWindow("Shell_TrayWnd", null);
        if (tray == IntPtr.Zero || !Native.GetWindowRect(tray, out var barRect)) return null;
        var notify = Native.FindWindowEx(tray, IntPtr.Zero, "TrayNotifyWnd", null);
        if (notify == IntPtr.Zero || !Native.GetWindowRect(notify, out var notifyRect)) return null;

        var bar = barRect.ToRectangle();
        if (bar.Height > bar.Width) return null; // barra vertical: fora do escopo

        var screen = Screen.FromHandle(tray).Bounds;
        var visible = Rectangle.Intersect(bar, screen);
        bool hidden = !Native.IsWindowVisible(tray) || visible.Height < bar.Height / 2 || IsFullScreenInFront(screen);

        int anchor = notifyRect.Left;
        int scanFrom = notifyRect.Left - NeighborScan;
        var neighbors = new List<IntPtr>();
        Native.EnumWindows((h, _) =>
        {
            if (h == self || !Native.IsWindowVisible(h)) return true;
            Native.GetWindowThreadProcessId(h, out uint pid);
            if (pid == OwnPid) return true; // tooltip e afins do próprio app
            long ex = Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE).ToInt64();
            if ((ex & Native.WS_EX_LAYERED) == 0 || (ex & Native.WS_EX_TOOLWINDOW) == 0) return true;
            if (!Native.GetWindowRect(h, out var r)) return true;
            var rc = r.ToRectangle();
            bool onBar = rc.Top >= bar.Top - 2 && rc.Bottom <= bar.Bottom + 2 && rc.Width < NeighborScan;
            if (onBar && rc.Right <= notifyRect.Left + 2 && rc.Right >= scanFrom)
            {
                anchor = Math.Min(anchor, rc.Left);
                neighbors.Add(h);
            }
            return true;
        }, IntPtr.Zero);

        int dpi = (int)Native.GetDpiForWindow(tray);
        bool atTop = bar.Top + bar.Height / 2 < screen.Top + screen.Height / 2;
        return new TaskbarSpot(bar, anchor, dpi, atTop, hidden, neighbors);
    }

    /// <summary>App em tela cheia na frente (vídeo, jogo, apresentação) no monitor da barra.</summary>
    private static bool IsFullScreenInFront(Rectangle screen)
    {
        var fg = Native.GetForegroundWindow();
        if (fg == IntPtr.Zero || !Native.GetWindowRect(fg, out var r)) return false;
        // Iniciar, pesquisa, bandeja expandida e afins ocupam a tela toda mas não são "tela cheia".
        var cls = Native.ClassName(fg);
        if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd"
            or "XamlExplorerHostIslandWindow" or "Windows.UI.Core.CoreWindow" or "TopLevelWindowForOverflowXamlIsland")
            return false;
        var rc = r.ToRectangle();
        return rc.Left <= screen.Left && rc.Top <= screen.Top && rc.Right >= screen.Right && rc.Bottom >= screen.Bottom;
    }
}
