using Islet.Platform.SystemInfo;

namespace Islet.Platform.Tests.SystemInfo;

/// <summary>Reads the real machine twice, a second apart, and checks every value is plausible.</summary>
public class SystemReadersTests
{
    [Fact]
    public async Task One_sample_has_every_reading_this_pc_supports()
    {
        using var readers = new SystemReaders();
        readers.Read(DateTimeOffset.UtcNow);
        await Task.Delay(1100, TestContext.Current.CancellationToken);
        var s = readers.Read(DateTimeOffset.UtcNow);

        s.CpuPercent.ShouldBeInRange(0, 100);
        s.CorePercents.Count.ShouldBe(Environment.ProcessorCount);
        s.CorePercents.ShouldAllBe(c => c >= 0 && c <= 100);
        s.MemoryTotalBytes.ShouldBeGreaterThan(1L << 30);
        s.MemoryPercent.ShouldBeInRange(1, 100);
        s.Drives.ShouldContain(d => d.Name.StartsWith("C:", StringComparison.OrdinalIgnoreCase));
        s.UploadBytesPerSecond.ShouldBeGreaterThanOrEqualTo(0);
        s.DownloadBytesPerSecond.ShouldBeGreaterThanOrEqualTo(0);
        if (s.GpuPercent is { } gpu)
        {
            gpu.ShouldBeInRange(0, 100);
        }

        TestContext.Current.SendDiagnosticMessage($"cpu {s.CpuPercent:0.0} gpu {s.GpuPercent:0.0} ram {s.MemoryPercent:0.0} up {s.UploadBytesPerSecond:0} down {s.DownloadBytesPerSecond:0} disk {s.DiskBusyPercent:0.0}");
    }
}
