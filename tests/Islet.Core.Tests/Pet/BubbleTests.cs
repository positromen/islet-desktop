using Islet.Core.Pet;

namespace Islet.Core.Tests.Pet;

public sealed class BubbleTests
{
    private static void Run(SpeechBubbles queue, double seconds)
    {
        for (var t = 0.0; t < seconds; t += 0.05)
        {
            queue.Tick(0.05);
        }
    }

    [Fact]
    public void Types_out_then_holds_four_seconds_then_fades()
    {
        var queue = new SpeechBubbles();
        queue.Say("Hehe, that tickles!");
        queue.Tick(0.1);
        queue.Current!.Value.Visible.ShouldBe("Hehe");
        Run(queue, 1);
        queue.Current!.Value.Typing.ShouldBeFalse();
        Run(queue, 3.2);
        queue.Current!.Value.Opacity.ShouldBe(1);
        Run(queue, 0.5);
        queue.Showing.ShouldBeFalse();
    }

    [Fact]
    public void Lines_queue_in_order_and_repeats_are_dropped()
    {
        var queue = new SpeechBubbles();
        queue.Say("one");
        queue.Say("two");
        queue.Say("two");
        queue.Say("one");
        queue.Current!.Value.Text.ShouldBe("one");
        Run(queue, 4.5);
        queue.Current!.Value.Text.ShouldBe("two");
        Run(queue, 4.5);
        queue.Showing.ShouldBeFalse();
    }

    [Fact]
    public void A_pose_line_replaces_the_bubble_at_once_and_the_queue_keeps_its_turn()
    {
        var queue = new SpeechBubbles();
        queue.Say("one");
        queue.Say("two");
        Run(queue, 1);
        queue.SayNow("Peace!");
        queue.Current!.Value.Text.ShouldBe("Peace!");
        queue.SayNow("Wheee!");
        queue.Current!.Value.Text.ShouldBe("Wheee!");
        Run(queue, 4.5);
        queue.Current!.Value.Text.ShouldBe("two");
    }

    [Fact]
    public void At_most_three_wait()
    {
        var queue = new SpeechBubbles();
        foreach (var text in new[] { "a", "b", "c", "d", "e" })
        {
            queue.Say(text);
        }

        var seen = new List<string>();
        for (var i = 0; i < 400 && queue.Showing; i++)
        {
            queue.Tick(0.05);
            if (queue.Current is { } frame && (seen.Count == 0 || seen[^1] != frame.Text))
            {
                seen.Add(frame.Text);
            }
        }

        seen.ShouldBe(["a", "b", "c", "d"]);
    }

    [Fact]
    public void Long_text_is_cut_to_two_lines()
    {
        var text = SpeechBubbles.Fit(new string('x', 200));
        text.Length.ShouldBe(SpeechBubbles.MaxLength);
        text.ShouldEndWith("…");
    }

    [Fact]
    public void Bubble_sits_above_the_head_and_never_leaves_the_screen()
    {
        var (left, top, tail, below) = BubbleLayout.Place(headX: 700, headTop: 760, petBottom: 825, width: 200, height: 56, areaLeft: 0, areaTop: 0, areaRight: 1536);
        (left, top, tail, below).ShouldBe((600.0, 760 - BubbleLayout.Gap - 56, 100.0, false));

        var right = BubbleLayout.Place(1530, 760, 825, 200, 56, 0, 0, 1536);
        (right.Left + 200).ShouldBeLessThanOrEqualTo(1536);
        right.TailX.ShouldBe(200 - BubbleLayout.TailInset);

        var leftEdge = BubbleLayout.Place(5, 760, 825, 200, 56, 0, 0, 1536);
        leftEdge.Left.ShouldBeGreaterThanOrEqualTo(0);
        leftEdge.TailX.ShouldBe(BubbleLayout.TailInset);
    }

    [Fact]
    public void With_no_room_above_it_goes_below()
    {
        var (_, top, _, below) = BubbleLayout.Place(700, headTop: 30, petBottom: 100, width: 200, height: 56, areaLeft: 0, areaTop: 48, areaRight: 1536);
        below.ShouldBeTrue();
        top.ShouldBe(100 + BubbleLayout.Gap);
    }

    [Fact]
    public void Every_moment_has_lines_and_never_repeats_back_to_back()
    {
#pragma warning disable CA5394
        var random = new Random(5);
#pragma warning restore CA5394
        foreach (var moment in BubbleLines.Moments)
        {
            var last = BubbleLines.For(moment, random);
            for (var i = 0; i < 10; i++)
            {
                var next = BubbleLines.For(moment, random);
                next.Length.ShouldBeLessThanOrEqualTo(SpeechBubbles.MaxLength);
                next.ShouldNotBe(last);
                last = next;
            }
        }
    }
}
