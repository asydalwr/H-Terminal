// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Net;
using System.Text;
using HTerminal.Core.Models;

namespace HTerminal.Services;

public static class ExportService
{
    public static void ExportAsText(string logicalDump, string filePath)
    {
        File.WriteAllText(filePath, logicalDump, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
    }

    public static void ExportAsHtml(string logicalDump, string title, string backgroundHex, string foregroundHex, string filePath)
    {
        // Strictly sanitize CSS colors via TerminalColor.FromHex to prevent CSS/HTML injection
        var bg = TerminalColor.FromHex(backgroundHex);
        var fg = TerminalColor.FromHex(foregroundHex);
        string safeBg = bg.Kind == ColorKind.Rgb ? $"#{bg.R:X2}{bg.G:X2}{bg.B:X2}" : "#12141A";
        string safeFg = fg.Kind == ColorKind.Rgb ? $"#{fg.R:X2}{fg.G:X2}{fg.B:X2}" : "#E8ECF2";

        var sb = new StringBuilder();
        sb.AppendLine("<!DOCTYPE html>");
        sb.AppendLine("<html lang=\"ar\" dir=\"auto\">");
        sb.AppendLine("<head>");
        sb.AppendLine("  <meta charset=\"utf-8\" />");
        sb.AppendLine($"  <title>{WebUtility.HtmlEncode(title)} - H-Terminal Export</title>");
        sb.AppendLine("  <style>");
        sb.AppendLine($"    body {{ background: {safeBg}; color: {safeFg}; font-family: 'Cascadia Mono', Consolas, 'Segoe UI', monospace; padding: 24px; line-height: 1.5; }}");
        sb.AppendLine("    pre { white-space: pre-wrap; word-break: break-word; unicode-bidi: plaintext; }");
        sb.AppendLine("  </style>");
        sb.AppendLine("</head>");
        sb.AppendLine("<body>");
        sb.AppendLine($"  <h2>{WebUtility.HtmlEncode(title)}</h2>");
        sb.AppendLine($"  <pre dir=\"auto\">{WebUtility.HtmlEncode(logicalDump)}</pre>");
        sb.AppendLine("</body>");
        sb.AppendLine("</html>");
        File.WriteAllText(filePath, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
    }
}
