using SteamSentimentAnalysis.Context;

namespace SteamSentimentAnalysis.Services.Sync;

/// <summary>
/// Servicio en segundo plano que procesa la cola de sincronizaciones de forma secuencial
/// (un juego a la vez) para no superar el límite de peticiones de Steam ni saturar la CPU
/// con la inferencia del modelo. También crea los índices de MongoDB al arrancar.
/// </summary>
public class ReviewSyncWorker(
  ReviewSyncCoordinator coordinator,
  IServiceScopeFactory scopeFactory,
  MongoDbContext mongo,
  ILogger<ReviewSyncWorker> logger) : BackgroundService
{
  protected override async Task ExecuteAsync(CancellationToken stoppingToken)
  {
    try
    {
      await mongo.EnsureIndexesAsync(stoppingToken);
      logger.LogInformation("Índices de MongoDB verificados.");
    }
    catch (Exception ex) when (ex is not OperationCanceledException)
    {
      logger.LogError(ex, "No se pudieron crear los índices de MongoDB.");
    }

    await foreach (var gameId in coordinator.Reader.ReadAllAsync(stoppingToken))
    {
      var progress = coordinator.Get(gameId);
      if (progress is null) continue;

      progress.Start();
      try
      {
        using var scope = scopeFactory.CreateScope();
        var sync = scope.ServiceProvider.GetRequiredService<ReviewSyncService>();
        await sync.SyncAsync(gameId, progress, stoppingToken);
      }
      catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
      {
        progress.Fail("La sincronización se interrumpió porque el servidor se detuvo.");
        break;
      }
      catch (Exception ex)
      {
        logger.LogError(ex, "Falló la sincronización del juego {GameId}", gameId);
        progress.Fail(ex.Message);
      }
    }
  }
}
