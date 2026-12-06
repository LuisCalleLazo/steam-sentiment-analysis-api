using SteamSentimentAnalysis.DTOs;
using SteamSentimentAnalysis.Entities;
using SteamSentimentAnalysis.Repositories;
using SteamSentimentAnalysis.Services.Interfaces;
using SteamSentimentAnalysis.Services.Sync;

namespace SteamSentimentAnalysis.Services;

/// <summary>
/// Consulta de comentarios almacenados y control de la sincronización con Steam.
/// La extracción en sí la realiza <see cref="ReviewSyncService"/> en segundo plano, porque
/// recorrer miles de reseñas y analizarlas no cabe en el tiempo de una petición HTTP.
/// </summary>
public class CommentService(
  ICommentRepository commentRepository,
  IGameRepository gameRepository,
  ReviewSyncCoordinator coordinator) : ICommentService
{
  public async Task<PagedResultDto<CommentDto>> GetCommentsByGameId(CommentQuery query)
  {
    var game = await gameRepository.GetAsync(query.GameId);
    // Solo se encola automáticamente si nunca se ha sincronizado (ni pausado) este juego.
    if (game?.LastSyncAt is null && coordinator.Get(query.GameId) is null)
      coordinator.Enqueue(query.GameId);

    var (items, total) = await commentRepository.SearchAsync(query);
    var size = Math.Clamp(query.PageSize, 1, 100);

    return new PagedResultDto<CommentDto>
    {
      Items = items.Select(ToDto).ToList(),
      Page = Math.Max(query.Page, 1),
      PageSize = size,
      Total = total,
      TotalPages = (int)Math.Ceiling(total / (double)size)
    };
  }

  public async Task<CommentHighlightsDto> GetHighlights(
    string gameId, DateTime? startDate, DateTime? endDate, int limit)
  {
    limit = Math.Clamp(limit, 1, 20);
    var positive = commentRepository.GetMostHelpfulAsync(gameId, SentimentLabels.Positive, limit, startDate, endDate);
    var negative = commentRepository.GetMostHelpfulAsync(gameId, SentimentLabels.Negative, limit, startDate, endDate);
    var neutral = commentRepository.GetMostHelpfulAsync(gameId, SentimentLabels.Neutral, limit, startDate, endDate);
    await Task.WhenAll(positive, negative, neutral);

    return new CommentHighlightsDto
    {
      Positive = positive.Result.Select(ToDto).ToList(),
      Negative = negative.Result.Select(ToDto).ToList(),
      Neutral = neutral.Result.Select(ToDto).ToList()
    };
  }

  public Task<SyncStatusDto> StartSync(string gameId)
  {
    coordinator.Enqueue(gameId);
    return GetSyncStatus(gameId);
  }

  public Task<SyncStatusDto> PauseSync(string gameId)
  {
    coordinator.Pause(gameId);
    return GetSyncStatus(gameId);
  }

  public async Task<SyncStatusDto> GetSyncStatus(string gameId)
  {
    var game = await gameRepository.GetAsync(gameId);
    var progress = coordinator.Get(gameId);
    var stored = progress?.IsActive == true
      ? progress.StoredTotal
      : await commentRepository.CountByGameIdAsync(gameId);
    var available = progress?.TotalAvailable ?? (game?.SteamTotalReviews > 0 ? game.SteamTotalReviews : null);

    return new SyncStatusDto
    {
      GameId = gameId,
      GameTitle = game?.Title ?? string.Empty,
      Status = progress?.Status ?? (string.IsNullOrEmpty(game?.LastSyncStatus)
        ? SyncStatuses.Idle
        : game.LastSyncStatus),
      Phase = progress?.Phase ?? string.Empty,
      IsActive = progress?.IsActive ?? false,
      PauseRequested = progress?.PauseRequested ?? false,
      PagesFetched = progress?.PagesFetched ?? 0,
      ReviewsFetched = progress?.ReviewsFetched ?? 0,
      Inserted = progress?.Inserted ?? 0,
      Updated = progress?.Updated ?? 0,
      Unchanged = progress?.Unchanged ?? 0,
      Reanalyzed = progress?.Reanalyzed ?? 0,
      Retries = progress?.Retries ?? 0,
      ModelsAnalyzed = progress?.ModelsAnalyzed ?? 0,
      ModelsWarning = progress?.ModelsWarning,
      TotalAvailable = available,
      StoredTotal = stored,
      Pending = available.HasValue ? Math.Max(0, available.Value - stored) : null,
      HistoryCompleted = game?.BackfillCompleted ?? false,
      LimitReached = progress?.LimitReached ?? false,
      StartedAt = progress?.StartedAt,
      FinishedAt = progress?.FinishedAt,
      LastSyncAt = game?.LastSyncAt,
      Error = progress?.Error ?? game?.LastSyncError
    };
  }

  public static CommentDto ToDto(Comment c) => new()
  {
    Id = c.Id,
    Comment = c.Content,
    HoursGameplay = c.HoursGameplay,
    Sentiment = c.Sentiment switch
    {
      SentimentLabels.Positive => 1,
      SentimentLabels.Negative => -1,
      _ => 0
    },
    SentimentLabel = c.Sentiment,
    SentimentScore = c.SentimentScore,
    Confidence = c.Confidence,
    IsRelevant = c.IsRelevant,
    RelevanceReason = c.RelevanceReason,
    ToneConflict = c.ToneConflict,
    SarcasmSuspected = c.SarcasmSuspected,
    VotedUp = c.VotedUp,
    VotesUp = c.VotesUp,
    VotesFunny = c.VotesFunny,
    Language = c.Language,
    Date = c.Date,
    Models = c.Models is null
      ? null
      : new CommentModelsDto
      {
        Lexicon = ToDto(c.Models.Lexicon),
        TfIdf = ToDto(c.Models.TfIdf),
        Transformer = ToDto(c.Models.Transformer)
      }
  };

  private static CommentModelPredictionDto? ToDto(ModelPrediction? p) =>
    p is null ? null : new CommentModelPredictionDto
    {
      Label = p.Label,
      PositiveScore = p.PositiveScore,
      Confidence = p.Confidence
    };
}
