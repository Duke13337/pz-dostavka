namespace Delivery.Tests;

public class ProjectSmokeTests
{
    [Fact]
    public void Core_assembly_is_loaded()
    {
        var assembly = typeof(Delivery.Core.Data.AppDbContext).Assembly;
        Assert.Equal("Delivery.Core", assembly.GetName().Name);
    }
}
