namespace Islet.Core.Tests;

public class BrandingTests
{
    [Fact]
    public void Names_are_set()
    {
        Branding.AppName.ShouldBe("Islet");
        Branding.CliName.ShouldBe("isletctl");
    }
}
