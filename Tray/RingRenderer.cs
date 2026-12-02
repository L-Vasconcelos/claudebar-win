using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using ClaudeBarWin.Data;
using ClaudeBarWin.Infra;

namespace ClaudeBarWin.Tray;

/// <summary>
/// Desenha os dois anéis: o de dentro é a sessão de 5h, o de fora a semana de 7d. Geometria do
/// mockup em px de projeto: anel de fora com raio 10, de dentro com raio 5, traço 3, ponta
/// arredondada, começando no topo e girando no sentido horário.
/// </summary>
public static class RingRenderer
{
    /// <summary>Lado do quadrado ocupado na barra de tarefas (px de projeto).</summary>
    public const int SlotSize = 32;

    internal const float OuterRadius = 10f;
    internal const float InnerRadius = 5f;
    internal const float Stroke = 3f;

    /// <summary>Ângulo do arco para um %: 0 some, qualquer valor positivo vira pelo menos um ponto.</summary>
    internal static float Sweep(double pct)
    {
        if (pct <= 0) return 0;
        return (float)Math.Clamp(360 * pct / 100, 1, 360);
    }

    public static void Draw(Graphics g, PointF center, float factor, UsageSnapshot? snap, bool stale, Palette p)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        DrawRing(g, center, OuterRadius * factor, Stroke * factor, snap?.SevenDay, stale, p);
        DrawRing(g, center, InnerRadius * factor, Stroke * factor, snap?.FiveHour, stale, p);
    }

    private static void DrawRing(Graphics g, PointF c, float r, float stroke, UsageWindow? w, bool stale, Palette p)
    {
        var rect = new RectangleF(c.X - r, c.Y - r, 2 * r, 2 * r);
        using (var track = new Pen(p.RingTrack, stroke))
            g.DrawEllipse(track, rect);

        if (w is null) return;
        float sweep = Sweep(w.Pct);
        if (sweep <= 0) return;

        using var pen = new Pen(p.ForPct(w.Pct, stale), stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        if (sweep >= 360) g.DrawEllipse(pen, rect);
        else g.DrawArc(pen, rect, -90, sweep);
    }

    /// <summary>
    /// Bitmap da janela sobre a barra. O fundo tem alfa 1: invisível, mas ainda recebe mouse
    /// (pixel com alfa 0 numa janela em camadas deixa o clique passar).
    /// </summary>
    public static Bitmap RenderSlot(float factor, UsageSnapshot? snap, bool stale, Palette p)
    {
        int size = Dpi.Scale(SlotSize, factor);
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.Clear(Color.FromArgb(1, 0, 0, 0));
        Draw(g, new PointF(size / 2f, size / 2f), factor, snap, stale, p);
        return bmp;
    }

    /// <summary>Ícone quadrado (bandeja ou aviso). O anel de fora ocupa o ícone inteiro.</summary>
    public static Icon RenderIcon(int sizePx, UsageSnapshot? snap, bool stale, Palette p)
    {
        using var bmp = new Bitmap(sizePx, sizePx, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            float factor = sizePx / (2 * (OuterRadius + Stroke / 2) + 1);
            Draw(g, new PointF(sizePx / 2f, sizePx / 2f), factor, snap, stale, p);
        }
        IntPtr h = bmp.GetHicon();
        try
        {
            using var tmp = Icon.FromHandle(h);
            return (Icon)tmp.Clone();
        }
        finally
        {
            DestroyIcon(h);
        }
    }

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);
}
