// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Reflection;
using System.Text.RegularExpressions;

namespace HTerminal.Core;

public static class AppMetadata
{
    public const string ProductName = "H-Terminal";
    public const string Subtitle = "A Modern Cross-Platform Terminal Emulator";
    public const string Developer = "Hayder Fuad";
    public const string CopyrightNotice = "Copyright © 2026 Hayder Fuad.";
    public const string CopyrightNoticeFull = "Copyright © 2026 Hayder Fuad. All Rights Reserved.";
    public const string Phone = "+967776797221";

    public static string GetVersionString(Assembly? entryAssembly = null)
    {
        var asm = entryAssembly ?? Assembly.GetEntryAssembly() ?? typeof(AppMetadata).Assembly;
        var info = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(info))
        {
            int plusIdx = info.IndexOf('+');
            return plusIdx > 0 ? info[..plusIdx] : info;
        }
        return asm.GetName().Version?.ToString(3) ?? "2.0.0";
    }
}

public static partial class AppPaths
{
    [GeneratedRegex(@"%([A-Za-z_][A-Za-z0-9_]*)%")]
    private static partial Regex WindowsEnvRegex();

    [GeneratedRegex(@"\$([A-Za-z_][A-Za-z0-9_]*)")]
    private static partial Regex UnixEnvRegex();

    public static string GetDefaultHomeDirectory()
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrWhiteSpace(home) && Directory.Exists(home))
            return home;
        return Environment.CurrentDirectory;
    }

    public static string GetConfigDirectory()
    {
        if (OperatingSystem.IsWindows())
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "HTerminal");
        }

        string? xdgConfig = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        string baseDir = !string.IsNullOrWhiteSpace(xdgConfig)
            ? xdgConfig
            : Path.Combine(GetDefaultHomeDirectory(), ".config");
        return Path.Combine(baseDir, "hterminal");
    }

    public static string GetDataDirectory()
    {
        if (OperatingSystem.IsWindows())
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "HTerminal");
        }

        string? xdgData = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        string baseDir = !string.IsNullOrWhiteSpace(xdgData)
            ? xdgData
            : Path.Combine(GetDefaultHomeDirectory(), ".local", "share");
        return Path.Combine(baseDir, "hterminal");
    }

    public static string GetPluginsDirectory() => Path.Combine(GetDataDirectory(), "plugins");
    public static string GetLogsDirectory() => Path.Combine(GetDataDirectory(), "logs");

    public static string ExpandPathVariables(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return GetDefaultHomeDirectory();

        string result = raw.Trim();
        if (result == "~" || result.StartsWith("~/") || result.StartsWith("~\\"))
        {
            string rest = result.Length > 1 ? result[2..].TrimStart('/', '\\') : string.Empty;
            result = string.IsNullOrEmpty(rest)
                ? GetDefaultHomeDirectory()
                : Path.Combine(GetDefaultHomeDirectory(), rest);
        }

        result = WindowsEnvRegex().Replace(result, m =>
        {
            string name = m.Groups[1].Value;
            if (string.Equals(name, "USERPROFILE", StringComparison.OrdinalIgnoreCase) && !OperatingSystem.IsWindows())
                return GetDefaultHomeDirectory();
            return Environment.GetEnvironmentVariable(name) ?? m.Value;
        });

        result = UnixEnvRegex().Replace(result, m =>
            Environment.GetEnvironmentVariable(m.Groups[1].Value) ?? m.Value);

        return result;
    }
}
