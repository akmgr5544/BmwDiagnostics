using Diag.App.Resources;
using Diag.App.Shell;

namespace Diag.App.Tests.Shell;

public class CloseGuardTests
{
    private sealed class FakeDialogs(bool answer) : IDialogService
    {
        public List<string> Asked { get; } = [];

        public Task<bool> ConfirmAsync(string message, CancellationToken ct = default)
        {
            Asked.Add(message);
            return Task.FromResult(answer);
        }
    }

    [Fact]
    public async Task NothingRunning_ClosesWithoutAsking()
    {
        var dialogs = new FakeDialogs(answer: false);

        var canClose = await new CloseGuard(new OperationTracker(), dialogs).CanCloseAsync();

        Assert.True(canClose);
        Assert.Empty(dialogs.Asked);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OperationRunning_AsksAndFollowsTheAnswer(bool answer)
    {
        var tracker = new OperationTracker();
        var dialogs = new FakeDialogs(answer);
        using var running = tracker.Begin("clear faults");

        var canClose = await new CloseGuard(tracker, dialogs).CanCloseAsync();

        Assert.Equal(answer, canClose);
        Assert.Equal(Text.Get("Close.Busy"), Assert.Single(dialogs.Asked));
    }

    [Fact]
    public async Task CloseGuard_DuringACheck_AsksTheCheckWording()
    {
        var tracker = new OperationTracker();
        var dialogs = new FakeDialogs(answer: true);
        using var running = tracker.Begin("health check");

        await new CloseGuard(tracker, dialogs).CanCloseAsync();

        Assert.Equal(Text.Get("Close.BusyCheck"), Assert.Single(dialogs.Asked));
        Assert.Equal("A check is in progress. Closing now stops it. Stop and close?", Text.Get("Close.BusyCheck"));
    }

    [Fact]
    public async Task CloseGuard_DuringAClear_StillAsksTheClearWording()
    {
        var tracker = new OperationTracker();
        var dialogs = new FakeDialogs(answer: true);
        using var running = tracker.Begin("clear faults");

        await new CloseGuard(tracker, dialogs).CanCloseAsync();

        Assert.Equal(Text.Get("Close.Busy"), Assert.Single(dialogs.Asked));
    }

    [Fact]
    public async Task AfterTheOperationEnds_DoesNotAsk()
    {
        var tracker = new OperationTracker();
        var dialogs = new FakeDialogs(answer: false);
        tracker.Begin("scan").Dispose();

        var canClose = await new CloseGuard(tracker, dialogs).CanCloseAsync();

        Assert.True(canClose);
        Assert.Empty(dialogs.Asked);
    }

    [Fact]
    public void Tracker_CountsOverlappingOperations_AndDisposingTwiceDoesNotUndercount()
    {
        var tracker = new OperationTracker();
        var first = tracker.Begin("one");
        var second = tracker.Begin("two");

        first.Dispose();
        first.Dispose(); // a second dispose of the same operation must not end "two"

        Assert.True(tracker.IsBusy);
        second.Dispose();
        Assert.False(tracker.IsBusy);
    }

    [Fact]
    public void CancelAll_CancelsTheTokensOfRunningOperations_ButNotFinishedOnes()
    {
        var tracker = new OperationTracker();
        using var running = tracker.Begin("running");
        var finished = tracker.Begin("finished");
        finished.Dispose();

        tracker.CancelAll();

        Assert.True(running.Token.IsCancellationRequested);
        Assert.False(finished.Token.IsCancellationRequested);
    }

    [Fact]
    public async Task WaitForIdle_CompletesWhenTheOperationsEnd()
    {
        var tracker = new OperationTracker();
        var scope = tracker.Begin("running");
        _ = Task.Run(async () =>
        {
            await Task.Delay(100, TestContext.Current.CancellationToken);
            scope.Dispose();
        }, TestContext.Current.CancellationToken);

        Assert.True(await tracker.WaitForIdleAsync(TimeSpan.FromSeconds(10)));
        Assert.False(tracker.IsBusy);
    }

    [Fact]
    public async Task WaitForIdle_NothingRunning_ReturnsAtOnce() =>
        Assert.True(await new OperationTracker().WaitForIdleAsync(TimeSpan.FromSeconds(10)));

    [Fact]
    public async Task WaitForIdle_AnOperationThatNeverEnds_TimesOut()
    {
        var tracker = new OperationTracker();
        using var stuck = tracker.Begin("stuck");

        Assert.False(await tracker.WaitForIdleAsync(TimeSpan.FromMilliseconds(100)));
    }
}
