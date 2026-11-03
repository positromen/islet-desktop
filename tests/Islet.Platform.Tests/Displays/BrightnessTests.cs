using Islet.Platform.Displays;

namespace Islet.Platform.Tests.Displays;

/// <summary>Reads the real screens and sets each supported one to the level it already has.</summary>
public class BrightnessTests
{
    [Fact]
    public void Screens_report_a_level_or_a_reason()
    {
        var targets = Brightness.Targets();
        if (targets.Count == 0)
        {
            Assert.Skip("No screens report brightness.");
            return;
        }

        foreach (var t in targets)
        {
            TestContext.Current.SendDiagnosticMessage($"{t.Name}: built-in {t.BuiltIn}, {(t.Supported ? $"{t.Level}%" : t.Reason)}");
            if (t.Supported)
            {
                t.Level.ShouldBeInRange(0, 100);
                Brightness.Set(t.Id, t.Level).ShouldBeTrue();
            }
            else
            {
                t.Reason.ShouldNotBeNullOrWhiteSpace();
            }
        }
    }
}
