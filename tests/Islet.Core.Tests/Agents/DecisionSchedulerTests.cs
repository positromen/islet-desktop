using Islet.Core.Agents;
using Microsoft.Extensions.Time.Testing;

namespace Islet.Core.Tests.Agents;

public class DecisionSchedulerTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(45);

    [Fact]
    public async Task Owner_choice_is_returned()
    {
        var scheduler = new DecisionScheduler(new FakeTimeProvider());

        var result = await scheduler.RunAsync(_ => Task.FromResult<string?>("allow"), Timeout, TestContext.Current.CancellationToken);

        result.ShouldBe("allow");
    }

    [Fact]
    public async Task Timeout_is_no_decision_and_cancels_the_card()
    {
        var time = new FakeTimeProvider();
        var scheduler = new DecisionScheduler(time);
        var cardCancelled = false;

        var pending = scheduler.RunAsync(
            async token =>
            {
                token.Register(() => cardCancelled = true);
                await Task.Delay(System.Threading.Timeout.Infinite, CancellationToken.None).WaitAsync(token);
                return "never";
            },
            Timeout,
            TestContext.Current.CancellationToken);
        time.Advance(Timeout);

        (await pending).ShouldBeNull();
        cardCancelled.ShouldBeTrue();
    }

    [Fact]
    public async Task Cards_show_one_at_a_time_in_arrival_order()
    {
        var scheduler = new DecisionScheduler(new FakeTimeProvider());
        var first = new TaskCompletionSource<string?>();
        var order = new List<string>();

        var a = scheduler.RunAsync(_ => { order.Add("a"); return first.Task; }, Timeout, TestContext.Current.CancellationToken);
        var b = scheduler.RunAsync(_ => { order.Add("b"); return Task.FromResult<string?>("b"); }, Timeout, TestContext.Current.CancellationToken);

        order.ShouldBe(["a"]);
        scheduler.Waiting.ShouldBe(2);
        first.SetResult("a");

        (await a).ShouldBe("a");
        (await b).ShouldBe("b");
        order.ShouldBe(["a", "b"]);
        scheduler.Waiting.ShouldBe(0);
    }

    [Fact]
    public async Task Time_spent_queued_counts_toward_the_timeout()
    {
        var time = new FakeTimeProvider();
        var scheduler = new DecisionScheduler(time);
        var first = new TaskCompletionSource<string?>();
        var secondShown = false;

        var a = scheduler.RunAsync(_ => first.Task, Timeout, TestContext.Current.CancellationToken);
        var b = scheduler.RunAsync(_ => { secondShown = true; return Task.FromResult<string?>("b"); }, Timeout, TestContext.Current.CancellationToken);
        time.Advance(Timeout);

        (await a).ShouldBeNull();
        (await b).ShouldBeNull();
        secondShown.ShouldBeFalse();
    }
}
