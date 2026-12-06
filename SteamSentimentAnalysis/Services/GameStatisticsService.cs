using System.Globalization;
using SteamSentimentAnalysis.DTOs;
using SteamSentimentAnalysis.Entities;
using SteamSentimentAnalysis.Repositories;
using SteamSentimentAnalysis.Services.Analysis;
using SteamSentimentAnalysis.Services.Models;

namespace SteamSentimentAnalysis.Services;

public interface IGameStatisticsService
{
  Task<GameStatsDto> GetGameStats(string gameId, DateTime? startDate, DateTime? endDate);
  Task<List<RankedGameDto>> GetRanking();
}

/// <summary>
/// Calcula todas las estadísticas a partir de los datos reales almacenados en MongoDB.
/// Es la única fuente de los dashboards y de los reportes PDF, así ambos muestran
/// exactamente las mismas cifras.
/// </summary>
public class GameStatisticsService(
  ICommentRepository comments,
  IGameRepository games,
  ReviewAnalyzer analyzer) : IGameStatisticsService
{
  private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

  private static readonly (string Label, double Min, double? Max)[] PlaytimeRanges =
  [
    ("< 2 h", 0, 2), ("2–10 h", 2, 10), ("10–50 h", 10, 50), ("50–200 h", 50, 200), ("≥ 200 h", 200, null)
  ];

  public async Task<GameStatsDto> GetGameStats(string gameId, DateTime? startDate, DateTime? endDate)
  {
    var gameTask = games.GetAsync(gameId);
    var rowsTask = comments.GetStatRowsAsync(gameId, startDate, endDate);
    var storedTask = comments.CountByGameIdAsync(gameId);
    await Task.WhenAll(gameTask, rowsTask, storedTask);

    var game = gameTask.Result;
    var rows = rowsTask.Result;
    var stored = storedTask.Result;

    var relevant = rows.Where(r => r.IsRelevant).ToList();
    var positive = relevant.Count(r => r.Sentiment == SentimentLabels.Positive);
    var neutral = relevant.Count(r => r.Sentiment == SentimentLabels.Neutral);
    var negative = relevant.Count(r => r.Sentiment == SentimentLabels.Negative);
    var irrelevant = rows.Count - relevant.Count;

    var scores = relevant.Select(r => r.SentimentScore).ToList();
    var hours = rows.Select(r => r.HoursGameplay).ToList();

    // Concordancia: reseñas relevantes cuyo texto tiene una polaridad clara.
    var clearText = relevant.Where(r => Math.Abs(r.ModelScore) >= 0.25).ToList();
    var agreement = clearText.Count(r => r.ModelScore > 0 == r.VotedUp);

    var steamTotal = game?.SteamTotalReviews ?? 0;

    var stats = new GameStatsDto
    {
      GameId = gameId,
      GameTitle = game?.Title ?? string.Empty,
      ImageUrl = game?.ImageUrl ?? string.Empty,
      Developer = game?.Developer ?? string.Empty,
      Category = game?.Category ?? string.Empty,
      Language = game?.Language ?? string.Empty,
      AnalysisEngine = analyzer.EngineName,
      StartDate = startDate,
      EndDate = endDate,
      FirstReviewDate = rows.Count > 0 ? rows.Min(r => r.Date) : null,
      LastReviewDate = rows.Count > 0 ? rows.Max(r => r.Date) : null,

      TotalStored = stored,
      SteamTotalReviews = steamTotal,
      SteamTotalPositive = game?.SteamTotalPositive ?? 0,
      SteamTotalNegative = game?.SteamTotalNegative ?? 0,
      SteamReviewScoreDesc = game?.SteamReviewScoreDesc ?? string.Empty,
      PendingReviews = Math.Max(0, steamTotal - stored),
      CoveragePct = steamTotal == 0 ? 0 : Math.Round(Math.Min(100, stored * 100.0 / steamTotal), 2),
      LastSyncAt = game?.LastSyncAt,

      TotalInRange = rows.Count,
      Relevant = relevant.Count,
      Irrelevant = irrelevant,
      Positive = positive,
      Neutral = neutral,
      Negative = negative,
      PositivePct = Statistics.Pct(positive, relevant.Count),
      NeutralPct = Statistics.Pct(neutral, relevant.Count),
      NegativePct = Statistics.Pct(negative, relevant.Count),
      IrrelevantPct = Statistics.Pct(irrelevant, rows.Count),
      WilsonPositiveLowerBound = Math.Round(
        Statistics.WilsonLowerBound(positive, positive + negative) * 100, 2),
      SteamRecommended = rows.Count(r => r.VotedUp),
      SteamRecommendedPct = Statistics.Pct(rows.Count(r => r.VotedUp), rows.Count),
      ModelVoteAgreementPct = Statistics.Pct(agreement, clearText.Count),
      ToneConflicts = relevant.Count(r => r.ToneConflict),
      SarcasmSuspected = relevant.Count(r => r.SarcasmSuspected),
      AverageConfidence = relevant.Count == 0 ? 0 : Math.Round(relevant.Average(r => r.Confidence), 4),

      Score = Describe(scores),
      Hours = Describe(hours),
      PolarizationIndex = Statistics.Pct(scores.Count(s => Math.Abs(s) > 0.6), scores.Count),
      HoursScoreCorrelation = Math.Round(
        Statistics.Pearson(relevant.Select(r => r.HoursGameplay).ToList(), scores), 4),

      TimelineGranularity = Granularity(rows),
      Timeline = BuildTimeline(rows),
      PlaytimeBuckets = BuildPlaytimeBuckets(relevant),
      ScoreHistogram = BuildScoreHistogram(scores),
      IrrelevanceReasons = rows.Where(r => !r.IsRelevant)
        .GroupBy(r => r.RelevanceReason)
        .Select(g => new LabelCountDto
        {
          Key = g.Key,
          Label = RelevanceReasons.ToSpanish(g.Key),
          Count = g.Count(),
          Pct = Statistics.Pct(g.Count(), irrelevant)
        })
        .OrderByDescending(x => x.Count)
        .ToList(),
      Languages = rows.GroupBy(r => r.Language)
        .Select(g => new LabelCountDto
        {
          Key = g.Key,
          Label = g.Key,
          Count = g.Count(),
          Pct = Statistics.Pct(g.Count(), rows.Count)
        })
        .OrderByDescending(x => x.Count)
        .Take(8)
        .ToList()
    };

    stats.Models = ModelComparisonBuilder.Build(rows, game?.TfIdfModel);
    stats.Summary = InsightBuilder.ExecutiveSummary(stats);
    stats.Insights = InsightBuilder.Conclusions(stats);
    return stats;
  }

  public async Task<List<RankedGameDto>> GetRanking()
  {
    var aggregates = await comments.AggregateByGameAsync();
    var infos = (await games.GetManyAsync(aggregates.Select(a => a.GameId)))
      .ToDictionary(g => g.Id);

    return aggregates
      .Where(a => a.Positive + a.Negative + a.Neutral > 0)
      .Select(a =>
      {
        infos.TryGetValue(a.GameId, out var info);
        var relevant = a.Positive + a.Neutral + a.Negative;
        return new RankedGameDto
        {
          Id = a.GameId,
          Title = string.IsNullOrEmpty(info?.Title) ? a.GameTitle : info.Title,
          Description = info?.Description ?? string.Empty,
          Date = info?.ReleaseDate ?? default,
          Developer = info?.Developer ?? string.Empty,
          Category = info?.Category ?? string.Empty,
          ImageUrl = info?.ImageUrl ?? string.Empty,
          TotalReviews = a.Total,
          Relevant = relevant,
          Positive = a.Positive,
          Neutral = a.Neutral,
          Negative = a.Negative,
          PositivePct = Statistics.Pct(a.Positive, relevant),
          NegativePct = Statistics.Pct(a.Negative, relevant),
          WilsonScore = Math.Round(Statistics.WilsonLowerBound(a.Positive, a.Positive + a.Negative) * 100, 2),
          AverageScore = Math.Round(a.AvgScore, 4),
          AverageHours = Math.Round(a.AvgHours, 1),
          SteamTotalReviews = info?.SteamTotalReviews ?? 0,
          LastSyncAt = info?.LastSyncAt
        };
      })
      .OrderByDescending(g => g.WilsonScore)
      .ThenByDescending(g => g.Relevant)
      .Select((g, i) =>
      {
        g.Rank = i + 1;
        return g;
      })
      .ToList();
  }

  private static DescriptiveStatsDto Describe(List<double> values)
  {
    if (values.Count == 0) return new DescriptiveStatsDto();
    var sorted = values.OrderBy(v => v).ToList();
    var mean = values.Average();
    var sd = Statistics.StandardDeviation(values);
    return new DescriptiveStatsDto
    {
      Count = values.Count,
      Mean = Math.Round(mean, 4),
      Median = Math.Round(Statistics.Quantile(sorted, 0.5), 4),
      StandardDeviation = Math.Round(sd, 4),
      Min = sorted[0],
      Max = sorted[^1],
      Q1 = Math.Round(Statistics.Quantile(sorted, 0.25), 4),
      Q3 = Math.Round(Statistics.Quantile(sorted, 0.75), 4),
      CoefficientOfVariation = mean == 0 ? 0 : Math.Round(sd / Math.Abs(mean) * 100, 2)
    };
  }

  private static string Granularity(List<CommentStatRow> rows)
  {
    if (rows.Count == 0) return "month";
    var span = rows.Max(r => r.Date) - rows.Min(r => r.Date);
    return span.TotalDays <= 45 ? "day" : span.TotalDays <= 400 ? "week" : "month";
  }

  private static List<TimelinePointDto> BuildTimeline(List<CommentStatRow> rows)
  {
    if (rows.Count == 0) return [];
    var granularity = Granularity(rows);

    DateTime PeriodOf(DateTime d) => granularity switch
    {
      "day" => d.Date,
      "week" => d.Date.AddDays(-(((int)d.DayOfWeek + 6) % 7)), // lunes
      _ => new DateTime(d.Year, d.Month, 1)
    };

    string LabelOf(DateTime p) => granularity switch
    {
      "day" => p.ToString("dd MMM", Es),
      "week" => "Sem. " + p.ToString("dd MMM yy", Es),
      _ => p.ToString("MMM yyyy", Es)
    };

    DateTime Next(DateTime p) => granularity switch
    {
      "day" => p.AddDays(1),
      "week" => p.AddDays(7),
      _ => p.AddMonths(1)
    };

    var groups = rows.GroupBy(r => PeriodOf(r.Date)).ToDictionary(g => g.Key, g => g.ToList());
    var result = new List<TimelinePointDto>();

    // Se incluyen los periodos sin reseñas para no deformar el eje temporal.
    for (var p = groups.Keys.Min(); p <= groups.Keys.Max(); p = Next(p))
    {
      var items = groups.GetValueOrDefault(p) ?? [];
      var rel = items.Where(i => i.IsRelevant).ToList();
      var pos = rel.Count(i => i.Sentiment == SentimentLabels.Positive);
      var neg = rel.Count(i => i.Sentiment == SentimentLabels.Negative);
      result.Add(new TimelinePointDto
      {
        PeriodStart = DateTime.SpecifyKind(p, DateTimeKind.Utc),
        Label = LabelOf(p),
        ShortLabel = granularity == "month" ? p.ToString("MMM yy", Es) : p.ToString("dd MMM", Es),
        Positive = pos,
        Neutral = rel.Count(i => i.Sentiment == SentimentLabels.Neutral),
        Negative = neg,
        Irrelevant = items.Count - rel.Count,
        Total = items.Count,
        PositivePct = Statistics.Pct(pos, rel.Count),
        AverageScore = rel.Count == 0 ? 0 : Math.Round(rel.Average(i => i.SentimentScore), 4)
      });
    }

    return result;
  }

  private static List<SentimentBucketDto> BuildPlaytimeBuckets(List<CommentStatRow> relevant) =>
    PlaytimeRanges.Select(range =>
    {
      var items = relevant.Where(r => r.HoursGameplay >= range.Min &&
                                      (range.Max is null || r.HoursGameplay < range.Max)).ToList();
      var pos = items.Count(i => i.Sentiment == SentimentLabels.Positive);
      return new SentimentBucketDto
      {
        Label = range.Label,
        MinHours = range.Min,
        MaxHours = range.Max,
        Positive = pos,
        Neutral = items.Count(i => i.Sentiment == SentimentLabels.Neutral),
        Negative = items.Count(i => i.Sentiment == SentimentLabels.Negative),
        Total = items.Count,
        PositivePct = Statistics.Pct(pos, items.Count)
      };
    }).ToList();

  private static List<HistogramBinDto> BuildScoreHistogram(List<double> scores)
  {
    const int bins = 10;
    const double width = 2.0 / bins;
    var result = new List<HistogramBinDto>(bins);
    for (var i = 0; i < bins; i++)
    {
      var lower = Math.Round(-1 + i * width, 2);
      var upper = Math.Round(lower + width, 2);
      var freq = scores.Count(s => s >= lower && (i == bins - 1 ? s <= upper : s < upper));
      result.Add(new HistogramBinDto
      {
        LowerLimit = lower,
        UpperLimit = upper,
        BinLabel = $"{lower.ToString("0.0", CultureInfo.InvariantCulture)} a {upper.ToString("0.0", CultureInfo.InvariantCulture)}",
        Frequency = freq,
        RelativeFrequency = scores.Count == 0 ? 0 : Math.Round(freq / (double)scores.Count, 4)
      });
    }
    return result;
  }
}
