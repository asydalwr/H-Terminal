// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using HTerminal.Core;
using HTerminal.Core.Models;

namespace HTerminal.Services;

public sealed record PasteSafetyAssessment(bool RequiresConfirmation, string? WarningMessage);

/// <summary>
/// Enforces H-Terminal security controls: safe paste warnings, path validation,
/// image path verification, and command injection prevention when launching profiles or opening links.
/// </summary>
public static class SecurityGuard
{
    private static readonly HashSet<string> AllowedImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".bmp", ".webp"
    };

    public static PasteSafetyAssessment EvaluatePaste(string text, AppSettings settings)
    {
        if (string.IsNullOrEmpty(text))
            return new PasteSafetyAssessment(false, null);

        bool hasNewlines = text.Contains('\n') || text.Contains('\r');
        if (settings.WarnOnMultiLinePaste && hasNewlines)
        {
            int lineCount = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Length;
            return new PasteSafetyAssessment(
                true,
                $"النص المراد لصقه يحتوي على {lineCount} أسطر وقد يؤدي إلى تنفيذ أوامر متعددة فوراً. هل تريد المتابعة؟");
        }

        if (settings.WarnOnLargePaste && text.Length >= settings.LargePasteThresholdChars)
        {
            return new PasteSafetyAssessment(
                true,
                $"حجم النص المراد لصقه كبير ({text.Length:N0} حرفاً). هل تريد المتابعة باللصق؟");
        }

        return new PasteSafetyAssessment(false, null);
    }

    public static bool IsSafeHttpUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return false;
        return uri.Scheme is "http" or "https";
    }

    public static bool IsValidWorkingDirectory(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return true;
        if (path.IndexOfAny(['|', '&', ';', '`', '\r', '\n']) >= 0) return false;
        string expanded = AppPaths.ExpandPathVariables(path);
        return Directory.Exists(expanded);
    }

    public static bool IsValidExecutablePath(string commandLine)
    {
        if (string.IsNullOrWhiteSpace(commandLine)) return false;
        return commandLine.IndexOfAny(['|', '&', ';', '>', '<', '`', '\r', '\n']) < 0;
    }

    public static bool IsSafeBackgroundImagePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return true;
        if (!Path.IsPathRooted(path) || path.IndexOfAny(['|', '&', ';', '\r', '\n']) >= 0)
            return false;
        string ext = Path.GetExtension(path);
        return AllowedImageExtensions.Contains(ext) && File.Exists(path);
    }
}
