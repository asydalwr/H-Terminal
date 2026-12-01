// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Reflection;
using System.Runtime.Loader;
using HTerminal.Core;
using HTerminal.Core.Abstractions;
using HTerminal.Diagnostics;

namespace HTerminal.Plugins;

public sealed record PluginCommandDescriptor(
    string PluginId,
    string CommandId,
    string DisplayName,
    Action<IPluginContext> Execute);

public interface IPluginContext
{
    void SendTextToActiveSession(string text);
    void ShowNotification(string title, string message);
    PlatformCapabilityReport? GetPlatformCapabilities();
}

public interface IHTerminalPlugin
{
    string Id { get; }
    string Name { get; }
    string Version { get; }
    string Author { get; }
    string Description { get; }

    void Initialize(IPluginContext context);
    IReadOnlyList<PluginCommandDescriptor> GetCommands();
}

public sealed class PluginManager
{
    private readonly List<IHTerminalPlugin> _loadedPlugins = [];
    private readonly List<PluginCommandDescriptor> _commands = [];
    private readonly StructuredLogger _logger;
    private IPluginContext? _context;

    public IReadOnlyList<IHTerminalPlugin> LoadedPlugins => _loadedPlugins;
    public IReadOnlyList<PluginCommandDescriptor> Commands => _commands;

    public PluginManager(StructuredLogger? logger = null)
    {
        _logger = logger ?? StructuredLogger.Default;
    }

    public void LoadBuiltInAndLocalPlugins(IPluginContext context, string? customPluginDirectory = null)
    {
        _context = context;
        _loadedPlugins.Clear();
        _commands.Clear();

        RegisterPlugin(new SystemDiagnosticsPlugin());
        RegisterPlugin(new TimestampInsertPlugin());

        string pluginDir = customPluginDirectory ?? AppPaths.GetPluginsDirectory();
        if (!Directory.Exists(pluginDir))
            return;

        foreach (var dllPath in Directory.EnumerateFiles(pluginDir, "*.HTerminalPlugin.dll", SearchOption.TopDirectoryOnly))
        {
            try
            {
                var alc = new AssemblyLoadContext($"HTerminalPlugin_{Path.GetFileNameWithoutExtension(dllPath)}", isCollectible: false);
                Assembly asm = alc.LoadFromAssemblyPath(dllPath);
                foreach (var type in asm.GetTypes())
                {
                    if (!type.IsAbstract && typeof(IHTerminalPlugin).IsAssignableFrom(type))
                    {
                        if (Activator.CreateInstance(type) is IHTerminalPlugin plugin)
                            RegisterPlugin(plugin);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning("PluginManager", $"Failed loading plugin '{dllPath}': {ex.Message}");
            }
        }
    }

    public void RegisterPlugin(IHTerminalPlugin plugin)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        if (_context is not null)
        {
            try
            {
                plugin.Initialize(_context);
            }
            catch (Exception ex)
            {
                _logger.LogError("PluginManager", $"Plugin '{plugin.Id}' failed to initialize.", ex);
                return;
            }
        }

        _loadedPlugins.Add(plugin);
        foreach (var cmd in plugin.GetCommands())
            _commands.Add(cmd);

        _logger.LogInfo("PluginManager", $"Loaded plugin '{plugin.Name}' v{plugin.Version} ({plugin.Id}).");
    }
}

internal sealed class SystemDiagnosticsPlugin : IHTerminalPlugin
{
    public string Id => "hterminal.builtin.diagnostics";
    public string Name => "System & PTY Diagnostics";
    public string Version => "2.0.0";
    public string Author => AppMetadata.Developer;
    public string Description => "Displays current OS, Desktop Environment, Architecture, and PTY Backend status.";

    public void Initialize(IPluginContext context) { }

    public IReadOnlyList<PluginCommandDescriptor> GetCommands() =>
    [
        new PluginCommandDescriptor(
            Id,
            "show-platform-info",
            "إضافة: عرض معلومات النظام و PTY (Platform Diagnostics)",
            ctx =>
            {
                var cap = ctx.GetPlatformCapabilities();
                string msg = cap is null
                    ? $"{Environment.OSVersion} | {System.Runtime.InteropServices.RuntimeInformation.OSArchitecture}"
                    : $"النظام: {cap.ReleaseName}\nالبيئة: {cap.DesktopEnvironment} ({cap.DisplayServer})\nالمعمارية: {cap.Architecture}\nمحرك الطرفية: {cap.PtyBackendName}";
                ctx.ShowNotification("H-Terminal — معلومات النظام", msg);
            })
    ];
}

internal sealed class TimestampInsertPlugin : IHTerminalPlugin
{
    public string Id => "hterminal.builtin.timestamp";
    public string Name => "ISO Timestamp Inserter";
    public string Version => "2.0.0";
    public string Author => AppMetadata.Developer;
    public string Description => "Inserts current UTC ISO-8601 timestamp into the active terminal session.";

    public void Initialize(IPluginContext context) { }

    public IReadOnlyList<PluginCommandDescriptor> GetCommands() =>
    [
        new PluginCommandDescriptor(
            Id,
            "insert-iso-timestamp",
            "إضافة: إدراج الطابع الزمني الحالي (Insert ISO Timestamp)",
            ctx => ctx.SendTextToActiveSession(DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss")))
    ];
}
