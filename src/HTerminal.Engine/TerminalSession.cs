// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Threading.Channels;
using HTerminal.Core;
using HTerminal.Core.Abstractions;
using HTerminal.Core.Models;
using HTerminal.Diagnostics;

namespace HTerminal.Engine;

/// <summary>
/// Live interactive cross-platform terminal session bridging ITerminalPtyProcess (Windows ConPTY or Linux POSIX PTY),
/// streaming VT parser, and TerminalState.
/// Uses strict lock ordering: events and PTY responses are always dispatched outside _stateLock.
/// </summary>
public sealed class TerminalSession : IDisposable
{
    private readonly ITerminalPtyProcess _process;
    private readonly VtParser _parser;
    private readonly CancellationTokenSource _cts = new();
    private readonly object _stateLock = new();
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private readonly Channel<byte[]> _responseQueue;
    private readonly Task _readTask;
    private readonly Task _responseTask;
    private string _currentWorkingDirectory;
    private int _disposedFlag;

    public string SessionId { get; } = Guid.NewGuid().ToString("N");
    public TerminalProfile Profile { get; }
    public TerminalState State { get; }
    public int ProcessId => _process.ProcessId;
    public bool IsConPtyMode => _process.IsPtyMode;
    public bool IsPtyMode => _process.IsPtyMode;
    public bool HasExited => _process.HasExited;
    public int? ExitCode => _process.ExitCode;
    public string CurrentWorkingDirectory => Volatile.Read(ref _currentWorkingDirectory);

    public event EventHandler? OutputUpdated;
    public event EventHandler<string>? TitleChanged;
    public event EventHandler<string>? WorkingDirectoryChanged;
    public event EventHandler<int>? SessionExited;

    public TerminalSession(
        TerminalProfile profile,
        int columns = 120,
        int rows = 32,
        int scrollbackLines = 10000,
        Func<PtyStartOptions, ITerminalPtyProcess>? ptyFactory = null)
    {
        Profile = profile ?? throw new ArgumentNullException(nameof(profile));
        _currentWorkingDirectory = AppPaths.ExpandPathVariables(profile.WorkingDirectory);
        State = new TerminalState(columns, rows, scrollbackLines);
        _parser = new VtParser(State);

        _responseQueue = Channel.CreateBounded<byte[]>(new BoundedChannelOptions(64)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true
        });

        // Never invoke async writes synchronously inside _stateLock; enqueue to bounded response channel.
        State.ResponseGenerated += (_, responseBytes) =>
        {
            if (Volatile.Read(ref _disposedFlag) == 0 && responseBytes.Length > 0)
                _responseQueue.Writer.TryWrite(responseBytes);
        };

        string fullCmd = string.IsNullOrWhiteSpace(profile.Arguments)
            ? QuoteIfNeeded(profile.CommandLine)
            : $"{QuoteIfNeeded(profile.CommandLine)} {profile.Arguments}";

        var options = new PtyStartOptions
        {
            CommandLine = fullCmd,
            Executable = profile.CommandLine,
            Arguments = profile.Arguments,
            WorkingDirectory = _currentWorkingDirectory,
            EnvironmentVariables = profile.EnvironmentVariables,
            Columns = (short)Math.Clamp(columns, 2, short.MaxValue),
            Rows = (short)Math.Clamp(rows, 2, short.MaxValue)
        };

        _process = ptyFactory is not null
            ? ptyFactory(options)
            : PtyBackendRegistry.CreateProcess(options);

        _process.Exited += (_, code) =>
        {
            try { SessionExited?.Invoke(this, code); }
            catch (Exception ex) { StructuredLogger.Default.LogWarning("TerminalSession", $"SessionExited handler error: {ex.Message}"); }
        };

        _responseTask = Task.Run(() => ResponseLoopAsync(_cts.Token));
        _readTask = Task.Run(() => ReadLoopAsync(_cts.Token));

        if (!string.IsNullOrWhiteSpace(profile.StartupCommand))
        {
            _ = SendTextAsync(profile.StartupCommand + "\r");
        }
    }

    public T ReadState<T>(Func<TerminalState, T> reader)
    {
        lock (_stateLock)
        {
            return reader(State);
        }
    }

    public async Task SendBytesAsync(byte[] bytes)
    {
        if (Volatile.Read(ref _disposedFlag) != 0 || _process.HasExited || bytes.Length == 0)
            return;

        bool lockAcquired = false;
        try
        {
            await _writeLock.WaitAsync(_cts.Token).ConfigureAwait(false);
            lockAcquired = true;
            if (Volatile.Read(ref _disposedFlag) != 0 || _process.HasExited)
                return;

            await _process.InputStream.WriteAsync(bytes, _cts.Token).ConfigureAwait(false);
            await _process.InputStream.FlushAsync(_cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { }
        catch (IOException) { }
        catch (ObjectDisposedException) { }
        finally
        {
            if (lockAcquired)
            {
                try { _writeLock.Release(); } catch (ObjectDisposedException) { }
            }
        }
    }

    public Task SendTextAsync(string text) => SendBytesAsync(InputEncoder.EncodeText(text));

    public Task SendCtrlCAsync() => SendBytesAsync([0x03]);

    public Task SendCtrlBreakAsync() => SendKeyAsync(TerminalKey.Break);

    public void SendSignal(PtySignal signal)
    {
        if (Volatile.Read(ref _disposedFlag) == 0)
            _process.SendSignal(signal);
    }

    public Task SendPasteAsync(string text)
    {
        bool bracketed;
        lock (_stateLock) bracketed = State.BracketedPasteMode;
        return SendBytesAsync(InputEncoder.EncodePaste(text, bracketed));
    }

    public Task SendKeyAsync(TerminalKey key, TerminalModifiers mods = TerminalModifiers.None)
    {
        bool appCursor;
        lock (_stateLock) appCursor = State.ApplicationCursorKeys;
        return SendBytesAsync(InputEncoder.EncodeSpecialKey(key, mods, appCursor));
    }

    public void Resize(int columns, int rows)
    {
        if (Volatile.Read(ref _disposedFlag) != 0) return;
        columns = Math.Max(2, columns);
        rows = Math.Max(2, rows);

        lock (_stateLock)
        {
            State.Resize(columns, rows);
        }
        _process.Resize((short)Math.Min(columns, short.MaxValue), (short)Math.Min(rows, short.MaxValue));
        SafeInvoke(() => OutputUpdated?.Invoke(this, EventArgs.Empty), nameof(OutputUpdated));
    }

    public void TerminateStuckProcess()
    {
        if (Volatile.Read(ref _disposedFlag) == 0)
            _process.Terminate();
    }

    private async Task ResponseLoopAsync(CancellationToken ct)
    {
        try
        {
            await foreach (byte[] payload in _responseQueue.Reader.ReadAllAsync(ct).ConfigureAwait(false))
            {
                if (Volatile.Read(ref _disposedFlag) != 0 || _process.HasExited)
                    break;
                await SendBytesAsync(payload).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            StructuredLogger.Default.LogWarning("TerminalSession", $"ResponseLoop error: {ex.Message}");
        }
    }

    private async Task ReadLoopAsync(CancellationToken ct)
    {
        byte[] buffer = new byte[32768];
        string lastTitle;
        string? lastCwd;
        lock (_stateLock)
        {
            lastTitle = State.WindowTitle;
            lastCwd = State.CurrentWorkingDirectory;
        }

        try
        {
            while (!ct.IsCancellationRequested)
            {
                int bytesRead = await _process.OutputStream.ReadAsync(buffer, ct).ConfigureAwait(false);
                if (bytesRead <= 0)
                {
                    SafeInvoke(() => OutputUpdated?.Invoke(this, EventArgs.Empty), nameof(OutputUpdated));
                    break;
                }

                string? pendingTitle = null;
                string? pendingCwd = null;

                lock (_stateLock)
                {
                    _parser.Feed(buffer.AsSpan(0, bytesRead));
                    if (!string.Equals(State.WindowTitle, lastTitle, StringComparison.Ordinal))
                    {
                        lastTitle = State.WindowTitle;
                        pendingTitle = lastTitle;
                    }
                    if (!string.Equals(State.CurrentWorkingDirectory, lastCwd, StringComparison.Ordinal))
                    {
                        lastCwd = State.CurrentWorkingDirectory;
                        pendingCwd = lastCwd;
                    }
                }

                // Invoke UI/external events strictly outside _stateLock to prevent deadlocks.
                if (pendingTitle is not null)
                    SafeInvoke(() => TitleChanged?.Invoke(this, pendingTitle), nameof(TitleChanged));
                if (pendingCwd is not null)
                {
                    Volatile.Write(ref _currentWorkingDirectory, pendingCwd);
                    SafeInvoke(() => WorkingDirectoryChanged?.Invoke(this, pendingCwd), nameof(WorkingDirectoryChanged));
                }

                SafeInvoke(() => OutputUpdated?.Invoke(this, EventArgs.Empty), nameof(OutputUpdated));
            }
        }
        catch (OperationCanceledException) { }
        catch (IOException) { }
        catch (ObjectDisposedException) { }
        catch (Exception ex)
        {
            StructuredLogger.Default.LogError("TerminalSession", "Unexpected error in PTY ReadLoopAsync.", ex);
        }
    }

    private static void SafeInvoke(Action action, string eventName)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            StructuredLogger.Default.LogWarning("TerminalSession", $"Subscriber exception in {eventName}: {ex.Message}");
        }
    }

    private static string QuoteIfNeeded(string path)
    {
        if (string.IsNullOrEmpty(path)) return string.Empty;
        if (!path.Contains(' ') && !path.Contains('"')) return path;
        if (path.StartsWith('"') && path.EndsWith('"') && path.Length >= 2) return path;
        return "\"" + path.Replace("\"", "\\\"") + "\"";
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposedFlag, 1) != 0)
            return;

        _responseQueue.Writer.TryComplete();
        _cts.Cancel();
        _process.Dispose();

        try { Task.WhenAll(_readTask, _responseTask).Wait(TimeSpan.FromMilliseconds(400)); } catch { }

        _cts.Dispose();
        _writeLock.Dispose();
    }
}
