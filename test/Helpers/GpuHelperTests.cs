using core.Helpers;

namespace test.Helpers;

public class GpuHelperTests
{
    [Fact]
    public void GetStats_ShouldReturnValidValues()
    {
        using var helper = new GpuHelper();

        // The PDH queries are built in the background; give them a moment.
        (double usage, double vramMB) = (0, 0);
        for (int i = 0; i < 20 && usage == 0 && vramMB == 0; i++)
        {
            (usage, vramMB) = helper.GetStats();
            Thread.Sleep(150);
        }

        Assert.InRange(usage, 0.0, 100.0);
        Assert.True(vramMB >= 0, $"VRAM usage should be non-negative, got {vramMB}");
    }

    [Fact]
    public void GetGPUInfo_ShouldReturnValidGpuInfo()
    {
        var (name, driverVer, totalVramMB) = GpuHelper.GetGPUInfo();

        // Either valid GPU info or fallback values — both are acceptable
        if (name != "Unknown GPU")
        {
            Assert.NotEmpty(name?.Trim() ?? string.Empty);
            Assert.NotEmpty(driverVer?.Trim() ?? string.Empty);
            Assert.NotEqual("Unknown Driver Version", driverVer);
            Assert.True(totalVramMB > 0, "GPU with a valid name should report VRAM > 0");
        }
        else
        {
            // Fallback case: no GPU detected
            Assert.Equal("Unknown GPU", name);
            Assert.Equal("Unknown Driver Version", driverVer);
            Assert.Equal(0, totalVramMB);
        }
    }

    [Fact]
    public void GetStats_CalledMultipleTimes_ShouldReturnValidValues()
    {
        using var helper = new GpuHelper();

        for (int i = 0; i < 3; i++)
        {
            (double usage, double vramMB) = helper.GetStats();
            Assert.InRange(usage, 0.0, 100.0);
            Assert.True(vramMB >= 0);
        }
    }

    [Fact]
    public void Dispose_ShouldNotThrow()
    {
        var helper = new GpuHelper();
        var ex = Record.Exception(() => helper.Dispose());
        Assert.Null(ex);
    }

    [Fact]
    public void Dispose_CalledTwice_ShouldNotThrow()
    {
        var helper = new GpuHelper();
        helper.Dispose();
        var ex = Record.Exception(() => helper.Dispose());
        Assert.Null(ex);
    }
}
