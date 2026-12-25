using Vairas.ChatBackend.Domain;
using Xunit;

namespace Vairas.ChatBackend.Tests;

/// <summary>A wall clock that steps back (virtual-machine time synchronisation) must not fail a request.</summary>
public sealed class ClockTests
{
    [Fact]
    public async Task A_clock_that_steps_back_during_a_run_keeps_the_stored_time_order()
    {
        var w = new TestWorld();
        var session = await w.Service.CreateAsync(new(w.School), Guid.NewGuid(), w.Actor, default);
        // The model call returns while the clock has been corrected two seconds backwards.
        w.Model.BeforeResponse = _ =>
        {
            w.Clock.Now = w.Clock.Now.AddSeconds(-2);
            return Task.CompletedTask;
        };
        await w.Service.MessageAsync(w.School, session.SessionId, new("Hello"), Guid.NewGuid(), w.Actor, default);
        var run = Assert.Single(w.Store.Rows<AssistantRun>());
        Assert.Equal(RunStatus.Completed, run.Status);
        // The database enforces exactly this order (run_time_order); before the fix the request failed with MODEL_FAILURE.
        Assert.True(run.StartedAt >= run.CreatedAt);
        Assert.True(run.FinishedAt >= run.StartedAt);
    }
}
