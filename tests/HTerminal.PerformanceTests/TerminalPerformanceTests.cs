using System.Diagnostics;
using System.Text;
using HTerminal.Arabic;
using HTerminal.Engine;
using HTerminal.Platform.Windows;
using Xunit;

namespace HTerminal.PerformanceTests;

public sealed class TerminalPerformanceTests
{
    [Fact]
    public void StressTest_OneMillionCharactersThroughput()
    {
        var state = new TerminalState(120, 40, maxScrollback: 5000);
        var parser = new VtParser(state);

        byte[] chunk = Encoding.UTF8.GetBytes(new string('A', 99) + "\n");
        var sw = Stopwatch.StartNew();
        for (int i = 0; i < 10_000; i++)
            parser.Feed(chunk);
        sw.Stop();

        Assert.Equal(5000, state.ActiveBuffer.ScrollbackCount);
        Assert.True(sw.ElapsedMilliseconds < 5_000, $"1M char parse took {sw.ElapsedMilliseconds}ms");
    }

    [Fact]
    public void ScrollbackRingBuffer_FiftyThousandLinesBoundedO1Access()
    {
        var buffer = new TerminalBuffer(120, 32, maxScrollback: 10_000);
        var sw = Stopwatch.StartNew();
        for (int i = 0; i < 50_000; i++)
            buffer.ScrollUp(1, pushToScrollback: true);

        for (int i = 0; i < 10_000; i += 100)
            _ = buffer.GetViewportSnapshot(i);
        sw.Stop();

        Assert.Equal(10_000, buffer.ScrollbackCount);
        Assert.True(sw.ElapsedMilliseconds < 2_000, $"50k scroll + O(1) snapshots took {sw.ElapsedMilliseconds}ms");
    }

    [Fact]
    public void Benchmark_ArabicLayoutTenThousandMixedLines()
    {
        var engine = new ArabicTextLayoutEngine();
        string sample = @"مرحبا Hello 123 C:\Users\Hayder\Desktop";

        var sw = Stopwatch.StartNew();
        for (int i = 0; i < 10_000; i++)
        {
            var layout = engine.LayoutLine(sample, true, true);
            Assert.Equal(sample, layout.LogicalText);
        }
        sw.Stop();

        Assert.True(sw.ElapsedMilliseconds < 5_000, $"10k Arabic layouts took {sw.ElapsedMilliseconds}ms");
    }

    [Fact]
    public void Benchmark_DirectWriteArabicMeasurement()
    {
        if (!OperatingSystem.IsWindows()) return;

        var sw = Stopwatch.StartNew();
        for (int i = 0; i < 500; i++)
        {
            var m = DirectWriteInterop.MeasureText("السَّلَامُ عَلَيْكُمْ Hello 123", "Segoe UI", 14f, true);
            Assert.NotNull(m);
        }
        sw.Stop();

        Assert.True(sw.ElapsedMilliseconds < 5_000, $"500 DirectWrite Arabic layouts took {sw.ElapsedMilliseconds}ms");
    }
}
