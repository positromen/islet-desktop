using Islet.Core.Activities;

namespace Islet.Core.Tests.Activities;

public sealed class SpinnerTests
{
    [Fact]
    public void Frames_step_and_wrap_around()
    {
        Spinner.Frame(0).ShouldNotBe(Spinner.Frame(1));
        Spinner.Frame(Spinner.Count).ShouldBe(Spinner.Frame(0));
        Spinner.Frame(-1).ShouldBe(Spinner.Frame(Spinner.Count - 1));
    }

    [Fact]
    public void Steps_about_ten_times_a_second() => Spinner.Interval.ShouldBe(TimeSpan.FromMilliseconds(100));

    [Fact]
    public void Activities_are_not_busy_unless_asked() =>
        new ActivityRequest("a", "test", ActivityPriority.Low, "Title").Busy.ShouldBeFalse();
}
