// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Windows.Controls;
using HTerminal.Configuration;
using HTerminal.Core.Models;
using HTerminal.Engine;
using HTerminal.Rendering;

namespace HTerminal.App.Models;

public sealed class PaneNode : IDisposable
{
    public string Id { get; } = Guid.NewGuid().ToString("N");
    public PaneNode? Parent { get; set; }

    public TerminalProfile? Profile { get; set; }
    public TerminalSession? Session { get; set; }
    public TerminalViewportControl? Viewport { get; set; }

    public Orientation? SplitOrientation { get; set; }
    public double SplitRatio { get; set; } = 0.5;
    public PaneNode? FirstChild { get; set; }
    public PaneNode? SecondChild { get; set; }

    public bool IsLeaf => FirstChild is null && SecondChild is null;

    public static PaneNode CreateLeaf(
        TerminalProfile profile,
        AppSettings settings,
        Action<TerminalViewportControl> onViewportFocused,
        Action<string, TerminalProfile> onCommand,
        string? workingDirOverride = null)
    {
        var effectiveProfile = string.IsNullOrWhiteSpace(workingDirOverride)
            ? profile
            : new TerminalProfile
            {
                Id = profile.Id,
                Name = profile.Name,
                CommandLine = profile.CommandLine,
                Arguments = profile.Arguments,
                WorkingDirectory = workingDirOverride,
                IconGlyph = profile.IconGlyph,
                StartupCommand = profile.StartupCommand,
                ThemeId = profile.ThemeId,
                EnvironmentVariables = new Dictionary<string, string>(profile.EnvironmentVariables, StringComparer.OrdinalIgnoreCase),
                IsAutoDiscovered = profile.IsAutoDiscovered,
                IsDefault = profile.IsDefault
            };

        var session = new TerminalSession(effectiveProfile, 120, 32, settings.ScrollbackLines);
        var viewport = new TerminalViewportControl();
        viewport.ApplySettings(settings);
        viewport.AttachSession(session);

        var node = new PaneNode
        {
            Profile = effectiveProfile,
            Session = session,
            Viewport = viewport
        };

        viewport.PaneFocused += (sender, _) =>
        {
            if (sender is TerminalViewportControl vp)
                onViewportFocused(vp);
        };
        viewport.CommandSubmitted += (_, cmd) => onCommand(cmd, effectiveProfile);
        return node;
    }

    public PaneNode Split(
        Orientation orientation,
        TerminalProfile newProfile,
        AppSettings settings,
        Action<TerminalViewportControl> onViewportFocused,
        Action<string, TerminalProfile> onCommand)
    {
        if (!IsLeaf) throw new InvalidOperationException("Only leaf panes can be split.");

        var existingClone = new PaneNode
        {
            Parent = this,
            Profile = Profile,
            Session = Session,
            Viewport = Viewport
        };

        string? inheritedDir = Session?.CurrentWorkingDirectory;
        var newLeaf = CreateLeaf(newProfile, settings, onViewportFocused, onCommand, inheritedDir);
        newLeaf.Parent = this;

        Profile = null;
        Session = null;
        Viewport = null;

        SplitOrientation = orientation;
        SplitRatio = 0.5;
        FirstChild = existingClone;
        SecondChild = newLeaf;
        return newLeaf;
    }

    public PaneNode? FindLeafByViewport(TerminalViewportControl viewport)
    {
        foreach (var leaf in EnumerateLeaves())
        {
            if (ReferenceEquals(leaf.Viewport, viewport))
                return leaf;
        }
        return null;
    }

    public SavedPaneState ToSavedState(string fallbackProfileId)
    {
        if (IsLeaf)
        {
            return new SavedPaneState
            {
                IsLeaf = true,
                ProfileId = Profile?.Id ?? fallbackProfileId,
                WorkingDirectory = Session?.CurrentWorkingDirectory ?? Profile?.WorkingDirectory ?? "%USERPROFILE%"
            };
        }

        return new SavedPaneState
        {
            IsLeaf = false,
            SplitOrientation = SplitOrientation == Orientation.Vertical ? "Vertical" : "Horizontal",
            SplitRatio = SplitRatio,
            FirstChild = FirstChild?.ToSavedState(fallbackProfileId),
            SecondChild = SecondChild?.ToSavedState(fallbackProfileId)
        };
    }

    public static PaneNode CreateFromSavedState(
        SavedPaneState saved,
        Func<string, TerminalProfile> resolveProfile,
        AppSettings settings,
        Action<TerminalViewportControl> onViewportFocused,
        Action<string, TerminalProfile> onCommand)
    {
        if (saved.IsLeaf || saved.FirstChild is null || saved.SecondChild is null)
        {
            var prof = resolveProfile(saved.ProfileId);
            return CreateLeaf(prof, settings, onViewportFocused, onCommand, saved.WorkingDirectory);
        }

        var first = CreateFromSavedState(saved.FirstChild, resolveProfile, settings, onViewportFocused, onCommand);
        var second = CreateFromSavedState(saved.SecondChild, resolveProfile, settings, onViewportFocused, onCommand);

        var container = new PaneNode
        {
            SplitOrientation = string.Equals(saved.SplitOrientation, "Vertical", StringComparison.OrdinalIgnoreCase)
                ? Orientation.Vertical
                : Orientation.Horizontal,
            SplitRatio = Math.Clamp(saved.SplitRatio, 0.15, 0.85),
            FirstChild = first,
            SecondChild = second
        };
        first.Parent = container;
        second.Parent = container;
        return container;
    }

    public IEnumerable<PaneNode> EnumerateLeaves()
    {
        if (IsLeaf)
        {
            yield return this;
            yield break;
        }

        if (FirstChild is not null)
            foreach (var leaf in FirstChild.EnumerateLeaves())
                yield return leaf;

        if (SecondChild is not null)
            foreach (var leaf in SecondChild.EnumerateLeaves())
                yield return leaf;
    }

    public void Dispose()
    {
        Session?.Dispose();
        FirstChild?.Dispose();
        SecondChild?.Dispose();
    }
}

public sealed class TabItemModel : IDisposable
{
    public string Id { get; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; }
    public PaneNode RootPane { get; set; }
    public PaneNode ActivePane { get; set; }

    public TabItemModel(string title, PaneNode rootPane)
    {
        Title = title;
        RootPane = rootPane;
        ActivePane = rootPane.EnumerateLeaves().First();
    }

    public void Dispose() => RootPane.Dispose();
}
