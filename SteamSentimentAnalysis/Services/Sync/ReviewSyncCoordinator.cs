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
  /// ese mismo trabajo en lugar de crear uno nuevo. Si se está pausando, se reanudará
  /// automáticamente en cuanto termine de pausarse.
  /// </summary>
  public SyncProgress Enqueue(string gameId)
  {
    lock (_gate)
    {
      if (_jobs.TryGetValue(gameId, out var existing) && existing.IsActive)
      {
        if (existing.PauseRequested)
          existing.RequestResumeAfterPause();
        return existing;
      }

      var progress = new SyncProgress(gameId);
      _jobs[gameId] = progress;
      _queue.Writer.TryWrite(gameId);
      return progress;
    }
  }

  /// <summary>
  /// Pausa la sincronización de un juego. Si está en cola se retira de la cola; si se está
  /// ejecutando, se detiene de forma segura tras la reseña en curso. Lo ya almacenado se
  /// conserva y la siguiente sincronización continúa desde el mismo punto.
  /// </summary>
  public SyncProgress? Pause(string gameId)
  {
    lock (_gate)
    {
      if (!_jobs.TryGetValue(gameId, out var job) || !job.IsActive)
        return job;
      job.RequestPause();
      return job;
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
  private readonly CancellationTokenSource _pause = new();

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

  /// <summary>Reseñas analizadas con los tres modelos del cuaderno en esta sincronización.</summary>
  public int ModelsAnalyzed { get; private set; }

  /// <summary>Aviso si el servicio de modelos no estuvo disponible.</summary>
  public string? ModelsWarning { get; private set; }
  public int? TotalAvailable { get; private set; }
  public long StoredTotal { get; private set; }
  public bool ReachedEnd { get; private set; }
  public bool LimitReached { get; private set; }
  public DateTime QueuedAt { get; } = DateTime.UtcNow;
  public DateTime? StartedAt { get; private set; }
  public DateTime? FinishedAt { get; private set; }
  public string? Error { get; private set; }

  /// <summary>El usuario pidió pausar y la sincronización se está deteniendo.</summary>
  public bool PauseRequested { get; private set; }

  /// <summary>Se pidió reanudar mientras se pausaba: el worker la vuelve a encolar.</summary>
  public bool ResumeAfterPause { get; private set; }

  /// <summary>Se cancela cuando el usuario pausa la sincronización.</summary>
  public CancellationToken PauseToken => _pause.Token;

  public bool IsActive => Status is SyncStatuses.Queued or SyncStatuses.Running;

  public void RequestPause()
  {
    lock (_gate)
    {
      if (Status == SyncStatuses.Queued)
      {
        // Todavía no empezó: se marca como pausada y el worker la omitirá.
        Status = SyncStatuses.Paused;
        Phase = "En pausa";
        FinishedAt = DateTime.UtcNow;
        return;
      }

      if (Status != SyncStatuses.Running || PauseRequested) return;
      PauseRequested = true;
      ResumeAfterPause = false;
      Phase = "Pausando…";
    }
    _pause.Cancel();
  }

  public void RequestResumeAfterPause() => Set(() => ResumeAfterPause = true);

  public void MarkPaused(long stored) => Set(() =>
  {
    Status = SyncStatuses.Paused;
    Phase = "En pausa";
    StoredTotal = stored;
    FinishedAt = DateTime.UtcNow;
  });

  public void Start() => Set(() =>
  {
    Status = SyncStatuses.Running;
    StartedAt = DateTime.UtcNow;
  });

  public void SetPhase(string phase) => Set(() =>
  {
    if (!PauseRequested) Phase = phase;
  });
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
  public void AddModelsAnalyzed(int count) => Set(() => ModelsAnalyzed += count);
  public void SetModelsWarning(string message) => Set(() => ModelsWarning = message);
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
  public const string Paused = "Paused";
}
