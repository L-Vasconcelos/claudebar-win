using System.Drawing.Imaging;
using ClaudeBarWin.Data;
using ClaudeBarWin.Infra;
using ClaudeBarWin.Tray;

namespace ClaudeBarWin;

internal static class Program
{
    /// <summary>Mesmo nome que o instalador (AppMutex) usa para fechar o app antes de atualizar.</summary>
    private const string MutexName = "ClaudeBarWin_SingleInstance";

    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();

        int i = Array.IndexOf(args, "--preview");
        if (i >= 0)
        {
            RenderPreview(i + 1 < args.Length ? args[i + 1] : Environment.CurrentDirectory);
            return;
        }

        using var mutex = new Mutex(initiallyOwned: true, MutexName, out bool createdNew);
        if (!createdNew) return;

        using var ctx = new TrayContext();
        Application.Run(ctx);
    }

    /// <summary>
    /// Gera PNGs dos anéis (4 estados, 100% e 150%, barra escura e clara) e do painel em 3
    /// situações, para conferir o visual sem abrir o app: <c>ClaudeBarWin --preview pasta</c>.
    /// </summary>
    private static void RenderPreview(string dir)
    {
        Directory.CreateDirectory(dir);
        var now = DateTimeOffset.Now;
        UsageSnapshot Api(double five, double seven, double opus, double sonnet, TimeSpan age) => new(
            new UsageWindow(five, now.AddHours(2).AddMinutes(13)),
            new UsageWindow(seven, now.AddDays(3).AddHours(5)),
            new UsageWindow(opus, now.AddDays(3).AddHours(5)),
            new UsageWindow(sonnet, now.AddDays(3).AddHours(5)),
            UsageSource.Api, now - age);

        var states = new (string Name, UsageSnapshot? Snap, bool Stale)[]
        {
            ("normal", Api(42, 18, 9, 12, TimeSpan.FromMinutes(3)), false),
            ("atencao", Api(78, 55, 30, 40, TimeSpan.FromMinutes(3)), false),
            ("critico", Api(96, 81, 50, 60, TimeSpan.FromMinutes(3)), false),
            ("desatualizado", Api(42, 18, 9, 12, TimeSpan.FromHours(2)), true),
            ("vazio", null, true),
        };

        foreach (var (pal, palName) in new[] { (Palette.Dark, "escuro"), (Palette.LightTheme, "claro") })
        foreach (var dpi in new[] { 96, 144 })
        {
            float f = Dpi.FactorFor(dpi);
            int slot = Dpi.Scale(RingRenderer.SlotSize, f);
            int gap = Dpi.Scale(16, f);
            using var strip = new Bitmap(states.Length * (slot + gap) + gap, slot + 2 * gap);
            using (var g = Graphics.FromImage(strip))
            {
                g.Clear(pal.Light ? ColorTranslator.FromHtml("#F3F3F3") : ColorTranslator.FromHtml("#1C1C1C"));
                for (int k = 0; k < states.Length; k++)
                {
                    using var ring = RingRenderer.RenderSlot(f, states[k].Snap, states[k].Stale, pal);
                    g.DrawImage(ring, gap + k * (slot + gap), gap);
                }
            }
            strip.Save(Path.Combine(dir, $"aneis-{palName}-{dpi}dpi.png"), ImageFormat.Png);
        }

        var desktop = new UsageSnapshot(
            new UsageWindow(78, now.AddHours(1).AddMinutes(40), true),
            new UsageWindow(55, now.AddDays(3), true),
            null, null, UsageSource.Desktop, now.AddMinutes(-12));
        var flyouts = new (string Name, UsageStatus Status)[]
        {
            ("normal", new UsageStatus(states[0].Snap, FetchProblem.None, null, false, "Max 5×")),
            ("token-expirado", new UsageStatus(desktop, FetchProblem.TokenExpired, null, false, "Max 5×")),
            ("pausa-429", new UsageStatus(states[3].Snap, FetchProblem.RateLimited, now.AddMinutes(25), true, "Max 5×")),
            ("sem-login", new UsageStatus(null, FetchProblem.NoCredentials, null, true, null)),
        };
        foreach (var (pal, palName) in new[] { (Palette.Dark, "escuro"), (Palette.LightTheme, "claro") })
        foreach (var (name, status) in flyouts)
        {
            using var bmp = UsageFlyout.RenderPreview(status, pal, 96);
            bmp.Save(Path.Combine(dir, $"painel-{name}-{palName}.png"), ImageFormat.Png);
        }

        using var icon = RingRenderer.RenderIcon(32, states[1].Snap, false, Palette.Dark);
        using var iconBmp = icon.ToBitmap();
        iconBmp.Save(Path.Combine(dir, "icone-nativo-32.png"), ImageFormat.Png);

        File.WriteAllText(Path.Combine(dir, "tooltips.txt"),
            string.Join("\n\n", flyouts.Select(x => $"[{x.Name}]\n{UsageFormat.Tooltip(x.Status, now)}")));
    }
}
