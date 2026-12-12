using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

using KeePass.Plugins;
using KeePass.Util.Spr;
using KeePassLib;
using KeePassLib.Security;

namespace RdpAutoType
{
    /// <summary>
    /// Cursor popup menu:
    ///   search box (type to filter, live)
    ///   level 1: "Recent" + root groups + Cancel
    ///   level 2+: subgroups (recursive) and each group's entries
    ///   entry level: submenu with actions (Login / Username / Password / URL)
    /// Entries and groups show their KeePass icons.
    /// </summary>
    internal sealed class PopupMenu
    {
        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern int GetWindowText(IntPtr hWnd, System.Text.StringBuilder s, int max);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        // Cue banner (placeholder gri) pe un edit control. wParam=1 => ramane
        // vizibil si cand are focus.
        private const int EM_SETCUEBANNER = 0x1501;

        /// <summary>Cate rezultate maxim afisate in cautare (ca sa nu umple ecranul).</summary>
        private const int SearchResultCap = 50;

        private readonly IPluginHost m_host;
        private readonly Func<Settings> m_getSettings;

        // Punctul in care e ancorat meniul (sus pe ecran). Il reasertam cand
        // lista se schimba, ca sa nu sara caseta de cautare.
        private Point m_anchor;
        private bool m_anchorSet;

        // Parola temporara: doar in memorie, niciodata pe disc. null = neseta.
        private ProtectedString m_tempPw;

        // Layout-ul activ ales din popup (sticky, pe sesiune). Default EN(US).
        private string m_layoutKlid;
        private bool m_layoutInit;

        // Lista rapida de layout-uri din popup: { cod, KLID, nume }.
        private static readonly string[][] QuickLayouts = new string[][]
        {
            new string[] { "en",  "00000409", "English (US)" },
            new string[] { "uk",  "00000809", "English (UK)" },
            new string[] { "fr",  "0000040C", "French (France)" },
            new string[] { "be",  "0000080C", "French (Belgium)" },
            new string[] { "chf", "0000100C", "French (Switzerland)" },
            new string[] { "de",  "00000407", "German (Germany)" },
            new string[] { "chd", "00000807", "German (Switzerland)" },
            new string[] { "it",  "00000410", "Italian" },
            new string[] { "es",  "0000040A", "Spanish" }
        };

        public PopupMenu(IPluginHost host, Func<Settings> getSettings)
        {
            m_host = host;
            m_getSettings = getSettings;
        }

        public void ShowAtCursor(bool withDelay)
        {
            IntPtr target = GetForegroundWindow();

            PwDatabase db = (m_host != null) ? m_host.Database : null;
            if (db == null || !db.IsOpen)
            {
                ShowInfo("No database is open in KeePass.");
                return;
            }

            List<PwEntry> all = CollectEntries(db.RootGroup);
            if (all.Count == 0)
            {
                ShowInfo("The database has no entries.");
                return;
            }

            Settings st = GetSettings();
            ApplyMenuTheme(st);
            ContextMenuStrip menu = NewMenu();

            // Fix sus: chip layout + caseta de cautare + separator. Restul
            // (indexele >= 3) se reconstruieste pe masura ce se tasteaza.
            EnsureLayoutInit(st);
            menu.Items.Add(BuildLayoutChip());   // index 0

            ToolStripTextBox search = new ToolStripTextBox();
            search.AutoSize = false;
            search.Width = 240;
            search.BorderStyle = BorderStyle.FixedSingle;
            try { search.BackColor = m_menuBack; search.ForeColor = m_menuFore; }
            catch { }
            search.ToolTipText = "Search entries...";
            menu.Items.Add(search);
            menu.Items.Add(new ToolStripSeparator());

            // Continutul normal (Recent + grupuri + Cancel), construit o data.
            List<ToolStripItem> baseItems = BuildBaseItems(menu, db, all, st, target, withDelay);
            foreach (ToolStripItem it in baseItems)
                menu.Items.Add(it);

            // Filtrare live.
            search.TextChanged += delegate
            {
                RebuildSearch(menu, search.Text, db, all, baseItems, target, withDelay);
            };

            // Tastatura din caseta de cautare: jos = intra in lista, Enter =
            // deschide actiunile primului rezultat, Esc = inchide.
            search.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Down)
                {
                    ToolStripMenuItem first = FirstActionItem(menu);
                    if (first != null) { first.Select(); e.Handled = true; }
                }
                else if (e.KeyCode == Keys.Enter)
                {
                    ToolStripMenuItem first = FirstActionItem(menu);
                    if (first != null)
                    {
                        first.Select();
                        first.ShowDropDown();
                        e.Handled = true;
                        e.SuppressKeyPress = true;
                    }
                }
                else if (e.KeyCode == Keys.Escape)
                {
                    menu.Close();
                    e.Handled = true;
                }
            };

            // Focus pe caseta imediat ce meniul s-a deschis. ContextMenuStrip da
            // focusul meniului (iar chip-ul de pe pozitia 0 il mai fura), deci
            // fortam focusul pe textbox cu cateva reincercari scurte.
            menu.Opened += delegate
            {
                try { SendMessage(search.TextBox.Handle, EM_SETCUEBANNER, (IntPtr)1, "Search entries..."); }
                catch { }
                Timer t = new Timer();
                t.Interval = 15;
                int[] tries = { 0 };
                t.Tick += delegate
                {
                    tries[0]++;
                    bool ok = false;
                    try
                    {
                        search.Focus();
                        if (search.TextBox != null)
                        {
                            search.TextBox.Focus();
                            ok = search.TextBox.Focused;
                        }
                    }
                    catch { }
                    if (ok || tries[0] >= 6) { t.Stop(); t.Dispose(); }
                };
                t.Start();
            };

            // Deschidem meniul chiar la cursor si NU-i mai schimbam punctul de
            // start. Lista se intinde in jos cat permite ecranul (cu scroll daca
            // e nevoie), iar pozitia de pornire ramane fixa cand tastezi.
            Point cur = Cursor.Position;
            Rectangle wa = Screen.FromPoint(cur).WorkingArea;
            int maxDown = wa.Bottom - cur.Y - 4; // spatiul in jos, pana la marginea ecranului
            if (maxDown > 0) menu.MaximumSize = new Size(0, maxDown);
            menu.Show(cur);
            try { m_anchor = menu.Location; m_anchorSet = true; }
            catch { m_anchorSet = false; }
        }

        /// <summary>Construieste continutul normal al meniului (fara caseta de
        /// cautare): Recent (optional) + grupurile radacina + Cancel.</summary>
        private List<ToolStripItem> BuildBaseItems(ContextMenuStrip menu, PwDatabase db,
            List<PwEntry> all, Settings st, IntPtr target, bool withDelay)
        {
            List<ToolStripItem> items = new List<ToolStripItem>();

            // Parola temporara (in memorie): item sus + Set/Replace.
            if (m_tempPw != null)
            {
                ToolStripMenuItem tmp = new ToolStripMenuItem("Temporary password");
                try { tmp.Image = LoginScriptForm.MakeIconBitmap(16); } catch { }
                ToolStripMenuItem tType = new ToolStripMenuItem("Type password");
                tType.Click += delegate { TypeTemp(target, withDelay); };
                tmp.DropDownItems.Add(tType);
                ToolStripMenuItem tClear = new ToolStripMenuItem("Clear");
                tClear.Click += delegate { m_tempPw = null; };
                tmp.DropDownItems.Add(tClear);
                Style(tmp.DropDown);
                items.Add(tmp);
            }
            ToolStripMenuItem setTmp = new ToolStripMenuItem(
                (m_tempPw == null) ? "Set temporary password..." : "Replace temporary password...");
            setTmp.Click += delegate { PromptSetTempPassword(); };
            items.Add(setTmp);
            items.Add(new ToolStripSeparator());

            if (st.ShowRecent)
            {
                List<PwEntry> recentSorted = new List<PwEntry>(all);
                recentSorted.Sort(delegate(PwEntry a, PwEntry b)
                {
                    return b.LastAccessTime.CompareTo(a.LastAccessTime);
                });

                ToolStripMenuItem recent = new ToolStripMenuItem("Recent");
                int rc = 0;
                int max = (st.RecentCount > 0) ? st.RecentCount : 8;
                foreach (PwEntry pe in recentSorted)
                {
                    if (rc >= max) break;
                    recent.DropDownItems.Add(MakeEntryMenu(db, pe, target, withDelay));
                    rc++;
                }
                if (recent.DropDownItems.Count > 0)
                {
                    Style(recent.DropDown);
                    items.Add(recent);
                    items.Add(new ToolStripSeparator());
                }
            }

            foreach (ToolStripItem it in BuildGroupItems(db, db.RootGroup, target, withDelay))
                items.Add(it);

            items.Add(new ToolStripSeparator());
            ToolStripMenuItem cancel = new ToolStripMenuItem("Cancel");
            cancel.Click += delegate { menu.Close(); };
            items.Add(cancel);

            return items;
        }

        /// <summary>Reconstruieste zona de sub separator: lista normala cand
        /// cautarea e goala, altfel rezultatele plate (cu submeniul lor).</summary>
        private void RebuildSearch(ContextMenuStrip menu, string query, PwDatabase db,
            List<PwEntry> all, List<ToolStripItem> baseItems, IntPtr target, bool withDelay)
        {
            menu.SuspendLayout();
            try
            {
                // Scoate tot ce e sub chip + caseta + separator (indexele 0,1,2).
                while (menu.Items.Count > 3)
                    menu.Items.RemoveAt(menu.Items.Count - 1);

                string q = (query ?? "").Trim();
                if (q.Length == 0)
                {
                    foreach (ToolStripItem it in baseItems)
                        menu.Items.Add(it);
                }
                else
                {
                    string[] toks = q.ToLowerInvariant().Split(
                        (char[])null, StringSplitOptions.RemoveEmptyEntries);

                    // 1. Foldere al caror NUME se potriveste - deasupra, ca
                    //    grupuri expandabile (cu tot continutul lor).
                    int groupsShown = 0;
                    foreach (PwGroup g in AllGroups(db.RootGroup))
                    {
                        if (!GroupMatches(g, toks)) continue;
                        menu.Items.Add(MakeGroupItem(db, g, target, withDelay, true));
                        groupsShown++;
                    }
                    if (groupsShown > 0)
                        menu.Items.Add(new ToolStripSeparator());

                    // 2. Intrari individuale care fac match pe titlu/user/URL.
                    int shown = 0, matched = 0;
                    foreach (PwEntry pe in all)
                    {
                        if (!MatchesQuery(pe, toks)) continue;
                        matched++;
                        if (shown < SearchResultCap)
                        {
                            menu.Items.Add(MakeEntryMenu(db, pe, target, withDelay, true));
                            shown++;
                        }
                    }

                    if (groupsShown == 0 && shown == 0)
                    {
                        ToolStripMenuItem none = new ToolStripMenuItem("(no matches)");
                        none.Enabled = false;
                        menu.Items.Add(none);
                    }
                    else if (matched > shown)
                    {
                        ToolStripMenuItem more = new ToolStripMenuItem(
                            "... " + (matched - shown) + " more - refine search");
                        more.Enabled = false;
                        menu.Items.Add(more);
                    }

                    menu.Items.Add(new ToolStripSeparator());
                    ToolStripMenuItem cancel = new ToolStripMenuItem("Cancel");
                    cancel.Click += delegate { menu.Close(); };
                    menu.Items.Add(cancel);
                }
            }
            finally
            {
                menu.ResumeLayout();
                // Tine meniul ancorat sus: cand lista se mareste/micsoreaza,
                // WinForms l-ar repozitiona si caseta de cautare ar sari.
                try { if (m_anchorSet) menu.Location = m_anchor; } catch { }
            }
        }

        /// <summary>Primul element de actiune (dupa caseta + separator) care e
        /// o intrare activa, pentru navigare din tastatura.</summary>
        private static ToolStripMenuItem FirstActionItem(ContextMenuStrip menu)
        {
            for (int i = 3; i < menu.Items.Count; i++)
            {
                ToolStripMenuItem mi = menu.Items[i] as ToolStripMenuItem;
                if (mi != null && mi.Enabled) return mi;
            }
            return null;
        }

        private static bool MatchesQuery(PwEntry pe, string[] toks)
        {
            string hay = SearchText(pe);
            foreach (string t in toks)
                if (hay.IndexOf(t, StringComparison.Ordinal) < 0) return false;
            return true;
        }

        /// <summary>Textul cautabil al unei intrari: doar titlu + user + URL.
        /// NU include calea grupului - altfel cautarea dupa numele unui folder ar
        /// returna toate intrarile din el.</summary>
        private static string SearchText(PwEntry pe)
        {
            string title = pe.Strings.ReadSafe(PwDefs.TitleField);
            string user = pe.Strings.ReadSafe(PwDefs.UserNameField);
            string url = pe.Strings.ReadSafe(PwDefs.UrlField);
            return ((title ?? "") + "\n" + (user ?? "") + "\n" + (url ?? "")).ToLowerInvariant();
        }

        /// <summary>Toate grupurile descendente (fara radacina).</summary>
        private static List<PwGroup> AllGroups(PwGroup root)
        {
            List<PwGroup> list = new List<PwGroup>();
            if (root != null) CollectGroups(root, list);
            return list;
        }

        private static void CollectGroups(PwGroup g, List<PwGroup> acc)
        {
            foreach (PwGroup sub in g.Groups)
            {
                acc.Add(sub);
                CollectGroups(sub, acc);
            }
        }

        /// <summary>Un folder se potriveste daca NUMELE lui contine toti termenii.</summary>
        private static bool GroupMatches(PwGroup g, string[] toks)
        {
            string name = SafeName(g.Name).ToLowerInvariant();
            foreach (string t in toks)
                if (name.IndexOf(t, StringComparison.Ordinal) < 0) return false;
            return true;
        }

        /// <summary>Tasteaza direct login-ul celei mai recente intrari (fara meniu).</summary>
        public void RunMostRecent(IntPtr target, bool withDelay)
        {
            PwDatabase db = (m_host != null) ? m_host.Database : null;
            if (db == null || !db.IsOpen) { ShowInfo("No database is open in KeePass."); return; }

            List<PwEntry> all = CollectEntries(db.RootGroup);
            if (all.Count == 0) { ShowInfo("The database has no entries."); return; }

            all.Sort(delegate(PwEntry a, PwEntry b)
            {
                return b.LastAccessTime.CompareTo(a.LastAccessTime);
            });
            TypeLogin(all[0], target, withDelay);
        }

        /// <summary>Tasteaza login-ul intrarii potrivite cu fereastra activa
        /// (match pe titlu / host din URL). Fara meniu.</summary>
        public void RunAssociated(IntPtr target, bool withDelay)
        {
            PwDatabase db = (m_host != null) ? m_host.Database : null;
            if (db == null || !db.IsOpen) { ShowInfo("No database is open in KeePass."); return; }

            string wt = WindowTitle(target);
            if (string.IsNullOrEmpty(wt)) { ShowInfo("Could not read the active window title."); return; }

            List<PwEntry> all = CollectEntries(db.RootGroup);
            PwEntry best = null;
            DateTime bt = DateTime.MinValue;
            foreach (PwEntry pe in all)
            {
                if (!MatchesWindow(pe, wt)) continue;
                if (best == null || pe.LastAccessTime.CompareTo(bt) >= 0)
                {
                    best = pe;
                    bt = pe.LastAccessTime;
                }
            }

            if (best == null)
            {
                ShowInfo("No entry matches the active window:\n\"" + wt + "\"");
                return;
            }
            TypeLogin(best, target, withDelay);
        }

        private static bool MatchesWindow(PwEntry pe, string windowTitle)
        {
            string title = pe.Strings.ReadSafe(PwDefs.TitleField);
            if (!string.IsNullOrEmpty(title) &&
                windowTitle.IndexOf(title, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;

            string url = pe.Strings.ReadSafe(PwDefs.UrlField);
            if (!string.IsNullOrEmpty(url))
            {
                string host = UrlHost(url);
                if (!string.IsNullOrEmpty(host) &&
                    windowTitle.IndexOf(host, StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        private static string UrlHost(string url)
        {
            try { return new Uri(url).Host; }
            catch { return url; }
        }

        private static string WindowTitle(IntPtr hWnd)
        {
            try
            {
                if (hWnd == IntPtr.Zero) return "";
                System.Text.StringBuilder sb = new System.Text.StringBuilder(512);
                GetWindowText(hWnd, sb, sb.Capacity);
                return sb.ToString();
            }
            catch { return ""; }
        }

        // Teme meniu: 0=Auto (urmeaza tema), 1=Light, 2=Dark. Alese din Settings.
        private static readonly ToolStripProfessionalRenderer s_lightRenderer =
            new ThemedMenuRenderer(false, new LightColors());
        private static readonly ToolStripProfessionalRenderer s_darkRenderer =
            new ThemedMenuRenderer(true, new DarkColors());

        private ToolStripProfessionalRenderer m_renderer;
        private Color m_menuBack = Color.White;
        private Color m_menuFore = Color.Black;

        private void ApplyMenuTheme(Settings s)
        {
            int mt = (s != null) ? s.MenuTheme : 0;
            bool dark = (mt == 2) || (mt == 0 && IsSystemDark());
            if (dark)
            {
                m_renderer = s_darkRenderer;
                m_menuBack = Color.FromArgb(45, 45, 48);
                m_menuFore = Color.FromArgb(235, 235, 235);
            }
            else
            {
                m_renderer = s_lightRenderer;
                m_menuBack = Color.White;
                m_menuFore = Color.Black;
            }
        }

        private void Style(ToolStripDropDown dd)
        {
            if (dd == null) return;
            if (m_renderer == null) m_renderer = s_lightRenderer;
            dd.Renderer = m_renderer;
            dd.BackColor = m_menuBack;
            dd.ForeColor = m_menuFore;
        }

        private static bool IsSystemDark()
        {
            try
            {
                object v = Microsoft.Win32.Registry.GetValue(
                    @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                    "AppsUseLightTheme", 1);
                if (v is int) return ((int)v) == 0;
            }
            catch { }
            Color c = SystemColors.Menu;
            return (c.R * 0.299 + c.G * 0.587 + c.B * 0.114) < 128;
        }

        private ContextMenuStrip NewMenu()
        {
            ContextMenuStrip m = new ContextMenuStrip();
            m.ShowImageMargin = true;   // loc pentru iconite
            m.ShowCheckMargin = false;
            m.ImageScalingSize = new Size(16, 16);
            m.MaximumSize = new Size(0, Screen.PrimaryScreen.WorkingArea.Height - 40);
            Style(m);
            return m;
        }

        /// <summary>Renderer cu culori fortate (text lizibil), light sau dark.</summary>
        private sealed class ThemedMenuRenderer : ToolStripProfessionalRenderer
        {
            private readonly bool m_dark;
            public ThemedMenuRenderer(bool dark, ProfessionalColorTable t) : base(t)
            {
                m_dark = dark;
                RoundedEdges = false;
            }
            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                Color on = m_dark ? Color.FromArgb(235, 235, 235) : Color.Black;
                Color off = m_dark ? Color.FromArgb(130, 130, 130) : Color.FromArgb(140, 140, 140);
                e.TextColor = e.Item.Enabled ? on : off;
                base.OnRenderItemText(e);
            }
        }

        private sealed class LightColors : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground { get { return Color.White; } }
            public override Color ImageMarginGradientBegin { get { return Color.FromArgb(245, 245, 245); } }
            public override Color ImageMarginGradientMiddle { get { return Color.FromArgb(245, 245, 245); } }
            public override Color ImageMarginGradientEnd { get { return Color.FromArgb(245, 245, 245); } }
            public override Color MenuItemSelected { get { return Color.FromArgb(205, 225, 250); } }
            public override Color MenuItemSelectedGradientBegin { get { return Color.FromArgb(205, 225, 250); } }
            public override Color MenuItemSelectedGradientEnd { get { return Color.FromArgb(205, 225, 250); } }
            public override Color MenuItemPressedGradientBegin { get { return Color.FromArgb(230, 240, 250); } }
            public override Color MenuItemPressedGradientEnd { get { return Color.FromArgb(230, 240, 250); } }
            public override Color MenuItemBorder { get { return Color.FromArgb(120, 160, 210); } }
            public override Color MenuBorder { get { return Color.FromArgb(160, 160, 160); } }
            public override Color SeparatorDark { get { return Color.FromArgb(210, 210, 210); } }
            public override Color SeparatorLight { get { return Color.White; } }
        }

        private sealed class DarkColors : ProfessionalColorTable
        {
            private static readonly Color Bg = Color.FromArgb(45, 45, 48);
            private static readonly Color Margin = Color.FromArgb(37, 37, 38);
            private static readonly Color Sel = Color.FromArgb(62, 92, 130);
            public override Color ToolStripDropDownBackground { get { return Bg; } }
            public override Color ImageMarginGradientBegin { get { return Margin; } }
            public override Color ImageMarginGradientMiddle { get { return Margin; } }
            public override Color ImageMarginGradientEnd { get { return Margin; } }
            public override Color MenuItemSelected { get { return Sel; } }
            public override Color MenuItemSelectedGradientBegin { get { return Sel; } }
            public override Color MenuItemSelectedGradientEnd { get { return Sel; } }
            public override Color MenuItemPressedGradientBegin { get { return Color.FromArgb(70, 100, 140); } }
            public override Color MenuItemPressedGradientEnd { get { return Color.FromArgb(70, 100, 140); } }
            public override Color MenuItemBorder { get { return Color.FromArgb(90, 120, 160); } }
            public override Color MenuBorder { get { return Color.FromArgb(80, 80, 80); } }
            public override Color SeparatorDark { get { return Color.FromArgb(70, 70, 70); } }
            public override Color SeparatorLight { get { return Color.FromArgb(70, 70, 70); } }
        }

        private List<ToolStripItem> BuildGroupItems(PwDatabase db, PwGroup group,
            IntPtr target, bool withDelay)
        {
            List<ToolStripItem> items = new List<ToolStripItem>();
            if (group == null) return items;

            foreach (PwGroup sub in group.Groups)
                items.Add(MakeGroupItem(db, sub, target, withDelay, false));

            foreach (PwEntry pe in group.Entries)
                items.Add(MakeEntryMenu(db, pe, target, withDelay));

            return items;
        }

        /// <summary>Un item de grup (folder) cu submeniu lazy. showPath adauga
        /// calea parintelui in paranteza, pentru dezambiguizare in cautare.</summary>
        private ToolStripMenuItem MakeGroupItem(PwDatabase db, PwGroup sub,
            IntPtr target, bool withDelay, bool showPath)
        {
            PwGroup capturedSub = sub;
            string text = SafeName(sub.Name);
            if (showPath && sub.ParentGroup != null)
            {
                string pp = GroupPath(sub.ParentGroup);
                if (!string.IsNullOrEmpty(pp)) text = text + "  (" + pp + ")";
            }
            ToolStripMenuItem gi = new ToolStripMenuItem(text);
            gi.Image = GroupIcon(db, sub);
            gi.DropDownOpening += delegate
            {
                PopulateGroupSubmenu(gi, db, capturedSub, target, withDelay);
            };
            gi.DropDownItems.Add(new ToolStripMenuItem("")); // placeholder pt sageata
            Style(gi.DropDown);
            return gi;
        }

        private void PopulateGroupSubmenu(ToolStripMenuItem gi, PwDatabase db,
            PwGroup group, IntPtr target, bool withDelay)
        {
            if (gi.Tag != null) return;
            gi.Tag = true;

            gi.DropDownItems.Clear();
            List<ToolStripItem> children = BuildGroupItems(db, group, target, withDelay);
            if (children.Count == 0)
            {
                ToolStripMenuItem empty = new ToolStripMenuItem("(empty)");
                empty.Enabled = false;
                gi.DropDownItems.Add(empty);
            }
            else
            {
                foreach (ToolStripItem c in children)
                    gi.DropDownItems.Add(c);
            }
        }

        private ToolStripMenuItem MakeEntryMenu(PwDatabase db, PwEntry pe,
            IntPtr target, bool withDelay)
        {
            return MakeEntryMenu(db, pe, target, withDelay, false);
        }

        private ToolStripMenuItem MakeEntryMenu(PwDatabase db, PwEntry pe,
            IntPtr target, bool withDelay, bool forcePath)
        {
            string title = pe.Strings.ReadSafe(PwDefs.TitleField);
            string user = pe.Strings.ReadSafe(PwDefs.UserNameField);
            string url = pe.Strings.ReadSafe(PwDefs.UrlField);
            string label = string.IsNullOrEmpty(title) ? "(no title)" : title;

            if ((forcePath || GetSettings().ShowFullPath) && pe.ParentGroup != null)
            {
                string gp = GroupPath(pe.ParentGroup);
                if (!string.IsNullOrEmpty(gp)) label = label + "  (" + gp + ")";
            }

            ToolStripMenuItem root = new ToolStripMenuItem(label);
            root.Image = EntryIcon(db, pe);

            PwEntry captured = pe;
            bool delay = withDelay;

            // Login: ruleaza scriptul salvat al intrarii (username {TAB} parola ...).
            ToolStripMenuItem login = new ToolStripMenuItem("Login");
            login.Click += delegate { TypeLogin(captured, target, delay); };
            root.DropDownItems.Add(login);

            root.DropDownItems.Add(new ToolStripSeparator());

            // Toate campurile standard (chiar daca sunt goale) + campurile custom,
            // fiecare taparabil individual.
            AddFieldItem(root, "Username", PwDefs.UserNameField, user, false, captured, target, delay);
            AddFieldItem(root, "Password", PwDefs.PasswordField,
                pe.Strings.ReadSafe(PwDefs.PasswordField), true, captured, target, delay);
            AddFieldItem(root, "URL", PwDefs.UrlField, url, false, captured, target, delay);

            foreach (KeyValuePair<string, ProtectedString> kv in pe.Strings)
            {
                if (PwDefs.IsStandardField(kv.Key)) continue;
                AddFieldItem(root, kv.Key, kv.Key, kv.Value.ReadString(),
                    kv.Value.IsProtected, captured, target, delay);
            }

            Style(root.DropDown);
            return root;
        }

        private void AddFieldItem(ToolStripMenuItem root, string label, string field,
            string value, bool secret, PwEntry pe, IntPtr target, bool withDelay)
        {
            string text = label;
            if (!secret && !string.IsNullOrEmpty(value))
                text = label + ": " + Shorten(value);
            ToolStripMenuItem it = new ToolStripMenuItem(text);
            string f = field;
            PwEntry captured = pe;
            it.Click += delegate { TypeField(f, captured, target, withDelay); };
            root.DropDownItems.Add(it);
        }

        // --- icons ---

        private Image EntryIcon(PwDatabase db, PwEntry pe)
        {
            try
            {
                if (pe.CustomIconUuid != null && !pe.CustomIconUuid.Equals(PwUuid.Zero) && db != null)
                {
                    Image ci = db.GetCustomIcon(pe.CustomIconUuid, 16, 16);
                    if (ci != null) return ci;
                }
                return StandardIcon((int)pe.IconId);
            }
            catch { return null; }
        }

        private Image GroupIcon(PwDatabase db, PwGroup g)
        {
            try
            {
                if (g.CustomIconUuid != null && !g.CustomIconUuid.Equals(PwUuid.Zero) && db != null)
                {
                    Image ci = db.GetCustomIcon(g.CustomIconUuid, 16, 16);
                    if (ci != null) return ci;
                }
                return StandardIcon((int)g.IconId);
            }
            catch { return null; }
        }

        private Image StandardIcon(int iconId)
        {
            try
            {
                var mw = m_host.MainWindow;
                if (mw == null || mw.ClientIcons == null) return null;
                var imgs = mw.ClientIcons.Images;
                if (imgs != null && iconId >= 0 && iconId < imgs.Count)
                    return imgs[iconId];
            }
            catch { }
            return null;
        }

        // --- helpers ---

        private static List<PwEntry> CollectEntries(PwGroup root)
        {
            List<PwEntry> list = new List<PwEntry>();
            if (root == null) return list;
            foreach (PwEntry pe in root.GetEntries(true))
                list.Add(pe);
            return list;
        }

        private static string SafeName(string s)
        {
            return string.IsNullOrEmpty(s) ? "(group)" : s;
        }

        private static string GroupPath(PwGroup g)
        {
            List<string> parts = new List<string>();
            PwGroup cur = g;
            // urca pana la radacina; radacina (fara parinte) se omite
            while (cur != null && cur.ParentGroup != null)
            {
                parts.Insert(0, SafeName(cur.Name));
                cur = cur.ParentGroup;
            }
            return string.Join(" / ", parts.ToArray());
        }

        private static string Shorten(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return (s.Length > 40) ? s.Substring(0, 37) + "..." : s;
        }

        // --- typing ---

        private void TypeLogin(PwEntry pe, IntPtr target, bool withDelay)
        {
            Settings s = GetSettings();
            Touch(pe);

            PwDatabase db = (m_host != null) ? m_host.Database : null;
            List<SeqElement> elems = BuildSequence(pe, s);
            IntPtr hkl = LayoutFor(pe);
            RunTyping(target, withDelay, s, delegate
            {
                ScanCodeTyper.TargetHkl = hkl;
                RunElements(pe, elems, s, db);
            });
        }

        /// <summary>Initializeaza layout-ul sticky o singura data: din setarea
        /// globala daca e setata, altfel EN(US).</summary>
        private void EnsureLayoutInit(Settings st)
        {
            if (m_layoutInit) return;
            string g = (st != null) ? st.TargetLayout : null;
            m_layoutKlid = !string.IsNullOrEmpty(g) ? g.Trim() : "00000409"; // EN(US)
            m_layoutInit = true;
        }

        /// <summary>Codul scurt (en/fr/de...) pentru un KLID; "en" daca nu-l stim.</summary>
        private static string CodeFor(string klid)
        {
            if (!string.IsNullOrEmpty(klid))
                foreach (string[] q in QuickLayouts)
                    if (string.Equals(q[1], klid, StringComparison.OrdinalIgnoreCase)) return q[0];
            return "en";
        }

        /// <summary>Chip-ul de layout din capul popup-ului (sticky). Submeniu cu
        /// lista rapida; alegerea seteaza layout-ul si redeschide popup-ul.</summary>
        private ToolStripMenuItem BuildLayoutChip()
        {
            ToolStripMenuItem chip = new ToolStripMenuItem(
                "Layout: " + CodeFor(m_layoutKlid).ToUpperInvariant());
            foreach (string[] q in QuickLayouts)
            {
                string klid = q[1];
                ToolStripMenuItem li = new ToolStripMenuItem(q[0] + "  -  " + q[2]);
                li.Checked = string.Equals(klid, m_layoutKlid, StringComparison.OrdinalIgnoreCase);
                li.Click += delegate { m_layoutKlid = klid; ReopenAfterLayout(); };
                chip.DropDownItems.Add(li);
            }
            Style(chip.DropDown);
            return chip;
        }

        /// <summary>Redeschide popup-ul dupa ce s-a ales un layout (meniul s-a
        /// inchis la click pe submeniu), ca sa poti continua direct cu Login.</summary>
        private void ReopenAfterLayout()
        {
            try
            {
                Form mw = (m_host != null) ? m_host.MainWindow : null;
                if (mw != null && mw.IsHandleCreated)
                    mw.BeginInvoke((MethodInvoker)delegate { ShowAtCursor(false); });
            }
            catch { }
        }

        /// <summary>HKL-ul layout-ului pentru o intrare: override per intrare
        /// (campul custom "RdpAutoType-Layout"), altfel layout-ul ales sticky din
        /// popup. Zero = layout local.</summary>
        private IntPtr LayoutFor(PwEntry pe)
        {
            string klid = null;
            if (pe != null)
            {
                string o = pe.Strings.ReadSafe("RdpAutoType-Layout");
                if (!string.IsNullOrEmpty(o)) klid = o.Trim();
            }
            if (string.IsNullOrEmpty(klid))
            {
                EnsureLayoutInit(GetSettings());
                klid = m_layoutKlid;
            }
            return string.IsNullOrEmpty(klid) ? IntPtr.Zero : ScanCodeTyper.LoadLayout(klid);
        }

        /// <summary>Tasteaza parola temporara (daca e setata), cu layout-ul global.</summary>
        private void TypeTemp(IntPtr target, bool withDelay)
        {
            if (m_tempPw == null) return;
            string val = m_tempPw.ReadString();
            if (string.IsNullOrEmpty(val)) return;
            Settings s = GetSettings();
            IntPtr hkl = LayoutFor(null);
            RunTyping(target, withDelay, s, delegate
            {
                ScanCodeTyper.TargetHkl = hkl;
                ScanCodeTyper.Type(val, s.PerCharDelayMs);
            });
        }

        /// <summary>Dialog mic pentru a seta/inlocui parola temporara.</summary>
        private void PromptSetTempPassword()
        {
            using (Form f = new Form())
            {
                f.Text = "Temporary password";
                f.FormBorderStyle = FormBorderStyle.FixedDialog;
                f.StartPosition = FormStartPosition.CenterScreen;
                f.MaximizeBox = false; f.MinimizeBox = false; f.ShowInTaskbar = false;
                f.Font = SystemFonts.MessageBoxFont;
                f.AutoScaleMode = AutoScaleMode.Font;
                int u = f.Font.Height;
                f.ClientSize = new Size(u * 24, u * 9);

                // Butoane intr-un panou ancorat JOS, ca sa nu poata fi taiate.
                Panel bottom = new Panel();
                bottom.Dock = DockStyle.Bottom;
                bottom.Height = (int)(u * 2.8);
                FlowLayoutPanel btns = new FlowLayoutPanel();
                btns.Dock = DockStyle.Right;
                btns.FlowDirection = FlowDirection.LeftToRight;
                btns.AutoSize = true;
                btns.AutoSizeMode = AutoSizeMode.GrowAndShrink;
                btns.WrapContents = false;
                btns.Padding = new Padding(0, (int)(u * 0.5), u, (int)(u * 0.5));
                Button ok = new Button();
                ok.Text = "OK"; ok.DialogResult = DialogResult.OK;
                ok.AutoSize = true; ok.AutoSizeMode = AutoSizeMode.GrowAndShrink;
                ok.MinimumSize = new Size(u * 5, (int)(u * 1.8));
                Button cancel = new Button();
                cancel.Text = "Cancel"; cancel.DialogResult = DialogResult.Cancel;
                cancel.AutoSize = true; cancel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
                cancel.MinimumSize = new Size(u * 5, (int)(u * 1.8));
                cancel.Margin = new Padding(u / 2, 0, 0, 0);
                btns.Controls.Add(ok); btns.Controls.Add(cancel);
                bottom.Controls.Add(btns);

                // Continutul, deasupra.
                TableLayoutPanel t = new TableLayoutPanel();
                t.Dock = DockStyle.Fill;
                t.ColumnCount = 1;
                t.Padding = new Padding(u, u, u, u);

                Label lbl = new Label();
                lbl.Text = "Enter a temporary password (kept in memory only):";
                lbl.AutoSize = true;
                lbl.Margin = new Padding(0, 0, 0, u / 2);

                TextBox tb = new TextBox();
                tb.UseSystemPasswordChar = true;
                tb.Width = u * 20;
                tb.Anchor = AnchorStyles.Left | AnchorStyles.Right;
                if (m_tempPw != null) tb.Text = m_tempPw.ReadString();

                CheckBox show = new CheckBox();
                show.Text = "Show password";
                show.AutoSize = true;
                show.Margin = new Padding(0, u / 3, 0, 0);
                show.CheckedChanged += delegate { tb.UseSystemPasswordChar = !show.Checked; };

                t.Controls.Add(lbl);
                t.Controls.Add(tb);
                t.Controls.Add(show);

                // Fill primul, apoi Bottom.
                f.Controls.Add(t);
                f.Controls.Add(bottom);
                f.AcceptButton = ok; f.CancelButton = cancel;

                if (f.ShowDialog() == DialogResult.OK)
                {
                    string v = tb.Text;
                    m_tempPw = string.IsNullOrEmpty(v) ? null : new ProtectedString(true, v);
                }
            }
        }

        /// <summary>Secventa de rulat: cea salvata pe intrare (Login Script),
        /// altfel default-ul user {TAB} parola (+ Enter daca Auto Submit).</summary>
        private static List<SeqElement> BuildSequence(PwEntry pe, Settings s)
        {
            string seq = SafeSequence(pe);
            if (!string.IsNullOrEmpty(seq))
                return SeqCodec.Parse(seq);

            // Default: Ctrl+A inainte de fiecare camp (goleste ce era),
            // apoi Username {TAB} Ctrl+A Password {ENTER}.
            List<SeqElement> d = new List<SeqElement>();
            d.Add(SeqElement.NewChar('a', true, false, false));   // Ctrl+A
            d.Add(SeqElement.NewField("USERNAME"));
            d.Add(SeqElement.NewSpecial("TAB", false, false, false, 1));
            if (s.FieldDelayMs > 0) d.Add(SeqElement.NewDelay(s.FieldDelayMs));
            d.Add(SeqElement.NewChar('a', true, false, false));   // Ctrl+A
            d.Add(SeqElement.NewField("PASSWORD"));
            d.Add(SeqElement.NewSpecial("ENTER", false, false, false, 1));
            return d;
        }

        private static string SafeSequence(PwEntry pe)
        {
            try { return (pe.AutoType != null) ? pe.AutoType.DefaultSequence : null; }
            catch { return null; }
        }

        private static void RunElements(PwEntry pe, List<SeqElement> elems, Settings s, PwDatabase db)
        {
            foreach (SeqElement e in elems)
            {
                switch (e.Kind)
                {
                    case SeqKind.Text:
                        if (!string.IsNullOrEmpty(e.Text))
                            ScanCodeTyper.Type(e.Text, s.PerCharDelayMs);
                        break;
                    case SeqKind.Field:
                        string v = ResolveField(pe, e.FieldToken, db);
                        if (!string.IsNullOrEmpty(v))
                            ScanCodeTyper.Type(v, s.PerCharDelayMs);
                        break;
                    case SeqKind.Key:
                        byte vk = (e.SpecialKey.Length > 0)
                            ? SeqCodec.VkFor(e.SpecialKey)
                            : ScanCodeTyper.VkForChar(e.KeyChar);
                        if (vk != 0)
                            ScanCodeTyper.SendKey(vk, e.Ctrl, e.Shift, e.Alt, e.Count);
                        break;
                    case SeqKind.Delay:
                        if (e.DelayMs > 0)
                            System.Threading.Thread.Sleep(e.DelayMs);
                        break;
                }
            }
        }

        private static string ResolveField(PwEntry pe, string token, PwDatabase db)
        {
            if (string.IsNullOrEmpty(token)) return "";
            string up = token.ToUpperInvariant();
            string raw;
            if (up == "USERNAME") raw = pe.Strings.ReadSafe(PwDefs.UserNameField);
            else if (up == "PASSWORD") raw = pe.Strings.ReadSafe(PwDefs.PasswordField);
            else if (up == "URL") raw = pe.Strings.ReadSafe(PwDefs.UrlField);
            else if (up == "TITLE") raw = pe.Strings.ReadSafe(PwDefs.TitleField);
            else if (up == "NOTES") raw = pe.Strings.ReadSafe(PwDefs.NotesField);
            else if (up.StartsWith("S:")) raw = pe.Strings.ReadSafe(token.Substring(2));
            else raw = "";
            return Deref(raw, pe, db);
        }

        /// <summary>Rezolva referintele de camp ({REF:...}) si celelalte
        /// placeholdere prin motorul KeePass (SprEngine), exact ca la copy/autotype:
        /// asa valoarea reala e tastata, nu textul referintei. Daca valoarea nu
        /// contine '{', e returnata neschimbata.</summary>
        private static string Deref(string value, PwEntry pe, PwDatabase db)
        {
            if (string.IsNullOrEmpty(value) || value.IndexOf('{') < 0) return value;
            if (pe == null || db == null) return value;
            try
            {
                SprContext ctx = new SprContext(pe, db, SprCompileFlags.All);
                string outp = SprEngine.Compile(value, ctx);
                return (outp != null) ? outp : value;
            }
            catch { return value; }
        }

        private void TypeField(string field, PwEntry pe, IntPtr target, bool withDelay)
        {
            PwDatabase db = (m_host != null) ? m_host.Database : null;
            string val = Deref(pe.Strings.ReadSafe(field), pe, db);
            Settings s = GetSettings();
            Touch(pe);
            IntPtr hkl = LayoutFor(pe);

            RunTyping(target, withDelay, s, delegate
            {
                ScanCodeTyper.TargetHkl = hkl;
                if (!string.IsNullOrEmpty(val))
                    ScanCodeTyper.Type(val, s.PerCharDelayMs);
            });
        }

        private void RunTyping(IntPtr target, bool withDelay, Settings s, Action body)
        {
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                System.Threading.Thread.Sleep(150);
                if (target != IntPtr.Zero) SetForegroundWindow(target);
                System.Threading.Thread.Sleep(withDelay ? 3000 : 100);
                try
                {
                    ScanCodeTyper.KeyPressDelayMs = s.KeyPressDelayMs;
                    body();
                }
                catch { }
            });
        }

        private Settings GetSettings()
        {
            return (m_getSettings != null) ? m_getSettings() : new Settings();
        }

        private static void Touch(PwEntry pe)
        {
            try { pe.Touch(false); } catch { }
        }

        private static void ShowInfo(string msg)
        {
            MessageBox.Show(msg, "RdpAutoType", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }
}
