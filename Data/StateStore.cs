using System.Text.Json;
using System.Text.Json.Serialization;
using ClaudeBarWin.Infra;

namespace ClaudeBarWin.Data;

/// <summary>O que sobrevive a um reinício do app.</summary>
public sealed class AppState
{
    /// <summary>Última leitura boa, para não começar com a bandeja vazia.</summary>
    public UsageSnapshot? LastSnapshot { get; set; }

    /// <summary>Até quando não chamar a API depois de um 429. Persistido para que reiniciar não fure a pausa.</summary>
    public DateTimeOffset? CooldownUntil { get; set; }

    /// <summary>Janelas (por <see cref="AlertTracker"/>) que já avisaram e esperam baixar para rearmar.</summary>
    public List<string> AlertsFired { get; set; } = new();
}

/// <summary>Estado em <c>%APPDATA%\ClaudeBarWin\state.json</c>. Arquivo ausente ou corrompido = estado vazio.</summary>
public sealed class StateStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly string _path;

    public StateStore(string? path = null)
        => _path = path ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "ClaudeBarWin", "state.json");

    public AppState Load()
    {
        try
        {
            if (!File.Exists(_path)) return new AppState();
            return JsonSerializer.Deserialize<AppState>(File.ReadAllText(_path), Options) ?? new AppState();
        }
        catch
        {
            return new AppState();
        }
    }

    public void Save(AppState state)
    {
        try
        {
            AtomicFile.WriteAllText(_path, JsonSerializer.Serialize(state, Options));
        }
        catch
        {
            // Sem disco gravável o app continua funcionando; só perde o estado no próximo início.
        }
    }
}
