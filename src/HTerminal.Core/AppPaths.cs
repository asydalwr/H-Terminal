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
            return plusIdx >= 0 ? info[..plusIdx] : info;
        }
        return asm.GetName().Version?.ToString(3) ?? "2.0.0";
    }
}

public static partial class AppPaths
{
    [GeneratedRegex(@"%([A-Za-z_][A-Za-z0-9_]*)%|\$([A-Za-z_][A-Za-z0-9_]*)")]
    private static partial Regex SinglePassEnvRegex();

    public static string GetDefaultHomeDirectory()
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrWhiteSpace(home) && Path.IsPathFullyQualified(home) && Directory.Exists(home))
            return home;

        string? envHome = Environment.GetEnvironmentVariable(OperatingSystem.IsWindows() ? "USERPROFILE" : "HOME");
        if (!string.IsNullOrWhiteSpace(envHome) && Path.IsPathFullyQualified(envHome) && Directory.Exists(envHome))
            return envHome;

        return Path.GetTempPath();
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
        string baseDir = IsRootedDirectoryPath(xdgConfig)
            ? xdgConfig!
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
        string baseDir = IsRootedDirectoryPath(xdgData)
            ? xdgData!
            : Path.Combine(GetDefaultHomeDirectory(), ".local", "share");
        return Path.Combine(baseDir, "hterminal");
    }

    public static string GetStateDirectory()
    {
        if (OperatingSystem.IsWindows())
            return GetDataDirectory();

        string? xdgState = Environment.GetEnvironmentVariable("XDG_STATE_HOME");
        string baseDir = IsRootedDirectoryPath(xdgState)
            ? xdgState!
            : Path.Combine(GetDefaultHomeDirectory(), ".local", "state");
        return Path.Combine(baseDir, "hterminal");
    }

    public static string GetPluginsDirectory() => Path.Combine(GetDataDirectory(), "plugins");
    public static string GetLogsDirectory() => Path.Combine(GetStateDirectory(), "logs");

    private static bool IsRootedDirectoryPath(string? value)
        => !string.IsNullOrWhiteSpace(value) && Path.IsPathFullyQualified(value);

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

        // Single-pass replacement prevents chained/double expansion of substituted values.
        result = SinglePassEnvRegex().Replace(result, m =>
        {
            if (m.Groups[1].Success)
            {
                string winName = m.Groups[1].Value;
                if (OperatingSystem.IsWindows())
                    return Environment.GetEnvironmentVariable(winName) ?? m.Value;
                if (string.Equals(winName, "USERPROFILE", StringComparison.OrdinalIgnoreCase))
                    return GetDefaultHomeDirectory();
                return m.Value;
            }

            if (m.Groups[2].Success && !OperatingSystem.IsWindows())
            {
                string unixName = m.Groups[2].Value;
                return Environment.GetEnvironmentVariable(unixName) ?? m.Value;
            }

            return m.Value;
        });

        return result;
    }

    public static void RestrictFilePermissionsToUser(string path)
    {
        if (OperatingSystem.IsWindows() || string.IsNullOrWhiteSpace(path))
            return;

        try
        {
            if (File.Exists(path))
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        catch { }
    }

    public static void RestrictDirectoryPermissionsToUser(string path)
    {
        if (OperatingSystem.IsWindows() || string.IsNullOrWhiteSpace(path))
            return;

        try
        {
            if (Directory.Exists(path))
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        catch { }
    }

    public static bool IsSymlinkOrReparsePoint(string path)
    {
        try
        {
            if (File.Exists(path))
                return File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)
                    || new FileInfo(path).LinkTarget is not null;
            if (Directory.Exists(path))
                return File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)
                    || new DirectoryInfo(path).LinkTarget is not null;
        }
        catch { }
        return false;
    }
}
