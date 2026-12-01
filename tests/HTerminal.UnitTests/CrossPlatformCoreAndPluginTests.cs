// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.IO;
using System.Text.Json;
using HTerminal.Core;
using HTerminal.Core.Abstractions;
using HTerminal.Core.Models;
using HTerminal.Diagnostics;
using HTerminal.Plugins;
using Xunit;

namespace HTerminal.UnitTests;

public sealed class CrossPlatformCoreAndPluginTests
{
    private sealed class MockPluginContext : IPluginContext
    {
        public string? LastSent { get; private set; }
        public string? LastNotification { get; private set; }

        public void SendTextToActiveSession(string text) => LastSent = text;
        public void ShowNotification(string title, string message) => LastNotification = $"{title}: {message}";
        public PlatformCapabilityReport? GetPlatformCapabilities() => PtyBackendRegistry.Capabilities?.GetReport();
    }

    [Fact]
    public void AppMetadata_MatchesHayderFuadCopyrightAndPhone()
    {
        Assert.Equal("H-Terminal", AppMetadata.ProductName);
        Assert.Equal("A Modern Cross-Platform Terminal Emulator", AppMetadata.Subtitle);
        Assert.Equal("Hayder Fuad", AppMetadata.Developer);
        Assert.Equal("+967776797221", AppMetadata.Phone);
        Assert.Contains("Hayder Fuad", AppMetadata.CopyrightNotice);
        Assert.False(string.IsNullOrWhiteSpace(AppMetadata.GetVersionString()));
    }

    [Fact]
    public void AppPaths_ExpandsTildeAndEnvVarsAcrossPlatforms()
    {
        string home = AppPaths.GetDefaultHomeDirectory();
        string expandedTilde = AppPaths.ExpandPathVariables("~/projects");
        Assert.StartsWith(home, expandedTilde);

        Environment.SetEnvironmentVariable("HTERMINAL_TEST_VAR", "TestFolder");
        try
        {
            string expandedEnv = AppPaths.ExpandPathVariables("$HTERMINAL_TEST_VAR/sub");
            Assert.Contains("TestFolder", expandedEnv);
        }
        finally
        {
            Environment.SetEnvironmentVariable("HTERMINAL_TEST_VAR", null);
        }
    }

    [Fact]
    public void PluginManager_LoadsBuiltInPluginsAndExecutesSafely()
    {
        var manager = new PluginManager();
        var ctx = new MockPluginContext();
        manager.LoadBuiltInAndLocalPlugins(ctx, customPluginDirectory: Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")));

        Assert.True(manager.LoadedPlugins.Count >= 2);
        Assert.True(manager.Commands.Count >= 2);

        foreach (var cmd in manager.Commands)
            cmd.Execute(ctx);

        Assert.False(string.IsNullOrWhiteSpace(ctx.LastSent ?? ctx.LastNotification));
    }

    [Fact]
    public void StructuredLogger_WritesBoundedJsonlEntriesLocally()
    {
        string dir = Path.Combine(Path.GetTempPath(), "hterm-log-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var logger = new StructuredLogger(dir);
            logger.LogInfo("TestCat", "Structured Arabic log مرحبا");
            Assert.Single(logger.GetRecentEntries());
            Assert.Single(Directory.GetFiles(dir, "*.jsonl"));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void AppSettings_VisibleToolbarItems_RoundTripsThroughJson()
    {
        var settings = new AppSettings
        {
            VisibleToolbarItems = ["Search", "Palette", "About"]
        };
        string json = JsonSerializer.Serialize(settings);
        var loaded = JsonSerializer.Deserialize<AppSettings>(json);
        Assert.NotNull(loaded);
        Assert.Equal(["Search", "Palette", "About"], loaded!.VisibleToolbarItems);
    }
}
