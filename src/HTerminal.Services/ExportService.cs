// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Net;
using System.Text;
using HTerminal.Core;
using HTerminal.Core.Models;

namespace HTerminal.Services;

public static class ExportService
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly UTF8Encoding Utf8WithBom = new(encoderShouldEmitUTF8Identifier: true);

    public static void ExportAsText(string logicalDump, string filePath)
    {
        EnsureSafeTargetPath(filePath);
        File.WriteAllText(filePath, logicalDump, OperatingSystem.IsWindows() ? Utf8WithBom : Utf8NoBom);
        AppPaths.RestrictFilePermissionsToUser(filePath);
    }

    public static void ExportAsHtml(string logicalDump, string title, string backgroundHex, string foregroundHex, string filePath)
    {
        EnsureSafeTargetPath(filePath);
        var bg = TerminalColor.FromHex(backgroundHex);
        var fg = TerminalColor.FromHex(foregroundHex);
        string safeBg = bg.Kind == ColorKind.Rgb ? $"#{bg.R:X2}{bg.G:X2}{bg.B:X2}" : "#060A13";
        string safeFg = fg.Kind == ColorKind.Rgb ? $"#{fg.R:X2}{fg.G:X2}{fg.B:X2}" : "#F8FAFC";

        var sb = new StringBuilder();
        sb.AppendLine("<!DOCTYPE html>");
        sb.AppendLine("<html dir=\"auto\">");
        sb.AppendLine("<head>");
        sb.AppendLine("  <meta charset=\"utf-8\" />");
        sb.AppendLine($"  <title>{WebUtility.HtmlEncode(title)} - H-Terminal Export</title>");
        sb.AppendLine("  <style>");
        sb.AppendLine($"    body {{ background: {safeBg}; color: {safeFg}; font-family: 'JetBrains Mono', 'IBM Plex Sans Arabic', 'Noto Sans Arabic', 'Cascadia Mono', Consolas, monospace; padding: 24px; line-height: 1.5; }}");
        sb.AppendLine("    pre { white-space: pre-wrap; word-break: break-word; unicode-bidi: plaintext; }");
        sb.AppendLine("  </style>");
        sb.AppendLine("</head>");
        sb.AppendLine("<body>");
        sb.AppendLine($"  <h2>{WebUtility.HtmlEncode(title)}</h2>");
        sb.AppendLine($"  <pre dir=\"auto\">{WebUtility.HtmlEncode(logicalDump)}</pre>");
        sb.AppendLine("</body>");
        sb.AppendLine("</html>");
        File.WriteAllText(filePath, sb.ToString(), Utf8NoBom);
        AppPaths.RestrictFilePermissionsToUser(filePath);
    }

    public static void ExportAsMarkdown(string logicalDump, string title, string filePath)
    {
        EnsureSafeTargetPath(filePath);
        int maxRun = 2;
        int curRun = 0;
        foreach (char c in logicalDump)
        {
            if (c == '`') { curRun++; if (curRun > maxRun) maxRun = curRun; }
            else curRun = 0;
        }
        string fence = new('`', maxRun + 1);
        string safeTitle = title.Replace('\r', ' ').Replace('\n', ' ').Trim();
        string content = $"# {safeTitle}\n\n{fence}text\n{logicalDump}\n{fence}\n";
        File.WriteAllText(filePath, content, Utf8NoBom);
        AppPaths.RestrictFilePermissionsToUser(filePath);
    }

    private static void EnsureSafeTargetPath(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            throw new ArgumentException("Export path cannot be empty.", nameof(filePath));
        if (AppPaths.IsSymlinkOrReparsePoint(filePath))
            throw new IOException("Refusing to overwrite symbolic link.");
        string? dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);
    }
}
