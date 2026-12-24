// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Text;
using HTerminal.Core;
using HTerminal.Core.Models;

namespace HTerminal.Services;

public sealed record PasteSafetyAssessment(bool RequiresConfirmation, string? WarningMessage);

/// <summary>
/// Enforces H-Terminal security controls: safe paste warnings (including escape/bracketed-paste
/// breakout detection), fully-qualified path validation, UNC/NTLM leak blocking,
/// image path verification, and URL userinfo phishing rejection.
/// </summary>
public static class SecurityGuard
{
    private static readonly HashSet<string> AllowedImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".bmp", ".webp"
    };

    private static readonly char[] DangerousPathChars = ['|', '&', ';', '>', '<', '`', '\r', '\n', '\0', '\t', '\u2028', '\u2029'];

    public static PasteSafetyAssessment EvaluatePaste(string text, AppSettings settings)
    {
        if (string.IsNullOrEmpty(text))
            return new PasteSafetyAssessment(false, null);

        bool hasEscapeOrBreakout = text.Contains('\x1b')
            || text.Contains('\u009B')
            || text.Contains("\x1b[201~", StringComparison.Ordinal)
            || text.Contains("\u009B201~", StringComparison.Ordinal);

        if (hasEscapeOrBreakout)
        {
            return new PasteSafetyAssessment(
                true,
                "النص المراد لصقه يحتوي على تسلسلات تحكم أو هروب (ESC/CSI) قد تتجاوز حماية اللصق. هل تريد المتابعة بعد إزالتها؟");
        }

        int lineCount = CountLogicalLines(text);
        if (settings.WarnOnMultiLinePaste && lineCount > 1)
        {
            return new PasteSafetyAssessment(
                true,
                $"النص المراد لصقه يحتوي على {lineCount} أسطر وقد يؤدي إلى تنفيذ أوامر متعددة فوراً. هل تريد المتابعة؟");
        }

        int utf8Bytes = Encoding.UTF8.GetByteCount(text);
        if (settings.WarnOnLargePaste && (text.Length >= settings.LargePasteThresholdChars || utf8Bytes >= settings.LargePasteThresholdChars * 2))
        {
            return new PasteSafetyAssessment(
                true,
                $"حجم النص المراد لصقه كبير ({text.Length:N0} حرفاً / {utf8Bytes:N0} بايت). هل تريد المتابعة باللصق؟");
        }

        return new PasteSafetyAssessment(false, null);
    }

    public static bool IsSafeHttpUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return false;

        foreach (char c in url)
        {
            if (char.IsControl(c) || char.IsWhiteSpace(c) || c == '\\')
                return false;
        }

        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return false;

        if (uri.Scheme is not ("http" or "https"))
            return false;

        // Reject userinfo phishing URLs like https://github.com@evil.test
        if (!string.IsNullOrEmpty(uri.UserInfo))
            return false;

        return !string.IsNullOrWhiteSpace(uri.Host);
    }

    public static bool IsUncPath(string path)
    {
        if (string.IsNullOrEmpty(path))
            return false;
        return path.StartsWith(@"\\", StringComparison.Ordinal)
            || path.StartsWith("//", StringComparison.Ordinal);
    }

    public static bool ContainsShellSubstitution(string value)
        => value.Contains("$(", StringComparison.Ordinal)
           || value.Contains("${", StringComparison.Ordinal)
           || value.Contains('`');

    public static bool IsValidWorkingDirectory(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return true;
        if (path.IndexOfAny(DangerousPathChars) >= 0 || ContainsShellSubstitution(path))
            return false;

        string expanded = AppPaths.ExpandPathVariables(path);
        if (IsUncPath(expanded) || !Path.IsPathFullyQualified(expanded))
            return false;

        return !AppPaths.IsSymlinkOrReparsePoint(expanded) && Directory.Exists(expanded);
    }

    public static bool IsValidExecutablePath(string commandLine)
    {
        if (string.IsNullOrWhiteSpace(commandLine)) return false;
        if (commandLine.IndexOfAny(DangerousPathChars) >= 0 || ContainsShellSubstitution(commandLine))
            return false;

        string trimmed = commandLine.Trim();
        if (IsUncPath(trimmed))
            return false;

        return true;
    }

    public static bool IsSafeBackgroundImagePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return true;
        string expanded = AppPaths.ExpandPathVariables(path);

        if (expanded.IndexOfAny(DangerousPathChars) >= 0 || ContainsShellSubstitution(expanded))
            return false;
        if (IsUncPath(expanded) || !Path.IsPathFullyQualified(expanded))
            return false;
        if (AppPaths.IsSymlinkOrReparsePoint(expanded))
            return false;

        string ext = Path.GetExtension(expanded);
        if (!AllowedImageExtensions.Contains(ext) || !File.Exists(expanded))
            return false;

        try
        {
            var info = new FileInfo(expanded);
            // Prevent OOM from enormous background image files (cap at 25 MB).
            return info.Length > 0 && info.Length <= 25 * 1024 * 1024;
        }
        catch
        {
            return false;
        }
    }

    public static string QuotePosixShellPath(string path)
    {
        if (string.IsNullOrEmpty(path))
            return "''";
        return "'" + path.Replace("'", "'\\''") + "'";
    }

    private static int CountLogicalLines(string text)
    {
        int lines = 1;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\r')
            {
                lines++;
                if (i + 1 < text.Length && text[i + 1] == '\n')
                    i++;
            }
            else if (c is '\n' or '\u0085' or '\u2028' or '\u2029' or '\v' or '\f')
            {
                lines++;
            }
        }
        return lines;
    }
}
