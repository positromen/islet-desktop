namespace Islet.Core.Pet;

/// <summary>What the bubble shows right now: the text, how much of it is typed out, and its opacity.</summary>
public readonly record struct BubbleFrame(string Text, int Revealed, double Opacity)
{
    public string Visible => Text[..Math.Clamp(Revealed, 0, Text.Length)];

    public bool Typing => Revealed < Text.Length;
}

/// <summary>
/// PET-10: speech bubbles one at a time. Typewriter reveal at 40 characters a second, then 4 s on
/// screen and a short fade; the next line waits its turn. At most three wait, repeats are dropped,
/// and lines are cut to fit two lines.
/// </summary>
public sealed class SpeechBubbles
{
    public const double CharsPerSecond = 40;
    public const double HoldSeconds = 4;
    public const double FadeSeconds = 0.25;
    public const int MaxWaiting = 3;
    public const int MaxLength = 64;

    private readonly Queue<string> _waiting = new();
    private string? _text;
    private double _age;

    /// <summary>The current bubble, or null when nothing is showing.</summary>
    public BubbleFrame? Current { get; private set; }

    public bool Showing => _text is not null;

    public void Say(string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        text = Fit(text.Trim());
        if (text == _text || _waiting.Contains(text) || _waiting.Count >= MaxWaiting)
        {
            return;
        }

        _waiting.Enqueue(text);
        if (_text is null)
        {
            Next();
        }
    }

    /// <summary>
    /// A line that belongs to the pose on screen (a click's "Peace!"): it replaces the current
    /// bubble at once instead of waiting; the queue behind it keeps its turn.
    /// </summary>
    public void SayNow(string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        _text = Fit(text.Trim());
        _age = 0;
        Current = new BubbleFrame(_text, 0, 1);
    }

    public void Clear()
    {
        _waiting.Clear();
        _text = null;
        Current = null;
    }

    /// <summary>Advances time; returns true while a bubble is showing.</summary>
    public bool Tick(double seconds)
    {
        if (_text is null)
        {
            return false;
        }

        _age += Math.Max(0, seconds);
        var typing = _text.Length / CharsPerSecond;
        var end = typing + HoldSeconds;
        if (_age >= end + FadeSeconds)
        {
            Next();
            return _text is not null;
        }

        var revealed = (int)Math.Floor(_age * CharsPerSecond);
        var opacity = _age <= end ? 1 : 1 - ((_age - end) / FadeSeconds);
        Current = new BubbleFrame(_text, revealed, Math.Clamp(opacity, 0, 1));
        return true;
    }

    private void Next()
    {
        _age = 0;
        _text = _waiting.Count > 0 ? _waiting.Dequeue() : null;
        Current = _text is null ? null : new BubbleFrame(_text, 0, 1);
    }

    /// <summary>Two lines of the bubble's width hold about 64 characters; longer text ends with an ellipsis.</summary>
    public static string Fit(string text) => text.Length <= MaxLength ? text : text[..(MaxLength - 1)].TrimEnd() + "…";
}

/// <summary>
/// PET-10: where the bubble goes, in DIPs. Centred above the pet's head; pushed inside the work
/// area at the edges, with the tail still pointing at the pet; below the head only if there's no
/// room above (a taskbar on top).
/// </summary>
public static class BubbleLayout
{
    public const double Gap = 6;
    public const double TailInset = 18;

    public static (double Left, double Top, double TailX, bool Below) Place(
        double headX, double headTop, double petBottom, double width, double height, double areaLeft, double areaTop, double areaRight)
    {
        var left = Math.Clamp(headX - (width / 2), areaLeft + 4, Math.Max(areaLeft + 4, areaRight - width - 4));
        var top = headTop - Gap - height;
        var below = top < areaTop + 2;
        if (below)
        {
            top = petBottom + Gap;
        }

        var tail = Math.Clamp(headX - left, TailInset, width - TailInset);
        return (left, top, tail, below);
    }
}

/// <summary>What the pet says: a few original lines per moment, never the same line twice in a row.</summary>
public static class BubbleLines
{
    private static readonly Dictionary<string, string[]> Lines = new()
    {
        ["tap"] = ["Hehe, that tickles!", "Again! Again!", "Boop right back at you!"],
        ["shaken"] = ["Whoa… the room is spinning", "Stop shaking me!", "My tummy is doing flips"],
        ["landed"] = ["Wheee!", "Nailed the landing!", "Ta-da!"],
        ["sleepy"] = ["*yaaawn*", "Getting sleepy…", "Yawn… just resting my eyes"],
        ["woke"] = ["Huh?! I wasn't sleeping!", "Mmm… was I asleep?", "Five more minutes…"],
        ["curious"] = ["Ooh, what's that?", "Whatcha doing?"],
        ["agent-done"] = ["Claude's done! Go have a look", "Task finished. High five!"],
        ["agent-error"] = ["Uh oh, Claude hit a snag", "Something broke… want to check?"],
        ["agent-input"] = ["Claude needs you!", "Psst, Claude is asking something"],
        ["battery-low"] = ["Battery's getting low… snack time?", "Running on fumes here"],
        ["charging"] = ["Ooh, power snack!", "Mmm, electricity"],
        ["battery-full"] = ["Fully charged!", "Stretch! All topped up"],
        ["music"] = ["Dance time!", "Ooh, I love this one!", "Dance break!"],
        ["music-paused"] = ["Aww, no music", "Hey, I was dancing!"],
        ["hot"] = ["Phew, it's getting hot in here", "Your PC is working so hard"],
        ["hello"] = ["Here I am!", "You called?"],
        ["found"] = ["Over here!", "Peekaboo!", "Right here, next to you"],
        ["bye"] = ["See you soon!", "Off for a nap in the tray"],
        ["petted"] = ["Hehe, more please!", "I like you too!", "Mmm, that's nice"],
        ["headphones-on"] = ["Ooh, headphones! Music time?", "Private concert mode!"],
        ["headphones-off"] = ["Hey, where did the music go?", "Back to the speakers"],
        ["usb-in"] = ["Ooh, a new drive! What's on it?", "Something just plugged in!"],
        ["usb-out"] = ["Bye bye, drive!", "And it's gone"],
        ["offline"] = ["Uh oh, we're offline!", "The internet ran away!"],
        ["online"] = ["We're back online!", "Internet's back, phew"],
        ["no-internet"] = ["Connected, but no internet…", "Hmm, the Wi-Fi isn't talking"],

        // Pet v2: the prototype's own lines for clicks and idle poses.
        ["tap-laugh"] = ["Hehehe!", "Hehe, that tickles!"],
        ["tap-tongue"] = ["Beeeh~", "Bleh!"],
        ["tap-victory"] = ["Peace!", "Peace, peace!"],
        ["tap-kamen"] = ["Action beam!", "Beam! Pew pew!"],
        ["tap-joy"] = ["Wheee!", "Yahoo!"],
        ["tap-excited"] = ["Ooh!", "Ooh, again!"],
        ["double-tap"] = ["Buri buri~!", "Buri buri buri~!"],
        ["idle-sassy"] = ["Hmph.", "Hmph, whatever."],
        ["idle-eating"] = ["Chocobi!", "Munch munch…"],
        ["idle-flowers"] = ["For you~", "These are for you~"],
        ["idle-kamen"] = ["Action Kamen!", "Ha-ha-ha-ha!"],
        ["battery-very-low"] = ["So c-c-cold… plug me in!", "Battery's almost gone!"],
        ["tool-failed"] = ["A tool broke! Not fair!", "Waaah, that didn't work"],
        ["approved"] = ["Yes! Go go go!", "Approved!"],
        ["denied"] = ["Okay, okay… sorry", "Fine, not that one"],
        ["too-loud"] = ["Too loud! My ears!", "Whoa, that's loud"],
    };

    private static readonly Dictionary<string, int> LastPick = [];

    public static IReadOnlyCollection<string> Moments => Lines.Keys;

    public static string For(string moment, Random random)
    {
        ArgumentNullException.ThrowIfNull(random);
        var options = Lines.TryGetValue(moment, out var lines) ? lines : ["…"];
        lock (LastPick)
        {
#pragma warning disable CA5394 // variety, not security
            var pick = random.Next(options.Length);
#pragma warning restore CA5394
            if (options.Length > 1 && LastPick.TryGetValue(moment, out var last) && last == pick)
            {
                pick = (pick + 1) % options.Length;
            }

            LastPick[moment] = pick;
            return options[pick];
        }
    }
}
