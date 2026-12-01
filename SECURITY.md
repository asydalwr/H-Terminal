# Security Policy & Threat Model — سياسة الأمان

## Security Principles — مبادئ الأمان في H-Terminal

1. **Least Privilege Execution — التشغيل بأقل صلاحيات:**
   - **Windows:** Runs as standard user (`asInvoker` manifest). Never requests UAC elevation automatically. ConPTY child trees are bound to an OS `Job Object` (`JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE`) to prevent orphaned shells.
   - **Linux:** Spawns POSIX PTY sessions under the active user UID/GID via `setsid()` and `TIOCSCTTY`. Never uses `setuid`, `sudo`, or automatic root elevation.
2. **Clipboard Paste Injection Defense — الحماية من هجمات حقن الحافظة:**
   - Before pasting clipboard payloads containing newlines (`\r` / `\n`) or exceeding configurable byte/character thresholds (`LargePasteThresholdChars = 1024`), `SecurityGuard.EvaluatePaste` prompts explicit user confirmation so copied web commands cannot execute silently.
   - Honors VT bracketed paste mode (`CSI 200 ~ ... CSI 201 ~`) via `InputEncoder.EncodePaste`.
3. **Working Directory & URL Validation:**
   - Shell command & working-directory configurations are checked by `SecurityGuard.IsValidWorkingDirectory` (rejecting pipe/command injection metacharacters such as `|`, `&`, `;`, `` ` ``, `\r`, `\n`).
   - Clicking terminal hyperlinks (`Ctrl+Click`) strictly validates `http://` or `https://` schemes (`SecurityGuard.IsSafeHttpUrl`) before launching `xdg-open` (Linux) or shell open (Windows), preventing `file://` or arbitrary protocol handler exploits.
4. **Zero Telemetry & Local-Only Diagnostics:**
   - No background HTTP telemetry, analytics, or update polling.
   - `StructuredLogger` writes bounded (`500` in-memory + daily `.jsonl`) diagnostic logs strictly locally (`%LOCALAPPDATA%\HTerminal\logs` on Windows; `$XDG_STATE_HOME/hterminal/logs` on Linux).
5. **Plugin Surface Awareness:**
   - External plugins (`*.HTerminalPlugin.dll`) are loaded only from the user's explicit local plugins directory (`%LOCALAPPDATA%\HTerminal\plugins` or `$XDG_DATA_HOME/hterminal/plugins`) and never auto-downloaded from remote sources.

## Reporting a Vulnerability — الإبلاغ عن الثغرات

Please contact the maintainer **Hayder Fuad** directly via official contact (`+967776797221`) or project repository security advisories before public disclosure.
