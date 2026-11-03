namespace Islet.Core.Pet;

public enum PetBehaviour
{
    Wander,
    Idle,
    Sit,
    LookAtCursor,
    Nap,
}

/// <summary>PET-03: needs from 0 (empty) to 1 (full). Walking tires, rest restores, attention fades.</summary>
public sealed class PetNeeds
{
    public double Energy { get; private set; } = 0.8;

    public double Fun { get; private set; } = 0.6;

    public double Attention { get; private set; } = 0.6;

    public void Tick(double seconds, PetBehaviour doing)
    {
        var minutes = seconds / 60;
        Energy += doing switch
        {
            PetBehaviour.Wander => -0.06,
            PetBehaviour.Nap => 0.25,
            PetBehaviour.Sit => 0.06,
            _ => 0.01,
        } * minutes;
        Fun -= 0.03 * minutes;
        Attention -= 0.05 * minutes;
        Clamp();
    }

    /// <summary>Sleeping fully restores energy over a few minutes.</summary>
    public void Sleep(double seconds)
    {
        Energy += 0.4 * seconds / 60;
        Clamp();
    }

    public void Played(double amount = 0.25)
    {
        Fun += amount;
        Attention += amount;
        Clamp();
    }

    private void Clamp()
    {
        Energy = Math.Clamp(Energy, 0, 1);
        Fun = Math.Clamp(Fun, 0, 1);
        Attention = Math.Clamp(Attention, 0, 1);
    }
}

/// <summary>
/// PET-03: utility-AI picker. Each behaviour scores from mood and needs; a weighted random draw
/// picks one, the last pick is discounted and nothing runs three times in a row, so the routine
/// never loops.
/// </summary>
public sealed class BehaviourPicker(Random random)
{
    private readonly List<PetBehaviour> _history = [];

    public IReadOnlyList<PetBehaviour> History => _history;

    public double Utility(PetBehaviour behaviour, PetMood mood, PetNeeds needs, bool cursorNear)
    {
        ArgumentNullException.ThrowIfNull(needs);
        var u = behaviour switch
        {
            PetBehaviour.Wander => 0.55 * (0.3 + needs.Energy) * (1.2 - (needs.Fun * 0.4)),
            PetBehaviour.Idle => 0.35,
            PetBehaviour.Sit => 0.3 * (1.3 - needs.Energy),
            PetBehaviour.LookAtCursor => (cursorNear ? 0.6 : 0.05) * (1.3 - needs.Attention),
            PetBehaviour.Nap => 0.9 * Math.Pow(1 - needs.Energy, 2),
            _ => 0,
        };
        u *= (behaviour, mood) switch
        {
            (PetBehaviour.Wander, PetMood.Curious or PetMood.Excited) => 1.6,
            (PetBehaviour.Wander, PetMood.Sleepy or PetMood.Focused) => 0.35,
            (PetBehaviour.Wander, PetMood.Dizzy) => 0.2,
            (PetBehaviour.Sit, PetMood.Focused) => 2.2,
            (PetBehaviour.Sit or PetBehaviour.Nap, PetMood.Sleepy) => 2.5,
            (PetBehaviour.Nap, PetMood.Excited or PetMood.Dizzy) => 0.1,
            (PetBehaviour.LookAtCursor, PetMood.Curious or PetMood.InLove) => 2.0,
            _ => 1,
        };

        // Novelty: the last pick counts half, and a third time in a row is ruled out.
        if (_history.Count > 0 && _history[^1] == behaviour)
        {
            u *= _history.Count > 1 && _history[^2] == behaviour ? 0 : 0.5;
        }

        return Math.Max(0, u);
    }

    public (PetBehaviour Behaviour, TimeSpan Duration) Next(PetMood mood, PetNeeds needs, bool cursorNear)
    {
        var options = Enum.GetValues<PetBehaviour>().Select(b => (Behaviour: b, Weight: Utility(b, mood, needs, cursorNear))).ToList();
        var total = options.Sum(o => o.Weight);
#pragma warning disable CA5394 // behaviour variety, not security
        var roll = random.NextDouble() * total;
        var pick = options[^1].Behaviour;
        foreach (var (behaviour, weight) in options)
        {
            roll -= weight;
            if (roll <= 0 && weight > 0)
            {
                pick = behaviour;
                break;
            }
        }

        _history.Add(pick);
        if (_history.Count > 20)
        {
            _history.RemoveAt(0);
        }

        var seconds = pick switch
        {
            PetBehaviour.Idle => 4 + (random.NextDouble() * 6),
            PetBehaviour.Sit => 8 + (random.NextDouble() * 12),
            PetBehaviour.LookAtCursor => 3 + (random.NextDouble() * 3),
            PetBehaviour.Nap => 15 + (random.NextDouble() * 25),
            _ => 0,
        };
#pragma warning restore CA5394
        return (pick, TimeSpan.FromSeconds(seconds));
    }

    /// <summary>The expression a mood shows.</summary>
    public static PipExpression ExpressionFor(PetMood mood) => mood switch
    {
        PetMood.Curious => PipExpression.Curious,
        PetMood.Focused => PipExpression.Focused,
        PetMood.Sleepy => PipExpression.Sleepy,
        PetMood.Dizzy => PipExpression.Dizzy,
        PetMood.Excited => PipExpression.Excited,
        PetMood.InLove => PipExpression.InLove,
        _ => PipExpression.Happy,
    };
}
