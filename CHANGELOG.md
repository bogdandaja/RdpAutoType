# Changelog

All notable changes to RdpAutoType are documented here.
The format is based on [Keep a Changelog](https://keepachangelog.com/),
and the project uses [Semantic Versioning](https://semver.org/).

## [0.1.6] - 2026-12-12

### Changed
- **Keyboard layout is now selectable from the popup**, not just Preferences.
  A "Layout" item at the top of the cursor popup lets you switch the target
  layout on the fly (en, uk, fr, be, chf, de, chd, it, es). The choice is
  sticky across the session until you change it; EN (US) is the default. The
  Preferences setting now just provides the default, and the per-entry
  `RdpAutoType-Layout` override still wins.

### Fixed
- Temporary-password dialog: OK/Cancel are docked in a bottom bar so they are
  no longer clipped.

## [0.1.5] - 2026-12-12

### Added
- **Destination keyboard layout.** New setting (Preferences -> Typing ->
  "Keyboard layout at destination") to pick the layout active in the target
  session (AZERTY/QWERTZ/etc.). Keystrokes are then computed against that
  layout (`VkKeyScanEx` / `MapVirtualKeyEx`), still sent as scan codes so they
  survive RDP, so a password typed into a French or German session comes out
  correctly. AltGr characters are handled. Can be overridden per entry with a
  string field named `RdpAutoType-Layout` holding a KLID (e.g. `0000040C`).
- **Temporary password.** A popup entry ("Set temporary password...") holds an
  ad-hoc password in memory only (never written to the database, config or
  disk). Once set it appears at the top of the popup with Type / Clear actions,
  and stays until you replace or clear it, or until KeePass is closed.

## [0.1.4] - 2026-12-12

### Changed
- Popup search now opens at the cursor and keeps its **start position fixed**:
  the list extends downward as far as the screen allows (scrolling beyond),
  and the menu no longer jumps as results narrow while you type.

### Added
- Releases now also ship a **`.plgx`** package alongside the `.dll`, built in
  CI with `KeePass.exe --plgx-create`. The DLL remains the recommended format;
  the PLGX is a convenience for users who prefer it. Install only one of the
  two (if both are in the Plugins folder, KeePass loads the DLL and ignores
  the PLGX).

## [0.1.3] - 2026-11-19

### Fixed
- **Field references are now resolved before typing.** Username, password and
  custom-field values are run through KeePass's own placeholder engine
  (`SprEngine`) with the entry and database as context, so a value like
  `{REF:P@I:<UUID>}` types the referenced entry's real password instead of the
  literal reference text. The same path also resolves other KeePass
  placeholders (`{S:Field}`, environment variables, etc.). Menu labels still
  show the raw stored value; resolution happens only when a field is typed.

## [0.1.2] - 2026-11-02

### Added
- Live **search box** at the top of the cursor popup menu. Typing filters the
  whole database (all terms must match). Entries are matched by title, username
  and URL; folders whose name matches are listed on top as expandable groups so
  you can browse their contents. Each entry shows its group path to
  disambiguate similar names, and offers the usual Login / field actions.
  `Down`, `Enter` and `Esc` work from the box. An empty query restores the
  normal Recent + groups view.

## [0.1.1] - 2026-10-26

### Fixed
- Settings dialog layout is now DPI-robust (auto-sizing panels instead of fixed
  coordinates): the "Reset activation" button text is no longer clipped, the
  "Menu theme" label no longer overlaps its combo, OK/Cancel are aligned, and
  the "Clear" button on the Shortcut page is no longer cramped.

## [0.1.0] - 2026-10-25

### Added
- Initial public release: scan-code typing engine for simple and nested RDP,
  cursor popup menu, keyboard and mouse activators, visual Login Script editor,
  configurable timing and a configurable Edit Login Script shortcut,
  configurable popup menu theme (Auto / Light / Dark).
