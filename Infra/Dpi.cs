namespace ClaudeBarWin.Infra;

/// <summary>
/// Escala px de projeto (pensados a 96 DPI) para o DPI do monitor. Todo tamanho na interface passa
/// por <see cref="Scale(int, float)"/>: a 100% é identidade exata; a 150% um traço de 3 px vira 5.
/// Arredonda o meio pixel para cima (AwayFromZero), como o próprio Windows.
/// </summary>
public static class Dpi
{
    public const float BaseDpi = 96f;

    /// <summary>Fator para um DPI (96→1.0, 120→1.25, 144→1.5). DPI inválido ⇒ 1.0.</summary>
    public static float FactorFor(int dpi) => dpi <= 0 ? 1f : dpi / BaseDpi;

    public static int Scale(int px, float factor) =>
        (int)Math.Round(px * (double)factor, MidpointRounding.AwayFromZero);

    public static float ScaleF(float px, float factor) => px * factor;
}
