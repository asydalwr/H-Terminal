// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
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

public sealed record DiscoveredExternalPlugin(
    string FilePath,
    string FileName,
    string Sha256Hex,
    bool IsTrusted,
    string Status);

public sealed class PluginManager
{
    private readonly object _lock = new();
    private readonly List<IHTerminalPlugin> _loadedPlugins = [];
    private readonly List<PluginCommandDescriptor> _commands = [];
    private readonly List<DiscoveredExternalPlugin> _discoveredExternal = [];
    private readonly List<AssemblyLoadContext> _externalContexts = [];
    private readonly HashSet<string> _pluginIds = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _commandIds = new(StringComparer.OrdinalIgnoreCase);
    private readonly StructuredLogger _logger;
    private IPluginContext? _context;

    public IReadOnlyList<IHTerminalPlugin> LoadedPlugins
    {
        get { lock (_lock) return _loadedPlugins.ToArray(); }
    }

    public IReadOnlyList<PluginCommandDescriptor> Commands
    {
        get { lock (_lock) return _commands.ToArray(); }
    }

    public IReadOnlyList<DiscoveredExternalPlugin> DiscoveredExternalPlugins
    {
        get { lock (_lock) return _discoveredExternal.ToArray(); }
    }

    public PluginManager(StructuredLogger? logger = null)
    {
        _logger = logger ?? StructuredLogger.Default;
    }

    public void LoadBuiltInAndLocalPlugins(
        IPluginContext context,
        string? customPluginDirectory = null,
        IReadOnlyCollection<string>? trustedSha256Hashes = null)
    {
        lock (_lock)
        {
            _context = context;
            _loadedPlugins.Clear();
            _commands.Clear();
            _discoveredExternal.Clear();
            _pluginIds.Clear();
            _commandIds.Clear();

            foreach (var oldAlc in _externalContexts)
            {
                try { oldAlc.Unload(); } catch { }
            }
            _externalContexts.Clear();
        }

        RegisterPlugin(new SystemDiagnosticsPlugin());
        RegisterPlugin(new TimestampInsertPlugin());

        string pluginDir = customPluginDirectory ?? AppPaths.GetPluginsDirectory();
        if (!Directory.Exists(pluginDir) || AppPaths.IsSymlinkOrReparsePoint(pluginDir))
            return;

        var trustedSet = new HashSet<string>(
            trustedSha256Hashes ?? Array.Empty<string>(),
            StringComparer.OrdinalIgnoreCase);

        foreach (var dllPath in Directory.EnumerateFiles(pluginDir, "*.HTerminalPlugin.dll", SearchOption.TopDirectoryOnly))
        {
            try
            {
                if (AppPaths.IsSymlinkOrReparsePoint(dllPath))
                {
                    RecordExternal(dllPath, string.Empty, false, "Blocked (symlink)");
                    _logger.LogWarning("PluginManager", $"Blocked symlink plugin '{dllPath}'.");
                    continue;
                }

                if (!IsSafeFilePermissions(dllPath))
                {
                    RecordExternal(dllPath, string.Empty, false, "Blocked (writable permissions)");
                    _logger.LogWarning("PluginManager", $"Blocked plugin '{dllPath}' due to unsafe group/world write permissions.");
                    continue;
                }

                string sha256 = ComputeSha256Hex(dllPath);
                if (!trustedSet.Contains(sha256))
                {
                    RecordExternal(dllPath, sha256, false, "Blocked (awaiting user opt-in)");
                    _logger.LogWarning("PluginManager", $"External plugin '{Path.GetFileName(dllPath)}' (SHA256={sha256[..12]}...) blocked until explicitly trusted in Settings.");
                    continue;
                }

                var alc = new AssemblyLoadContext(
                    $"HTerminalPlugin_{Path.GetFileNameWithoutExtension(dllPath)}_{sha256[..8]}",
                    isCollectible: true);
                Assembly asm = alc.LoadFromAssemblyPath(dllPath);

                Type?[] types;
                try
                {
                    types = asm.GetTypes();
                }
                catch (ReflectionTypeLoadException rtle)
                {
                    types = rtle.Types;
                }

                int loadedCount = 0;
                foreach (var type in types)
                {
                    if (type is null || type.IsAbstract || type.IsGenericTypeDefinition)
                        continue;
                    if (!typeof(IHTerminalPlugin).IsAssignableFrom(type))
                        continue;
                    if (type.GetConstructor(Type.EmptyTypes) is null)
                        continue;

                    if (Activator.CreateInstance(type) is IHTerminalPlugin plugin)
                    {
                        if (RegisterPlugin(plugin))
                            loadedCount++;
                    }
                }

                if (loadedCount > 0)
                {
                    lock (_lock) _externalContexts.Add(alc);
                    RecordExternal(dllPath, sha256, true, "Loaded (trusted)");
                }
                else
                {
                    alc.Unload();
                    RecordExternal(dllPath, sha256, true, "No valid plugin entry point");
                }
            }
            catch (Exception ex)
            {
                RecordExternal(dllPath, string.Empty, false, $"Error: {ex.Message}");
                _logger.LogWarning("PluginManager", $"Failed loading plugin '{dllPath}': {ex.Message}");
            }
        }
    }

    public bool RegisterPlugin(IHTerminalPlugin plugin)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        if (string.IsNullOrWhiteSpace(plugin.Id))
            return false;

        lock (_lock)
        {
            if (_pluginIds.Contains(plugin.Id))
            {
                _logger.LogWarning("PluginManager", $"Duplicate plugin ID '{plugin.Id}' skipped.");
                return false;
            }
        }

        IPluginContext? ctx;
        lock (_lock) ctx = _context;

        if (ctx is not null)
        {
            try
            {
                plugin.Initialize(ctx);
            }
            catch (Exception ex)
            {
                _logger.LogError("PluginManager", $"Plugin '{plugin.Id}' failed to initialize.", ex);
                return false;
            }
        }

        IReadOnlyList<PluginCommandDescriptor>? pluginCommands;
        try
        {
            pluginCommands = plugin.GetCommands();
        }
        catch (Exception ex)
        {
            _logger.LogError("PluginManager", $"Plugin '{plugin.Id}' failed in GetCommands().", ex);
            return false;
        }

        lock (_lock)
        {
            if (!_pluginIds.Add(plugin.Id))
                return false;

            _loadedPlugins.Add(plugin);
            if (pluginCommands is not null)
            {
                foreach (var cmd in pluginCommands)
                {
                    if (cmd is null || string.IsNullOrWhiteSpace(cmd.CommandId))
                        continue;
                    string key = $"{plugin.Id}:{cmd.CommandId}";
                    if (_commandIds.Add(key))
                        _commands.Add(cmd);
                }
            }
        }

        _logger.LogInfo("PluginManager", $"Loaded plugin '{plugin.Name}' v{plugin.Version} ({plugin.Id}).");
        return true;
    }

    public static string ComputeSha256Hex(string filePath)
    {
        using var stream = File.OpenRead(filePath);
        byte[] hash = SHA256.HashData(stream);
        return Convert.ToHexString(hash);
    }

    private void RecordExternal(string path, string sha256, bool trusted, string status)
    {
        lock (_lock)
        {
            _discoveredExternal.Add(new DiscoveredExternalPlugin(path, Path.GetFileName(path), sha256, trusted, status));
        }
    }

    private static bool IsSafeFilePermissions(string path)
    {
        if (OperatingSystem.IsWindows())
            return true;

        try
        {
            UnixFileMode mode = File.GetUnixFileMode(path);
            return !mode.HasFlag(UnixFileMode.GroupWrite) && !mode.HasFlag(UnixFileMode.OtherWrite);
        }
        catch
        {
            return false;
        }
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
            "عرض معلومات النظام و PTY (Platform Diagnostics)",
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
            "إدراج الطابع الزمني الحالي UTC (Insert ISO Timestamp)",
            ctx => ctx.SendTextToActiveSession(DateTimeOffset.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ")))
    ];
}
