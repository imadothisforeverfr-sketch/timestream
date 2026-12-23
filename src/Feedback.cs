// Timestream: Feedback form, notes for Claude, player submissions.
// Split out of RivalsCompanion.cs in 2.1, code unchanged.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using System.Threading;

namespace RivalsCompanion
{
    public partial class MainWindow
    {
        // ------------------------------------------------------------ FEEDBACK -> Google Form (answers land in the owner's Google Sheet)
        // ------------------------------------------------------------ NOTES FOR CLAUDE (user, 2026-12-13): this PC only
        // config.json "tab_notes": true shows a NOTE button in the top bar. It opens a pop-up for the tab you are on; each note is
        // added to notes\tab-notes\<tab>.md with the date, for Claude to read and improve that tab. The public build's config.json
        // never has this switch (release.py refuses it), and notes\ is never copied to the public folder.
        bool TabNotesOn { get { return J.G(cfg, "tab_notes") is bool && (bool)J.G(cfg, "tab_notes"); } }
        static string NoteSlug(string s) { return Regex.Replace((s ?? "").ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-'); }
        string TabNoteKey() { var h = Get(sel); return page == "heroes" && h != null ? "heroes-" + NoteSlug(h.Name) : page == "maps" && !string.IsNullOrEmpty(mapSel) ? "maps-" + NoteSlug(mapSel) : NoteSlug(page); }
        string TabNoteLabel() { var h = Get(sel); return page == "heroes" && h != null ? "HEROES · " + h.Name : page == "maps" && !string.IsNullOrEmpty(mapSel) ? "MAPS · " + mapSel : page.ToUpperInvariant(); }
        // 1.5.0 (teach Timestream): YOUR NOTES on a hero's or map's page, from the same notes files as the NOTE button
        // (this PC only: shown only where "tab_notes" is on). Newest first; ✎ ADD A NOTE opens the NOTE pop-up.
        FrameworkElement YourNotes(string key)
        {
            if (!TabNotesOn) return null;
            var box = new StackPanel();
            Action fill = null;
            fill = () =>
            {
                box.Children.Clear();
                var head = new DockPanel();
                var add = U.Button("✎ Add a note", () => { ShowTabNotes(); fill(); }); add.Tag = "yournotes:add"; DockPanel.SetDock(add, Dock.Right); head.Children.Add(add);
                head.Children.Add(U.Section("Your notes"));
                box.Children.Add(head);
                string f = System.IO.Path.Combine(TabNotesDir, key + ".md");
                var parts = File.Exists(f) ? Regex.Split(File.ReadAllText(f), @"(?m)^## ").Skip(1).Reverse().ToList() : new List<string>();
                var intro = U.T(parts.Count == 0 ? "Nothing yet. Write what you know (tips, spots, matchups, a creator's guide) and it's kept on this PC for Claude to turn into real content at the next update."
                    : "On this PC only. Yellow = not yet folded into the app, green = done.", 12, P.Dim);
                intro.TextWrapping = TextWrapping.Wrap; intro.Margin = new Thickness(0, 0, 0, 4); box.Children.Add(intro);
                foreach (var p0 in parts.Take(4))
                {
                    int nl = p0.IndexOf('\n'); string when = nl > 0 ? p0.Substring(0, nl).Trim() : p0.Trim(), body = nl > 0 ? p0.Substring(nl + 1).Trim() : "";
                    var hh = U.T(when, 11.5, when.Contains("(done") ? P.Green : P.Yellow); hh.Margin = new Thickness(0, 8, 0, 1); box.Children.Add(hh);
                    var b = U.T(body.Length > 600 ? body.Substring(0, 600) + "…" : body, 12.5, P.Text); b.TextWrapping = TextWrapping.Wrap; box.Children.Add(b);
                }
                if (parts.Count > 4) { var more = U.T("+ " + (parts.Count - 4) + " older (in the notes pop-up and notes\\tab-notes\\" + key + ".md)", 11.5, P.Dim2); more.Margin = new Thickness(0, 6, 0, 0); box.Children.Add(more); }
            };
            fill();
            return box;
        }
        string tabNotesDirTest;   // self-test only: a temp folder, so the real notes are never touched
        string TabNotesDir { get { return tabNotesDirTest ?? System.IO.Path.Combine(root, "notes", "tab-notes"); } }
        void SaveTabNote(string key, string label, string text)
        {
            text = (text ?? "").Trim(); if (text == "") return;
            Directory.CreateDirectory(TabNotesDir);
            string f = System.IO.Path.Combine(TabNotesDir, key + ".md");
            string head = File.Exists(f) ? "" : "# Notes on the " + label + " tab (Timestream " + AppVer + ")\n\nNewest last. Claude: read these, improve the tab, then mark each one (done) with the version.\n\n";
            File.AppendAllText(f, head + "## " + DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " · " + AppVer + " (open)\n" + text + "\n\n", new System.Text.UTF8Encoding(false));
        }
        // the two-button question when a pop-up closes with unsaved changes (user: Save / Discard only)
        bool AskSaveDiscard(Window owner, string what)
        {
            if (SelfTest) return false;
            StackPanel sp; var w = MakeDialog(owner, "Save first?", null, 420, out sp);
            var t = U.T(what, 13.5, P.Text); t.TextWrapping = TextWrapping.Wrap; sp.Children.Add(t);
            bool save = false;
            var row = U.Wrap(); row.Margin = new Thickness(0, 14, 0, 0); row.HorizontalAlignment = HorizontalAlignment.Right;
            var bs = U.Button("Save", () => { save = true; w.Close(); }, true); bs.Margin = new Thickness(0, 0, 8, 0);
            var bd = U.Button("Discard", () => { save = false; w.Close(); });
            row.Children.Add(bs); row.Children.Add(bd); sp.Children.Add(row);
            w.ShowDialog();
            return save;
        }
        void ShowTabNotes()
        {
            string key = TabNoteKey(), label = TabNoteLabel();
            string f = System.IO.Path.Combine(TabNotesDir, key + ".md");
            StackPanel sp; var w = MakeDialog(this, "Notes for Claude", label + " · saved on this PC only (notes\\tab-notes\\" + key + ".md)", 640, out sp);
            var intro = U.T("What should change on this tab? Anything you write is added to the notes file for this tab, with the date, for Claude to read next time. Nothing is sent anywhere.", 13, P.Dim);
            intro.TextWrapping = TextWrapping.Wrap; intro.Margin = new Thickness(0, 2, 0, 10); sp.Children.Add(intro);
            var msg = new TextBox { Background = P.Panel2, Foreground = P.Text, CaretBrush = P.Text, BorderBrush = P.Line, Padding = new Thickness(8, 6, 8, 6), FontSize = 14,
                AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 170, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            sp.Children.Add(U.Field(msg));
            var status = U.T("", 12.5, P.Dim); status.TextWrapping = TextWrapping.Wrap; status.Margin = new Thickness(0, 8, 0, 0);
            var row = U.Wrap(); row.Margin = new Thickness(0, 10, 0, 0);
            var save = U.Button("Save note", () =>
            {
                if (msg.Text.Trim() == "") { status.Text = "Write something first."; return; }
                try { SaveTabNote(key, label, msg.Text); msg.Text = ""; status.Text = "Saved. Write another, or close."; status.Foreground = P.Green; ShowEarlier(sp, f, w); }
                catch (Exception ex) { status.Text = "Couldn't save: " + ex.Message; status.Foreground = P.Red; }
            }, true);
            save.Margin = new Thickness(0, 0, 8, 0); save.Tag = "tabnotes:save";
            var open = U.Button("Open notes folder", () => { Directory.CreateDirectory(TabNotesDir); Open(TabNotesDir); });
            row.Children.Add(save); row.Children.Add(open); sp.Children.Add(row); sp.Children.Add(status);
            // 1.5.0 (teach Timestream): a creator's guide or video timestamps, saved into the same notes with who made it and where
            var gHead = U.T("▸ Paste a creator guide or video timestamps", 12, P.Orange, FontWeights.Bold); gHead.Margin = new Thickness(0, 14, 0, 0);
            var gBox = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 6, 0, 0) };
            Func<string, TextBox> one = hint => new TextBox { Background = P.Panel2, Foreground = P.Text, CaretBrush = P.Text, BorderBrush = P.Line, Padding = new Thickness(8, 5, 8, 5), FontSize = 13.5, ToolTip = hint };
            var gWho = one("The creator's name, as they go by"); var gLink = one("A link to the guide or video (timestamps welcome)");
            var gText = new TextBox { Background = P.Panel2, Foreground = P.Text, CaretBrush = P.Text, BorderBrush = P.Line, Padding = new Thickness(8, 6, 8, 6), FontSize = 13.5, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 130, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            foreach (var pr in new[] { Tuple.Create("CREATOR", gWho), Tuple.Create("LINK", gLink), Tuple.Create("The guide, tips or timestamps", gText) })
            { var l = U.T(pr.Item1, 11, P.Dim, FontWeights.Bold); l.Margin = new Thickness(0, 6, 0, 2); gBox.Children.Add(l); gBox.Children.Add(U.Field(pr.Item2)); }
            var gStatus = U.T("", 12.5, P.Dim); gStatus.Margin = new Thickness(0, 6, 0, 0);
            var gSave = U.Button("Save guide", () =>
            {
                if (gText.Text.Trim() == "") { gStatus.Text = "Paste the guide or timestamps first."; gStatus.Foreground = P.Yellow; return; }
                string who = gWho.Text.Trim() == "" ? "a creator (name not given)" : gWho.Text.Trim();
                try { SaveTabNote(key, label, "Creator guide from " + who + (gLink.Text.Trim() != "" ? " · " + gLink.Text.Trim() : "") + ":\n" + gText.Text.Trim()); gText.Text = ""; gStatus.Text = "Saved with the creator's name. Claude checks it against the kit before anything goes in."; gStatus.Foreground = P.Green; ShowEarlier(sp, f, w); }
                catch (Exception ex) { gStatus.Text = "Couldn't save: " + ex.Message; gStatus.Foreground = P.Red; }
            });
            gSave.Margin = new Thickness(0, 8, 0, 0); gSave.HorizontalAlignment = HorizontalAlignment.Left; gSave.Tag = "tabnotes:guide";
            gBox.Children.Add(gSave); gBox.Children.Add(gStatus);
            U.Click(gHead, () => { bool o = gBox.Visibility != Visibility.Visible; gBox.Visibility = o ? Visibility.Visible : Visibility.Collapsed; gHead.Text = (o ? "▾" : "▸") + " Paste a creator guide or video timestamps"; });
            sp.Children.Add(gHead); sp.Children.Add(gBox);
            ShowEarlier(sp, f, w);
            bool asked = false;
            w.Closing += (s0, e0) =>
            {
                if (asked || msg.Text.Trim() == "") return;
                asked = true;
                if (AskSaveDiscard(w, "You wrote a note on the " + label + " tab and didn't save it.")) { try { SaveTabNote(key, label, msg.Text); } catch { } }
            };
            w.Loaded += (s0, e0) => msg.Focus();
            CloseOnOutsideClick(w);
            if (SelfTest) { lastDialog = w; w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = -32000; w.Top = -32000; w.ShowActivated = false; w.Show(); w.UpdateLayout(); return; }
            w.ShowDialog();
        }
        // the notes already written for this tab, newest first, under the box
        void ShowEarlier(StackPanel sp, string f, Window w)
        {
            var old = sp.Children.OfType<FrameworkElement>().FirstOrDefault(x => (x.Tag as string) == "tabnotes:earlier");
            if (old != null) sp.Children.Remove(old);
            if (!File.Exists(f)) return;
            var parts = Regex.Split(File.ReadAllText(f), @"(?m)^## ").Skip(1).Reverse().Take(8).ToList();
            if (parts.Count == 0) return;
            var box = new StackPanel { Margin = new Thickness(0, 14, 0, 0), Tag = "tabnotes:earlier" };
            box.Children.Add(U.T("Earlier notes on this tab", 11.5, P.Dim, FontWeights.Bold));
            foreach (var p in parts)
            {
                int nl = p.IndexOf('\n'); string when = nl > 0 ? p.Substring(0, nl).Trim() : p.Trim(), body = nl > 0 ? p.Substring(nl + 1).Trim() : "";
                var h = U.T(when, 11.5, when.Contains("(done") ? P.Green : P.Yellow); h.Margin = new Thickness(0, 8, 0, 1); box.Children.Add(h);
                var b = U.T(body, 12.5, P.Text); b.TextWrapping = TextWrapping.Wrap; box.Children.Add(b);
            }
            sp.Children.Add(box);
        }

        const string FormPost = "https://docs.google.com/forms/d/e/1FAIpQLSdhV_5H0WnBlgSG_WIO5ZNc_As1_woC3WgYHDZyxgUe2AkeWQ/formResponse";
        static readonly string[][] FeedbackTabs = {
            new[] { "home", "HOME" }, new[] { "heroes", "HEROES" }, new[] { "threats", "WHO COUNTERS ME" }, new[] { "counter", "COUNTER PICK" }, new[] { "meta", "TIER & META" },
            new[] { "pool", "MY POOL" }, new[] { "you", "YOU" }, new[] { "stats", "STATS" }, new[] { "prof", "PROFICIENCY" }, new[] { "plan", "RANKED PLAN" },
            new[] { "match", "MATCH" }, new[] { "guide", "GUIDE" }, new[] { "maps", "MAPS" }, new[] { "notes", "PATCH NOTES" }, new[] { "", "General" } };
        internal Func<string> lastFeedbackAbout;   // self-test: what the ABOUT line says
        string FeedbackPageNow()
        {
            var cur = Get(sel);
            if ((page == "heroes" || page == "threats" || page == "prof") && cur != null) return cur.Name;
            if (page == "maps" && !string.IsNullOrEmpty(mapSel)) return mapSel;
            if (page == "stats") return (statsMode == "qp" ? "Quick Play" : statsMode == "all" ? "Quick Play + Ranked" : statsMode == "every" ? "All modes" : statsMode == "g18" ? "18v18" : "Ranked") + (statsSeason != "" ? " · " + statsSeason : "");
            return "";
        }
        void ShowFeedback() { ShowFeedback(null); }
        void ShowFeedback(string pageText)
        {
            StackPanel sp; var w = MakeDialog(this, "Send feedback", "Anonymous · goes straight to the developer", 540, out sp);
            var intro = U.T("Found a bug, wrong hero info, or have an idea? No name, player ID or account is sent. Leave Contact empty to stay anonymous.", 13, P.Dim); intro.TextWrapping = TextWrapping.Wrap; intro.Margin = new Thickness(0, 4, 0, 12);
            sp.Children.Add(intro);
            Func<string, UIElement> lab = t => { var l = U.T(t, 11.5, P.Dim, FontWeights.Bold); l.Margin = new Thickness(0, 8, 0, 3); return l; };
            var types = new[] { "Bug", "Idea", "Hero info is wrong", "Other" }; string type = "Bug";
            var tw = U.Wrap(); var tbtns = new List<Border>();
            foreach (var t in types)
            {
                string tt = t; Border b = null;
                b = U.Slant(U.H(t.ToUpperInvariant(), 13, t == type ? P.Black : P.Dim), t == type ? (Brush)P.Hot : P.Panel2, new Thickness(11, 4, 11, 4), -12);
                b.Margin = new Thickness(0, 0, 6, 4); tbtns.Add(b);
                U.Click(b, () => { type = tt; for (int i = 0; i < types.Length; i++) { bool on = types[i] == tt; U.SetPill(tbtns[i], on); } });
                tw.Children.Add(b);
            }
            sp.Children.Add(lab("TYPE")); sp.Children.Add(tw);
            Func<bool, double, TextBox> box = (multi, h) => new TextBox { Background = P.Panel2, Foreground = P.Text, CaretBrush = P.Text, BorderBrush = P.Line, Padding = new Thickness(8, 6, 8, 6), FontSize = 14,
                AcceptsReturn = multi, TextWrapping = multi ? TextWrapping.Wrap : TextWrapping.NoWrap, Height = h, VerticalScrollBarVisibility = multi ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled };
            // 1.6.2 (user): starts on the tab and page you're on; both can be changed, and they go at the front of what's sent
            var aboutTab = new ComboBox { FontSize = 13, MinWidth = 190, Margin = new Thickness(0, 0, 8, 0) };
            foreach (var t in FeedbackTabs) aboutTab.Items.Add(t[1]);
            var ft = FeedbackTabs.FirstOrDefault(t => t[0] == page); aboutTab.SelectedItem = ft != null ? ft[1] : "General";
            var hero = box(false, double.NaN); hero.MinWidth = 230; hero.Text = pageText ?? FeedbackPageNow();
            hero.ToolTip = "The page inside the tab: a hero, a map, a sub-tab. Empty = the whole tab.";
            var aboutRow = U.Row(aboutTab, U.Field(hero)); aboutRow.Tag = "feedback:about";
            sp.Children.Add(lab("About (tab · page, change if needed)")); sp.Children.Add(aboutRow);
            Func<string> about = () => (aboutTab.SelectedItem as string ?? "General") + (hero.Text.Trim() != "" ? " · " + hero.Text.Trim() : "");
            lastFeedbackAbout = about;
            var msg = box(true, 130); sp.Children.Add(lab("What happened, or what's your idea?")); sp.Children.Add(U.Field(msg));
            var contact = box(false, double.NaN); sp.Children.Add(lab("Contact, if you want a reply (optional)")); sp.Children.Add(U.Field(contact));
            var info = U.Toggle(new CheckBox { Content = new TextBlock { Text = "Include app details (version, page, screen size). No personal info.", TextWrapping = TextWrapping.Wrap, Foreground = P.Dim, FontSize = 12.5 }, IsChecked = true, Margin = new Thickness(0, 14, 0, 0) });
            sp.Children.Add(info);
            var status = U.T("", 12.5, P.Dim); status.TextWrapping = TextWrapping.Wrap; status.Margin = new Thickness(0, 10, 0, 0);
            var send = U.Button("Send", () => { }, true); send.HorizontalAlignment = HorizontalAlignment.Right; send.Margin = new Thickness(0, 12, 0, 0);
            bool busy = false;
            U.Click(send, () =>
            {
                if (busy) return;
                if (msg.Text.Trim().Length < 3) { status.Text = "Write a few words first."; status.Foreground = P.Yellow; return; }
                busy = true; status.Text = "Sending…"; status.Foreground = P.Dim;
                var ver = AppVer + " (" + File.GetLastWriteTime(System.Reflection.Assembly.GetExecutingAssembly().Location).ToString("yyyy-MM-dd") + ")";
                string details = info.IsChecked == true ? "build " + ver + " · page " + page + " · " + (narrow ? "stacked" : "wide") + " " + (int)ActualWidth + "x" + (int)ActualHeight + " · " + Environment.OSVersion.VersionString + " · season " + J.S(D, "season") : "";
                var fields = new Dictionary<string, string> { { "entry.1601127632", type }, { "entry.1921027462", about() }, { "entry.555279651", "[" + about() + "] " + msg.Text.Trim() }, { "entry.579131332", contact.Text.Trim() }, { "entry.298746769", details } };
                // local copy first, always
                string saved = "";
                try
                {
                    var dir = System.IO.Path.Combine(root, "data", "feedback"); Directory.CreateDirectory(dir);
                    saved = System.IO.Path.Combine(dir, DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt");
                    File.WriteAllText(saved, "Type: " + type + "\r\nAbout: " + about() + "\r\nContact: " + contact.Text + "\r\n" + details + "\r\n\r\n" + msg.Text);
                }
                catch { }
                var post = FormPost;
                new Thread(() =>
                {
                    string err = null;
                    try
                    {
                        System.Net.ServicePointManager.SecurityProtocol |= (System.Net.SecurityProtocolType)3072; // TLS 1.2
                        var body = string.Join("&", fields.Select(kv => kv.Key + "=" + Uri.EscapeDataString(kv.Value)));
                        var req = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(post);
                        req.Method = "POST"; req.ContentType = "application/x-www-form-urlencoded"; req.UserAgent = "Timestream"; req.Timeout = 15000;
                        var bytes = System.Text.Encoding.UTF8.GetBytes(body);
                        using (var st = req.GetRequestStream()) st.Write(bytes, 0, bytes.Length);
                        using (var resp = (System.Net.HttpWebResponse)req.GetResponse()) if ((int)resp.StatusCode >= 400) err = "HTTP " + (int)resp.StatusCode;
                    }
                    catch (Exception ex) { err = ex.Message; }
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        busy = false;
                        if (err == null) { status.Text = "Sent. Thank you!"; status.Foreground = P.Green; msg.Text = ""; var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.2) }; t.Tick += (a, b) => { t.Stop(); w.Close(); }; t.Start(); }
                        else { status.Text = "Couldn't send (" + err + "). It's saved in " + saved + ", so nothing is lost. Try again when you're online."; status.Foreground = P.Red; }
                    }));
                }) { IsBackground = true }.Start();
            });
            sp.Children.Add(status); sp.Children.Add(send);
            if (SelfTest) { lastDialog = w; w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = -32000; w.Top = -32000; w.ShowActivated = false; w.Show(); w.UpdateLayout(); return; }
            w.ShowDialog();
        }

        // ------------------------------------------------------------ 1.5.0: player submissions (map feedback, markers, combos)
        // Same anonymous Google Form as Send feedback (type "Other", a [tag] at the start of the message). Only what the player
        // typed plus the map or hero name is sent; nothing personal. Up to 5 sends a day per PC. A copy stays in data\feedback.
        const int SendsPerDay = 5;
        internal string lastSubmission;   // self-test: what would have been sent (nothing is posted during the self-test)
        List<string> RecentSends()
        {
            var now = DateTime.Now;
            return J.S(state, "sends").Split(';').Where(x => { DateTime t; return DateTime.TryParseExact(x, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out t) && (now - t).TotalHours < 24; }).ToList();
        }
        static string FormSend(Dictionary<string, string> fields)
        {
            try
            {
                System.Net.ServicePointManager.SecurityProtocol |= (System.Net.SecurityProtocolType)3072; // TLS 1.2
                var body = string.Join("&", fields.Select(kv => kv.Key + "=" + Uri.EscapeDataString(kv.Value)));
                var req = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(FormPost);
                req.Method = "POST"; req.ContentType = "application/x-www-form-urlencoded"; req.UserAgent = "Timestream"; req.Timeout = 15000;
                var bytes = System.Text.Encoding.UTF8.GetBytes(body);
                using (var st = req.GetRequestStream()) st.Write(bytes, 0, bytes.Length);
                using (var resp = (System.Net.HttpWebResponse)req.GetResponse()) if ((int)resp.StatusCode >= 400) return "HTTP " + (int)resp.StatusCode;
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }
        // long text (a map's markers) is split into parts, each posted as its own answer; done(null) = everything sent
        void PostSubmission(string tag, string subject, string text, Action<string> done)
        {
            var parts = new List<string>(); const int Max = 1500;
            for (int i = 0; i < text.Length; i += Max) parts.Add(text.Substring(i, Math.Min(Max, text.Length - i)));
            if (parts.Count == 0) parts.Add("");
            if (SelfTest) { lastSubmission = tag + "|" + subject + "|" + parts.Count + "|" + text; done(null); return; }
            if (RecentSends().Count >= SendsPerDay) { done("You've sent " + SendsPerDay + " in the last 24 hours, the most for one day. Try again tomorrow."); return; }
            try
            {
                var dir = System.IO.Path.Combine(root, "data", "feedback"); Directory.CreateDirectory(dir);
                File.WriteAllText(System.IO.Path.Combine(dir, DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Regex.Replace(tag.ToLowerInvariant(), "[^a-z]+", "-") + ".txt"), "[" + tag + "] " + subject + "\r\n\r\n" + text);
            }
            catch { }
            string ver = AppVer, id = DateTime.UtcNow.ToString("MMddHHmmss");
            new Thread(() =>
            {
                string err = null;
                for (int i = 0; i < parts.Count && err == null; i++)
                    err = FormSend(new Dictionary<string, string> { { "entry.1601127632", "Other" }, { "entry.1921027462", subject }, { "entry.555279651", "[" + tag + "]" + (parts.Count > 1 ? " " + id + " part " + (i + 1) + "/" + parts.Count : "") + "\n" + parts[i] }, { "entry.579131332", "" }, { "entry.298746769", "build " + ver } });
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (err == null) { var l = RecentSends(); l.Add(DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)); state["sends"] = string.Join(";", l); SaveState(); }
                    done(err == null ? null : "Couldn't send (" + err + "). A copy is saved in data\\feedback, so nothing is lost. Try again when you're online.");
                }));
            }) { IsBackground = true }.Start();
        }
        // a small pop-up: a title line, what's being sent, an optional/required text box, SEND
        void SubmitDialog(string title, string sub, UIElement summary, string boxLabel, bool boxNeeded, string tag, string subject, Func<string, string> build)
        {
            StackPanel sp; var w = MakeDialog(this, title, sub, 540, out sp);
            if (summary != null) sp.Children.Add(summary);
            var l = U.T(boxLabel, 11.5, P.Dim, FontWeights.Bold); l.Margin = new Thickness(0, 12, 0, 3); sp.Children.Add(l);
            var msg = new TextBox { Background = P.Panel2, Foreground = P.Text, CaretBrush = P.Text, BorderBrush = P.Line, Padding = new Thickness(8, 6, 8, 6), FontSize = 14, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 120, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            sp.Children.Add(U.Field(msg));
            var priv = U.T("Only what you see here is sent, with no name, player ID or account. Up to " + SendsPerDay + " sends a day. We check every one before anything goes into a Timestream update.", 12, P.Dim2);
            priv.TextWrapping = TextWrapping.Wrap; priv.Margin = new Thickness(0, 10, 0, 0); sp.Children.Add(priv);
            var status = U.T("", 12.5, P.Dim); status.TextWrapping = TextWrapping.Wrap; status.Margin = new Thickness(0, 10, 0, 0);
            bool busy = false;
            var send = U.Button("Send", () =>
            {
                if (busy) return;
                if (boxNeeded && msg.Text.Trim().Length < 3) { status.Text = "Write a few words first."; status.Foreground = P.Yellow; return; }
                busy = true; status.Text = "Sending…"; status.Foreground = P.Dim;
                PostSubmission(tag, subject, build(msg.Text.Trim()), err =>
                {
                    busy = false;
                    if (err == null) { status.Text = "Sent. Thank you!"; status.Foreground = P.Green; msg.Text = ""; if (!SelfTest) { var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.2) }; t.Tick += (a, b) => { t.Stop(); w.Close(); }; t.Start(); } }
                    else { status.Text = err; status.Foreground = P.Red; }
                });
            }, true);
            send.HorizontalAlignment = HorizontalAlignment.Right; send.Margin = new Thickness(0, 12, 0, 0); send.Tag = "submit:send";
            sp.Children.Add(status); sp.Children.Add(send);
            w.Loaded += (s0, e0) => msg.Focus();
            CloseOnOutsideClick(w);
            if (SelfTest) { lastDialog = w; w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = -32000; w.Top = -32000; w.ShowActivated = false; w.Show(); w.UpdateLayout(); return; }
            w.ShowDialog();
        }
        // 1.5.0: SUBMIT A COMBO on each hero's combo list. Steps are picked from the hero's real abilities and keys (so every
        // step is valid), each with x2 and a short note. Creator combo (creator's name + link) or personal (a name to credit, or
        // anonymous). Sent like map feedback; nothing shows in the app before we've checked it (user, 2026-12-13).
        internal List<string[]> comboDraft;   // self-test: the steps picked in the open pop-up (key, ability, x2, note)
        void ShowSubmitCombo(Hero h)
        {
            StackPanel sp; var w = MakeDialog(this, "Submit a combo", h.Name + " · anonymous · we check it before it goes in", 600, out sp);
            Func<string, TextBlock> lab = t => { var l = U.T(t, 11.5, P.Dim, FontWeights.Bold); l.Margin = new Thickness(0, 10, 0, 3); return l; };
            Func<bool, double, TextBox> box = (multi, ht) => new TextBox { Background = P.Panel2, Foreground = P.Text, CaretBrush = P.Text, BorderBrush = P.Line, Padding = new Thickness(8, 5, 8, 5), FontSize = 13.5,
                AcceptsReturn = multi, TextWrapping = multi ? TextWrapping.Wrap : TextWrapping.NoWrap, Height = ht, VerticalScrollBarVisibility = multi ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled };
            var name = box(false, double.NaN); sp.Children.Add(lab("Combo name")); sp.Children.Add(U.Field(name));
            // the hero's moves: abilities with their keys, the ultimate, plus melee and jump
            var moves = new List<string[]>();
            foreach (var a in J.A(h.Raw, "abil")) if (J.S(a, "n") != "") moves.Add(new[] { J.S(a, "k"), J.S(a, "n") });
            var ult = J.G(h.Raw, "ult"); if (J.S(ult, "n") != "" && !moves.Any(m => m[1] == J.S(ult, "n"))) moves.Add(new[] { "Q", J.S(ult, "n") });
            moves.Add(new[] { "V", "Melee" }); moves.Add(new[] { "Space", "Jump" });
            sp.Children.Add(lab("STEPS: CLICK " + h.Name.ToUpperInvariant() + "'S MOVES IN ORDER"));
            var pick = U.Wrap(); sp.Children.Add(pick);
            var steps = new List<string[]>(); comboDraft = steps;
            var stepsBox = new StackPanel { Margin = new Thickness(0, 6, 0, 0) }; sp.Children.Add(stepsBox);
            Action redraw = null;
            redraw = () =>
            {
                stepsBox.Children.Clear();
                if (steps.Count == 0) { stepsBox.Children.Add(U.T("No steps yet.", 12, P.Dim2)); return; }
                for (int i = 0; i < steps.Count; i++)
                {
                    int ii = i; var st = steps[i];
                    var row = U.Cols(-26, -230, -54, 1, -30); row.Margin = new Thickness(0, 2, 0, 2);
                    row.Children.Add(U.At(U.T((i + 1) + ".", 13, P.Orange, FontWeights.Bold), 0));
                    var mv = U.Row(); if (st[0] != "" && st[0].Length <= 7) { var kb = U.Key(st[0]); kb.Margin = new Thickness(0, 0, 5, 0); mv.Children.Add(kb); } mv.Children.Add(U.T(st[1], 13, P.Text, FontWeights.SemiBold));
                    row.Children.Add(U.At(mv, 1));
                    var x2 = U.Chip(st[2] == "x2" ? "x2 ✓" : "x2", st[2] == "x2" ? P.Black : P.Dim, st[2] == "x2" ? (Brush)P.Orange : P.Panel2, null, 11); x2.Cursor = Cursors.Hand; x2.ToolTip = "Done twice in a row";
                    U.Click(x2, () => { st[2] = st[2] == "x2" ? "" : "x2"; redraw(); }); row.Children.Add(U.At(x2, 2));
                    var nb = box(false, double.NaN); nb.Text = st[3]; nb.ToolTip = "A short note for this step (optional), e.g. \"behind the support\""; nb.FontSize = 12.5; nb.Padding = new Thickness(6, 2, 6, 2); nb.TextChanged += (o, e) => st[3] = nb.Text;
                    row.Children.Add(U.At(nb, 3));
                    var del = U.T("✕", 13, P.Dim); del.Cursor = Cursors.Hand; del.HorizontalAlignment = HorizontalAlignment.Center; del.ToolTip = "Remove this step"; U.Click(del, () => { steps.RemoveAt(ii); redraw(); }); row.Children.Add(U.At(del, 4));
                    stepsBox.Children.Add(row);
                }
            };
            foreach (var m in moves)
            {
                var mm = m; var row = U.Row(); if (m[0] != "" && m[0].Length <= 7) { var kb = U.Key(m[0]); kb.Margin = new Thickness(0, 0, 5, 0); row.Children.Add(kb); } row.Children.Add(U.T(m[1], 12, P.Text));
                var b = new Border { Child = row, Padding = new Thickness(7, 3, 9, 3), Margin = new Thickness(0, 0, 5, 5), CornerRadius = new CornerRadius(6), Background = P.Panel2, BorderBrush = P.Line, BorderThickness = new Thickness(1), Cursor = Cursors.Hand, Tag = "combo:move:" + m[1] };
                U.Click(b, () => { if (steps.Count < 15) { steps.Add(new[] { mm[0], mm[1], "", "" }); redraw(); } });
                pick.Children.Add(b);
            }
            redraw();
            var note = box(true, 70); sp.Children.Add(lab("Note (optional): when to use it, damage, team-up needed…")); sp.Children.Add(U.Field(note));
            // creator or personal
            sp.Children.Add(lab("Whose combo is it?"));
            string kind = "creator"; var kinds = new[] { "creator", "personal" }; var kbs = new List<Border>();
            var credA = new StackPanel(); var credB = new StackPanel { Visibility = Visibility.Collapsed };
            var kw = U.Wrap(); sp.Children.Add(kw);
            foreach (var k in kinds)
            {
                string kk = k; var b = U.Slant(U.H(k == "creator" ? "A creator's combo" : "My own combo", 12.5, k == kind ? P.Black : P.Dim), k == kind ? (Brush)P.Hot : P.Panel2, new Thickness(11, 4, 11, 4), -12);
                b.Margin = new Thickness(0, 0, 6, 4); b.Tag = "combo:kind:" + k; kbs.Add(b); kw.Children.Add(b);
                U.Click(b, () => { kind = kk; for (int i = 0; i < kinds.Length; i++) U.SetPill(kbs[i], kinds[i] == kk); credA.Visibility = kk == "creator" ? Visibility.Visible : Visibility.Collapsed; credB.Visibility = kk == "creator" ? Visibility.Collapsed : Visibility.Visible; });
            }
            var who = box(false, double.NaN); var link = box(false, double.NaN); var credit = box(false, double.NaN);
            credA.Children.Add(lab("Creator's name")); credA.Children.Add(U.Field(who)); credA.Children.Add(lab("Link to where they show it (a video, with the time if you can)")); credA.Children.Add(U.Field(link));
            credB.Children.Add(lab("Name to credit (leave empty for anonymous)")); credB.Children.Add(U.Field(credit));
            sp.Children.Add(credA); sp.Children.Add(credB);
            var priv = U.T("Only what you typed here is sent, with " + h.Name + "'s name: no player ID or account. Up to " + SendsPerDay + " sends a day. It shows in Timestream only after we've checked it against the kit and added it in an update.", 12, P.Dim2);
            priv.TextWrapping = TextWrapping.Wrap; priv.Margin = new Thickness(0, 12, 0, 0); sp.Children.Add(priv);
            var status = U.T("", 12.5, P.Dim); status.TextWrapping = TextWrapping.Wrap; status.Margin = new Thickness(0, 8, 0, 0);
            bool busy = false;
            var send = U.Button("Send", () =>
            {
                if (busy) return;
                string err = name.Text.Trim() == "" ? "Give the combo a name." : steps.Count < 2 ? "Pick at least two steps." : kind == "creator" && who.Text.Trim() == "" ? "Add the creator's name (or pick MY OWN COMBO)." : kind == "creator" && link.Text.Trim() != "" && !link.Text.Trim().StartsWith("http") ? "The link should start with https://" : null;
                if (err != null) { status.Text = err; status.Foreground = P.Yellow; return; }
                string chain = string.Join(" → ", steps.Select(x => (x[0] != "" ? x[0] + " " : "") + x[1] + (x[2] == "x2" ? " x2" : "") + (x[3].Trim() != "" ? " " + x[3].Trim() : "")));
                string text = "Hero: " + h.Name + "\nName: " + name.Text.Trim() + "\nSteps: " + chain + (note.Text.Trim() != "" ? "\nNote: " + note.Text.Trim() : "")
                    + (kind == "creator" ? "\nCreator combo by: " + who.Text.Trim() + (link.Text.Trim() != "" ? "\nLink: " + link.Text.Trim() : "") : "\nPersonal combo, credit: " + (credit.Text.Trim() == "" ? "anonymous" : credit.Text.Trim()));
                busy = true; status.Text = "Sending…"; status.Foreground = P.Dim;
                PostSubmission("Combo", h.Name, text, e2 =>
                {
                    busy = false;
                    if (e2 == null) { status.Text = "Sent. Thank you! We'll check it against " + h.Name + "'s kit."; status.Foreground = P.Green; if (!SelfTest) { var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.4) }; t.Tick += (a, b) => { t.Stop(); w.Close(); }; t.Start(); } }
                    else { status.Text = e2; status.Foreground = P.Red; }
                });
            }, true);
            send.HorizontalAlignment = HorizontalAlignment.Right; send.Margin = new Thickness(0, 12, 0, 0); send.Tag = "submit:send";
            sp.Children.Add(status); sp.Children.Add(send);
            w.Closed += (s0, e0) => comboDraft = null;
            CloseOnOutsideClick(w);
            if (SelfTest) { lastDialog = w; w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = -32000; w.Top = -32000; w.ShowActivated = false; w.Show(); w.UpdateLayout(); return; }
            w.ShowDialog();
        }
        // 1.6.2 (user): SUGGEST A CALL-OUT, built like SUBMIT A COMBO: the hero is known, the player types what to say and when,
        // marks it new or a fix to one already shown, optional credit. Same form, same 5 sends a day, a copy in data\feedback,
        // nothing shows in the app until it's checked against the hero's kit and added by hand.
        void ShowSubmitCallout(Hero h)
        {
            StackPanel sp; var w = MakeDialog(this, "Suggest a call-out", h.Name + " · anonymous · we check it before it goes in", 560, out sp);
            Func<string, UIElement> lab = t => { var l = U.T(t, 11.5, P.Dim, FontWeights.Bold); l.Margin = new Thickness(0, 8, 0, 3); return l; };
            Func<bool, double, TextBox> box = (multi, ht) => new TextBox { Background = P.Panel2, Foreground = P.Text, CaretBrush = P.Text, BorderBrush = P.Line, Padding = new Thickness(8, 6, 8, 6), FontSize = 13,
                AcceptsReturn = multi, TextWrapping = multi ? TextWrapping.Wrap : TextWrapping.NoWrap, Height = ht };
            string kind = "new"; var kb = new List<Border>(); var kinds = new[] { new[] { "new", "New call-out" }, new[] { "fix", "Fix one shown" } };
            var fixOf = new ComboBox { FontSize = 13, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 4, 0, 0) };
            foreach (var c in Logic.Callouts(h)) fixOf.Items.Add("\u201C" + c[0] + "\u201D");
            if (fixOf.Items.Count > 0) fixOf.SelectedIndex = 0;
            var kw = U.Wrap();
            foreach (var k in kinds)
            {
                string kk = k[0];
                var b = U.Slant(U.H(k[1], 13, kk == kind ? P.Black : P.Dim), kk == kind ? (Brush)P.Hot : P.Panel2, new Thickness(11, 4, 11, 4), -12); b.Margin = new Thickness(0, 0, 6, 4); kb.Add(b);
                U.Click(b, () => { kind = kk; for (int i = 0; i < kinds.Length; i++) U.SetPill(kb[i], kinds[i][0] == kk); fixOf.Visibility = kk == "fix" ? Visibility.Visible : Visibility.Collapsed; });
                kw.Children.Add(b);
            }
            sp.Children.Add(lab("KIND")); sp.Children.Add(kw); sp.Children.Add(fixOf);
            var say = box(false, double.NaN); sp.Children.Add(lab("What to say (short, hero name first, e.g. \"Hela ult ready, play cover\")")); sp.Children.Add(U.Field(say));
            var when = box(true, 70); sp.Children.Add(lab("When to say it, and why")); sp.Children.Add(U.Field(when));
            var credit = box(false, double.NaN); sp.Children.Add(lab("Name to credit (leave empty for anonymous)")); sp.Children.Add(U.Field(credit));
            var priv = U.T("Only what you typed here is sent, with " + h.Name + "'s name: no player ID or account. Up to " + SendsPerDay + " sends a day. It shows in Timestream only after we've checked it against the kit and added it in an update.", 12, P.Dim2);
            priv.TextWrapping = TextWrapping.Wrap; priv.Margin = new Thickness(0, 12, 0, 0); sp.Children.Add(priv);
            var status = U.T("", 12.5, P.Dim); status.TextWrapping = TextWrapping.Wrap; status.Margin = new Thickness(0, 8, 0, 0);
            bool busy = false;
            var send = U.Button("Send", () =>
            {
                if (busy) return;
                if (say.Text.Trim().Length < 4) { status.Text = "Write the call-out first."; status.Foreground = P.Yellow; return; }
                string text = "Hero: " + h.Name + "\nKind: " + (kind == "fix" ? "fix to " + (fixOf.SelectedItem as string ?? "?") : "new") + "\nSay: " + say.Text.Trim()
                    + (when.Text.Trim() != "" ? "\nWhen: " + when.Text.Trim() : "") + "\nCredit: " + (credit.Text.Trim() == "" ? "anonymous" : credit.Text.Trim());
                busy = true; status.Text = "Sending…"; status.Foreground = P.Dim;
                PostSubmission("Callout", h.Name, text, e2 =>
                {
                    busy = false;
                    if (e2 == null) { status.Text = "Sent. Thank you! We'll check it against " + h.Name + "'s kit."; status.Foreground = P.Green; say.Text = ""; when.Text = ""; }
                    else { status.Text = e2; status.Foreground = P.Red; }
                });
            }, true);
            send.HorizontalAlignment = HorizontalAlignment.Right; send.Margin = new Thickness(0, 12, 0, 0); send.Tag = "submit:send";
            sp.Children.Add(status); sp.Children.Add(send);
            calloutDialog = new Tuple<TextBox, TextBox, Border>(say, when, send);
            CloseOnOutsideClick(w);
            if (SelfTest) { lastDialog = w; w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = -32000; w.Top = -32000; w.ShowActivated = false; w.Show(); w.UpdateLayout(); return; }
            w.ShowDialog();
        }
        internal Tuple<TextBox, TextBox, Border> calloutDialog;   // self-test

        // MAPS: "something's off here" (button under the map, or right-click a spot)
        void ShowMapFeedback(string map, double? x, double? y, string near)
        {
            string where = x == null ? "the whole map" : "the spot at " + x.Value.ToString("0.0", CultureInfo.InvariantCulture) + "% across, " + y.Value.ToString("0.0", CultureInfo.InvariantCulture) + "% down" + (near != "" ? " (near: " + near + ")" : "");
            var sum = U.T("Map: " + map + "\nAbout: " + where, 13, P.Text); sum.TextWrapping = TextWrapping.Wrap;
            SubmitDialog("Something's off here?", "Map feedback · anonymous", sum, "What's wrong, and what should it be?", true, "Map feedback", map,
                t => "About: " + where + "\n\n" + t);
        }
        // MAPS: a player's own markers for one map, sent for review
        void SendMarkersForReview(string map, string slug, object entry)
        {
            int np = 0, nl = 0;
            if (entry != null) { var m = J.G(entry, "m") as Dictionary<string, object>; if (m != null) np = m.Values.Sum(v => J.Arr(v).Length); nl = J.A(entry, "L").Count(); }
            if (np + nl == 0) { SetStatus("Place at least one marker on " + map + " first."); return; }
            string json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(new Dictionary<string, object> { { slug, entry } });
            var sum = U.T("Map: " + map + "\nYour markers: " + np + " marker" + (np == 1 ? "" : "s") + ", " + nl + " line" + (nl == 1 ? "" : "s") + ".", 13, P.Text); sum.TextWrapping = TextWrapping.Wrap;
            SubmitDialog("Send your markers for review", "Map markers · anonymous", sum, "Anything we should know? (optional)", false, "Map markers", map,
                t => (t != "" ? "Note: " + t + "\n\n" : "") + json);
        }

        public bool SelfTest, NoAnim; Window lastDialog;

        // Borderless dark dialog: accent stripe, title header, close button, rounded corners (Windows 11).
        public static Window MakeDialog(Window owner, string title, string sub, double width, out StackPanel body)
        {
            var w = new Window { Title = title, Width = width, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize, WindowStyle = WindowStyle.None,
                Background = P.Bg, Foreground = P.Text, FontFamily = P.Body, ShowInTaskbar = owner == null,
                WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen };
            if (owner != null && owner.IsLoaded) { w.Owner = owner; w.Topmost = owner.Topmost; }
            WindowChrome.SetWindowChrome(w, new WindowChrome { CaptionHeight = 58, ResizeBorderThickness = new Thickness(0), GlassFrameThickness = new Thickness(0), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });
            var outer = new DockPanel();
            var stripe = new Border { Height = 3, Background = P.G(0, "#F1D08A", "#E0A046") }; DockPanel.SetDock(stripe, Dock.Top); outer.Children.Add(stripe);
            var head = new Grid { Height = 58, Background = P.G(90, "#15181C", "#08090B") }; DockPanel.SetDock(head, Dock.Top);
            var tcol = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(24, 0, 60, 0) };
            tcol.Children.Add(U.H(title.ToUpperInvariant(), 22, P.Text));
            if (!string.IsNullOrEmpty(sub)) tcol.Children.Add(U.T(sub, 11.5, P.Dim));
            head.Children.Add(tcol);
            var x = new TextBlock { Text = "\uE8BB", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 10.5, Foreground = P.Dim, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var xb = new Border { Width = 46, Height = 36, Background = Brushes.Transparent, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Child = x, ToolTip = "Close (Esc)" };
            xb.MouseEnter += (s, e) => { xb.Background = P.B("#E81123"); x.Foreground = Brushes.White; };
            xb.MouseLeave += (s, e) => { xb.Background = Brushes.Transparent; x.Foreground = P.Dim; };
            xb.MouseLeftButtonUp += (s, e) => w.Close();
            WindowChrome.SetIsHitTestVisibleInChrome(xb, true);
            head.Children.Add(xb);
            outer.Children.Add(head);
            var line = new Border { Height = 1, Background = P.Line }; DockPanel.SetDock(line, Dock.Top); outer.Children.Add(line);
            body = new StackPanel { Margin = new Thickness(24, 16, 24, 22) };
            // tall dialogs scroll instead of running off small screens
            var bodySv = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            outer.Children.Add(bodySv);
            // 1.5.0 (Settings fix): the wheel scrolls the pop-up wherever the mouse is. Before, a text box or toggle under the
            // mouse kept the wheel to itself (WPF's text boxes swallow it even when they can't scroll) and a notch moved 48 px.
            w.PreviewMouseWheel += (s0, e0) =>
            {
                DependencyObject d = e0.OriginalSource as DependencyObject; ScrollViewer sv = null;
                while (d != null && sv == null) { var c = d as ScrollViewer; if (c != null && c.ScrollableHeight > 0 && c != bodySv) sv = c; d = (d is Visual || d is System.Windows.Media.Media3D.Visual3D) ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d); }
                if (sv == null) sv = bodySv;
                if (sv.ScrollableHeight <= 0) return;
                sv.ScrollToVerticalOffset(sv.VerticalOffset - e0.Delta * 0.9); e0.Handled = true;
            };
            w.MaxHeight = SystemParameters.WorkArea.Height - 30;
            w.Content = new Border { BorderBrush = P.Line, BorderThickness = new Thickness(1), Child = outer };
            w.SourceInitialized += (s0, e0) => { try { var h = new WindowInteropHelper(w).Handle; int dark = 1; DwmSetWindowAttribute(h, 20, ref dark, 4); int round = 2; DwmSetWindowAttribute(h, 33, ref round, 4); } catch { } };
            w.PreviewKeyDown += (s0, e0) => { if (e0.Key == Key.Escape) { w.Close(); e0.Handled = true; } };
            return w;
        }
    }
}
