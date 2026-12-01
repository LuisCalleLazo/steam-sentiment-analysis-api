using System.Threading.Channels;

namespace SteamSentimentAnalysis.Services.Sync;

/// <summary>
/// Cola de sincronizaciones (singleton). Garantiza que un mismo juego no se sincronice
/// dos veces a la vez y expone el progreso de cada trabajo en memoria.
/// </summary>
public class ReviewSyncCoordinator
{
  private readonly Channel<string> _queue = Channel.CreateUnbounded<string>();
  private readonly Dictionary<string, SyncProgress> _jobs = new();
  private readonly object _gate = new();

  internal ChannelReader<string> Reader => _queue.Reader;

  /// <summary>
  /// Encola la sincronización de un juego. Si ya está en cola o en ejecución devuelve
  /// ese mismo trabajo en lugar de crear uno nuevo.
  /// </summary>
  public SyncProgress Enqueue(string gameId)
  {
    lock (_gate)
    {
      if (_jobs.TryGetValue(gameId, out var existing) && existing.IsActive)
        return existing;

      var progress = new SyncProgress(gameId);
      _jobs[gameId] = progress;
      _queue.Writer.TryWrite(gameId);
      return progress;
    }
  }

  public SyncProgress? Get(string gameId)
  {
    lock (_gate)
      return _jobs.GetValueOrDefault(gameId);
  }

  public bool IsActive(string gameId) => Get(gameId)?.IsActive == true;
}

/// <summary>Progreso de una sincronización (actualizado por el worker).</summary>
public class SyncProgress(string gameId)
{
  private readonly object _gate = new();

  public string GameId { get; } = gameId;
  public string Status { get; private set; } = SyncStatuses.Queued;
  public string Phase { get; private set; } = "En cola";
  public int PagesFetched { get; private set; }
  public int ReviewsFetched { get; private set; }
  public int Inserted { get; private set; }
  public int Updated { get; private set; }
  public int Unchanged { get; private set; }
  public int Reanalyzed { get; private set; }
  public int Retries { get; private set; }
  public int? TotalAvailable { get; private set; }
  public long StoredTotal { get; private set; }
  public bool ReachedEnd { get; private set; }
  public bool LimitReached { get; private set; }
  public DateTime QueuedAt { get; } = DateTime.UtcNow;
  public DateTime? StartedAt { get; private set; }
  public DateTime? FinishedAt { get; private set; }
  public string? Error { get; private set; }

  public bool IsActive => Status is SyncStatuses.Queued or SyncStatuses.Running;

  public void Start() => Set(() =>
  {
    Status = SyncStatuses.Running;
    StartedAt = DateTime.UtcNow;
  });

  public void SetPhase(string phase) => Set(() => Phase = phase);
  public void SetTotals(int? available, long stored) => Set(() =>
  {
    if (available.HasValue) TotalAvailable = available;
    StoredTotal = stored;
  });

  public void AddPage(int fetched, int inserted, int updated, int unchanged) => Set(() =>
  {
    PagesFetched++;
    ReviewsFetched += fetched;
    Inserted += inserted;
    Updated += updated;
    Unchanged += unchanged;
    StoredTotal += inserted;
  });

  public void AddReanalyzed(int count) => Set(() => Reanalyzed += count);
  public void AddRetry() => Set(() => Retries++);
  public void MarkEnd() => Set(() => ReachedEnd = true);
  public void MarkLimit() => Set(() => LimitReached = true);

  public void Complete(long stored) => Set(() =>
  {
    Status = SyncStatuses.Completed;
    Phase = "Completado";
    StoredTotal = stored;
    FinishedAt = DateTime.UtcNow;
  });

  public void Fail(string error) => Set(() =>
  {
    Status = SyncStatuses.Failed;
    Phase = "Error";
    Error = error;
    FinishedAt = DateTime.UtcNow;
  });

  private void Set(Action action)
  {
    lock (_gate) action();
  }
}

public static class SyncStatuses
{
  public const string Idle = "Idle";
  public const string Queued = "Queued";
  public const string Running = "Running";
  public const string Completed = "Completed";
  public const string Failed = "Failed";
}
