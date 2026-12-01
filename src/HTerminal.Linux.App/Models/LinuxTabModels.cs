// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using HTerminal.Configuration;
using HTerminal.Core;
using HTerminal.Core.Abstractions;
using HTerminal.Core.Models;
using HTerminal.Diagnostics;
using HTerminal.Engine;
using HTerminal.Linux.App.Controls;

namespace HTerminal.Linux.App.Models;

public enum PaneSplitDirection
{
    Horizontal, // Side by side
    Vertical    // Stacked top/bottom
}

public sealed class PaneNode : IDisposable
{
    public PaneNode? Parent { get; private set; }
    public PaneSplitDirection SplitDirection { get; private set; }
    public PaneNode? FirstChild { get; private set; }
    public PaneNode? SecondChild { get; private set; }
    public double SplitRatio { get; set; } = 0.5;

    public string? ProfileId { get; set; }
    public TerminalSession? Session { get; private set; }
    public LinuxTerminalControl? TerminalView { get; private set; }

    public bool IsLeaf => FirstChild is null && SecondChild is null;

    public string Title => Session?.ReadState(s => s.WindowTitle) is { Length: > 0 } wt ? wt : "H-Terminal";

    public static PaneNode CreateLeaf(
        TerminalProfile profile,
        AppSettings settings,
        Action<PaneNode> onFocused,
        Action<string> onCommandSubmitted,
        Action? onStateChanged,
        Func<PtyStartOptions, ITerminalPtyProcess>? ptyFactoryOverride = null)
    {
        var node = new PaneNode { ProfileId = profile.Id };
        var session = new TerminalSession(profile, 120, 32, settings.ScrollbackLines, ptyFactoryOverride);
        var control = new LinuxTerminalControl();
        control.ApplySettings(settings);
        control.AttachSession(session);
        control.PaneFocused += (_, _) => onFocused(node);
        control.CommandSubmitted += (_, cmd) => onCommandSubmitted(cmd);
        control.StatusInfoChanged += (_, _) => onStateChanged?.Invoke();

        node.Session = session;
        node.TerminalView = control;
        return node;
    }

    public static PaneNode CreateFromSavedState(
        SavedPaneState saved,
        Func<string, TerminalProfile> resolveProfile,
        AppSettings settings,
        Action<PaneNode> onFocused,
        Action<string> onCommandSubmitted,
        Action? onStateChanged,
        Func<PtyStartOptions, ITerminalPtyProcess>? ptyFactoryOverride = null)
    {
        if (saved.IsLeaf || saved.FirstChild is null || saved.SecondChild is null)
        {
            var profile = resolveProfile(saved.ProfileId ?? settings.DefaultProfileId);
            var clone = new TerminalProfile
            {
                Id = profile.Id,
                Name = profile.Name,
                CommandLine = profile.CommandLine,
                Arguments = profile.Arguments,
                WorkingDirectory = string.IsNullOrWhiteSpace(saved.WorkingDirectory)
                    ? profile.WorkingDirectory
                    : AppPaths.ExpandPathVariables(saved.WorkingDirectory),
                IconGlyph = profile.IconGlyph,
                StartupCommand = profile.StartupCommand,
                ThemeId = profile.ThemeId,
                EnvironmentVariables = new(profile.EnvironmentVariables)
            };
            return CreateLeaf(clone, settings, onFocused, onCommandSubmitted, onStateChanged, ptyFactoryOverride);
        }

        var parent = new PaneNode
        {
            SplitDirection = saved.SplitOrientation == "Vertical" ? PaneSplitDirection.Vertical : PaneSplitDirection.Horizontal,
            SplitRatio = Math.Clamp(saved.SplitRatio, 0.15, 0.85)
        };
        parent.FirstChild = CreateFromSavedState(saved.FirstChild, resolveProfile, settings, onFocused, onCommandSubmitted, onStateChanged, ptyFactoryOverride);
        parent.SecondChild = CreateFromSavedState(saved.SecondChild, resolveProfile, settings, onFocused, onCommandSubmitted, onStateChanged, ptyFactoryOverride);
        parent.FirstChild.Parent = parent;
        parent.SecondChild.Parent = parent;
        return parent;
    }

    public SavedPaneState ToSaveNode()
    {
        if (IsLeaf)
        {
            string? cwd = Session?.ReadState(s => s.CurrentWorkingDirectory);
            return new SavedPaneState
            {
                IsLeaf = true,
                ProfileId = ProfileId ?? string.Empty,
                WorkingDirectory = cwd ?? AppPaths.GetDefaultHomeDirectory()
            };
        }

        return new SavedPaneState
        {
            IsLeaf = false,
            SplitOrientation = SplitDirection == PaneSplitDirection.Vertical ? "Vertical" : "Horizontal",
            SplitRatio = SplitRatio,
            FirstChild = FirstChild?.ToSaveNode(),
            SecondChild = SecondChild?.ToSaveNode()
        };
    }

    public PaneNode Split(
        PaneSplitDirection direction,
        TerminalProfile newProfile,
        AppSettings settings,
        Action<PaneNode> onFocused,
        Action<string> onCommandSubmitted,
        Action? onStateChanged,
        Func<PtyStartOptions, ITerminalPtyProcess>? ptyFactoryOverride = null)
    {
        if (!IsLeaf || Session is null || TerminalView is null)
            throw new InvalidOperationException("Only leaf panes can be split.");

        var existingLeaf = new PaneNode
        {
            Parent = this,
            ProfileId = ProfileId,
            Session = Session,
            TerminalView = TerminalView
        };

        var newLeaf = CreateLeaf(newProfile, settings, onFocused, onCommandSubmitted, onStateChanged, ptyFactoryOverride);
        newLeaf.Parent = this;

        Session = null;
        TerminalView = null;
        SplitDirection = direction;
        SplitRatio = 0.5;
        FirstChild = existingLeaf;
        SecondChild = newLeaf;

        // Rebind focus callback of moved leaf
        if (existingLeaf.TerminalView is not null)
        {
            existingLeaf.TerminalView.ClearPaneFocusHandlers();
            existingLeaf.TerminalView.PaneFocused += (_, _) => onFocused(existingLeaf);
        }

        return newLeaf;
    }

    public IEnumerable<PaneNode> GetLeaves()
    {
        if (IsLeaf)
        {
            yield return this;
            yield break;
        }

        if (FirstChild is not null)
        {
            foreach (var leaf in FirstChild.GetLeaves())
                yield return leaf;
        }
        if (SecondChild is not null)
        {
            foreach (var leaf in SecondChild.GetLeaves())
                yield return leaf;
        }
    }

    public bool TryCloseLeaf(PaneNode leaf, out PaneNode? promotedRoot)
    {
        promotedRoot = null;
        if (leaf.Parent is not { } parent)
            return false;

        PaneNode? sibling = parent.FirstChild == leaf ? parent.SecondChild : parent.FirstChild;
        if (sibling is null)
            return false;

        leaf.Dispose();

        if (parent.Parent is { } grandParent)
        {
            if (grandParent.FirstChild == parent)
                grandParent.FirstChild = sibling;
            else
                grandParent.SecondChild = sibling;
            sibling.Parent = grandParent;
        }
        else
        {
            sibling.Parent = null;
            promotedRoot = sibling;
        }

        return true;
    }

    public void Dispose()
    {
        try { Session?.Dispose(); } catch (Exception ex) { StructuredLogger.Default.LogWarning("PaneNode", ex.Message); }
        Session = null;
        FirstChild?.Dispose();
        SecondChild?.Dispose();
    }
}

public sealed class LinuxTabItemModel
{
    public required PaneNode RootPane { get; set; }
    public required PaneNode FocusedPane { get; set; }
    public string Title { get; set; } = "H-Terminal";
    public bool IsPinned { get; set; }
}
