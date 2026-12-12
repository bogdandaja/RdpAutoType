# Forum announcement — RdpAutoType

Ready-to-paste text for a KeePass forum / Reddit / changelog post. Trim to taste.

---

## [Plugin] RdpAutoType — auto-type through nested RDP and remote consoles

**RdpAutoType** is an open-source KeePass 2.x plugin that types your username,
password and any other field straight into whatever you're signing into — one
hotkey or one middle-click. It works not only in ordinary windows, but in the
hard places too: **nested RDP sessions and remote consoles**, where KeePass's
built-in auto-type and most password managers give up.

Under the hood it injects keystrokes at the **scan-code level** (real hardware
make/break codes with keyboard-layout sync), so the keys survive redirection
through RDP, and RDP-inside-RDP. It's a clean-room implementation written from a
behavioral specification, with no decompiled code. Licensed GPL-2.0.

**Highlights**
- Scan-code typing engine that works through simple and nested RDP.
- Cursor popup menu with Recent entries, groups, KeePass icons and a per-entry
  field list.
- **Live search** in the popup — filter by title, username or URL; matching
  folders appear on top.
- **On-the-fly keyboard layout**: when you land on an AZERTY/QWERTZ session,
  switch the target layout from the popup so passwords type correctly (still
  scan codes, so it survives RDP). Default EN; per-entry override available.
- **Temporary password**: hold an ad-hoc password in memory (never written to
  disk) and type it from the popup.
- **Visual Login Script editor** (right-click an entry → *Edit Login Script…*):
  drag-to-reorder Field/Key/Delay elements. Reads and writes the entry's native
  KeePass auto-type sequence and custom string fields.
- **Field references** (`{REF:…}`) and other KeePass placeholders are resolved
  before typing.
- Global hotkey (default `Ctrl+Alt+Space`) or a configurable mouse activator.

**Requirements:** Windows, KeePass 2.x, .NET Framework 4.8.

**Install:** download the latest `RdpAutoType.dll` from the releases page, drop
it in your KeePass `Plugins` folder, **Unblock** it (right-click → Properties →
Unblock), restart KeePass. A `.plgx` package is also provided — install only one
of the two.

- Download (latest): https://github.com/bogdandaja/RdpAutoType/releases/latest
- Source & docs: https://github.com/bogdandaja/RdpAutoType
- Cheat sheet: https://github.com/bogdandaja/RdpAutoType/blob/main/docs/CHEATSHEET.md

Feedback and issues welcome on GitHub.

> Note: typing into a local VMware console window is not supported (the guest
> doesn't accept the injected input); typing through RDP to a VM works.
