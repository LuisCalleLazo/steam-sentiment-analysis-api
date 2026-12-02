using SteamSentimentAnalysis.Services.Sync;

namespace SteamSentimentAnalysis.Tests;

public class SyncPauseTests
{
  [Fact]
  public void Pausing_a_queued_job_marks_it_paused_and_inactive()
  {
    var coordinator = new ReviewSyncCoordinator();
    coordinator.Enqueue("10");

    var job = coordinator.Pause("10")!;

    Assert.Equal(SyncStatuses.Paused, job.Status);
    Assert.False(job.IsActive);
  }

  [Fact]
  public void Resuming_after_a_pause_creates_a_new_queued_job()
  {
    var coordinator = new ReviewSyncCoordinator();
    var first = coordinator.Enqueue("10");
    coordinator.Pause("10");

    var resumed = coordinator.Enqueue("10");

    Assert.NotSame(first, resumed);
    Assert.Equal(SyncStatuses.Queued, resumed.Status);
  }

  [Fact]
  public void Pausing_a_running_job_cancels_its_token_and_waits_for_the_worker()
  {
    var coordinator = new ReviewSyncCoordinator();
    var job = coordinator.Enqueue("10");
    job.Start();

    coordinator.Pause("10");

    Assert.True(job.PauseRequested);
    Assert.True(job.PauseToken.IsCancellationRequested);
    Assert.True(job.IsActive); // sigue activo hasta que el worker guarda el estado
    Assert.Equal("Pausando…", job.Phase);

    job.SetPhase("Actualizando análisis"); // no debe ocultar que se está pausando
    Assert.Equal("Pausando…", job.Phase);

    job.MarkPaused(123);
    Assert.Equal(SyncStatuses.Paused, job.Status);
    Assert.Equal(123, job.StoredTotal);
    Assert.False(job.IsActive);
  }

  [Fact]
  public void Resume_requested_while_pausing_is_remembered()
  {
    var coordinator = new ReviewSyncCoordinator();
    var job = coordinator.Enqueue("10");
    job.Start();
    coordinator.Pause("10");

    var same = coordinator.Enqueue("10");

    Assert.Same(job, same);
    Assert.True(job.ResumeAfterPause);
  }

  [Fact]
  public void Pausing_an_unknown_game_does_nothing()
  {
    Assert.Null(new ReviewSyncCoordinator().Pause("999"));
  }
}
