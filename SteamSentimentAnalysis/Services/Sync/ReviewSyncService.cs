using Microsoft.Extensions.Options;
using SteamSentimentAnalysis.Entities;
using SteamSentimentAnalysis.Helpers;
using SteamSentimentAnalysis.Repositories;
using SteamSentimentAnalysis.Services.Analysis;
using SteamSentimentAnalysis.Services.Interfaces;
using SteamSentimentAnalysis.Services.Models;
using SteamSentimentAnalysis.Services.Steam;

namespace SteamSentimentAnalysis.Services.Sync;

/// <summary>
/// Flujo completo de una sincronización:
///   1. Obtener reseñas de Steam página a página (cursor) con reintentos.
///   2. Validar y normalizar cada reseña.
///   3. Descartar duplicados (dentro de la ejecución y contra la base de datos).
///   4. Analizar relevancia y sentimiento solo de las reseñas nuevas o editadas.
///   5. Guardar con upsert por id de Steam (índice único → nunca hay duplicados).
///   6. Actualizar los metadatos y el estado de sincronización del juego.
///
/// Estrategia de paginación (orden "Recent", de la más nueva a la más antigua):
///   • Histórico (backfill): avanza desde el cursor guardado hasta el final o el límite por
///     sincronización; el cursor se persiste tras cada página para reanudar más tarde.
///   • Incremental: en las siguientes ejecuciones se recorre desde la más reciente y se
///     detiene en la primera página sin reseñas nuevas, evitando peticiones innecesarias.
/// </summary>
public class ReviewSyncService(
  SteamReviewsClient steam,
  ICommentRepository comments,
  IGameRepository games,
  IGameService gameService,
  ReviewAnalyzer analyzer,
  ModelAnalysisService models,
  IOptions<SteamReviewsSettings> options,
  ILogger<ReviewSyncService> logger)
{
  private const string FirstCursor = "*";
  private const int ReanalysisBatch = 500;

  private readonly SteamReviewsSettings _settings = options.Value;

  public async Task SyncAsync(string gameId, SyncProgress progress, CancellationToken ct)
  {
    var game = await games.GetAsync(gameId) ?? new GameInfo { Id = gameId };

    try
    {
      await RunAsync(game, progress, ct);
    }
    catch (OperationCanceledException)
    {
      // Pausa solicitada por el usuario (o parada del servidor). Los cursores ya están en
      // el documento del juego, así que la próxima sincronización continúa desde aquí.
      game.LastSyncStatus = SyncStatuses.Paused;
      game.LastSyncError = null;
      game.LastSyncAt = DateTime.UtcNow;
      game.StoredReviews = (int)await comments.CountByGameIdAsync(gameId);
      await games.SaveAsync(game);
      progress.MarkPaused(game.StoredReviews);
      logger.LogInformation("Juego {GameId}: sincronización pausada con {Stored} reseñas almacenadas",
        gameId, game.StoredReviews);
      throw;
    }
    catch (Exception ex)
    {
      game.LastSyncStatus = SyncStatuses.Failed;
      game.LastSyncError = ex.Message;
      game.LastSyncAt = DateTime.UtcNow;
      game.StoredReviews = (int)await comments.CountByGameIdAsync(gameId);
      await games.SaveAsync(game);
      throw;
    }
  }

  private async Task RunAsync(GameInfo game, SyncProgress progress, CancellationToken ct)
  {
    var gameId = game.Id;

    progress.SetPhase("Obteniendo datos del juego");
    await RefreshMetadataAsync(game);

    // Si cambió el idioma configurado, el histórico debe recorrerse de nuevo.
    if (!string.Equals(game.Language, _settings.Language, StringComparison.OrdinalIgnoreCase))
    {
      game.Language = _settings.Language;
      game.BackfillCursor = null;
      game.BackfillCompleted = false;
      game.GapCursor = null;
    }

    // Los documentos del esquema anterior (scraping, sin id de Steam ni fecha) se
    // reemplazan por los obtenidos de la API para no duplicar reseñas.
    var legacy = await comments.DeleteLegacyAsync(gameId);
    if (legacy > 0)
      logger.LogInformation("Juego {GameId}: eliminados {Count} comentarios del esquema anterior", gameId, legacy);

    progress.SetTotals(null, await comments.CountByGameIdAsync(gameId));

    var run = new RunState(Math.Max(_settings.MaxReviewsPerSync, _settings.PageSize));
    var hasHistory = game.BackfillCursor is not null || game.BackfillCompleted;

    if (hasHistory)
    {
      // 1. Completar un hueco pendiente de una sincronización incremental anterior.
      if (game.GapCursor is not null)
      {
        progress.SetPhase("Completando reseñas pendientes");
        var gap = await TraverseAsync(game, game.GapCursor, PassMode.Incremental, run, progress, ct);
        game.GapCursor = gap.Caught ? null : gap.NextCursor;
        await games.SaveAsync(game);
      }

      // 2. Reseñas nuevas desde la última sincronización.
      if (game.GapCursor is null && !run.BudgetExhausted)
      {
        progress.SetPhase("Buscando reseñas nuevas");
        var head = await TraverseAsync(game, FirstCursor, PassMode.Incremental, run, progress, ct);
        game.GapCursor = head.Caught ? null : head.NextCursor;
        await games.SaveAsync(game);
      }
    }

    // 3. Histórico: continuar hacia reseñas más antiguas.
    if (!game.BackfillCompleted && !run.BudgetExhausted)
    {
      progress.SetPhase("Descargando histórico de reseñas");
      await TraverseAsync(game, game.BackfillCursor ?? FirstCursor, PassMode.Backfill, run, progress, ct);
    }

    if (run.BudgetExhausted) progress.MarkLimit();
    if (game.BackfillCompleted) progress.MarkEnd();

    // 4. Re-analizar reseñas almacenadas con una versión anterior del algoritmo.
    progress.SetPhase("Actualizando análisis");
    await ReanalyzeOutdatedAsync(game, progress, ct);

    // 5. Modelos del cuaderno: léxico y Transformer para las reseñas que aún no los tienen,
    //    y entrenamiento de TF-IDF + regresión logística con las reseñas del juego.
    if (models.Enabled)
    {
      progress.SetPhase("Analizando con los 3 modelos");
      await models.AnalyzePendingAsync(game, run.Models, progress, ct);
      progress.SetPhase("Entrenando TF-IDF + regresión logística");
      await models.TrainTfIdfAsync(game, progress.Inserted + progress.Updated > 0, run.Models, progress, ct);
    }

    var stored = await comments.CountByGameIdAsync(gameId);
    game.StoredReviews = (int)stored;
    game.LastSyncAt = DateTime.UtcNow;
    game.LastSyncStatus = SyncStatuses.Completed;
    game.LastSyncError = null;
    await games.SaveAsync(game);

    progress.Complete(stored);
    logger.LogInformation(
      "Juego {GameId}: sincronización completada. Páginas={Pages} nuevas={Inserted} actualizadas={Updated} almacenadas={Stored}/{Total}",
      gameId, progress.PagesFetched, progress.Inserted, progress.Updated, stored, game.SteamTotalReviews);
  }

  private enum PassMode { Backfill, Incremental }

  private sealed class RunState(int budget)
  {
    public int Remaining { get; set; } = budget;
    public HashSet<string> SeenIds { get; } = [];
    public bool BudgetExhausted => Remaining <= 0;
    public ModelAnalysisService.RunState Models { get; } = new();
  }

  /// <returns>
  /// Caught: en modo incremental, se alcanzó una página sin reseñas nuevas (ya almacenadas)
  /// o el final. NextCursor: cursor para continuar si se detuvo por el límite.
  /// </returns>
  private async Task<(bool Caught, string? NextCursor)> TraverseAsync(
    GameInfo game, string startCursor, PassMode mode, RunState run, SyncProgress progress,
    CancellationToken ct)
  {
    var cursor = startCursor;
    var seenCursors = new HashSet<string>();

    while (true)
    {
      ct.ThrowIfCancellationRequested();
      seenCursors.Add(cursor);

      var page = await steam.GetPageAsync(game.Id, cursor, _ => progress.AddRetry(), ct);

      if (cursor == FirstCursor && page.QuerySummary?.TotalReviews is { } total)
      {
        game.SteamTotalReviews = total;
        game.SteamTotalPositive = page.QuerySummary.TotalPositive ?? game.SteamTotalPositive;
        game.SteamTotalNegative = page.QuerySummary.TotalNegative ?? game.SteamTotalNegative;
        game.SteamReviewScoreDesc = page.QuerySummary.ReviewScoreDesc ?? game.SteamReviewScoreDesc;
        progress.SetTotals(total, progress.StoredTotal);
      }

      if (page.Reviews.Count == 0)
        return MarkEnd();

      var inserted = await ProcessPageAsync(game, page.Reviews, run, progress, ct);
      var next = page.Cursor;

      // Steam no indica explícitamente el final: se detecta por página vacía o cursor repetido.
      var ended = string.IsNullOrEmpty(next) || seenCursors.Contains(next);

      if (mode == PassMode.Backfill)
      {
        game.BackfillCursor = ended ? game.BackfillCursor : next;
        if (ended) return MarkEnd();
        await games.SaveAsync(game); // punto de reanudación
      }
      else
      {
        if (inserted == 0) return (true, null); // ya estaba todo almacenado a partir de aquí
        if (ended) return (true, null);

        // Punto de reanudación: si la sincronización se pausa o se interrumpe antes de
        // alcanzar las reseñas ya almacenadas, la siguiente completa el hueco desde aquí.
        game.GapCursor = next;
        await games.SaveAsync(game);
      }

      if (run.BudgetExhausted)
        return (false, next);

      cursor = next!;
      await Task.Delay(_settings.DelayBetweenRequestsMs, ct);
    }

    (bool, string?) MarkEnd()
    {
      if (mode == PassMode.Backfill)
        game.BackfillCompleted = true;
      return (true, null);
    }
  }

  /// <summary>Normaliza, deduplica, analiza y guarda una página. Devuelve las inserciones.</summary>
  private async Task<int> ProcessPageAsync(
    GameInfo game, List<SteamReview> reviews, RunState run, SyncProgress progress,
    CancellationToken ct)
  {
    var valid = reviews
      .Where(r => !string.IsNullOrWhiteSpace(r.RecommendationId))
      .Where(r => run.SeenIds.Add(r.RecommendationId)) // duplicados entre páginas
      .ToList();

    run.Remaining -= reviews.Count;

    var states = await comments.GetStatesAsync(valid.Select(r => r.RecommendationId).ToList());
    var toSave = new List<Comment>(valid.Count);
    var unchanged = 0;

    foreach (var review in valid)
    {
      // Si se pausa a mitad de página no se guarda nada de ella ni avanza el cursor:
      // al reanudar se vuelve a pedir la página completa.
      ct.ThrowIfCancellationRequested();
      var updatedAt = FromUnix(review.TimestampUpdated);
      var exists = states.TryGetValue(review.RecommendationId, out var state);

      if (exists && state.UpdatedAt == updatedAt && state.AnalysisVersion == ReviewAnalyzer.CurrentVersion)
      {
        unchanged++;
        continue;
      }

      var entity = ToEntity(game, review);
      entity.InsertedAt = exists ? state.InsertedAt : DateTime.UtcNow;
      ReviewAnalyzer.Apply(entity,
        analyzer.Analyze(entity.AuthorContent ?? entity.Content, entity.VotedUp));
      toSave.Add(entity);
    }

    await models.AttachAsync(toSave, run.Models, progress, ct);
    var (inserted, updated) = await comments.UpsertManyAsync(toSave);
    progress.AddPage(reviews.Count, inserted, updated, unchanged + (toSave.Count - inserted - updated));
    return inserted;
  }

  private async Task ReanalyzeOutdatedAsync(GameInfo game, SyncProgress progress, CancellationToken ct)
  {
    while (true)
    {
      ct.ThrowIfCancellationRequested();
      var outdated = await comments.GetOutdatedAnalysisAsync(game.Id, ReviewAnalyzer.CurrentVersion, ReanalysisBatch);
      if (outdated.Count == 0) return;

      var done = new List<Comment>(outdated.Count);
      foreach (var c in outdated)
      {
        if (ct.IsCancellationRequested) break;
        c.GameTitle = string.IsNullOrEmpty(game.Title) ? c.GameTitle : game.Title;
        ReviewAnalyzer.Apply(c, analyzer.Analyze(c.AuthorContent ?? c.Content, c.VotedUp));
        done.Add(c);
      }

      await comments.UpsertManyAsync(done);
      progress.AddReanalyzed(done.Count);
    }
  }

  private async Task RefreshMetadataAsync(GameInfo game)
  {
    // Los metadatos se refrescan como mucho una vez al día.
    if (!string.IsNullOrEmpty(game.Title) && game.LastSyncAt > DateTime.UtcNow.AddDays(-1))
      return;

    try
    {
      var detail = await gameService.GetGameDetail(game.Id);
      game.Title = detail.Title;
      game.Description = detail.Description;
      game.Developer = detail.Developer;
      game.Category = detail.Category;
      game.ImageUrl = detail.ImageUrl;
      game.ReleaseDate = detail.Date;
    }
    catch (Exception ex)
    {
      if (string.IsNullOrEmpty(game.Title))
        throw new InvalidOperationException(
          $"No se encontró el juego {game.Id} en Steam: {ex.Message}", ex);

      logger.LogWarning(ex, "No se pudieron refrescar los metadatos del juego {GameId}", game.Id);
    }
  }

  private static Comment ToEntity(GameInfo game, SteamReview review)
  {
    var text = TextNormalizer.Normalize(review.Review);
    var minutesAtReview = review.Author?.PlaytimeAtReview ?? review.Author?.PlaytimeForever ?? 0;

    return new Comment
    {
      Id = review.RecommendationId,
      SteamReviewId = review.RecommendationId,
      GameId = game.Id,
      GameTitle = game.Title,
      Content = text.Display,
      AuthorContent = text.HasQuotes ? text.AuthorText : null,
      Language = review.Language,
      Date = FromUnix(review.TimestampCreated),
      UpdatedAt = FromUnix(review.TimestampUpdated),
      HoursGameplay = Math.Round(minutesAtReview / 60.0, 1),
      HoursTotal = Math.Round((review.Author?.PlaytimeForever ?? 0) / 60.0, 1),
      VotedUp = review.VotedUp,
      VotesUp = review.VotesUp,
      // Steam devuelve a veces valores desbordados (uint32) en votes_funny.
      VotesFunny = (int)Math.Clamp(review.VotesFunny, 0, 1_000_000),
      WeightedVoteScore = review.WeightedVoteScore,
      CommentCount = review.CommentCount,
      SteamPurchase = review.SteamPurchase,
      ReceivedForFree = review.ReceivedForFree,
      WrittenDuringEarlyAccess = review.WrittenDuringEarlyAccess
    };
  }

  private static DateTime FromUnix(long seconds) =>
    DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime;
}
