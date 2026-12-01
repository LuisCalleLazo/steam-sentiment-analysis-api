using System.Globalization;
using SteamSentimentAnalysis.DTOs;
using SteamSentimentAnalysis.Entities;
using SteamSentimentAnalysis.Repositories;
using SteamSentimentAnalysis.Services.Analysis;
using SteamSentimentAnalysis.Services.Interfaces;

namespace SteamSentimentAnalysis.Services;

public class SentimentService(
  ICommentRepository commentRepository,
  IGameRepository gameRepository,
  IGameStatisticsService statistics,
  ITextSentimentModel textModel) : ISentimentAnalysis
{
  // ────────────────────────────── Sentimiento de texto ──────────────────────────────
  public Task<bool> GetAnalysisSentimentByComment(string comment)
  {
    if (string.IsNullOrWhiteSpace(comment))
      return Task.FromResult(false);

    var normalized = TextNormalizer.Normalize(comment);
    return Task.FromResult(textModel.Analyze(normalized.AuthorText).Polarity > 0);
  }

  public async Task<bool> GetAnalysisSentimentByComment(List<string>? comments)
  {
    if (comments is null || comments.Count == 0)
      return false;

    var results = await Task.WhenAll(comments.Select(GetAnalysisSentimentByComment));
    return results.Count(r => r) >= results.Length / 2.0;
  }

  // ────────────────────────────── Histograma de horas ──────────────────────────────
  public async Task<HistogramResultDto> GetHistogramByGameId(
    string gameId, DateTime? startDate, DateTime? endDate)
  {
    var rows = await commentRepository.GetStatRowsAsync(gameId, startDate, endDate);

    if (rows.Count == 0)
      return new HistogramResultDto
      {
        Title = $"Histograma de horas jugadas - {gameId}",
        TotalCount = 0
      };

    var hours = rows.Select(c => c.HoursGameplay).ToList();
    var sorted = hours.OrderBy(h => h).ToList();
    var title = (await gameRepository.GetAsync(gameId))?.Title ?? gameId;

    return new HistogramResultDto
    {
      Title = $"Histograma de horas jugadas - {title}",
      TotalCount = hours.Count,
      Summary = new HistogramSummaryDto
      {
        Mean = hours.Average(),
        Median = Statistics.Quantile(sorted, 0.5),
        StandardDeviation = Statistics.StandardDeviation(hours)
      },
      Bins = BuildHoursHistogram(sorted)
    };
  }

  // ────────────────────────────── Ranking de juegos ──────────────────────────────
  public Task<List<RankedGameDto>> GetRankedGames() => statistics.GetRanking();

  public Task<GameStatsDto> GetGameStats(string gameId, DateTime? startDate, DateTime? endDate) =>
    statistics.GetGameStats(gameId, startDate, endDate);

  // ────────────────────────────── Textos más repetidos ──────────────────────────────
  public async Task<List<CommentTop>> GetCommentsTop(
    DateTime? startDate, DateTime? endDate, string? gameId = null)
  {
    List<Comment> comments;
    if (!string.IsNullOrWhiteSpace(gameId))
      comments = await commentRepository.GetByGameIdAsync(gameId, startDate, endDate);
    else
      comments = (await commentRepository.GetAllAsync())
        .Where(c => c.SteamReviewId is not null &&
                    (!startDate.HasValue || c.Date >= startDate.Value.Date) &&
                    (!endDate.HasValue || c.Date < endDate.Value.Date.AddDays(1)))
        .ToList();

    return comments
      .Where(c => c.IsRelevant)
      .GroupBy(c => TextNormalizer.Fold(c.Content).Trim().TrimEnd('.', '!'))
      .Where(g => g.Key.Length > 0)
      .Select(g => new CommentTop
      {
        Comment = g.First().Content,
        Count = g.Count(),
        IsGood = g.Count(c => c.Sentiment == SentimentLabels.Positive) >=
                 g.Count(c => c.Sentiment == SentimentLabels.Negative) &&
                 g.Any(c => c.Sentiment == SentimentLabels.Positive),
        IsBad = g.Count(c => c.Sentiment == SentimentLabels.Negative) >
                g.Count(c => c.Sentiment == SentimentLabels.Positive)
      })
      .OrderByDescending(c => c.Count)
      .ThenBy(c => c.Comment.Length)
      .Take(10)
      .ToList();
  }

  /// <summary>
  /// Histograma de horas con clases de amplitud logarítmica: la distribución de horas
  /// jugadas es muy asimétrica, con clases lineales casi todo cae en la primera.
  /// </summary>
  private static List<HistogramBinDto> BuildHoursHistogram(List<double> sorted)
  {
    double[] edges = [0, 1, 2, 5, 10, 20, 50, 100, 200, 500, 1000];
    var max = sorted[^1];
    var bins = new List<HistogramBinDto>();

    for (var i = 0; i < edges.Length; i++)
    {
      var lower = edges[i];
      var upper = i + 1 < edges.Length ? edges[i + 1] : double.PositiveInfinity;
      if (lower > max) break;

      var freq = sorted.Count(v => v >= lower && v < upper);
      bins.Add(new HistogramBinDto
      {
        LowerLimit = lower,
        UpperLimit = double.IsPositiveInfinity(upper) ? max : upper,
        BinLabel = double.IsPositiveInfinity(upper)
          ? $"≥ {lower.ToString(CultureInfo.InvariantCulture)} h"
          : $"{lower.ToString(CultureInfo.InvariantCulture)}–{upper.ToString(CultureInfo.InvariantCulture)} h",
        Frequency = freq,
        RelativeFrequency = Math.Round(freq / (double)sorted.Count, 4)
      });
    }

    return bins;
  }
}
