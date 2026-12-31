using core.Helpers;

namespace test.Helpers;

public class PdhCounterSetTests
{
    [Fact]
    public void Collect_ShouldReadCounterValues()
    {
        using var set = new PdhCounterSet([@"\Memory\Available MBytes"]);
        Assert.True(set.IsValid);

        set.WarmUp();
        double[]? values = set.Collect();

        Assert.NotNull(values);
        Assert.Single(values!);
        Assert.True(values![0] > 0, $"Expected a plausible MB value, got {values[0]}");
    }

    [Fact]
    public void Collect_WithUnresolvablePath_ShouldBeInvalid()
    {
        using var set = new PdhCounterSet([@"\This\Counter\DoesNotExist"]);
        Assert.False(set.IsValid);
        Assert.Null(set.Collect());
    }
}
