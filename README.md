# RdpAutoType

### Stop copy‑pasting passwords. Stop alt‑tabbing.

RdpAutoType is a KeePass 2.x plugin that types your **username, password — and
anything else** straight into whatever you're signing into. One shortcut, or
one middle‑click, and you're in.

The problem it solves: it works not only in ordinary windows, but also in the
**hard places** — **nested RDP sessions and remote consoles** — where KeePass's
built‑in auto‑type and most password managers simply give up.

- 🔑 Fills **username, password, and more** — URLs, domains, any custom field
- 🖥️ Works in **standard windows** *and* **nested RDP / remote consoles**
- ⚡ One **hotkey** or **mouse click** — no copy‑paste, no alt‑tabbing
- 🧩 Visual **Login Script** editor; sequences are stored in your KeePass database

Under the hood it injects keystrokes at the **scan‑code level** (real hardware
make/break codes with keyboard‑layout sync), so the keys survive redirection
through RDP, and RDP‑inside‑RDP.

This is an open‑source, clean‑room implementation: written from a behavioral
specification, with no decompiled code.

## Documentation

- 📄 **[Cheat sheet](docs/CHEATSHEET.md)** — one‑page quick reference for the
  plugin and for chaining KeePass databases (a visual `docs/cheatsheet.html`
  version is included too).
- 🆕 **[Changelog](CHANGELOG.md)** — recent additions: popup live search,
  on‑the‑fly keyboard layout (AZERTY/QWERTZ), temporary password, and
  field‑reference resolution.

[![RdpAutoType cheat sheet](docs/images/cheatsheet.png)](docs/CHEATSHEET.md)

## Screenshots

Visual Login Script editor (Fields + the auto‑type sequence):

![Login Script editor](docs/images/login-script-editor.jpg)

Right‑click an entry → Edit Login Script:

![Entry context menu](docs/images/entry-context-menu.jpg)

Cursor popup menu with per‑entry fields:

![Cursor popup menu](docs/images/popup-menu.jpg)

## Features

- **Scan‑code typing engine** that works through simple and nested RDP.
- **Cursor popup menu**: Recent entries, groups as submenus,
  KeePass icons, and per‑entry field list + Login.
- **Live search** in the popup: type in the search box to filter the whole
  database. Entries are matched by title, username and URL; folders whose
  name matches are listed on top as expandable groups. Each entry shows its
  group, and `Down` / `Enter` / `Esc` drive it from the keyboard.
- **Activators**:
  - Global hotkey (default `Ctrl+Alt+Space`).
  - Mouse activator — left/middle/right button, optional `Ctrl/Shift/Alt`,
    single or double click, with actions: launch popup, run most‑recent entry,
    or run the entry associated with the active window.
- **Visual Login Script editor** (right‑click an entry → *Edit Login Script…*):
  side‑by‑side Fields | Login Script, drag‑to‑reorder, add Field/Key/Delay
  elements. Reads and writes the entry's **native** KeePass auto‑type sequence
  (`{USERNAME}{TAB}{S:Field}…`) and custom string fields — fully compatible with
  KeePass and other plugins.
- Default login script: `Ctrl+A, Username, Tab, Ctrl+A, Password, Enter`
  (the `Ctrl+A` clears any pre‑filled text before typing).
- Configurable timing (between characters, key press/release) and a
  configurable **Edit Login Script** shortcut (default `Ctrl+Enter`).
- **Destination keyboard layout**: switch it on the fly from the popup (the
  `Layout` item at the top) when you land on a session with a different layout
  (AZERTY, QWERTZ, …), so passwords type correctly; keystrokes stay as scan
  codes (RDP-safe). The choice is sticky until you change it; EN is the
  default. A per-entry override is also possible with a `RdpAutoType-Layout`
  string field, and a default can be set in Preferences.
- **Temporary password**: hold an ad-hoc password in memory (never written to
  the database or disk) and type it from the popup; it stays until you replace
  or clear it.

## Requirements

- Windows
- KeePass 2.x
- .NET Framework 4.8 (ships with current Windows 10/11)

## Install

1. Download the latest
   **[RdpAutoType.dll](https://github.com/bogdandaja/RdpAutoType/releases/latest/download/RdpAutoType.dll)**
   (or a `.plgx` from the [Releases](../../releases) page — install only one of
   the two; if both are present, KeePass loads the DLL).
2. Copy it into your KeePass `Plugins` folder, e.g.
   `C:\Program Files\KeePass Password Safe 2\Plugins\`.
3. **Unblock** the file (Windows marks files from other machines):
   right‑click → *Properties* → *Unblock*, or
   `Unblock-File "...\Plugins\RdpAutoType.dll"` in PowerShell.
4. Restart KeePass. Verify under *Tools → Plugins*.

> Login scripts are stored inside your `.kdbx` database, so they travel with it.
> Plugin settings are stored in KeePass's local config, per machine.

## Usage

- Press the activator (default `Ctrl+Alt+Space`, or your configured mouse
  button) to open the popup menu at the cursor; pick an entry → **Login** to run
  its login script, or pick a single field to type just that value.
- With the popup open, start typing in the **Search** box at the top to filter
  entries across all groups; pick a result to get its Login / field actions.
- Right‑click an entry (or `Ctrl+Enter`) → **Edit Login Script…** to build the
  sequence visually.
- *Tools → RdpAutoType → Settings…* for activator, timing, components and the
  shortcut.

> Note: typing into a local **VMware** console window is not supported (the
> guest doesn't accept the injected input); typing through **RDP to a VM** works.

## Build from source

Requires MSBuild (Visual Studio) and the .NET Framework 4.8 targeting pack.
KeePass.exe is referenced for the plugin API; point the build at it if it isn't
in the default location:

```
msbuild RdpAutoType\RdpAutoType.csproj /p:Configuration=Release ^
  /p:KeePassExe="C:\Program Files\KeePass Password Safe 2\KeePass.exe"
```

The output is `RdpAutoType\bin\Release\RdpAutoType.dll`.

## License

GPL‑2.0 — see [LICENSE](LICENSE). KeePass itself is GPL‑2.0+.
