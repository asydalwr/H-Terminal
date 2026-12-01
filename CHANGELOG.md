# Changelog

## [1.1.0] - 2026-12-01
### Fixed
- Fixed ConPTY child handle inheritance leak (`STARTF_USESTDHANDLES`) and handle-disposal / `ClosePseudoConsole` teardown ordering.
- Fixed raw NUL bytes in `ConPtyProcess.cs`, deadlock risk between `TerminalSession` lock and UI `Dispatcher.Invoke`, and `_renderTimer` stopping permanently after tab switches or pane splits.
- Fixed `PaneNode.Split` focus closure bug so clicking split panes resolves the exact leaf node.
- Fixed `VtParser` UTF-8 `0x9C` continuation byte truncation in OSC, DCS `ESC \` termination, and ISO `:` SGR subparameters.
- Fixed Arabic/mixed rendering desync by moving `TerminalViewportControl` to DirectWrite `TextFormatter` with pixel-exact hit testing and cluster-aligned copy/paste.

### Added
- Custom Theme Creator, full Shell Profile Manager (CRUD + `StartupCommand`), editable Keyboard Shortcuts Manager, and recursive split-pane Session Restore.
- Expanded VT support (`ICH`, `DCH`, `ECH`, `IL`, `DL`, `REP`, `DSR`, `DA1/DA2`, `DECSCUSR`, `DEC Line Drawing`, `OSC 7/9;9`, SGR mouse).
- Automated Inno Setup 6 installer (`H-Terminal-Setup-x64.exe`), `H-Terminal-Portable.zip`, and `H-Terminal-Release.zip`.
