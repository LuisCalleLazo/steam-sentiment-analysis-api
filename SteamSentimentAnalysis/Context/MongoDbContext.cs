using MongoDB.Bson;
using MongoDB.Driver;
using SteamSentimentAnalysis.Entities;
using SteamSentimentAnalysis.Helpers;

namespace SteamSentimentAnalysis.Context;

public class MongoDbContext
{
  public MongoDbContext(IConfiguration configuration)
  {
    var settings = configuration
                     .GetSection("MongoDbSettings")
                     .Get<MongoDbSettings>()
                   ?? throw new InvalidOperationException(
                     "No se encontró la configuración de MongoDB.");

    if (string.IsNullOrWhiteSpace(settings.ConnectionString))
      throw new InvalidOperationException(
        "Falta MongoDbSettings:ConnectionString (variable de entorno MongoDbSettings__ConnectionString).");

    var client = new MongoClient(settings.ConnectionString);

    var database = client.GetDatabase(settings.DatabaseName);

    Comments = database.GetCollection<Comment>(settings.CommentsCollectionName);
    Games = database.GetCollection<GameInfo>(settings.GamesCollectionName);
  }

  public IMongoCollection<Comment> Comments { get; }
  public IMongoCollection<GameInfo> Games { get; }

  /// <summary>
  /// Crea los índices necesarios. La deduplicación se garantiza a nivel de base de datos:
  /// el _id de cada comentario es el recommendationid de Steam y, además, existe un índice
  /// único sobre SteamReviewId. Es idempotente: MongoDB ignora índices ya existentes.
  /// </summary>
  public async Task EnsureIndexesAsync(CancellationToken ct = default)
  {
    var keys = Builders<Comment>.IndexKeys;

    var models = new List<CreateIndexModel<Comment>>
    {
      new(keys.Ascending(c => c.SteamReviewId), new CreateIndexOptions<Comment>
      {
        Name = "ux_steam_review_id",
        Unique = true,
        // Los documentos del esquema anterior no tienen SteamReviewId.
        PartialFilterExpression = new BsonDocument(
          nameof(Comment.SteamReviewId), new BsonDocument("$type", "string"))
      }),
      new(keys.Ascending(c => c.GameId).Descending(c => c.Date),
        new CreateIndexOptions { Name = "ix_game_date" }),
      new(keys.Ascending(c => c.GameId).Ascending(c => c.Sentiment).Descending(c => c.Date),
        new CreateIndexOptions { Name = "ix_game_sentiment_date" }),
      new(keys.Ascending(c => c.GameId).Descending(c => c.WeightedVoteScore),
        new CreateIndexOptions { Name = "ix_game_helpfulness" })
    };

    await Comments.Indexes.CreateManyAsync(models, ct);
  }
}
