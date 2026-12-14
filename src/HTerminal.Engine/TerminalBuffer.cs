// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Text;
using HTerminal.Core.Models;

namespace HTerminal.Engine;

public sealed class TerminalLine
{
    public TerminalCell[] Cells { get; private set; }
    public bool IsWrapped { get; set; }
    public long Revision { get; set; }

    private TerminalLine? _snapshot;
    internal TerminalLine Snapshot()
    {
        if (_snapshot == null || _snapshot.Revision != Revision || _snapshot.IsWrapped != IsWrapped)
        {
            _snapshot = (TerminalLine)MemberwiseClone();
            _snapshot._snapshot = null;
            _snapshot.Cells = (TerminalCell[])Cells.Clone();
        }
        return _snapshot;
    }

    public TerminalLine(int columns)
    {
        Cells = new TerminalCell[columns];
        Clear();
    }

    public void Clear()
    {
        for (int i = 0; i < Cells.Length; i++)
            Cells[i] = TerminalCell.Empty;
        IsWrapped = false;
        Revision++;
    }

    public void ClearRange(int startCol, int endColExclusive, TerminalColor? fillBackground = null)
    {
        int lo = Math.Clamp(startCol, 0, Cells.Length);
        int hi = Math.Clamp(endColExclusive, lo, Cells.Length);
        var blank = TerminalCell.Empty;
        if (fillBackground.HasValue)
            blank.Background = fillBackground.Value;

        // If erasing starts on a wide continuation cell, clear its leading wide cell too.
        if (lo > 0 && lo < Cells.Length && Cells[lo].IsWideContinuation)
            Cells[lo - 1] = blank;

        for (int i = lo; i < hi; i++)
            Cells[i] = blank;

        if (hi < Cells.Length && Cells[hi].IsWideContinuation)
            Cells[hi] = blank;

        Revision++;
    }

    public void InsertBlankCells(int col, int count, TerminalColor fillBackground)
    {
        if (col < 0 || col >= Cells.Length || count <= 0) return;
        int n = Math.Min(count, Cells.Length - col);

        for (int i = Cells.Length - 1; i >= col + n; i--)
            Cells[i] = Cells[i - n];

        var blank = TerminalCell.Empty;
        blank.Background = fillBackground;
        for (int i = col; i < col + n; i++)
            Cells[i] = blank;

        if (col + n < Cells.Length && Cells[col + n].IsWideContinuation)
            Cells[col + n] = blank;

        Revision++;
    }

    public void DeleteCells(int col, int count, TerminalColor fillBackground)
    {
        if (col < 0 || col >= Cells.Length || count <= 0) return;
        int n = Math.Min(count, Cells.Length - col);

        for (int i = col; i < Cells.Length - n; i++)
            Cells[i] = Cells[i + n];

        var blank = TerminalCell.Empty;
        blank.Background = fillBackground;
        for (int i = Cells.Length - n; i < Cells.Length; i++)
            Cells[i] = blank;

        if (col < Cells.Length && Cells[col].IsWideContinuation)
            Cells[col] = blank;

        Revision++;
    }

    public void Resize(int newColumns)
    {
        if (newColumns == Cells.Length) return;
        var next = new TerminalCell[newColumns];
        int copy = Math.Min(Cells.Length, newColumns);
        Array.Copy(Cells, next, copy);
        for (int i = copy; i < newColumns; i++)
            next[i] = TerminalCell.Empty;

        if (newColumns > 0 && next[^1].Width == 2)
            next[^1] = TerminalCell.Empty;

        Cells = next;
        Revision++;
    }

    /// <summary>
    /// Reconstructs the exact logical Unicode string stored in this terminal row.
    /// Trailing empty spaces are trimmed when trimEnd is true.
    /// </summary>
    public string GetLogicalText(bool trimEnd = true)
    {
        int end = Cells.Length;
        if (trimEnd)
        {
            while (end > 0 && Cells[end - 1].IsEmpty)
                end--;
        }

        if (end == 0) return string.Empty;

        var sb = new StringBuilder(end);
        for (int i = 0; i < end; i++)
        {
            if (Cells[i].IsWideContinuation)
                continue;
            sb.Append(string.IsNullOrEmpty(Cells[i].Content) ? " " : Cells[i].Content);
        }
        return sb.ToString();
    }

    /// <summary>
    /// Maps a character index inside GetLogicalText() back to the owning terminal cell column.
    /// </summary>
    public int LogicalCharIndexToCellColumn(int charIndex)
    {
        if (charIndex <= 0) return 0;
        int pos = 0;
        for (int c = 0; c < Cells.Length; c++)
        {
            if (Cells[c].IsWideContinuation) continue;
            int len = string.IsNullOrEmpty(Cells[c].Content) ? 1 : Cells[c].Content.Length;
            if (charIndex < pos + len)
                return c;
            pos += len;
        }
        return Math.Max(0, Cells.Length - 1);
    }
}

/// <summary>
/// O(1) array-backed circular ring buffer scrollback + active viewport screen buffer.
/// </summary>
public sealed class TerminalBuffer
{
    private readonly int _maxScrollback;
    private readonly TerminalLine[] _scrollbackRing;
    private int _scrollbackHead;
    private int _scrollbackCount;
    private TerminalLine[] _screen;

    public int Columns { get; private set; }
    public int Rows { get; private set; }
    public int ScrollTop { get; set; }
    public int ScrollBottom { get; set; }
    public long Revision { get; private set; }

    public int ScrollbackCount => _scrollbackCount;
    public int TotalLineCount => _scrollbackCount + Rows;

    public TerminalBuffer(int columns, int rows, int maxScrollback = 10000)
    {
        Columns = Math.Max(2, columns);
        Rows = Math.Max(2, rows);
        _maxScrollback = Math.Max(0, maxScrollback);
        _scrollbackRing = _maxScrollback > 0 ? new TerminalLine[_maxScrollback] : [];
        _screen = new TerminalLine[Rows];
        for (int r = 0; r < Rows; r++)
            _screen[r] = new TerminalLine(Columns);
        ScrollTop = 0;
        ScrollBottom = Rows - 1;
    }

    public TerminalLine GetScreenLine(int row) => _screen[Math.Clamp(row, 0, Rows - 1)];

    /// <summary>
    /// Gets a line across the unified virtualized space [0 .. ScrollbackCount + Rows - 1] in O(1).
    /// </summary>
    public TerminalLine GetAbsoluteLine(int absoluteIndex)
    {
        if (absoluteIndex >= 0 && absoluteIndex < _scrollbackCount)
        {
            int ringIdx = (_scrollbackHead + absoluteIndex) % _scrollbackRing.Length;
            return _scrollbackRing[ringIdx];
        }
        int screenRow = Math.Clamp(absoluteIndex - _scrollbackCount, 0, Rows - 1);
        return _screen[screenRow];
    }

    public List<TerminalLine> GetViewportSnapshot(int scrollOffsetFromBottom)
    {
        int total = TotalLineCount;
        int start = Math.Max(0, total - Rows - Math.Max(0, scrollOffsetFromBottom));
        var result = new List<TerminalLine>(Rows);

        for (int i = 0; i < Rows && (start + i) < total; i++)
            result.Add(GetAbsoluteLine(start + i).Snapshot());

        return result;
    }

    public void SetCell(int row, int col, TerminalCell cell)
    {
        if (row < 0 || row >= Rows || col < 0 || col >= Columns) return;

        var cells = _screen[row].Cells;
        // Clean up wide-character pair if overwriting either half
        if (cells[col].IsWideContinuation && col > 0)
            cells[col - 1] = TerminalCell.Empty;
        else if (cells[col].Width == 2 && col + 1 < Columns)
            cells[col + 1] = TerminalCell.Empty;

        cells[col] = cell;
        _screen[row].Revision++;
        Revision++;
    }

    public void ScrollUp(int count = 1, bool pushToScrollback = true)
    {
        int top = Math.Clamp(ScrollTop, 0, Rows - 1);
        int bottom = Math.Clamp(ScrollBottom, top, Rows - 1);
        int n = Math.Clamp(count, 1, bottom - top + 1);

        for (int k = 0; k < n; k++)
        {
            if (pushToScrollback && top == 0 && _maxScrollback > 0)
            {
                if (_scrollbackCount < _maxScrollback)
                {
                    int writeIdx = (_scrollbackHead + _scrollbackCount) % _scrollbackRing.Length;
                    _scrollbackRing[writeIdx] = _screen[top];
                    _scrollbackCount++;
                }
                else
                {
                    _scrollbackRing[_scrollbackHead] = _screen[top];
                    _scrollbackHead = (_scrollbackHead + 1) % _scrollbackRing.Length;
                }
            }

            for (int r = top; r < bottom; r++)
                _screen[r] = _screen[r + 1];

            _screen[bottom] = new TerminalLine(Columns);
        }
        Revision++;
    }

    public void ScrollDown(int count = 1)
    {
        int top = Math.Clamp(ScrollTop, 0, Rows - 1);
        int bottom = Math.Clamp(ScrollBottom, top, Rows - 1);
        int n = Math.Clamp(count, 1, bottom - top + 1);

        for (int k = 0; k < n; k++)
        {
            for (int r = bottom; r > top; r--)
                _screen[r] = _screen[r - 1];

            _screen[top] = new TerminalLine(Columns);
        }
        Revision++;
    }

    public void InsertLines(int atRow, int count)
    {
        int top = Math.Clamp(ScrollTop, 0, Rows - 1);
        int bottom = Math.Clamp(ScrollBottom, top, Rows - 1);
        if (atRow < top || atRow > bottom) return;

        int n = Math.Clamp(count, 1, bottom - atRow + 1);
        for (int k = 0; k < n; k++)
        {
            for (int r = bottom; r > atRow; r--)
                _screen[r] = _screen[r - 1];
            _screen[atRow] = new TerminalLine(Columns);
        }
        Revision++;
    }

    public void DeleteLines(int atRow, int count)
    {
        int top = Math.Clamp(ScrollTop, 0, Rows - 1);
        int bottom = Math.Clamp(ScrollBottom, top, Rows - 1);
        if (atRow < top || atRow > bottom) return;

        int n = Math.Clamp(count, 1, bottom - atRow + 1);
        for (int k = 0; k < n; k++)
        {
            for (int r = atRow; r < bottom; r++)
                _screen[r] = _screen[r + 1];
            _screen[bottom] = new TerminalLine(Columns);
        }
        Revision++;
    }

    public void ClearScreen()
    {
        for (int r = 0; r < Rows; r++)
            _screen[r].Clear();
        Revision++;
    }

    public void ClearScrollback()
    {
        Array.Clear(_scrollbackRing);
        _scrollbackHead = 0;
        _scrollbackCount = 0;
        Revision++;
    }

    // Repack visible logical rows, keeping wide pairs atomic. Older history
    // retains its original widths to avoid reflowing thousands of rows per drag.
    internal (int Row, int Col, bool Pending) Reflow(int width, int height, int row, int col, bool pending)
    {
        width = Math.Max(2, width);
        height = Math.Max(2, height);
        if (width == Columns && height == Rows) return (row, col, pending);
        var output = new List<TerminalLine>();
        TerminalLine current = new(width);
        int x = 0, cy = 0, cx = 0;
        void Flush(bool wrapped)
        {
            current.IsWrapped = wrapped;
            output.Add(current);
            current = new TerminalLine(width);
            x = 0;
        }
        for (int r = 0; r < Rows; r++)
        {
            var line = _screen[r];
            int end = Columns;
            while (end > 0 && line.Cells[end - 1].IsEmpty &&
                   !line.Cells[end - 1].IsWideContinuation &&
                   line.Cells[end - 1].Background.Kind == ColorKind.Default) end--;
            if (r == row) end = Math.Max(end, col + (pending ? 1 : 0));
            for (int c = 0; c < end; c++)
            {
                var cell = line.Cells[c];
                if (cell.IsWideContinuation) continue;
                bool pair = cell.Width == 2 && c + 1 < Columns && line.Cells[c + 1].IsWideContinuation;
                if (x + (pair ? 2 : 1) > width) Flush(true);
                if (r == row && !pending && (c == col || (pair && col == c + 1)))
                    (cy, cx) = (output.Count, x + col - c);
                current.Cells[x++] = cell;
                if (pair) current.Cells[x++] = line.Cells[c + 1];
            }
            if (r == row && (pending || col >= end)) (cy, cx) = (output.Count, x);
            if (!line.IsWrapped || r == Rows - 1) Flush(false);
        }
        while (output.Count > height && output.Count > cy + 1 &&
               output[^1].Cells.All(c => c.IsEmpty && c.Background.Kind == ColorKind.Default))
            output.RemoveAt(output.Count - 1);
        int skip = Math.Max(0, output.Count - height);
        for (int n = 0; n < skip && _maxScrollback > 0; n++)
        {
            _scrollbackRing[(_scrollbackHead + _scrollbackCount) % _maxScrollback] = output[n];
            if (_scrollbackCount < _maxScrollback) _scrollbackCount++;
            else _scrollbackHead = (_scrollbackHead + 1) % _maxScrollback;
        }
        _screen = output.Skip(skip).ToArray();
        Columns = width;
        Rows = _screen.Length;
        Resize(width, height);
        return (Math.Max(0, cy - skip), Math.Min(cx, width - 1), cx == width);
    }

    public void Resize(int newColumns, int newRows)
    {
        newColumns = Math.Max(2, newColumns);
        newRows = Math.Max(2, newRows);

        foreach (var line in _screen)
            line.Resize(newColumns);

        if (newRows != Rows)
        {
            var next = new TerminalLine[newRows];
            int copy = Math.Min(Rows, newRows);
            Array.Copy(_screen, next, copy);
            for (int r = copy; r < newRows; r++)
                next[r] = new TerminalLine(newColumns);
            _screen = next;
        }

        Columns = newColumns;
        Rows = newRows;
        ScrollTop = 0;
        ScrollBottom = Rows - 1;
        Revision++;
    }

    public string DumpAllLogicalText()
    {
        var sb = new StringBuilder();
        for (int i = 0; i < TotalLineCount; i++)
        {
            var line = GetAbsoluteLine(i);
            sb.Append(line.GetLogicalText());
            if (!line.IsWrapped) sb.AppendLine();
        }
        return sb.ToString();
    }

    public List<(int AbsoluteLine, int Column, int Length)> Search(string query, bool caseSensitive = false)
    {
        var hits = new List<(int, int, int)>();
        if (string.IsNullOrEmpty(query)) return hits;

        var comparison = caseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        int total = TotalLineCount;
        for (int absIdx = 0; absIdx < total; absIdx++)
        {
            var line = GetAbsoluteLine(absIdx);
            string text = line.GetLogicalText();
            if (string.IsNullOrEmpty(text)) continue;

            int pos = 0;
            while ((pos = text.IndexOf(query, pos, comparison)) >= 0)
            {
                int cellCol = line.LogicalCharIndexToCellColumn(pos);
                int endCol = line.LogicalCharIndexToCellColumn(pos + query.Length - 1);
                hits.Add((absIdx, cellCol, Math.Max(1, endCol - cellCol + 1)));
                pos += Math.Max(1, query.Length);
            }
        }
        return hits;
    }
}
