using Microsoft.Extensions.Configuration;
using MongoDB.Driver;
using SteamSentimentAnalysis.Context;
using SteamSentimentAnalysis.Entities;
using SteamSentimentAnalysis.Repositories;

namespace SteamSentimentAnalysis.Tests;

/// <summary>
/// Pruebas de integración de la deduplicación contra un MongoDB real. Usan una base de datos
/// temporal que se elimina al terminar. Se omiten si no se define MONGO_TEST_CONNECTION
/// (p. ej. MONGO_TEST_CONNECTION=mongodb://127.0.0.1:27017).
/// </summary>
public sealed class DeduplicationTests : IAsyncLifetime
{
  private readonly string? _connection = Environment.GetEnvironmentVariable("MONGO_TEST_CONNECTION");
  private readonly string _database = $"SteamSentimentTests_{Guid.NewGuid():N}";
  private MongoDbContext? _context;

  public async ValueTask InitializeAsync()
  {
    if (string.IsNullOrWhiteSpace(_connection)) return;

    var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
      ["MongoDbSettings:ConnectionString"] = _connection,
      ["MongoDbSettings:DatabaseName"] = _database,
      ["MongoDbSettings:CommentsCollectionName"] = "Comments",
      ["MongoDbSettings:GamesCollectionName"] = "Games"
    }).Build();

    _context = new MongoDbContext(config);
    await _context.EnsureIndexesAsync();
  }

  public async ValueTask DisposeAsync()
  {
    if (_connection is not null && _context is not null)
      await new MongoClient(_connection).DropDatabaseAsync(_database);
  }

  private static Comment Review(string id, string text = "juegazo") => new()
  {
    Id = id,
    SteamReviewId = id,
    GameId = "100",
    GameTitle = "Test",
    Content = text,
    Date = DateTime.UtcNow,
    UpdatedAt = DateTime.UtcNow,
    Sentiment = SentimentLabels.Positive,
    IsRelevant = true
  };

  [Fact]
  public async Task Repeated_extraction_does_not_duplicate_reviews()
  {
    Assert.SkipWhen(_context is null, "MONGO_TEST_CONNECTION no está definido.");
    var repo = new CommentRepository(_context!);

    var first = await repo.UpsertManyAsync([Review("1"), Review("2")]);
    var second = await repo.UpsertManyAsync([Review("1"), Review("2"), Review("3")]);

    Assert.Equal(2, first.Inserted);
    Assert.Equal(1, second.Inserted);
    Assert.Equal(3, await repo.CountByGameIdAsync("100"));
  }

  [Fact]
  public async Task Edited_review_updates_the_existing_document()
  {
    Assert.SkipWhen(_context is null, "MONGO_TEST_CONNECTION no está definido.");
    var repo = new CommentRepository(_context!);

    await repo.UpsertManyAsync([Review("10", "texto original")]);
    var result = await repo.UpsertManyAsync([Review("10", "texto editado por el autor")]);

    Assert.Equal(0, result.Inserted);
    Assert.Equal(1, result.Updated);
    Assert.Equal("texto editado por el autor", (await repo.GetByIdAsync("10"))!.Content);
    Assert.Equal(1, await repo.CountByGameIdAsync("100"));
  }

  [Fact]
  public async Task Concurrent_upserts_of_the_same_review_store_a_single_document()
  {
    Assert.SkipWhen(_context is null, "MONGO_TEST_CONNECTION no está definido.");

    // Varias "sincronizaciones" simultáneas insertan las mismas 50 reseñas.
    var batch = Enumerable.Range(0, 50).Select(i => Review($"c{i}")).ToList();
    await Task.WhenAll(Enumerable.Range(0, 8).Select(_ =>
      Task.Run(() => new CommentRepository(_context!).UpsertManyAsync(batch))));

    Assert.Equal(50, await new CommentRepository(_context!).CountByGameIdAsync("100"));
  }

  [Fact]
  public async Task Database_rejects_a_second_document_with_the_same_steam_review_id()
  {
    Assert.SkipWhen(_context is null, "MONGO_TEST_CONNECTION no está definido.");

    await _context!.Comments.InsertOneAsync(Review("dup"), cancellationToken: TestContext.Current.CancellationToken);
    var clash = Review("other-id");
    clash.SteamReviewId = "dup"; // mismo recommendationid con otro _id

    var ex = await Assert.ThrowsAsync<MongoWriteException>(() => _context.Comments.InsertOneAsync(clash, cancellationToken: TestContext.Current.CancellationToken));
    Assert.Equal(ServerErrorCategory.DuplicateKey, ex.WriteError.Category);
  }
}
