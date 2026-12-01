// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Text.RegularExpressions;

namespace HTerminal.Services;

public readonly record struct DetectedUrl(int StartIndex, int Length, string Url);

public static partial class UrlDetector
{
    [GeneratedRegex(@"https?://[^\s<>""'()\[\]]+", RegexOptions.Compiled | RegexOptions.IgnoreCase)]
    private static partial Regex HttpUrlRegex();

    public static List<DetectedUrl> FindUrls(string text)
    {
        var results = new List<DetectedUrl>();
        if (string.IsNullOrEmpty(text) || !text.Contains("http", StringComparison.OrdinalIgnoreCase))
            return results;

        foreach (Match m in HttpUrlRegex().Matches(text))
        {
            string trimmed = m.Value.TrimEnd('.', ',', ';', ':', '!', '?');
            if (SecurityGuard.IsSafeHttpUrl(trimmed))
                results.Add(new DetectedUrl(m.Index, trimmed.Length, trimmed));
        }

        return results;
    }
}
