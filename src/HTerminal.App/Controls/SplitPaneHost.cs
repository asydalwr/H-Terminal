// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using HTerminal.App.Models;

namespace HTerminal.App.Controls;

public static class SplitPaneHost
{
    public static void DetachTree(UIElement? element)
    {
        if (element is Decorator decorator)
        {
            decorator.Child = null;
            return;
        }

        if (element is Grid grid)
        {
            foreach (UIElement child in grid.Children)
                DetachTree(child);
            grid.Children.Clear();
        }
    }

    public static UIElement BuildVisualTree(PaneNode node, PaneNode activePane, Brush accentBrush, Brush borderBrush)
    {
        if (node.IsLeaf)
        {
            if (node.Viewport?.Parent is Decorator previousParent)
                previousParent.Child = null;

            bool isFocused = ReferenceEquals(node, activePane);
            return new Border
            {
                Tag = node,
                BorderBrush = isFocused ? accentBrush : borderBrush,
                BorderThickness = isFocused ? new Thickness(1.5) : new Thickness(0.5),
                Child = node.Viewport
            };
        }

        double ratio = Math.Clamp(node.SplitRatio, 0.15, 0.85);
        var grid = new Grid();

        if (node.SplitOrientation == Orientation.Horizontal)
        {
            var col0 = new ColumnDefinition { Width = new GridLength(ratio, GridUnitType.Star), MinWidth = 80 };
            var colSep = new ColumnDefinition { Width = new GridLength(4) };
            var col1 = new ColumnDefinition { Width = new GridLength(1.0 - ratio, GridUnitType.Star), MinWidth = 80 };
            grid.ColumnDefinitions.Add(col0);
            grid.ColumnDefinitions.Add(colSep);
            grid.ColumnDefinitions.Add(col1);

            var left = BuildVisualTree(node.FirstChild!, activePane, accentBrush, borderBrush);
            var right = BuildVisualTree(node.SecondChild!, activePane, accentBrush, borderBrush);
            var splitter = new GridSplitter
            {
                Width = 4,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Background = borderBrush,
                ResizeDirection = GridResizeDirection.Columns
            };
            splitter.DragCompleted += (_, _) =>
            {
                double total = col0.ActualWidth + col1.ActualWidth;
                if (total > 10)
                    node.SplitRatio = Math.Clamp(col0.ActualWidth / total, 0.15, 0.85);
            };

            Grid.SetColumn(left, 0);
            Grid.SetColumn(splitter, 1);
            Grid.SetColumn(right, 2);

            grid.Children.Add(left);
            grid.Children.Add(splitter);
            grid.Children.Add(right);
        }
        else
        {
            var row0 = new RowDefinition { Height = new GridLength(ratio, GridUnitType.Star), MinHeight = 60 };
            var rowSep = new RowDefinition { Height = new GridLength(4) };
            var row1 = new RowDefinition { Height = new GridLength(1.0 - ratio, GridUnitType.Star), MinHeight = 60 };
            grid.RowDefinitions.Add(row0);
            grid.RowDefinitions.Add(rowSep);
            grid.RowDefinitions.Add(row1);

            var top = BuildVisualTree(node.FirstChild!, activePane, accentBrush, borderBrush);
            var bottom = BuildVisualTree(node.SecondChild!, activePane, accentBrush, borderBrush);
            var splitter = new GridSplitter
            {
                Height = 4,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Background = borderBrush,
                ResizeDirection = GridResizeDirection.Rows
            };
            splitter.DragCompleted += (_, _) =>
            {
                double total = row0.ActualHeight + row1.ActualHeight;
                if (total > 10)
                    node.SplitRatio = Math.Clamp(row0.ActualHeight / total, 0.15, 0.85);
            };

            Grid.SetRow(top, 0);
            Grid.SetRow(splitter, 1);
            Grid.SetRow(bottom, 2);

            grid.Children.Add(top);
            grid.Children.Add(splitter);
            grid.Children.Add(bottom);
        }

        return grid;
    }

    public static void UpdateFocusBorders(UIElement? element, PaneNode activePane, Brush accentBrush, Brush borderBrush)
    {
        if (element is Border border && border.Tag is PaneNode leaf)
        {
            bool isFocused = ReferenceEquals(leaf, activePane);
            border.BorderBrush = isFocused ? accentBrush : borderBrush;
            border.BorderThickness = isFocused ? new Thickness(1.5) : new Thickness(0.5);
            return;
        }

        if (element is Grid grid)
        {
            foreach (UIElement child in grid.Children)
                UpdateFocusBorders(child, activePane, accentBrush, borderBrush);
        }
    }
}
