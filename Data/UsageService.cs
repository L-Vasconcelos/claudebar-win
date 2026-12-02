namespace ClaudeBarWin.Data;

/// <summary>
/// Junta as fontes numa leitura só. Ordem: API (se há token válido e não estamos em pausa por
/// 429) e, se ela não trouxe dado novo, o histórico do Claude Desktop, mas só quando ele for mais
/// recente que o que já temos. Nunca grava credenciais nem dispara o Claude Code.
/// </summary>
public sealed class UsageService
{
    private readonly ClaudeAccount _account;
    private readonly IUsageApi _api;
    private readonly DesktopUsageReader _desktop;
    private readonly StateStore _store;
    private readonly Func<DateTimeOffset> _clock;
    private readonly AppState _state;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public AlertTracker Alerts { get; }

    public UsageService(
        ClaudeAccount account, IUsageApi api, DesktopUsageReader desktop, StateStore store,
        Func<DateTimeOffset>? clock = null)
    {
        _account = account;
        _api = api;
        _desktop = desktop;
        _store = store;
        _clock = clock ?? (() => DateTimeOffset.Now);
        _state = store.Load();
        Alerts = new AlertTracker(_state.AlertsFired);
        Current = BuildStatus(FetchProblem.None, _account.ReadCredentials()?.PlanLabel);
    }

    /// <summary>Último status calculado (já vem preenchido com o cache ao iniciar).</summary>
    public UsageStatus Current { get; private set; }

    /// <summary>Avisos gerados pela última atualização (vazio na maioria das vezes).</summary>
    public IReadOnlyList<UsageAlert> PendingAlerts { get; private set; } = Array.Empty<UsageAlert>();

    public async Task<UsageStatus> RefreshAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            PendingAlerts = Array.Empty<UsageAlert>();
            var now = _clock();
            var creds = _account.ReadCredentials();
            var problem = await ReadApiAsync(creds, now, ct).ConfigureAwait(false);

            if (problem != FetchProblem.None)
            {
                var local = _desktop.Read(_account.ReadOrganizationUuid(), now);
                if (local is not null && (_state.LastSnapshot is null || local.At > _state.LastSnapshot.At))
                    Accept(local, now);
            }

            _state.AlertsFired = Alerts.Fired.ToList();
            _store.Save(_state);
            Current = BuildStatus(problem, creds?.PlanLabel);
            return Current;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<FetchProblem> ReadApiAsync(ClaudeCredentials? creds, DateTimeOffset now, CancellationToken ct)
    {
        if (_state.CooldownUntil is { } until && now < until) return FetchProblem.RateLimited;
        _state.CooldownUntil = null;

        if (creds is null) return FetchProblem.NoCredentials;
        // Token vencido: nem chama a API (seria um 401 certo). Quem renova é o Claude Code.
        if (creds.IsExpired(now)) return FetchProblem.TokenExpired;

        var result = await _api.FetchAsync(creds.AccessToken, ct).ConfigureAwait(false);
        switch (result.Problem)
        {
            case FetchProblem.None when result.Snapshot is not null:
                Accept(result.Snapshot, now);
                return FetchProblem.None;
            case FetchProblem.RateLimited:
                var wait = result.RetryAfter is { } ra && ra > Limits.MinCooldown ? ra : Limits.MinCooldown;
                _state.CooldownUntil = now + wait;
                return FetchProblem.RateLimited;
            case FetchProblem.None:
                return FetchProblem.Network;
            default:
                return result.Problem;
        }
    }

    private void Accept(UsageSnapshot snap, DateTimeOffset now)
    {
        _state.LastSnapshot = snap;
        PendingAlerts = now - snap.At < Limits.StaleAfter ? Alerts.Check(snap, now) : Array.Empty<UsageAlert>();
    }

    private UsageStatus BuildStatus(FetchProblem problem, string? plan)
    {
        var now = _clock();
        var snap = _state.LastSnapshot;
        bool stale = snap is null || now - snap.At > Limits.StaleAfter;
        DateTimeOffset? retry = problem == FetchProblem.RateLimited ? _state.CooldownUntil : null;
        return new UsageStatus(snap, problem, retry, stale, plan);
    }
}
