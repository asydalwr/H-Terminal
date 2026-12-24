# Security Policy & Threat Model — سياسة الأمان

## Security Principles — مبادئ الأمان في H-Terminal

1. **Least Privilege Execution — التشغيل بأقل صلاحيات:**
   - **Windows:** Runs as standard user (`asInvoker` manifest). Never requests UAC elevation automatically. ConPTY child trees are bound to an OS `Job Object` (`JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE`) to prevent orphaned shells.
   - **Linux:** Spawns POSIX PTY sessions under the active user UID/GID via the native `hterminal-pty-helper` binary (`setsid()`, `TIOCSCTTY`, clean FD closure, signal reset) instead of calling `fork()` directly inside the multithreaded .NET CLR. Never uses `setuid`, `sudo`, or automatic root elevation.
2. **Clipboard Paste Injection Defense — الحماية من هجمات حقن الحافظة:**
   - Before pasting clipboard payloads containing newlines (`\r` / `\n`), escape/CSI control sequences (`ESC`, `C1 CSI`, `CSI 201 ~`), or exceeding configurable character/UTF-8 byte thresholds (`LargePasteThresholdChars = 1024`), `SecurityGuard.EvaluatePaste` prompts explicit user confirmation (fail-closed if no confirmation handler is attached).
   - Honors VT bracketed paste mode (`CSI 200 ~ ... CSI 201 ~`) and strips embedded `ESC`, `U+009B`, and `200~`/`201~` breakout markers via `InputEncoder.EncodePaste`.
3. **Working Directory, Settings Import & URL Validation:**
   - Shell command & working-directory configurations are checked by `SecurityGuard.IsValidWorkingDirectory` and `SecurityGuard.IsValidExecutablePath` (rejecting pipe/command injection metacharacters, `$(`, UNC paths, and symlinks).
   - Imported settings JSON (`SettingsService.ImportSettings`) enforces a 5 MB cap, rejects symlinks, strips `StartupCommand`, clears `TrustedPluginHashes`, and removes unsafe profiles or background image paths.
   - Clicking terminal hyperlinks (`Ctrl+Click`) strictly validates `http://` or `https://` schemes without `UserInfo`, whitespace, backslashes, or control characters (`SecurityGuard.IsSafeHttpUrl`) before launching `xdg-open` with `ArgumentList` (Linux) or shell open (Windows).
4. **Zero Telemetry & Local-Only Diagnostics:**
   - No background HTTP telemetry, analytics, or update polling.
   - `StructuredLogger` writes bounded (`500` in-memory + rotated 5 MB × 3 daily `.jsonl`) diagnostic logs strictly locally with `0600`/`0700` POSIX permissions (`%LOCALAPPDATA%\HTerminal\logs` on Windows; `$XDG_STATE_HOME/hterminal/logs` on Linux).
5. **Explicit Opt-In Plugin Trust:**
   - External plugins (`*.HTerminalPlugin.dll`) discovered in the local plugins directory (`%LOCALAPPDATA%\HTerminal\plugins` or `$XDG_DATA_HOME/hterminal/plugins`) are **blocked by default** until their exact SHA-256 hash is added to `TrustedPluginHashes` in Settings. Symlinks and group/world-writable plugin files are always rejected, and trusted plugins load into collectible `AssemblyLoadContext`s.

## Reporting a Vulnerability — الإبلاغ عن الثغرات

Please contact the maintainer **Hayder Fuad** directly via official contact (`+967776797221`) or project repository security advisories before public disclosure.
