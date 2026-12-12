# RdpAutoType + KeePass — Cheat Sheet

A quick reference for two things: using the **RdpAutoType** plugin, and
**chaining KeePass databases** (one master opens the others).

---

## 1. RdpAutoType — quick reference

### Open the popup (activators)
- **Keyboard:** `Ctrl+Alt+Space` (global hotkey).
- **Mouse:** middle-click (default), configurable to left/right + `Ctrl/Shift/Alt`,
  single or double click.
- The popup opens at the cursor; its start position stays fixed while you type.

### In the popup
- **Layout chip** (top): `Layout: EN ▾` — pick the keyboard layout active in the
  target session (`en, uk, fr, be, chf, de, chd, it, es`). Sticky until changed.
- **Search box:** type to filter the whole database by **title / username / URL**.
  Folders whose **name** matches are listed on top as expandable groups.
- **Temporary password:** `Set temporary password…` holds an ad-hoc password in
  memory only (never saved to disk); `Type` / `Clear` from the top of the popup.
- **Recent** + **groups** (as submenus) below.

### Per-entry actions
- **Login** — runs the entry's login script
  (default: `Ctrl+A, Username, Tab, Ctrl+A, Password, Enter`).
- **Username / Password / URL / custom fields** — type just that one value.
- Field references like `{REF:P@I:<UUID>}` are resolved before typing.

### Keyboard layout (AZERTY / QWERTZ targets)
- Switch on the fly from the popup's **Layout** chip. EN is the default.
- Set a **default** in *Tools → RdpAutoType → Settings → Typing*.
- **Per-entry override:** add a string field named `RdpAutoType-Layout` with a
  KLID. Common KLIDs:
  - `00000409` English (US) · `00000809` English (UK)
  - `0000040C` French (FR) · `0000080C` French (BE) · `0000100C` French (CH)
  - `00000407` German (DE) · `00000807` German (CH)
  - `00000410` Italian · `0000040A` Spanish

### Edit Login Script
- Right-click an entry → **Edit Login Script…**, or press `Ctrl+Enter`
  (configurable). Build the sequence visually (Field / Key / Delay).

### Settings
- *Tools → RdpAutoType → Settings…* — activator, timing, popup components,
  menu theme, default layout, shortcut.

### Install / update (DLL)
- Latest DLL (always newest release):
  `https://github.com/bogdandaja/RdpAutoType/releases/latest/download/RdpAutoType.dll`
- Copy into the KeePass `Plugins` folder, **Unblock** it
  (right-click → Properties → Unblock), restart KeePass.
- Install **one** format only: DLL **or** PLGX (if both are present, KeePass
  loads the DLL and ignores the PLGX).

---

## 2. Chain KeePass databases (one master opens the others)

Keep one **master** database with an entry per child database. Clicking the
entry opens and unlocks that child — no plugin needed.

### Make an entry per child database
- **Password** = the child database's master password.
- **URL** =
  ```
  cmd://"{APPDIR}\KeePass.exe" "C:\path\to\Child.kdbx" -pw-enc:"{PASSWORD_ENC}"
  ```
- Select the entry → **`Ctrl+U`** (open URL) → the child opens, already unlocked.

**Notes**
- `{APPDIR}` = the KeePass folder (resolved automatically, portable-friendly).
- `-pw-enc:"{PASSWORD_ENC}"` sends the password **encrypted**, so it never
  appears in plain text on the command line.
- Child uses a **key file**: add `-keyfile:"C:\path\to\key.keyx"`.
- Child uses the **Windows user account** key: add `-useraccount`.
- By default the child opens as a **new tab** in the same KeePass instance.

### Keep the master as the primary database
So that closing/reopening KeePass always comes back to the master, not a child:
1. *Tools → Options → Advanced* → **uncheck**
   "Remember and automatically open last used database on startup".
2. Launch KeePass via a **shortcut that opens the master explicitly**:
   ```
   "C:\Program Files\KeePass Password Safe 2\KeePass.exe" "C:\path\to\Master.kdbx"
   ```
   Add `-minimize` to start minimized. Put the shortcut in `shell:startup` to
   run at logon.

### Optional
- **KeeAutoExec** plugin: auto-open selected child databases when the master
  opens (instead of on demand).
- A separate second **instance** (own window/plugins) needs *Tools → Options →
  Advanced* → uncheck "Limit to single instance" — note some plugins misbehave
  with multiple instances.

---

## Gotchas
- **OneDrive / cloud storage:** make sure `.kdbx` files are **downloaded
  locally** (not "cloud-only"), or opening is delayed while they sync.
- **Master = the keys to everything:** anyone who opens the master can open all
  child databases. Protect it accordingly (strong key, auto-lock).
