// Timestream - HOME: the welcome screen. Days left in the season, the season's new hero, the next one once it's
// officially announced (data\season.json, built into the exe), and your own season from your UID's public profile.
// Nothing here reads the game. 2026-12-12.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Text.RegularExpressions;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace RivalsCompanion
{
    public partial class MainWindow
    {
        Dictionary<string, object> seasonCache;
        // data\season.json next to the exe wins (so a newer one can be dropped in); else the copy built into the exe.
        Dictionary<string, object> SeasonInfo()
        {
            if (seasonCache != null) return seasonCache;
            var js = new JavaScriptSerializer();
            try
            {
                var f = System.IO.Path.Combine(root, "data", "season.json");
                if (File.Exists(f)) seasonCache = js.DeserializeObject(File.ReadAllText(f)) as Dictionary<string, object>;
                if (seasonCache != null && !seasonCache.ContainsKey("current")) { HookError("season.json", new Exception("no \"current\" season: using the copy built into the exe")); seasonCache = null; }   // 1.6.5 clean default
            }
            catch (Exception ex) { HookError("season.json read", ex); seasonCache = null; }
            if (seasonCache == null)
                try
                {
                    using (var st = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("season.json"))
                    using (var rd = new StreamReader(st)) seasonCache = js.DeserializeObject(rd.ReadToEnd()) as Dictionary<string, object>;
                }
                catch { }
            return seasonCache ?? (seasonCache = new Dictionary<string, object>());
        }

        // The in-game name from the saved public profile page (data\raw\player_all.html, og:title), for data built before 1.3.4.
        string profileName;
        // 1.6.0: RivalsVision's page title ends in " · Rivals Vision"; the welcome shows the player's name only (the app is independent)
        internal static string StripSiteName(string n)
        {
            return System.Text.RegularExpressions.Regex.Replace(n ?? "", @"\s*[·|\-–—:]\s*rivals\s*vision\s*$", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase).Trim();
        }
        string ProfileNameFromPage()
        {
            if (profileName != null) return profileName;
            profileName = "";
            try
            {
                var f = System.IO.Path.Combine(root, "data", "raw", "player_all.html");
                if (File.Exists(f))
                {
                    string head; using (var rd = new StreamReader(f, System.Text.Encoding.UTF8)) { var buf = new char[20000]; int n = rd.Read(buf, 0, buf.Length); head = new string(buf, 0, n); }
                    var m = System.Text.RegularExpressions.Regex.Match(head, "og:title\" content=\"([^\"]{1,80})\"");
                    if (m.Success) profileName = StripSiteName(System.Net.WebUtility.HtmlDecode(m.Groups[1].Value));
                }
            }
            catch { }
            return profileName;
        }

        // The next season's trailer picture: downloaded once (official video picture, see season.json "art") into
        // data\art\season\, then shown from disk. Returns null until it's there; the page redraws when it arrives.
        static readonly HashSet<string> artTrying = new HashSet<string>();
        System.Windows.Media.Imaging.BitmapImage SeasonArt(object s)
        {
            string url = J.S(s, "art");
            if (!url.StartsWith("https://i.ytimg.com/", StringComparison.OrdinalIgnoreCase)) return null;   // only official video pictures
            string rel = "art/season/" + System.Text.RegularExpressions.Regex.Replace(url.Substring(20), "[^A-Za-z0-9._-]", "_");
            var b = U.Bmp(rel, 1600);
            if (b != null || SelfTest || artTrying.Contains(url)) return b;
            artTrying.Add(url);
            string path = System.IO.Path.Combine(root, "data", rel.Replace('/', '\\'));
            new System.Threading.Thread(() =>
            {
                try
                {
                    System.Net.ServicePointManager.SecurityProtocol |= (System.Net.SecurityProtocolType)3072;
                    var req = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(url); req.UserAgent = "Timestream"; req.Timeout = 15000;
                    Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
                    using (var resp = req.GetResponse()) using (var st = resp.GetResponseStream()) using (var f = File.Create(path + ".part")) st.CopyTo(f);
                    if (new FileInfo(path + ".part").Length < 2000) { File.Delete(path + ".part"); return; }
                    if (File.Exists(path)) File.Delete(path);
                    File.Move(path + ".part", path);
                    Dispatcher.BeginInvoke(new Action(() => { if (page == "home" || page == "heroes") Show(page); }));
                }
                catch { try { File.Delete(path + ".part"); } catch { } }
            }) { IsBackground = true }.Start();
            return null;
        }

        // Pictures for skins with no reveal video (skin-pictures.json next to the exe): an official Marvel Rivals image, downloaded once
        // into data\art\src\, the costume cut out of it and kept as data\art\skins\<hero>-<costume>.png. Null until it's there.
        Dictionary<string, object> skinPics;
        static readonly object skinPicLock = new object();
        Dictionary<string, object> SkinPics()
        {
            if (skinPics != null) return skinPics;
            try { skinPics = new JavaScriptSerializer().DeserializeObject(File.ReadAllText(System.IO.Path.Combine(root, "skin-pictures.json"))) as Dictionary<string, object>; } catch (Exception ex_) { HookError("skin-pictures.json read", ex_); }
            return skinPics ?? (skinPics = new Dictionary<string, object>());
        }
        System.Windows.Media.Imaging.BitmapSource SkinPic(string hero, string name)
        {
            var e = J.G(SkinPics(), hero + "|" + name);
            string url = J.S(e, "img");
            if (!url.StartsWith("https://yt3.ggpht.com/", StringComparison.OrdinalIgnoreCase)) return null;   // only official Marvel Rivals posts
            var cr = J.A(e, "crop").Select(x => Convert.ToDouble(x, CultureInfo.InvariantCulture)).ToArray();
            if (cr.Length != 4) return null;
            string rel = "art/skins/" + System.Text.RegularExpressions.Regex.Replace((hero + "-" + name).ToLowerInvariant(), "[^a-z0-9]+", "-") + ".png";
            var b = U.Bmp(rel, 0);
            if (b != null || SelfTest || artTrying.Contains(rel)) return b;
            artTrying.Add(rel);
            string id = System.Text.RegularExpressions.Regex.Replace(url.Substring(22), "[^A-Za-z0-9_-]", "_");
            string src = System.IO.Path.Combine(root, "data", "art", "src", id.Substring(0, Math.Min(48, id.Length)) + ".jpg");
            string path = System.IO.Path.Combine(root, "data", rel.Replace('/', '\\'));
            new System.Threading.Thread(() =>
            {
                try
                {
                    lock (skinPicLock)   // several skins share one image: download it once
                    {
                        if (!File.Exists(src))
                        {
                            System.Net.ServicePointManager.SecurityProtocol |= (System.Net.SecurityProtocolType)3072;
                            var req = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(url); req.UserAgent = "Timestream"; req.Timeout = 30000;
                            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(src));
                            using (var resp = req.GetResponse()) using (var st = resp.GetResponseStream()) using (var f = File.Create(src + ".part")) st.CopyTo(f);
                            if (new FileInfo(src + ".part").Length < 20000) { File.Delete(src + ".part"); return; }
                            File.Move(src + ".part", src);
                        }
                        var fr = System.Windows.Media.Imaging.BitmapDecoder.Create(new Uri(src), System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad).Frames[0];
                        int x = (int)(cr[0] * fr.PixelWidth), y = (int)(cr[1] * fr.PixelHeight);
                        int w = Math.Min((int)(cr[2] * fr.PixelWidth), fr.PixelWidth - x), h = Math.Min((int)(cr[3] * fr.PixelHeight), fr.PixelHeight - y);
                        if (x < 0 || y < 0 || w < 20 || h < 20) return;
                        System.Windows.Media.Imaging.BitmapSource cut = new System.Windows.Media.Imaging.CroppedBitmap(fr, new Int32Rect(x, y, w, h));
                        if (w > 720) cut = new System.Windows.Media.Imaging.TransformedBitmap(cut, new ScaleTransform(720.0 / w, 720.0 / w));
                        var enc = new System.Windows.Media.Imaging.PngBitmapEncoder(); enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(cut));
                        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
                        using (var f = File.Create(path + ".part")) enc.Save(f);
                        if (File.Exists(path)) File.Delete(path);
                        File.Move(path + ".part", path);
                    }
                    Dispatcher.BeginInvoke(new Action(() => { if (page == "home" || page == "heroes") Show(page); }));
                }
                catch { try { File.Delete(path + ".part"); } catch { } }
            }) { IsBackground = true }.Start();
            return null;
        }

        static DateTime? SeasonDate(object o, string k)
        {
            DateTime d;
            return DateTime.TryParse(J.S(o, k), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out d) ? d : (DateTime?)null;
        }

        // When the season has ended by the clock, the "next" season is the current one.
        void SeasonNow(out object cur, out object next, DateTime nowUtc)
        {
            var si = SeasonInfo(); cur = J.G(si, "current"); next = J.G(si, "next");
            var nStart = SeasonDate(next, "start");
            if (next != null && J.S(next, "start_confirmed") == "True" && nStart.HasValue && nowUtc >= nStart.Value) { cur = next; next = null; }
        }

        static string DaysText(TimeSpan left)
        {
            if (left.TotalHours < 1) return "under an hour";
            if (left.TotalDays < 1) return Math.Floor(left.TotalHours) + " hours";
            int d = (int)Math.Ceiling(left.TotalDays - 0.0001);
            return d + (d == 1 ? " day" : " days");
        }

        FrameworkElement HomePage() { return HomePage(DateTime.UtcNow); }
        FrameworkElement HomePage(DateTime nowUtc)
        {
            var sp = new StackPanel();
            var p = J.G(D, "player");
            string name = StripSiteName(J.S(p, "name"));   // data built before 1.6.0 may still carry " · Rivals Vision"
            if (name == "" && p != null) name = ProfileNameFromPage();
            bool hasUid = J.S(cfg, "player_id") != "";
            object cur, next; SeasonNow(out cur, out next, nowUtc);
            var cStart = SeasonDate(cur, "start"); var cEnd = SeasonDate(cur, "end");
            bool endKnown = cEnd.HasValue && J.S(cur, "end_confirmed") == "True";
            TimeSpan left = endKnown ? cEnd.Value - nowUtc : TimeSpan.Zero;

            // ---- banner: welcome + the season clock, with the season's new hero (official card art) on the right
            string seasonTitle = J.S(cur, "title");
            var curHero = heroes.FirstOrDefault(x => x.Name.Equals(J.S(cur, "hero"), StringComparison.OrdinalIgnoreCase));
            var heroArt = curHero != null && !narrow ? U.Bmp(curHero.Card, 0) : null;   // narrow window: no room for the art, the name and rank need it
            var bg = new Grid { Height = 250, ClipToBounds = true };
            var bb = new Border { CornerRadius = new CornerRadius(16), Margin = new Thickness(7), Background = U.Calm ? P.G(0, "#141725", "#141725", "#1E1A2E") : P.G(0, "#090C1E", "#141034", "#2A0E36"), ClipToBounds = true, Child = bg,
                BorderBrush = P.B("#FFFFFF", 0.08), BorderThickness = new Thickness(1) };
            bg.ColumnDefinitions.Add(new ColumnDefinition()); bg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); bg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Action<UIElement> layer = el => { Grid.SetColumnSpan(el, 3); bg.Children.Add(el); };
            // a soft glow behind the hero, and the season's name as a faint watermark
            if (!U.Calm) layer(new Rectangle { Fill = new RadialGradientBrush(Color.FromArgb(90, 255, 77, 94), Color.FromArgb(0, 255, 77, 94)) { Center = new Point(0.9, 0.55), GradientOrigin = new Point(0.9, 0.55), RadiusX = 0.35, RadiusY = 0.9 } });
            if (heroArt != null)
            {
                var img = new Image { Source = heroArt, Height = 300, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, -6, 26, -60) };
                img.OpacityMask = new LinearGradientBrush(new GradientStopCollection { new GradientStop(Colors.Black, 0), new GradientStop(Colors.Black, 0.62), new GradientStop(Colors.Transparent, 0.92) }, 90);
                img.Effect = new DropShadowEffect { BlurRadius = 30, ShadowDepth = 0, Opacity = 0.7, Color = Color.FromRgb(255, 77, 94) };
                img.ToolTip = curHero.Name + ", new this season: click to open their HEROES page (art © Marvel / NetEase)";
                // 1.6.5: the art opens that hero's page; on hover it brightens and the glow grows
                string fid = curHero.Id; img.Cursor = Cursors.Hand; img.Tag = "home:heroart";
                var glow = (DropShadowEffect)img.Effect;
                img.MouseEnter += (o, e) => { img.Opacity = 1; glow.BlurRadius = 44; glow.Opacity = 0.95; };
                img.MouseLeave += (o, e) => { img.Opacity = 0.93; glow.BlurRadius = 30; glow.Opacity = 0.7; };
                img.Opacity = 0.93;
                img.MouseLeftButtonUp += (o, e) => { e.Handled = true; SelectHero(fid); };
                Grid.SetColumn(img, 2); bg.Children.Add(img);
            }
            var accent = new Rectangle { Height = 3, VerticalAlignment = VerticalAlignment.Bottom, Fill = P.G(0, "#FFD23F", "#FF4D5E", "#8E2DE2") }; layer(accent);

            var bl = new StackPanel { Margin = new Thickness(32, 26, 20, 20), VerticalAlignment = VerticalAlignment.Center };
            var tag = U.Slant(U.H(hasUid ? "WELCOME BACK" : "WELCOME", 13, P.Black), P.Hot, new Thickness(10, 2, 10, 2), -14); tag.HorizontalAlignment = HorizontalAlignment.Left; bl.Children.Add(tag);
            var title = U.H(name != "" ? name : (hasUid ? "AGENT" : AppName().ToUpperInvariant()), 54, Brushes.White);
            title.FontFamily = NameFont; title.Tag = "home:name";   // 1.6.5: names in other scripts (한국어, 日本語, 中文, ...) fall back to a font that has them
            title.RenderTransform = new SkewTransform(-8, 0); title.Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 0, Opacity = 0.6 };
            title.TextTrimming = TextTrimming.CharacterEllipsis; title.Margin = new Thickness(0, 2, 0, 6); bl.Children.Add(title);
            string sub; FrameworkElement crest = null;
            if (!hasUid) sub = "Add your UID with the 👤 PLAYER button and this page becomes yours: rank, goal, pool and what to work on.";
            else if (p == null) sub = "Getting your profile… press UPDATE if this stays empty.";
            else
            {
                string now = RankNow205();   // 2.0.5: your points decide the division, the same as RANKED PLAN (Pass205.cs)
                if (now != "") crest = Crest(now, 46, "");
                sub = (now != "" ? RankNowLabel205() : "Unranked this season") + (CurLevel() < TopLevel ? "  ·  goal " + GoalName() : "") + (J.S(p, "job") != "" ? "  ·  " + J.S(p, "job") : "");
            }
            var st = U.T(sub, 15.5, P.B("#FFFFFF", 0.9)); st.TextWrapping = TextWrapping.Wrap; st.VerticalAlignment = VerticalAlignment.Center;
            if (crest != null) { crest.Margin = new Thickness(-6, 0, 8, -14); var dp = new DockPanel(); DockPanel.SetDock(crest, Dock.Left); dp.Children.Add(crest); dp.Children.Add(st); bl.Children.Add(dp); }   // DockPanel so the line wraps instead of running off
            else bl.Children.Add(st);   // 2.0.5 fix: this else sat inside the comment above, so with no crest picture (public copy) HOME had no rank line
            // the middle of the banner (user, 2026-12-12: "fix the top"): the road to your goal, rank badge -> goal badge, wins to go
            var road = !narrow && p != null ? RoadToGoal(p, endKnown && left.TotalSeconds > 0 ? left : (TimeSpan?)null) : null;
            if (road != null)
            {
                var mid = new DockPanel { LastChildFill = true };
                DockPanel.SetDock(road, Dock.Right); mid.Children.Add(road); mid.Children.Add(bl);
                bg.Children.Add(mid);
            }
            else bg.Children.Add(bl);

            // the clock
            var clock = new StackPanel { Margin = new Thickness(20, 0, heroArt != null ? 6 : 34, 0), VerticalAlignment = VerticalAlignment.Center, Width = narrow ? 220 : 250 };
            Grid.SetColumn(clock, 1);
            clock.Children.Add(U.T((J.S(cur, "name") != "" ? J.S(cur, "name") : "This season").ToUpperInvariant() + (seasonTitle != "" ? "  ·  " + seasonTitle.ToUpperInvariant() : ""), 12, P.B("#FFFFFF", 0.75), FontWeights.Bold));
            if (endKnown && left.TotalSeconds > 0)
            {
                var big = U.H(DaysText(left).ToUpperInvariant(), 54, P.Yellow); big.Effect = new DropShadowEffect { BlurRadius = 12, ShadowDepth = 0, Opacity = 0.5 };
                clock.Children.Add(big);
                clock.Children.Add(U.T("left  ·  ends " + cEnd.Value.ToLocalTime().ToString("ddd MMM d", CultureInfo.InvariantCulture), 13, Brushes.White));
                if (cStart.HasValue && cEnd.Value > cStart.Value)
                {
                    double done = Math.Min(1, Math.Max(0, (nowUtc - cStart.Value).TotalSeconds / (cEnd.Value - cStart.Value).TotalSeconds));
                    var bar = U.Bar(done, P.G(0, "#FFD23F", "#FF4D5E"), 8); bar.Margin = new Thickness(0, 8, 0, 2); clock.Children.Add(bar);
                    clock.Children.Add(U.T(Math.Round(done * 100) + "% of the season gone", 11.5, P.B("#FFFFFF", 0.7)));
                }
            }
            else if (endKnown) clock.Children.Add(U.H("ENDED", 44, P.Yellow));
            else
            {
                clock.Children.Add(U.H("END DATE", 34, P.Yellow));
                clock.Children.Add(U.T("not announced yet", 13, Brushes.White));
            }
            clock.Background = Brushes.Transparent; Link(clock, "See what's coming each week this season (the roadmap below)", () => ShowAt("home", "roadmap:"));
            bg.Children.Add(clock);
            sp.Children.Add(bb);

            // HOME order (user, 2026-12-12: "remap the home list how you think it should be laid out", roadmap at the bottom):
            // what you do now first (jump-in strip, your season), then what's new (skins, this season's heroes), the season roadmap last.
            // ---- jump in: one row of big buttons straight under the banner
            sp.Children.Add(JumpStrip());
            { var cp205 = CollectorPrompt205(); if (cp205 != null) sp.Children.Add(cp205); }   // 2.0.5: the optional collector, asked once (Pass205.cs)

            // ---- your season (needs the UID)
            if (p != null) sp.Children.Add(YourSeasonCard(p, endKnown && left.TotalSeconds > 0 ? left : (TimeSpan?)null));
            else
            {
                var c = new StackPanel();
                c.Children.Add(U.Section("Your season")); c.Children.Add(SourceAge(true));   // 1.6.0: account / replay analysis / proficiency freshness, same line as every page
                c.Children.Add(U.T(hasUid ? "No profile data yet. Press UPDATE." : "Put in your Marvel Rivals UID and this shows your rank, how many wins a day your goal needs before the season ends, your best heroes and what to work on.", 14, P.Dim));
                if (!hasUid) { var b = U.Button("👤 ADD MY UID", () => ShowSetup(false), true); b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 10, 0, 0); c.Children.Add(b); }
                sp.Children.Add(U.Card(c));
            }

            // ---- this half-season's official roadmap, week by week (season.json "roadmap", typed in from Marvel Rivals' roadmap picture)
            var rm = RoadmapCard(nowUtc);
            if (rm != null) sp.Children.Add(rm);

            // ---- skins: official patch notes + reveal videos (data.json) and season.json
            var sk = SkinsCard(nowUtc, null);
            if (sk != null) sp.Children.Add(sk);

            // ---- heroes: this season's new hero, and the next one once announced
            var hg = U.Cols(1, 1);
            hg.Children.Add(U.At(SeasonHeroCard("NEW THIS SEASON", cur, true, nowUtc), 0));
            hg.Children.Add(U.At(SeasonHeroCard("COMING NEXT", next, false, nowUtc), 1));
            sp.Children.Add(R(hg));

            // ---- the season roadmap (every season so far, newest first) at the bottom
            var all = SeasonsCard(cur, next);
            if (all != null) sp.Children.Add(all);
            return U.Scroll(sp);
        }

        // Upcoming skins (user, 2026-12-12). From season.json "skins": [{ "hero", "name", "date" (UTC, only with "date_confirmed": true),
        // "source" (who announced it, where, when), "video" (official Marvel Rivals YouTube link, optional) }]. Only skins NetEase / Marvel
        // announced themselves go in; the video is linked, never copied. Skins whose date has passed by more than 2 days drop off.
        // heroName null: HOME (all of them); else only that hero's (hero page). Returns null when there is nothing to show.
        bool skinsAll;   // HOME: show every skin available now, not just the first 8
        class SkinRow { public string Hero, Name, How, Source, Link, Video, VideoTitle; public DateTime? From, Until; public bool NoVideoPic; public List<string> Channels = new List<string>(); public bool Drop { get { return (How ?? "").IndexOf("drop", StringComparison.OrdinalIgnoreCase) >= 0 || (VideoTitle ?? "").IndexOf("Twitch", StringComparison.OrdinalIgnoreCase) >= 0; } } }   // 1.6.6: NoVideoPic = the video's thumbnail is not this costume
        UIElement SkinsCard(DateTime nowUtc, string heroName)
        {
            var rows = SkinRows(nowUtc);
            if (heroName != null) rows = rows.Where(r => r.Hero.Equals(heroName, StringComparison.OrdinalIgnoreCase)).ToList();
            if (rows.Count == 0) return null;
            var owned = OwnedSkins();
            Func<SkinRow, bool> own = r => r.Name != "" && owned.Contains(SkinKey(r.Hero, r.Name));
            // skins you own (1.4.1): hidden from COMING SOON, marked and moved to the end in AVAILABLE NOW
            var comingAll = rows.Where(r => r.From == null || r.From.Value > nowUtc).ToList();
            var coming = comingAll.Where(r => !own(r)).OrderBy(r => r.From ?? DateTime.MaxValue).ThenBy(r => r.Hero).ToList();
            int hiddenOwned = comingAll.Count - coming.Count;
            var now = rows.Where(r => r.From != null && r.From.Value <= nowUtc).OrderBy(r => own(r) ? 1 : 0).ThenBy(r => r.Video == "" ? 1 : 0).ThenBy(r => r.Until ?? DateTime.MaxValue).ThenBy(r => r.Hero).ToList();

            double tw = heroName == null ? (narrow ? 228 : 248) : 300;
            var c = new StackPanel();
            var head = U.Wrap(); head.Children.Add(U.Section(heroName == null ? "Skins" : "Skins for " + heroName));
            if (heroName == null)
            {
                // MY SKINS: the RivalsData paste; 🔔: tray reminders for your top and favourite heroes' skins
                var mb = U.Button(skinPasteOpen ? "MY SKINS ▲" : "✓ MY SKINS (" + owned.Count + ")", () => { skinPasteOpen = !skinPasteOpen; Show(page); });
                mb.Margin = new Thickness(14, 0, 0, 0); mb.VerticalAlignment = VerticalAlignment.Center;
                mb.ToolTip = "Mark the skins you own: paste your RivalsData page, or click the round ✓ on a tile.";
                head.Children.Add(mb);
                bool remOn = SkinRemindersOn;
                var rb = U.Button(remOn ? "🔔 REMINDERS ON" : "🔕 REMINDERS OFF", () => { state["skinReminders"] = !SkinRemindersOn; SaveState(); Show(page); });
                rb.Margin = new Thickness(8, 0, 0, 0); rb.VerticalAlignment = VerticalAlignment.Center;
                rb.ToolTip = "A small notice by the clock when a skin for one of your top 5 heroes or your ♥ favourites comes out, and 3 days before a store skin leaves. Skins you own are left out.";
                head.Children.Add(rb);
            }
            c.Children.Add(head);
            if (heroName == null && skinPasteOpen) c.Children.Add(SkinPastePanel(rows));
            Action<string, List<SkinRow>, int> section = (label, list, max) =>
            {
                if (list.Count == 0) return;
                var lh = U.Row(U.H(label, 14, P.Dim), U.T("   " + list.Count, 12.5, P.Dim2, FontWeights.SemiBold)); lh.Margin = new Thickness(0, 6, 0, 6);
                c.Children.Add(lh);
                var wrap = U.Wrap();
                foreach (var r in list.Take(max)) wrap.Children.Add(SkinTile(r, nowUtc, tw, own(r)));
                c.Children.Add(wrap);
                if (list.Count > max)
                {
                    var more = U.Button("SHOW ALL " + list.Count + " ▼", () => { skinsAll = true; Show(page); }); more.HorizontalAlignment = HorizontalAlignment.Left; more.Margin = new Thickness(0, 4, 0, 0);
                    c.Children.Add(more);
                }
            };
            section("COMING SOON", coming, 99);
            if (hiddenOwned > 0) { var ho = U.T("✓ " + hiddenOwned + " coming skin" + (hiddenOwned == 1 ? "" : "s") + " you already own " + (hiddenOwned == 1 ? "is" : "are") + " not shown.", 11.5, P.Dim2); ho.Margin = new Thickness(2, 0, 0, 6); c.Children.Add(ho); }
            section("AVAILABLE NOW", now, heroName != null || skinsAll ? 99 : 8);
            var note = U.T("From Marvel Rivals' weekly patch notes (marvelrivals.com, and the same posts on Steam) and official costume reveal videos. Click a skin to watch its showcase on their YouTube channel; right-click for the patch notes; the round ✓ marks it as yours.", 11, P.Dim2);
            note.TextWrapping = TextWrapping.Wrap; note.Margin = new Thickness(0, 8, 0, 0); c.Children.Add(note);
            return U.Card(c);
        }

        // Every skin Timestream knows: data.json "skins" (build.py: Marvel Rivals' weekly patch notes + costume reveal videos) and
        // season.json "skins" (by hand from the season roadmap). Same hero + name: the first wins. Past its end date: dropped.
        List<SkinRow> SkinRows(DateTime nowUtc)
        {
            var rows = new List<SkinRow>(); var seen = new HashSet<string>();
            foreach (var x in J.A(D, "skins"))
            {
                if (J.S(x, "hero") == "" || !seen.Add((J.S(x, "hero") + "|" + J.S(x, "name") + "|" + J.S(x, "video")).ToLowerInvariant())) continue;
                string v = J.S(x, "video");
                rows.Add(new SkinRow { Hero = J.S(x, "hero"), Name = J.S(x, "name"), From = SeasonDate(x, "from"), Until = SeasonDate(x, "until"), How = J.S(x, "how"), Source = J.S(x, "source"), Link = J.S(x, "url"),
                    Video = System.Text.RegularExpressions.Regex.IsMatch(v, @"^[\w-]{11}$") ? v : "", VideoTitle = J.S(x, "videoTitle"), NoVideoPic = J.S(x, "videoPic") == "False" });
            }
            foreach (var x in J.A(SeasonInfo(), "skins"))
            {
                if (J.S(x, "hero") == "" || J.S(x, "source") == "" || !seen.Add((J.S(x, "hero") + "|" + J.S(x, "name") + "|").ToLowerInvariant())) continue;
                var d = J.G(x, "date_confirmed") is bool && (bool)J.G(x, "date_confirmed") ? SeasonDate(x, "date") : null;
                // the roadmap names a skin by its collection; once the patch notes list the real one (same hero, within 3 days), that one wins
                if (d != null && rows.Any(r => r.Hero == J.S(x, "hero") && r.From != null && Math.Abs((r.From.Value - d.Value).TotalDays) <= 3)) continue;
                string v = System.Text.RegularExpressions.Regex.Match(J.S(x, "video"), @"[?&]v=([\w-]{11})").Groups[1].Value;
                rows.Add(new SkinRow { Hero = J.S(x, "hero"), Name = J.S(x, "name"), From = d, How = J.S(x, "how"), Source = J.S(x, "source"), Link = J.S(x, "video"), Video = v,
                    Channels = J.SL(x, "channels").Where(u => u.StartsWith("https://www.twitch.tv/", StringComparison.OrdinalIgnoreCase) || u.StartsWith("https://www.tiktok.com/", StringComparison.OrdinalIgnoreCase)).ToList() });
            }
            // 2.0.1 (user, HOME note: "we got the mag skin twice"): two official reveal videos for the same costume (no name yet) made two
            // tiles. A nameless reveal is one per hero (the newest video wins), and it joins that hero's named skin when one exists.
            var reveals = rows.Where(r => r.Name == "" && r.How == "revealed").ToList();
            foreach (var g in reveals.GroupBy(r => r.Hero.ToLowerInvariant()))
            {
                var keep = g.Last();
                foreach (var r in g) if (r != keep) rows.Remove(r);
                var named = rows.FirstOrDefault(r => r != keep && r.Name != "" && r.Hero.Equals(keep.Hero, StringComparison.OrdinalIgnoreCase) && r.Video == "" && (r.Until == null || r.Until.Value > nowUtc));
                if (named != null) { named.Video = keep.Video; named.VideoTitle = keep.VideoTitle; named.NoVideoPic = keep.NoVideoPic; rows.Remove(keep); }
            }
            return rows.Where(r => r.Until == null || r.Until.Value > nowUtc).ToList();   // 1.4.21: gone at its end date (was 2 days later)
        }

        // ------------------------------------------------------------ skins you own (1.4.1)
        // Saved per PC in state.json "skinsOwned" ("hero|costume", lower case). Filled from a RivalsData paste (below) or the round ✓ on a tile.
        static string SkinKey(string hero, string name) { return ((hero ?? "").Trim() + "|" + (name ?? "").Trim()).ToLowerInvariant(); }
        HashSet<string> OwnedSkins() { return new HashSet<string>(J.SL(state, "skinsOwned").Select(s => s.ToLowerInvariant())); }
        void SetSkinsOwned(IEnumerable<SkinRow> list, bool on)
        {
            var l = J.SL(state, "skinsOwned").Select(s => s.ToLowerInvariant()).ToList();
            foreach (var r in list) { string k = SkinKey(r.Hero, r.Name); if (on && !l.Contains(k)) l.Add(k); else if (!on) l.Remove(k); }
            state["skinsOwned"] = l.ToArray(); SaveState();
        }

        // The paste: RivalsData's terms refuse automated reading, so Timestream never opens or downloads it. Your browser shows the page,
        // you copy it, and only that copy is read: every costume Timestream knows (SkinRows) whose name AND hero both appear in it is found.
        // The HTML copy is read too (picture names: alt and title text), as RivalsData shows heroes as pictures. Nothing changes until APPLY.
        bool skinPasteOpen; string skinPasteText = "", skinPasteDone = "";
        static string SkinNorm(string s)
        {
            s = (s ?? "").ToLowerInvariant().Replace("’", "").Replace("'", "").Replace("&", " and ");
            return " " + System.Text.RegularExpressions.Regex.Replace(s, "[^a-z0-9]+", " ").Trim() + " ";
        }
        static string SkinHtmlText(string html)
        {
            if (string.IsNullOrEmpty(html)) return "";
            int a = html.IndexOf("<!--StartFragment-->", StringComparison.OrdinalIgnoreCase), b = html.LastIndexOf("<!--EndFragment-->", StringComparison.OrdinalIgnoreCase);
            if (a >= 0 && b > a) html = html.Substring(a + 20, b - a - 20);
            else { int h = html.IndexOf('<'); if (h > 0) html = html.Substring(h); }
            var titles = System.Text.RegularExpressions.Regex.Matches(html, @"\s(?:title|alt|aria-label)\s*=\s*(?:""([^""]*)""|'([^']*)')", System.Text.RegularExpressions.RegexOptions.IgnoreCase)
                .Cast<System.Text.RegularExpressions.Match>().Select(m => System.Net.WebUtility.HtmlDecode(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value)).Where(t => t.Trim() != "");
            return HtmlToLines(html) + "\n" + string.Join("\n", titles);
        }
        List<SkinRow> ParseSkinPaste(string text, IEnumerable<SkinRow> known)
        {
            var found = new List<SkinRow>(); var seen = new HashSet<string>();
            if (string.IsNullOrWhiteSpace(text)) return found;
            string t = SkinNorm(text);
            foreach (var r in known)
            {
                string n = SkinNorm(r.Name);
                if (n.Trim().Length < 4 || !t.Contains(n) || !seen.Add(SkinKey(r.Hero, r.Name))) continue;
                bool heroThere = t.Contains(SkinNorm(r.Hero)) || PasteNames().Any(kv => kv.Value.Name.Equals(r.Hero, StringComparison.OrdinalIgnoreCase) && kv.Key.IsMatch(text));
                if (heroThere) found.Add(r);
            }
            return found;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "AddClipboardFormatListener")] static extern bool AddClipListenerForSkins(IntPtr h);
        DateTime skinWatchUntil = DateTime.MinValue; bool skinClipHooked;
        bool SkinWatching { get { return DateTime.Now < skinWatchUntil; } }
        // Same as Proficiency's OPEN MY RIVALSDATA: opens the page in your browser and, for 10 minutes, looks only at copies that name
        // a skin Timestream knows. Anything else you copy is ignored and never kept.
        void OpenRdSkinsAndWatch(string url)
        {
            skinWatchUntil = DateTime.Now.AddMinutes(10); skinPasteOpen = true;
            if (!skinClipHooked && !SelfTest)
            {
                var h = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                if (h != IntPtr.Zero)
                {
                    AddClipListenerForSkins(h);   // false when Proficiency's watch already registered this window: the message still comes
                    System.Windows.Interop.HwndSource.FromHwnd(h).AddHook((IntPtr hw, int msg, IntPtr wp, IntPtr lp, ref bool handled) =>
                    {
                        if (msg == 0x031D && SkinWatching) Dispatcher.BeginInvoke(new Action(OnClipForSkins));   // WM_CLIPBOARDUPDATE
                        return IntPtr.Zero;
                    });
                    skinClipHooked = true;
                }
            }
            if (!SelfTest) Open(url);
            if (page == "home") Show("home");
        }
        void OnClipForSkins()
        {
            if (!SkinWatching) return;
            string html = null, plain = "";
            try
            {
                var d = Clipboard.GetDataObject(); if (d == null) return;
                if (d.GetDataPresent(DataFormats.Html)) html = d.GetData(DataFormats.Html) as string;
                if (d.GetDataPresent(DataFormats.UnicodeText)) plain = d.GetData(DataFormats.UnicodeText) as string ?? "";
            }
            catch { return; }
            string text = (plain ?? "") + "\n" + SkinHtmlText(html);
            var found = ParseSkinPaste(text, SkinRows(DateTime.UtcNow));
            if (found.Count == 0) return;
            skinWatchUntil = DateTime.MinValue;
            skinPasteText = text.Length > 200000 ? text.Substring(0, 200000) : text; skinPasteOpen = true; skinPasteDone = "";
            Show("home"); BringUp();
            SetStatus("Found " + found.Count + " skin" + (found.Count == 1 ? "" : "s") + " in your RivalsData copy: check them on HOME and press APPLY.");
        }

        UIElement SkinPastePanel(List<SkinRow> known)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 4, 0, 10) };
            var box0 = new Border { Background = P.Panel2, CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 10, 14, 12), Margin = new Thickness(0, 0, 0, 6), Child = sp };
            sp.Children.Add(U.H("SKINS YOU OWN, FROM RIVALSDATA", 14, P.Text));
            string uid = J.S(cfg, "player_id"), rdUrl = "https://rivalsdata.com/player/" + uid;
            var steps = new StackPanel { Margin = new Thickness(0, 4, 0, 6) };
            Action<string> line = t => { var tb = U.T(t, 13, P.Text); tb.TextWrapping = TextWrapping.Wrap; tb.Margin = new Thickness(0, 2, 0, 2); steps.Children.Add(tb); };
            if (uidOk.IsMatch(uid))
            {
                var ob = U.Button(SkinWatching ? "OPEN MY RIVALSDATA AGAIN ↗" : "OPEN MY RIVALSDATA ↗", () => OpenRdSkinsAndWatch(rdUrl), !SkinWatching);
                ob.HorizontalAlignment = HorizontalAlignment.Left; ob.Margin = new Thickness(-5, 2, 0, 4);
                ob.ToolTip = "Opens " + rdUrl + " in your browser and watches for you to copy the part that lists your skins (10 minutes).";
                steps.Children.Add(ob);
                line("1. On your RivalsData page, open the part that lists your skins (costumes).");
            }
            else line("1. Open your RivalsData page in your web browser (rivalsdata.com, search your name) and go to the part that lists your skins (costumes).");
            line("2. Click an empty part of the page, hold Ctrl and press A, then hold Ctrl and press C.");
            line("3. Come back here: the skins Timestream knows show up below. Check them and press APPLY. Nothing showed up? Click the box and press Ctrl+V.");
            sp.Children.Add(steps);
            if (SkinWatching)
            {
                var w = U.T("● Watching for your copy (until " + skinWatchUntil.ToString("HH:mm") + "). Only a copy that names a skin listed here is used; anything else you copy is ignored and not kept.", 12, P.Green, FontWeights.SemiBold);
                w.TextWrapping = TextWrapping.Wrap; w.Margin = new Thickness(0, 0, 0, 6); sp.Children.Add(w);
            }
            var how = U.T("Timestream never opens or downloads anything from RivalsData itself (its terms don't allow apps to read it): your browser shows the page and you copy it. "
                + "Only the skins on this card can be found (the current season's store, events and reveals). You can also click the round ✓ on any tile.", 11.5, P.Dim2);
            how.TextWrapping = TextWrapping.Wrap; how.Margin = new Thickness(0, 0, 0, 6); sp.Children.Add(how);
            var box = new TextBox { AcceptsReturn = true, AcceptsTab = true, TextWrapping = TextWrapping.NoWrap, Height = 80, MaxLength = 200000, FontSize = 13,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Text = skinPasteText };
            // keep the HTML copy's picture names (alt / title) along with the plain text
            DataObject.AddPastingHandler(box, (s, e) =>
            {
                try
                {
                    if (!e.DataObject.GetDataPresent(DataFormats.Html)) return;
                    string plain = e.DataObject.GetDataPresent(DataFormats.UnicodeText) ? e.DataObject.GetData(DataFormats.UnicodeText) as string : "";
                    e.DataObject = new DataObject(DataFormats.UnicodeText, (plain ?? "") + "\n" + SkinHtmlText(e.DataObject.GetData(DataFormats.Html) as string));
                }
                catch { }
            });
            sp.Children.Add(U.Field(box));
            var btns = U.Wrap(); btns.Margin = new Thickness(-5, 8, 0, 0);
            var applySlot = new Border(); btns.Children.Add(applySlot);
            btns.Children.Add(U.Button("↺ EMPTY THE BOX", () => { box.Text = ""; skinPasteText = ""; skinPasteDone = ""; box.Focus(); }));
            var ownedNow = known.Where(r => r.Name != "" && OwnedSkins().Contains(SkinKey(r.Hero, r.Name))).ToList();
            if (ownedNow.Count > 0)
            {
                var clr = U.Button("FORGET MY " + ownedNow.Count + " MARKED", () => { if (Notice("Skins you own", "Unmark all " + ownedNow.Count + " skins on this card? You can mark them again any time.", "Unmark", "Cancel")) { SetSkinsOwned(ownedNow, false); Show(page); } });
                clr.ToolTip = "Takes the ✓ off every skin on this card."; btns.Children.Add(clr);
            }
            sp.Children.Add(btns);
            var prev = new StackPanel { Margin = new Thickness(0, 8, 0, 0) }; sp.Children.Add(prev);
            Action render = () =>
            {
                prev.Children.Clear();
                if (skinPasteDone != "") prev.Children.Add(U.T(skinPasteDone, 12.5, P.Green, FontWeights.SemiBold));
                Action off = () => { var ab = U.Button("APPLY", () => { }); ab.Opacity = 0.4; ab.IsHitTestVisible = false; applySlot.Child = ab; };
                if (skinPasteText.Trim() == "") { off(); prev.Children.Add(U.T("Waiting for your paste.", 12, P.Dim2)); return; }
                var found = ParseSkinPaste(skinPasteText, known);
                var owned = OwnedSkins(); var fresh = found.Where(r => !owned.Contains(SkinKey(r.Hero, r.Name))).ToList();
                if (found.Count == 0)
                {
                    off();
                    var nt = U.T(System.Text.RegularExpressions.Regex.IsMatch(skinPasteText.Trim(), @"^\S*rivalsdata\.com\S*$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)
                        ? "That's the link, not the page. Open it in your browser, then copy the page itself (Ctrl+A, Ctrl+C)."
                        : "None of the " + known.Count(r => r.Name != "") + " skins on this card are in that text (a skin counts when its name and its hero are both there).", 12.5, P.Orange);
                    nt.TextWrapping = TextWrapping.Wrap; prev.Children.Add(nt); return;
                }
                prev.Children.Add(U.T("Found " + found.Count + " skin" + (found.Count == 1 ? "" : "s") + (fresh.Count == 0 ? ", all already marked:" : ", " + fresh.Count + " new. Check them before you apply:"), 12.5, P.Text, FontWeights.Bold));
                var wrap = U.Wrap(); wrap.Margin = new Thickness(0, 6, 0, 0);
                foreach (var r in found)
                {
                    var hh = heroes.FirstOrDefault(y => y.Name.Equals(r.Hero, StringComparison.OrdinalIgnoreCase));
                    var row = U.Row(); if (hh != null) row.Children.Add(U.Avatar(hh, 24));
                    bool isNew = fresh.Contains(r);
                    row.Children.Add(U.T("  " + r.Hero + " · " + r.Name + (isNew ? "" : "  ✓"), 12.5, isNew ? P.Text : P.Dim));
                    row.Width = 300; row.Margin = new Thickness(0, 2, 8, 2); wrap.Children.Add(row);
                }
                prev.Children.Add(wrap);
                if (fresh.Count == 0) { off(); return; }
                applySlot.Child = U.Button("APPLY: MARK " + fresh.Count + " AS OWNED", () =>
                {
                    SetSkinsOwned(fresh, true);
                    skinPasteText = ""; skinPasteDone = "✓ Marked " + fresh.Count + " skin" + (fresh.Count == 1 ? "" : "s") + " as yours.";
                    Show(page);
                }, true);
            };
            box.TextChanged += (s, e) => { skinPasteText = box.Text; skinPasteDone = ""; render(); };
            render();
            return box0;
        }

        // ------------------------------------------------------------ skin reminders (1.4.1)
        // A tray notice (the balloon by the clock) when a skin for one of your top 5 heroes (proficiency) or your ♥ favourites comes out
        // (first 3 days), and 3 days before a store skin leaves. Only from the skins list Timestream already has; skins you own are left
        // out; each one is said once (state.json "skinReminded"). Off with 🔔 on HOME's Skins card (state.json "skinReminders": false).
        bool SkinRemindersOn { get { return !(J.G(state, "skinReminders") is bool) || (bool)J.G(state, "skinReminders"); } }
        HashSet<string> SkinReminderHeroes()
        {
            var ids = J.A(J.G(D, "player"), "prof").Take(5).Select(e => J.S(e, "id")).Concat(Favs());
            return new HashSet<string>(ids.Select(Get).Where(h => h != null).Select(h => h.Name), StringComparer.OrdinalIgnoreCase);
        }
        // key -> text, for every reminder due now (shown or not)
        List<KeyValuePair<string, string>> DueSkinReminders(DateTime nowUtc, HashSet<string> heroNames)
        {
            var due = new List<KeyValuePair<string, string>>();
            var owned = OwnedSkins();
            foreach (var r in skinRowsOverride ?? SkinRows(nowUtc))
            {
                if (r.Name == "" || !heroNames.Contains(r.Hero) || owned.Contains(SkinKey(r.Hero, r.Name))) continue;
                bool live = r.From != null && r.From.Value <= nowUtc && (r.Until == null || r.Until.Value > nowUtc);
                if (!live) continue;
                string how = r.How == "store" ? "in the store" : r.How == "event" ? "an event reward" : r.How == "rank reward" ? "a rank reward" : r.How;
                if (r.How == "store" && r.Until != null && (r.Until.Value - nowUtc).TotalDays <= 3)
                    due.Add(new KeyValuePair<string, string>("leave|" + SkinKey(r.Hero, r.Name) + "|" + r.Until.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                        r.Hero + ": " + r.Name + " leaves the store " + r.Until.Value.ToLocalTime().ToString("ddd MMM d", CultureInfo.InvariantCulture) + " (in " + DaysText(r.Until.Value - nowUtc) + ")"));
                else if ((nowUtc - r.From.Value).TotalDays <= 3)
                    due.Add(new KeyValuePair<string, string>("out|" + SkinKey(r.Hero, r.Name),
                        r.Hero + ": " + r.Name + " is out now" + (how != "" ? ", " + how : "") + (r.Until != null ? ", until " + r.Until.Value.ToLocalTime().ToString("MMM d", CultureInfo.InvariantCulture) : "")));
            }
            return due;
        }
        System.Windows.Threading.DispatcherTimer skinRemTimer; bool skinBalloonHooked;
        // Called after the data loads (start and every refresh): checks 30 s later, then every 3 hours while the app runs.
        void ScheduleSkinReminders()
        {
            if (SelfTest) return;
            if (skinRemTimer == null)
            {
                skinRemTimer = new System.Windows.Threading.DispatcherTimer();
                skinRemTimer.Tick += (s, e) => { skinRemTimer.Interval = TimeSpan.FromHours(3); try { SkinRemindersNow(); } catch { } };
            }
            skinRemTimer.Stop(); skinRemTimer.Interval = TimeSpan.FromSeconds(30); skinRemTimer.Start();
        }
        void SkinRemindersNow()
        {
            if (SelfTest || !SkinRemindersOn || tray == null) return;
            var said = J.SL(state, "skinReminded");
            var due = DueSkinReminders(DateTime.UtcNow, SkinReminderHeroes()).Where(kv => !said.Contains(kv.Key)).ToList();
            if (due.Count == 0) return;
            said.AddRange(due.Select(kv => kv.Key));
            state["skinReminded"] = said.Skip(Math.Max(0, said.Count - 200)).ToArray(); SaveState();
            if (!skinBalloonHooked) { tray.BalloonTipClicked += (s, e) => { FromTray(); Show("home"); }; skinBalloonHooked = true; }
            tray.BalloonTipTitle = due.Count == 1 ? "A skin for one of your heroes" : due.Count + " skins for your heroes";
            string txt = string.Join("\n", due.Take(4).Select(kv => kv.Value)) + (due.Count > 4 ? "\n…and " + (due.Count - 4) + " more on HOME" : "");
            tray.BalloonTipText = txt.Length > 250 ? txt.Substring(0, 247) + "…" : txt;   // Windows cuts balloon text at 255
            tray.BalloonTipIcon = System.Windows.Forms.ToolTipIcon.None;
            tray.ShowBalloonTip(10000);
        }

        // ------------------------------------------------------------ Shorts thumbnails (1.4.1)
        // Reveal videos are mostly YouTube Shorts: their 16:9 picture (mqdefault) is a narrow frame between blurred copies of itself.
        // Shorts also have a sharp 9:16 picture (oar2.jpg, 1080x1920); ordinary videos don't (404). That one is downloaded once, a 16:9
        // band across the head and upper body (the costume) is cut out and kept as data\art\skins\short-<id>.png. A 404 leaves a
        // short-<id>.no marker so it is asked only once. Null until the picture is there (the tile shows mqdefault meanwhile).
        System.Windows.Media.Imaging.BitmapSource ShortPic(string video)
        {
            if (!System.Text.RegularExpressions.Regex.IsMatch(video ?? "", @"^[\w-]{11}$")) return null;
            string rel = "art/skins/short-" + video + ".png";
            var b = U.Bmp(rel, 0);
            string path = System.IO.Path.Combine(root, "data", rel.Replace('/', '\\')), no = System.IO.Path.ChangeExtension(path, ".no");
            if (b == null && File.Exists(path) && !SelfTest) { try { File.Delete(path); } catch { } }   // 1.6.6: a saved picture that no longer opens is fetched again, not shown as a broken tile
            if (b != null || SelfTest || artTrying.Contains(rel) || File.Exists(no)) return b;
            artTrying.Add(rel);
            new System.Threading.Thread(() =>
            {
                try
                {
                    System.Net.ServicePointManager.SecurityProtocol |= (System.Net.SecurityProtocolType)3072;
                    var req = (System.Net.HttpWebRequest)System.Net.WebRequest.Create("https://i.ytimg.com/vi/" + video + "/oar2.jpg"); req.UserAgent = "Timestream"; req.Timeout = 20000;
                    var ms = new MemoryStream();
                    try { using (var resp = req.GetResponse()) using (var st = resp.GetResponseStream()) st.CopyTo(ms); }
                    catch (System.Net.WebException we)
                    {
                        var hr = we.Response as System.Net.HttpWebResponse;
                        if (hr != null && hr.StatusCode == System.Net.HttpStatusCode.NotFound) { Directory.CreateDirectory(System.IO.Path.GetDirectoryName(no)); File.WriteAllText(no, "not a Short"); }
                        return;
                    }
                    if (ms.Length < 20000) return;
                    ms.Position = 0;
                    var fr = System.Windows.Media.Imaging.BitmapDecoder.Create(ms, System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad).Frames[0];
                    var cut = ShortBand(fr); if (cut == null) return;
                    var enc = new System.Windows.Media.Imaging.PngBitmapEncoder(); enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(cut));
                    Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
                    using (var f = File.Create(path + ".part")) enc.Save(f);
                    if (File.Exists(path)) File.Delete(path);
                    File.Move(path + ".part", path);
                    Dispatcher.BeginInvoke(new Action(() => { if (page == "home" || page == "heroes") Show(page); }));
                }
                catch { try { File.Delete(path + ".part"); } catch { } }
            }) { IsBackground = true }.Start();
            return null;
        }
        // 1.6.6: the small tag on a tile that shows the hero's own art: never "no official picture" while one is still downloading
        internal static string SkinPicTag(bool pending, bool trailerOnly) { return pending ? "reveal picture not loaded yet" : trailerOnly ? "trailer: hero art shown" : "no official picture yet"; }
        // The 16:9 band of a tall picture from 10% down (checked on 5 reveal Shorts: face and upper body sit at 15-40%), scaled to 720 wide.
        // Null for a picture that isn't tall (not a Short's 9:16 frame).
        static System.Windows.Media.Imaging.BitmapSource ShortBand(System.Windows.Media.Imaging.BitmapSource fr)
        {
            int W = fr.PixelWidth, H = fr.PixelHeight;
            if (W < 200 || H < W * 1.3) return null;
            int h = (int)Math.Round(W * 9.0 / 16), y = Math.Min((int)Math.Round(H * 0.10), H - h);
            System.Windows.Media.Imaging.BitmapSource cut = new System.Windows.Media.Imaging.CroppedBitmap(fr, new Int32Rect(0, y, W, h));
            if (W > 720) cut = new System.Windows.Media.Imaging.TransformedBitmap(cut, new ScaleTransform(720.0 / W, 720.0 / W));
            cut.Freeze();
            return cut;
        }

        // One skin as a tile: picture (reveal video thumbnail, else the hero's official card art), status badge, hero, costume, how and when.
        FrameworkElement SkinTile(SkinRow r, DateTime nowUtc, double w, bool owned = false)
        {
            var h = heroes.FirstOrDefault(y => y.Name.Equals(r.Hero, StringComparison.OrdinalIgnoreCase));
            Func<DateTime, string> day = t => t.ToLocalTime().ToString("MMM d", CultureInfo.InvariantCulture).ToUpperInvariant();
            double ih = Math.Round(w * 9 / 16);
            var pic = new Grid { Height = ih, ClipToBounds = true };
            bool usePic = r.Video != "" && !r.NoVideoPic;   // 1.6.6: a trailer's thumbnail can be another hero: never used as the costume's picture
            System.Windows.Media.Imaging.BitmapSource img = usePic ? ShortPic(r.Video) : null;   // a Short's sharp vertical picture, cut to the costume
            if (img == null && usePic) img = SeasonArt(new Dictionary<string, object> { { "art", "https://i.ytimg.com/vi/" + r.Video + "/mqdefault.jpg" } });
            bool picPending = img == null && usePic;   // the reveal has a picture; it just isn't on this PC yet
            string post = J.S(J.G(SkinPics(), r.Hero + "|" + r.Name), "post");
            bool cutOut = false;
            if (img == null && r.Name != "") { img = SkinPic(r.Hero, r.Name); cutOut = img != null; }   // no video: the costume cut from an official Marvel Rivals image
            bool art = img == null && h != null;
            if (img == null && h != null) img = U.Bmp(h.Card, 600) ?? U.Bmp(h.Avatar, 300);
            if (art)
            {
                // no official picture of this costume yet (checked 2026-12-12: patch notes, Dev Vision, Steam posts and the official YouTube
                // channel have none for some): the hero's own official art, full colour, on a role-coloured backdrop, with a small tag saying so
                string rc = P.RoleHex(h.Role);
                pic.Children.Add(new Border { Background = P.G(0, "#141627", rc) });
                pic.Children.Add(new Border { Background = P.Halftone(0.08) });
                if (img != null) pic.Children.Add(new Image { Source = img, Stretch = Stretch.UniformToFill, Width = Math.Round(ih * 0.9), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 18, 0) });
                var tagNo = new Border { Background = P.B("#000000", 0.55), CornerRadius = new CornerRadius(4), Padding = new Thickness(6, 1, 6, 2), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(8, 0, 0, 8),
                    Child = U.T(SkinPicTag(picPending, r.Video != "" && r.NoVideoPic), 10.5, P.B("#FFFFFF", 0.85)) };
                pic.Children.Add(tagNo);
            }
            else pic.Children.Add(new Border { Background = img != null ? (Brush)new ImageBrush(img) { Stretch = Stretch.UniformToFill, AlignmentY = cutOut ? AlignmentY.Top : AlignmentY.Center } : P.Panel2 });
            // status badge
            string badge; Brush bb;
            if (r.From == null) { badge = r.How == "revealed" ? "REVEALED" : "COMING"; bb = P.Hot; }
            else if (r.From.Value > nowUtc) { badge = "COMING " + day(r.From.Value); bb = P.Yellow; }
            else { badge = "OUT NOW"; bb = P.Green; }
            if (owned) { badge = "✓ OWNED"; bb = P.Green; }
            var bdg = U.Slant(U.H(badge, 11.5, P.Black), bb, new Thickness(8, 2, 8, 2), -12);
            bdg.HorizontalAlignment = HorizontalAlignment.Left; bdg.VerticalAlignment = VerticalAlignment.Top; bdg.Margin = new Thickness(8, 8, 0, 0);
            pic.Children.Add(bdg);
            if (r.Name != "")
            {
                // the round ✓: mark / unmark as yours
                var mark = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 8, 8, 0),
                    Background = owned ? (Brush)P.Green : P.B("#000000", 0.55), BorderBrush = P.B("#FFFFFF", owned ? 0 : 0.6), BorderThickness = new Thickness(1.5), Cursor = Cursors.Hand,
                    ToolTip = owned ? "You own this. Click to unmark." : "Own it? Click to mark it as yours (it then drops off COMING SOON and skin reminders).",
                    Child = new TextBlock { Text = "✓", FontSize = 14, FontWeight = FontWeights.Bold, Foreground = owned ? P.Black : P.B("#FFFFFF", 0.8), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
                var rr = r;
                mark.MouseLeftButtonUp += (s, e) => { SetSkinsOwned(new[] { rr }, !owned); e.Handled = true; Show(page); };
                mark.MouseLeftButtonDown += (s, e) => e.Handled = true;
                pic.Children.Add(mark);
            }
            {
                var play = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(17), Background = P.B("#000000", 0.6), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 8, 8),
                    Child = new TextBlock { Text = r.Video != "" ? "▶" : post != "" ? "↗" : "🔍", FontSize = r.Video != "" ? 14 : 12, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 0, 1) } };
                pic.Children.Add(play);
            }
            // text
            var txt = new StackPanel { Margin = new Thickness(12, 9, 12, 11) };
            var hn = U.T(r.Hero.ToUpperInvariant(), 10.5, h != null ? (Brush)P.RoleB(h.Role) : P.Dim, FontWeights.Bold); txt.Children.Add(hn);
            var nm = U.H(r.Name != "" ? r.Name : "New costume", 17, P.Text); nm.TextTrimming = TextTrimming.CharacterEllipsis; nm.TextWrapping = TextWrapping.NoWrap; nm.Margin = new Thickness(0, 1, 0, 3); txt.Children.Add(nm);
            string how = r.How == "store" ? "Store" : r.How == "event" ? "Event reward" : r.How == "rank reward" ? "Rank reward" : r.How == "revealed" ? "Revealed" : r.How;
            string when = r.From == null ? "date not announced yet" : r.From.Value > nowUtc ? "from " + r.From.Value.ToLocalTime().ToString("ddd MMM d", CultureInfo.InvariantCulture) + " · in " + Math.Max(1, (int)Math.Ceiling((r.From.Value - nowUtc).TotalDays)) + " d"
                : r.Until != null ? (r.How == "store" ? "in store until " : "until ") + r.Until.Value.ToLocalTime().ToString("ddd MMM d", CultureInfo.InvariantCulture) : r.How == "store" ? "in store now" : "out now";
            if (r.How == "store" && r.From != null && r.From.Value <= nowUtc) { how = ""; when = Cap(when); }   // 1.4.21: "In store until Fri Jan 8"
            var sub = U.T((how != "" ? how + "  ·  " : "") + when, 12, P.Dim); sub.TextTrimming = TextTrimming.CharacterEllipsis; txt.Children.Add(sub);
            if (r.Drop)
            {
                // 2.0.1 (user, HOME note): a drop skin links to the streams that give it. Channels named in season.json "channels" first;
                // otherwise Twitch's own list of Marvel Rivals streams with drops turned on.
                var dl = new TextBlock { FontSize = 12, Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap }; dl.Tag = "skin:drops";
                Action<string, string> add = (label, url) =>
                {
                    if (dl.Inlines.Count > 0) dl.Inlines.Add(new System.Windows.Documents.Run("  ·  ") { Foreground = P.Dim2 });
                    var hl = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(label)) { Foreground = P.Purple }; string u0 = url;
                    hl.PreviewMouseLeftButtonUp += (s, e) => { Open(u0); e.Handled = true; };
                    dl.Inlines.Add(hl);
                };
                foreach (var ch in r.Channels.Take(3)) add("▶ " + ch.TrimEnd('/').Split('/').Last() + " ↗", ch);
                add(r.Channels.Count > 0 ? "all drops streams ↗" : "▶ WATCH A DROPS STREAM ↗", "https://www.twitch.tv/directory/category/marvel-rivals?filter=drops");
                txt.Children.Add(dl);
            }
            var tile = new Border { Width = w, Margin = new Thickness(0, 0, 12, 12), CornerRadius = new CornerRadius(10), Background = P.Panel2, BorderBrush = P.Line, BorderThickness = new Thickness(1), ClipToBounds = true };
            tile.Child = new Border { CornerRadius = new CornerRadius(10), ClipToBounds = true, Child = U.Col(pic, txt) };
            // click: the official reveal video; no video known yet: a search for this costume on Marvel Rivals' own YouTube channel.
            // Right-click: the patch notes it came from.
            string q = Uri.EscapeDataString((r.Hero + " " + (r.Name != "" ? r.Name : "") + " costume").Replace("  ", " "));
            bool postOk = post.StartsWith("https://www.youtube.com/post/", StringComparison.OrdinalIgnoreCase);
            string link = r.Video != "" ? "https://www.youtube.com/watch?v=" + r.Video : postOk ? post : "https://www.youtube.com/@MarvelRivals/search?query=" + q;
            string notes = r.Link.StartsWith("https://www.marvelrivals.com/", StringComparison.OrdinalIgnoreCase) || r.Link.StartsWith("https://store.steampowered.com/news/app/2767030/", StringComparison.OrdinalIgnoreCase) ? r.Link : "";
            tile.ToolTip = (r.Video != "" ? (r.VideoTitle != "" ? r.VideoTitle : "Official reveal video") + "\nClick to watch it on Marvel Rivals' YouTube channel."
                                          : postOk ? "Picture from Marvel Rivals' official post (no reveal video for this one).\nClick to open the post."
                                          : "Click to look for its showcase on Marvel Rivals' YouTube channel.")
                + (notes != "" ? "\nRight-click for the patch notes." : "") + "\nSource: " + r.Source;
            tile.Cursor = Cursors.Hand;
            tile.MouseEnter += (s, e) => tile.BorderBrush = P.Hot; tile.MouseLeave += (s, e) => tile.BorderBrush = P.Line;
            tile.MouseLeftButtonUp += (s, e) => { Open(link); e.Handled = true; };
            if (notes != "") tile.MouseRightButtonUp += (s, e) => { Open(notes); e.Handled = true; };
            return tile;
        }

        // A hero card for HOME. For "next", the hero shows only when hero_confirmed; the date only when start_confirmed.
        UIElement SeasonHeroCard(string label, object s, bool isCurrent, DateTime nowUtc)
        {
            var c = new StackPanel();
            c.Children.Add(U.Section(label));
            if (s == null)
            {
                c.Children.Add(U.T(isCurrent ? "No season info." : "The next season hasn't been announced yet.", 14, P.Dim));
                return U.Card(c);
            }
            string heroName = isCurrent || J.S(s, "hero_confirmed") == "True" ? J.S(s, "hero") : "";
            var start = SeasonDate(s, "start"); bool startKnown = start.HasValue && (isCurrent || J.S(s, "start_confirmed") == "True");
            string seasonLine = J.S(s, "name") + (J.S(s, "title") != "" ? ": " + J.S(s, "title") : "");
            var h = heroName != "" ? heroes.FirstOrDefault(x => x.Name.Equals(heroName, StringComparison.OrdinalIgnoreCase)) : null;
            var sart = !isCurrent && heroName != "" ? SeasonArt(s) : null;
            string vid0 = J.S(s, "video");
            bool vidOk = vid0.StartsWith("https://www.youtube.com/watch?v=", StringComparison.OrdinalIgnoreCase);
            var row = U.Cols(sart != null && h == null ? -214 : -84, 1);
            if (h != null) row.Children.Add(U.At(U.Avatar(h, 72), 0));
            else if (sart != null)
            {
                // the official trailer's picture, 16:9, with a play button
                var pic = new Grid { Width = 200, Height = 112.5, VerticalAlignment = VerticalAlignment.Top };
                pic.Children.Add(new Border { CornerRadius = new CornerRadius(10), Background = new ImageBrush(sart) { Stretch = Stretch.UniformToFill }, BorderBrush = P.B("#FFFFFF", 0.15), BorderThickness = new Thickness(1) });
                if (vidOk)
                {
                    var play = new Border { Width = 44, Height = 44, CornerRadius = new CornerRadius(22), Background = P.B("#000000", 0.6), BorderBrush = Brushes.White, BorderThickness = new Thickness(2),
                        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                        Child = new TextBlock { Text = "▶", FontSize = 18, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(3, 0, 0, 0) } };
                    pic.Children.Add(play);
                    pic.Cursor = Cursors.Hand; pic.ToolTip = J.S(s, "video_title") + " (" + J.S(s, "video_channel") + " on YouTube)";
                    U.Click(pic, () => Open(vid0));
                }
                row.Children.Add(U.At(pic, 0));
            }
            else
            {
                var ph = new Border { Width = 72, Height = 72, CornerRadius = new CornerRadius(36), Background = P.Panel2, BorderBrush = P.Yellow, BorderThickness = new Thickness(2), VerticalAlignment = VerticalAlignment.Top };
                ph.Child = new TextBlock { Text = heroName != "" ? heroName.Substring(0, 1) : "?", FontSize = 30, Foreground = P.Yellow, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.Bold };
                row.Children.Add(U.At(ph, 0));
            }
            var info = new StackPanel { Margin = new Thickness(14, 0, 0, 0) };
            info.Children.Add(U.H(heroName != "" ? heroName.ToUpperInvariant() : "NOT ANNOUNCED YET", 26, heroName != "" ? P.Text : P.Dim));
            info.Children.Add(U.T(seasonLine, 13.5, P.Yellow));
            if (isCurrent)
            {
                if (h != null)
                {
                    var bits = new List<string>();
                    if (h.Role != "") bits.Add(h.Role);
                    if (!double.IsNaN(h.Wr) && h.G >= MinWrGames) bits.Add(Pct(h.Wr) + " win rate at " + RankLabel(statRank));
                    if (bits.Count > 0) info.Children.Add(U.T(string.Join("  ·  ", bits), 13, P.Dim));
                    var p = J.G(D, "player"); var pr = J.A(p, "prof").FirstOrDefault(x => J.S(x, "id") == h.Id);
                    if (pr != null) info.Children.Add(U.T("You: level " + J.S(pr, "lv") + " proficiency", 13, P.Green));
                    else if (p != null) info.Children.Add(U.T("You haven't played " + h.Name + " yet", 13, P.Orange));
                    var b = U.Button("OPEN " + h.Name.ToUpperInvariant(), () => SelectHero(h.Id)); b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 8, 0, 0); info.Children.Add(b);
                }
            }
            else
            {
                if (startKnown)
                {
                    var l = start.Value - nowUtc;
                    info.Children.Add(U.T((heroName != "" ? "Playable " : "Starts ") + start.Value.ToLocalTime().ToString("dddd MMM d", CultureInfo.InvariantCulture) + (l.TotalSeconds > 0 ? "  ·  in " + DaysText(l) : ""), 13.5, P.Text));
                }
                else info.Children.Add(U.T("Start date not announced yet", 13, P.Dim));
                if (heroName == "") info.Children.Add(U.T("Shows here once NetEase announces it.", 12.5, P.Dim2));
                string vid = J.S(s, "video");
                if (vid.StartsWith("https://www.youtube.com/watch?v=", StringComparison.OrdinalIgnoreCase))
                {
                    var tb = U.Button("▶ WATCH THE TRAILER", () => Open(vid), true); tb.HorizontalAlignment = HorizontalAlignment.Left; tb.Margin = new Thickness(0, 8, 0, 0);
                    tb.ToolTip = J.S(s, "video_title") + " (" + J.S(s, "video_channel") + " on YouTube)"; info.Children.Add(tb);
                }
            }
            if (J.S(s, "source") != "") info.Children.Add(InfoLine("Source: " + J.S(s, "source"), "ⓘ where this comes from", new Thickness(0, 6, 0, 0)));
            row.Children.Add(U.At(info, 1));
            c.Children.Add(row);
            var card = U.Card(c);
            if (isCurrent && h != null) card.Cursor = Cursors.Hand;
            return card;
        }

        // Your season at a glance: rank -> goal (and what that needs per day before the season ends), last game, streak,
        // your best heroes, and the one thing your replays say to work on.
        // Rank badge -> goal badge, the wins still needed and how far along the climb you are (Bronze III -> goal). Null when there's no goal.
        FrameworkElement RoadToGoal(object p, TimeSpan? left)
        {
            var cp = J.G(p, "comp"); double score = J.N(cp, "score");
            int goal = RankLevel(GoalName());
            if (double.IsNaN(score) || goal <= 0 || CurLevel() >= TopLevel) return null;
            int level = (int)Math.Floor((score - 3000) / 100) + 1;
            double goalScore = 3000 + (goal - 1) * 100, togo = Math.Max(0, goalScore - score);
            var road = Road(score, goal); double wins = road.WinsToGo;   // 1.5.0: your own points per win and per loss
            var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 30, 0), MinWidth = 300 };
            s.Children.Add(U.T("ROAD TO " + GoalName().ToUpperInvariant(), 12, P.B("#FFFFFF", 0.75), FontWeights.Bold));
            var c1 = Crest(RankName(level), 70, RankName(level)); var c2 = Crest(GoalName(), 70, GoalName());
            if (c1 != null && c2 != null)
            {
                var arrow = U.H("  →  ", 30, P.B("#FFFFFF", 0.6)); arrow.VerticalAlignment = VerticalAlignment.Center;
                var badges = U.Row(c1, arrow, c2); badges.Margin = new Thickness(0, 6, 0, 4);
                s.Children.Add(badges);
            }
            var big = U.H(togo <= 0 ? "GOAL REACHED" : "≈ " + wins + " WINS TO GO", 30, togo <= 0 ? (Brush)P.Green : P.Yellow); big.Effect = new DropShadowEffect { BlurRadius = 10, ShadowDepth = 0, Opacity = 0.5 };
            s.Children.Add(big);
            double frac = Math.Min(1, Math.Max(0, (score - 3000) / Math.Max(1, goalScore - 3000)));
            var bar = U.Bar(frac, P.G(0, "#8E2DE2", "#FF4D5E", "#FFD23F"), 8); bar.Margin = new Thickness(0, 6, 0, 2); s.Children.Add(bar);
            var line = U.T(Math.Round(score) + " points  ·  " + Math.Ceiling(togo) + " to go  ·  +" + Math.Round(road.W) + " / −" + Math.Round(road.L), 11.5, P.B("#FFFFFF", 0.7));
            line.ToolTip = "Points per ranked win and loss: " + RoadPts(road) + ".";
            s.Children.Add(line);
            // v1.7 (user, 2026-12-18): the same trend line as RANKED PLAN's WINS NEEDED, instead of the games estimate
            if (togo > 0)
            {
                var trend = RankTrend(J.G(D, "mine"));
                var tl = U.T(RankTrendText(trend), 11.5, RankTrendBrush(trend), FontWeights.SemiBold); tl.Tag = "home:trend"; tl.TextWrapping = TextWrapping.Wrap;
                if (trend.State == "few") tl.Foreground = P.B("#FFFFFF", 0.7);
                tl.ToolTip = "Rank score change over the ranked games in RANKED PLAN's RANK SCORE chart: more than +15 is trending toward your goal, ±15 holding steady, more than −15 down trending away.";
                s.Children.Add(tl);
            }
            s.Cursor = System.Windows.Input.Cursors.Hand; s.ToolTip = "Open your Ranked plan"; U.Click(s, () => Show("plan"));
            return s;
        }

        // 1.6.0 (user: "these clicks still arent taking me anywhere"): open a page and scroll to the card whose Tag is (or starts with) tag
        void ShowAt(string pg, string tag)
        {
            if (!string.IsNullOrEmpty(tag)) scrollIntent = true;   // 2.0.2: a jump, not a return
            Show(pg);
            if (string.IsNullOrEmpty(tag)) return;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
                all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                var el = all((DependencyObject)Content).OfType<FrameworkElement>().FirstOrDefault(x => x.Tag is string && ((string)x.Tag == tag || ((string)x.Tag).StartsWith(tag)));
                if (el == null) return;
                UpdateLayout(); DependencyObject sv0 = el; while (sv0 != null && !(sv0 is ScrollViewer)) sv0 = VisualTreeHelper.GetParent(sv0);
                var sv = sv0 as ScrollViewer;
                if (sv != null) { var top = el.TransformToAncestor(sv).Transform(new Point(0, 0)).Y; sv.ScrollToVerticalOffset(Math.Max(0, sv.VerticalOffset + top - 8)); }
                else el.BringIntoView();
            }), System.Windows.Threading.DispatcherPriority.Loaded);
        }
        // a card or tile that opens somewhere: hand cursor, hover fade, a tooltip saying where
        // 1.6.5: the game's own heading face first; WPF falls back glyph by glyph along this list, so a name in Korean, Japanese,
        // Chinese, Cyrillic, Thai, Arabic or with symbols shows its real characters instead of boxes.
        internal static readonly FontFamily NameFont = new FontFamily("Bahnschrift, Segoe UI, Malgun Gothic, Yu Gothic UI, Microsoft YaHei UI, Microsoft JhengHei UI, Leelawadee UI, Nirmala UI, Segoe UI Symbol, Segoe UI Emoji");

        static void Link(FrameworkElement el, string tip, Action go)
        {
            U.Click(el, go); el.ToolTip = tip;
            var b = el as Border;
            if (b != null) { var edge = b.BorderBrush; b.MouseEnter += (s0, e0) => b.BorderBrush = P.B("#FFFFFF", 0.22); b.MouseLeave += (s0, e0) => b.BorderBrush = edge; }
        }

        static T LinkTile<T>(string tip, Action go, T el) where T : FrameworkElement { Link(el, tip, go); return el; }
        static Border TrendTile(Border tile, RankTrendInfo t, double togo) { if (togo > 0) StyleTrendSub(tile, t, "home:trend"); return tile; }

        UIElement YourSeasonCard(object p, TimeSpan? left)
        {
            var c = new StackPanel();
            c.Children.Add(U.Section("Your season")); c.Children.Add(SourceAge(true));   // 1.6.0: account / replay analysis / proficiency freshness, same line as every page
            var tiles = new UniformGrid { Columns = U.GridCols(narrow, 4) };
            var cp = J.G(p, "comp"); double score = J.N(cp, "score");
            int goal = RankLevel(GoalName());
            if (!double.IsNaN(score) && goal > 0 && CurLevel() < TopLevel)
            {
                int level = (int)Math.Floor((score - 3000) / 100) + 1;
                double goalScore = 3000 + (goal - 1) * 100, togo = Math.Max(0, goalScore - score);
                var road = Road(score, goal); double wins = road.WinsToGo;
                var trend = RankTrend(J.G(D, "mine"));   // v1.7: same trend line as RANKED PLAN (no games estimate)
                var yt = Tile("YOU ARE", RankName(level), P.Text, Math.Round(score) + " points", double.NaN, null); Link(yt, "Open RANKED PLAN: your rank, rank score over time and the countdown", () => ShowAt("plan", null)); tiles.Children.Add(yt);
                tiles.Children.Add(LinkTile("Open RANKED PLAN's countdown: points to go, wins needed, change the goal", () => ShowAt("plan", null), TrendTile(Tile("TO " + GoalName().ToUpperInvariant(), togo <= 0 ? "DONE" : "≈ " + wins + " wins", togo <= 0 ? (Brush)P.Green : P.HotV, togo <= 0 ? "goal reached" : RankTrendText(trend), double.NaN, null), trend, togo)));
            }
            else tiles.Children.Add(LinkTile("Open RANKED PLAN", () => ShowAt("plan", null), Tile("RANK", J.S(p, "rank") != "" ? J.S(p, "rank") : "Unranked", P.Text, "this season", double.NaN, null)));

            var mine = J.G(D, "mine");
            var rec = J.A(p, "recent").FirstOrDefault();
            if (rec != null)
            {
                var rh = Get(J.S(rec, "h")); bool win = J.S(rec, "win") == "True";
                tiles.Children.Add(LinkTile("Open this game on the MATCH tab: its Impact Score, what went well and what cost you", () => ShowAt("match", "impact:last"), Tile("LAST GAME", win ? "WIN" : "LOSS", win ? (Brush)P.Green : P.Red, (rh != null ? rh.Name + " · " : "") + J.S(rec, "map") + (rh == null && J.N(rec, "k") == 0 && J.N(rec, "d") == 0 && J.N(rec, "a") == 0 ? "" : " · " + J.S(rec, "k") + "/" + J.S(rec, "d") + "/" + J.S(rec, "a")), double.NaN, null)));
            }
            var stk = J.G(mine, "streak");
            if (stk != null && J.S(stk, "n") != "" && J.N(stk, "n") > 0)
            {
                bool w = J.S(stk, "win") == "True";   // 1.4.21: build.py saves {"n", "win"} (this read "kind"/"w", so every streak showed as losses)
                var stTile = Tile("STREAK", J.S(stk, "n") + (w ? " win" : " loss") + (J.N(stk, "n") == 1 ? "" : (w ? "s" : "es")), w ? (Brush)P.Green : P.Red, "in a row, Quick Play + Competitive", double.NaN, null);
                stTile.Tag = "home:streak:" + (w ? "win" : "loss") + ":" + J.S(stk, "n");
                Link(stTile, "Open RANKED PLAN: your streak and how you play after a losing run", () => ShowAt("plan", "mine:tilt"));
                tiles.Children.Add(stTile);
            }
            c.Children.Add(tiles);

            // best heroes by proficiency + the newest pool
            var pw = U.Wrap(); pw.Margin = new Thickness(0, 10, 0, 0);
            var pl = U.T("YOUR TOP HEROES  ", 11.5, P.Dim, FontWeights.Bold); pl.VerticalAlignment = VerticalAlignment.Center; pl.Width = 150; pw.Children.Add(pl);
            foreach (var e in J.A(p, "prof").Take(5))
            {
                var h = Get(J.S(e, "id")); if (h == null) continue;
                var chip = U.Row(U.Avatar(h, 26), U.T("  " + h.Name, 13, P.Text, FontWeights.SemiBold), U.T("  LV " + J.S(e, "lv"), 11.5, ProfColor(J.S(e, "t"))));
                var cb = new Border { Child = chip, Background = P.Panel2, CornerRadius = new CornerRadius(14), Padding = new Thickness(4, 2, 12, 2), Margin = new Thickness(0, 0, 8, 4) };
                string id = h.Id; U.Click(cb, () => SelectHero(id)); cb.ToolTip = "Open " + h.Name; pw.Children.Add(cb);
            }
            if (pw.Children.Count > 1) c.Children.Add(pw);

            // the one thing to work on, from your replays (1.4.2: says which way is better; the tooltip says what it measures)
            var worst = J.A(p, "worst").FirstOrDefault();
            if (worst != null)
            {
                var wl = U.Row(U.T("WORK ON  ", 11.5, P.Dim, FontWeights.Bold), U.T(Cap(J.S(worst, "ph")), 14, P.Orange, FontWeights.SemiBold),
                    U.T("   you " + J.S(worst, "you") + ", a typical " + J.S(p, "vs") + " " + J.S(worst, "typ") + BetterWay(worst), 12.5, P.Dim));
                Link(wl, PlainNums(worst, J.S(p, "vs")) + "\n\nClick: RANKED PLAN, your full list of what to work on", () => ShowAt("plan", null));
                wl.Margin = new Thickness(0, 10, 0, 0); U.Kid<TextBlock>(wl, 0, k => k.Width = 150); c.Children.Add(wl);
            }
            var best = J.A(p, "best").FirstOrDefault();
            if (best != null)
            {
                var bl = U.Row(U.T("YOU'RE GOOD AT  ", 11.5, P.Dim, FontWeights.Bold), U.T(Cap(J.S(best, "ph")), 14, P.Green, FontWeights.SemiBold),
                    U.T("   you " + J.S(best, "you") + ", typical " + J.S(best, "typ") + BetterWay(best), 12.5, P.Dim));
                Link(bl, PlainNums(best, J.S(p, "vs")) + "\n\nClick: RANKED PLAN, what you're good at and what to work on", () => ShowAt("plan", null));
                bl.Margin = new Thickness(0, 4, 0, 0); U.Kid<TextBlock>(bl, 0, k => k.Width = 150); c.Children.Add(bl);
            }
            var more = U.Wrap(); more.Margin = new Thickness(0, 12, 0, 0);
            foreach (var t in new[] { new[] { "RANKED PLAN", "plan" }, new[] { "STATS", "stats" }, new[] { "MY POOL", "pool" } })
            { string pg = t[1]; var b = U.Button(t[0] + " →", () => Show(pg)); b.Margin = new Thickness(0, 0, 8, 0); more.Children.Add(b); }
            c.Children.Add(more);
            return U.Card(c);
        }

        // ROADMAP (1.4.1, user's request): one column per week, the week we're in highlighted, past weeks dimmed. Each line has a coloured
        // bar for its kind (new hero, mode, event, costume, item, season). Hidden once the roadmap's last week is more than 7 days past.
        static readonly Dictionary<string, string[]> RoadmapKinds = new Dictionary<string, string[]> {
            { "hero", new[] { "NEW HERO", "#FFD23F" } }, { "mode", new[] { "NEW MODE", "#4FA3FF" } }, { "event", new[] { "EVENT", "#3DDC97" } },
            { "costume", new[] { "COSTUMES", "#FF6FB1" } }, { "item", new[] { "ITEMS", "#B48CFF" } }, { "season", new[] { "SEASON", "#FF8A3D" } } };
        UIElement RoadmapCard(DateTime nowUtc)
        {
            var rm = J.G(SeasonInfo(), "roadmap");
            var weeks = J.A(rm, "weeks").Select(w => new { w, d = SeasonDate(w, "date") }).Where(x => x.d != null).OrderBy(x => x.d.Value).ToList();
            if (weeks.Count == 0 || nowUtc > weeks.Last().d.Value.AddDays(7)) return null;
            var c = new StackPanel();
            var head = U.Wrap(); head.Children.Add(U.Section(J.S(rm, "season") + " roadmap"));
            c.Children.Add(head);
            var g = narrow ? null : U.Cols(weeks.Select(x => 1.0).ToArray());
            var stack = narrow ? new StackPanel() : null;
            for (int i = 0; i < weeks.Count; i++)
            {
                var from = weeks[i].d.Value; DateTime? to = i + 1 < weeks.Count ? weeks[i + 1].d : (DateTime?)null;
                bool now = nowUtc >= from && (to == null || nowUtc < to.Value), past = to != null && nowUtc >= to.Value;
                var col = new StackPanel();
                var dh = new Border { Padding = new Thickness(10, 6, 10, 6), CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 0, 0, 8), Background = now ? P.Yellow : P.Panel2 };
                var dr = U.Row(U.H(from.ToString("MMMM d", CultureInfo.InvariantCulture).ToUpperInvariant(), 14, now ? P.Black : P.Text));
                if (now) { var tw = U.T("  THIS WEEK", 11, P.Black, FontWeights.Bold); tw.VerticalAlignment = VerticalAlignment.Center; dr.Children.Add(tw); }
                dh.Child = dr; col.Children.Add(dh);
                foreach (var it in J.A(weeks[i].w, "items"))
                {
                    string[] kd; if (!RoadmapKinds.TryGetValue(J.S(it, "k"), out kd)) kd = new[] { "", "#8A93A6" };
                    var body = new StackPanel();
                    if (kd[0] != "") body.Children.Add(U.T(kd[0], 10.5, P.B(kd[1]), FontWeights.Bold));
                    var t = U.T(J.S(it, "t"), 12.5, P.Text); t.TextWrapping = TextWrapping.Wrap; body.Children.Add(t);
                    var rb = new Border { Child = body, BorderBrush = P.B(kd[1]), BorderThickness = new Thickness(3, 0, 0, 0), Background = P.Panel2, CornerRadius = new CornerRadius(4), Padding = new Thickness(9, 6, 9, 7), Margin = new Thickness(0, 0, 0, 6) };
                    RoadmapLink(rb, J.S(it, "k"), J.S(it, "t"));
                    col.Children.Add(rb);
                }
                col.Opacity = past ? 0.5 : 1;
                col.Margin = narrow ? new Thickness(0, 0, 0, 12) : new Thickness(0, 0, i + 1 < weeks.Count ? 10 : 0, 0);
                if (narrow) stack.Children.Add(col); else g.Children.Add(U.At(col, i));
            }
            c.Children.Add(narrow ? (UIElement)stack : g);
            var src = U.T("From Marvel Rivals' official " + J.S(rm, "season") + " roadmap. Dates are when each week starts.", 11.5, P.Dim2);
            src.Margin = new Thickness(0, 6, 0, 0); c.Children.Add(src);
            var card = U.Card(c); card.Tag = "roadmap:" + weeks.Count;
            return card;
        }

        // a roadmap line opens what it's about: a new hero or costume opens that hero (the first hero the line names), anything else
        // (mode, event, item, season) opens GUIDE > PATCH NOTES, where the official notes for that week land
        void RoadmapLink(Border rb, string kind, string text)
        {
            var named = heroes.Where(h => h.Name.Length > 2 && Regex.IsMatch(text, @"\b" + Regex.Escape(h.Name) + @"\b", RegexOptions.IgnoreCase))
                              .OrderBy(h => text.IndexOf(h.Name, StringComparison.OrdinalIgnoreCase)).FirstOrDefault();
            if ((kind == "hero" || kind == "costume") && named != null) { string id = named.Id; Link(rb, "Open " + named.Name + (kind == "costume" ? " (and their costumes on HOME > SKINS)" : ""), () => SelectHero(id)); }
            else Link(rb, "Open GUIDE > PATCH NOTES: the official notes for each week", () => Show("notes"));
        }

        // ALL SEASONS: one tile per season (name as NetEase writes it, start month, its new heroes), newest first.
        UIElement SeasonsCard(object cur, object next)
        {
            var list = J.A(SeasonInfo(), "seasons").ToList();
            if (list.Count == 0) return null;
            string curBase = System.Text.RegularExpressions.Regex.Replace(J.S(cur, "name"), @"\.5$", "");
            string nextName = next != null && J.S(next, "start_confirmed") == "True" ? J.S(next, "name") : "";
            var c = new StackPanel();
            c.Children.Add(U.Section("All seasons"));
            var w = U.Wrap();
            foreach (var e in Enumerable.Reverse(list))
            {
                string nm = J.S(e, "name");
                bool isNow = nm == curBase, isNext = nm == nextName && nm != curBase;
                var start = SeasonDate(e, "start");
                if (!isNext && start.HasValue && start.Value > DateTime.UtcNow.AddDays(1) && nm != curBase) continue;   // not out yet and not announced as next
                var t = new StackPanel();
                var top = U.Row(U.T(nm.ToUpperInvariant(), 11.5, isNow ? (Brush)P.Hot : isNext ? P.Yellow : P.Dim, FontWeights.Bold),
                    U.T(start.HasValue ? "   " + start.Value.ToString("MMM yyyy", CultureInfo.InvariantCulture) : "", 11.5, P.Dim2));
                if (isNow || isNext)
                {
                    var pill = U.Slant(U.H(isNow ? "NOW" : "NEXT", 11, P.Black), isNow ? (Brush)P.Hot : P.Yellow, new Thickness(7, 0, 7, 0), -14);
                    pill.Margin = new Thickness(8, 0, 0, 0); top.Children.Add(pill);
                }
                t.Children.Add(top);
                var ttl = U.H(J.S(e, "title"), 19, P.Text); ttl.TextTrimming = TextTrimming.CharacterEllipsis; ttl.Margin = new Thickness(0, 2, 0, 6); t.Children.Add(ttl);
                var hr = U.Wrap();
                Action<object, bool> addHeroes = (arr, half) =>
                {
                    foreach (var o in (arr as IEnumerable ?? new object[0]))
                    {
                        string hn = Convert.ToString(o);
                        var hh = heroes.FirstOrDefault(x => x.Name.Equals(hn, StringComparison.OrdinalIgnoreCase));
                        FrameworkElement chip;
                        if (hh != null) { chip = U.Avatar(hh, 30); string id = hh.Id; U.Click(chip, () => SelectHero(id)); chip.Cursor = Cursors.Hand; }
                        else chip = U.T(hn, 12, P.Dim);
                        chip.ToolTip = hn + (half ? " (the .5 half-season)" : "");
                        chip.Margin = new Thickness(0, 0, 5, 0); chip.VerticalAlignment = VerticalAlignment.Center;
                        if (half && hr.Children.Count > 0 && !(hr.Children[hr.Children.Count - 1] is TextBlock && ((TextBlock)hr.Children[hr.Children.Count - 1]).Text == "½")) { var hl = U.T("½", 12, P.Dim2, FontWeights.Bold); hl.VerticalAlignment = VerticalAlignment.Center; hl.Margin = new Thickness(4, 0, 6, 0); hl.ToolTip = "Added in the .5 half-season"; hr.Children.Add(hl); }
                        hr.Children.Add(chip);
                    }
                };
                addHeroes(J.G(e, "heroes"), false); addHeroes(J.G(e, "half_heroes"), true);
                t.Children.Add(hr);
                var tile = new Border { Child = t, Width = 232, Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 0, 10, 10), CornerRadius = new CornerRadius(10),
                    Background = isNow ? P.B("#FF4D5E", 0.10) : P.Panel2, BorderBrush = isNow ? (Brush)P.Hot : isNext ? P.Yellow : P.B("#FFFFFF", 0.06), BorderThickness = new Thickness(isNow || isNext ? 1.5 : 1) };
                w.Children.Add(tile);
            }
            c.Children.Add(w);
            c.Children.Add(InfoLine("Source: " + J.S(SeasonInfo(), "seasons_source"), "ⓘ where these come from", new Thickness(0, 2, 0, 0)));
            return U.Card(c);
        }

        // Quick actions under the banner: icon, name and one line on what it's for; the whole tile is the button.
        UIElement JumpStrip()
        {
            var items = new[] {
                new[] { "⚔", "COUNTER PICK", "What to swap to", "counter", "#FF4D5E" },
                new[] { "🛡", "WHO COUNTERS ME", "What beats your hero", "threats", "#FF7A1A" },
                new[] { "📈", "TIER & META", "Best picks right now", "meta", "#FFD23F" },
                new[] { "🎯", "MATCH", "Read your last game", "match", "#3DDC97" },
                new[] { "🦸", "ALL HEROES", "Kits, combos, tips", "heroes", "#A855F7" } };
            var g = new UniformGrid { Columns = narrow ? 3 : items.Length, Margin = new Thickness(7, 0, 7, 0) };
            foreach (var it in items)
            {
                string pg = it[3];
                var ic = new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(10), Background = P.B(it[4], 0.16), Margin = new Thickness(0, 0, 12, 0),
                    Child = new TextBlock { Text = it[0], FontSize = 19, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Foreground = P.B(it[4]) } };
                var tx = U.Col(U.H(it[1], 15.5, P.Text), U.T(it[2], 11.5, P.Dim)); tx.VerticalAlignment = VerticalAlignment.Center;
                var row = U.Row(ic, tx);
                var b = new Border { Child = row, Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 0, 10, 10), CornerRadius = new CornerRadius(12),
                    Background = P.G(0, "#191C30", "#141627"), BorderBrush = P.B("#FFFFFF", 0.07), BorderThickness = new Thickness(1), Cursor = Cursors.Hand, ToolTip = "Open " + it[1].ToLowerInvariant() };
                b.MouseEnter += (s, e) => b.BorderBrush = P.B(it[4], 0.8); b.MouseLeave += (s, e) => b.BorderBrush = P.B("#FFFFFF", 0.07);
                b.MouseLeftButtonUp += (s, e) => { Show(pg); e.Handled = true; };
                g.Children.Add(b);
            }
            return g;
        }

        static string Cap(string s) { return string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1); }

        // Self-test steps for the 1.4.1 skin work (called from RunSelfTest). State is put back after each step.
        void SkinSelfTests(Action<string, Action> step, string L)
        {
            DateTime t0 = new DateTime(2027, 3, 1, 12, 0, 0, DateTimeKind.Utc);
            var known = new List<SkinRow> {
                new SkinRow { Hero = "Rogue", Name = "Jingle Belle", How = "store", From = t0.AddDays(-10), Until = t0.AddDays(2) },
                new SkinRow { Hero = "Spider-Man", Name = "Winter Neighbor", How = "store", From = t0.AddDays(-1), Until = t0.AddDays(20) },
                new SkinRow { Hero = "Storm", Name = "Sapphire Storm", How = "Pop & Win", From = t0.AddDays(-1) },
                new SkinRow { Hero = "Moon Knight", Name = "Moonjack Hacker", How = "store", From = t0.AddDays(-1) } };
            step(L + "skins: a RivalsData paste finds known skins by name + hero (plain text and HTML picture names), nothing else", () =>
            {
                string html = "Version:0.9\r\n<html><body><!--StartFragment--><div><img alt=\"Spider-Man\" src=\"/x.webp\"><span>Winter Neighbor</span></div>"
                    + "<div><img title=\"Storm\"><span>Sapphire&nbsp;Storm</span></div><div>Moonjack Hackers</div><!--EndFragment--></body></html>";
                var f = ParseSkinPaste("Owned costumes\nROGUE\n  Jingle Belle  \n" + SkinHtmlText(html), known);
                var names = string.Join(",", f.Select(r => r.Name).OrderBy(x => x));
                if (names != "Jingle Belle,Sapphire Storm,Winter Neighbor") throw new Exception("found " + names);
                if (ParseSkinPaste("Jingle Belle", known).Count != 0) throw new Exception("a costume name without its hero was taken");
                if (ParseSkinPaste("", known).Count != 0 || ParseSkinPaste("https://rivalsdata.com/player/123", known).Count != 0) throw new Exception("empty / link text matched");
            });
            var keepOwned = state.ContainsKey("skinsOwned") ? state["skinsOwned"] : null;
            var keepFav = state.ContainsKey("favorites") ? state["favorites"] : null;
            step(L + "skins: owned skins are hidden from COMING SOON, marked OWNED, and skipped by reminders", () =>
            {
                var sc = SeasonInfo(); object keepSk; sc.TryGetValue("skins", out keepSk);
                try
                {
                    sc["skins"] = new object[] { new Dictionary<string, object> { { "hero", "Thor" }, { "name", "Qc Owned Coat" }, { "source", "self-test" } },
                                                 new Dictionary<string, object> { { "hero", "Thor" }, { "name", "Qc Other Coat" }, { "source", "self-test" } } };
                    state["skinsOwned"] = new[] { SkinKey("Thor", "Qc Owned Coat") };
                    Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
                    all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(x => all(x)));
                    var card = SkinsCard(DateTime.UtcNow, null) as DependencyObject;
                    var tx = all(card).OfType<TextBlock>().Select(t => t.Text).ToList();
                    if (tx.Contains("Qc Owned Coat")) throw new Exception("owned coming skin still shown");
                    if (!tx.Contains("Qc Other Coat")) throw new Exception("other coming skin missing");
                    if (!tx.Any(t => t.Contains("1 coming skin you already own"))) throw new Exception("no 'already own' line");
                    var tile = SkinTile(new SkinRow { Hero = "Thor", Name = "Qc Owned Coat", How = "store", From = DateTime.UtcNow.AddDays(-1), Source = "", Link = "", Video = "" }, DateTime.UtcNow, 248, true);
                    if (!all(tile).OfType<TextBlock>().Any(t => t.Text == "✓ OWNED")) throw new Exception("owned tile has no OWNED badge");
                    skinPasteOpen = true; Show("home"); skinPasteOpen = false; Show("home");
                    // reminders: top/favourite heroes only, store skin leaving in <= 3 days, new skin in its first 3 days, owned left out
                    var heroesWanted = new HashSet<string>(new[] { "Rogue", "Spider-Man", "Moon Knight" }, StringComparer.OrdinalIgnoreCase);
                    state["skinsOwned"] = new[] { SkinKey("Moon Knight", "Moonjack Hacker") };
                    var due = DueFor(known, t0, heroesWanted);
                    string keys = string.Join(",", due.Select(kv => kv.Key.Split('|')[0] + ":" + kv.Key.Split('|')[2]));
                    if (keys != "leave:jingle belle,out:winter neighbor") throw new Exception("reminders were " + keys);
                    if (!due[0].Value.Contains("leaves the store")) throw new Exception("leave text: " + due[0].Value);
                    if (DueFor(known, t0.AddDays(5), heroesWanted).Count != 0) throw new Exception("reminders after the 3-day windows");
                    state["favorites"] = new string[0];
                    var hs = SkinReminderHeroes();
                    foreach (var e in J.A(J.G(D, "player"), "prof").Take(5)) { var h = Get(J.S(e, "id")); if (h != null && !hs.Contains(h.Name)) throw new Exception("top hero " + h.Name + " not watched"); }
                }
                finally
                {
                    if (keepSk != null) sc["skins"] = keepSk; else sc.Remove("skins");
                    if (keepOwned == null) state.Remove("skinsOwned"); else state["skinsOwned"] = keepOwned;
                    if (keepFav == null) state.Remove("favorites"); else state["favorites"] = keepFav;
                    Show("home");
                }
            });
            // 1.4.21: the store list is only as good as its source: every in-store skin needs its post and dates, and leaves at its end date
            step(L + "skins: every in-store skin has a source post and dates; nothing past its end date shows; tiles say 'In store until'", () =>
            {
                var nowU = DateTime.UtcNow; var bad = new List<string>();
                foreach (var x in J.A(D, "skins"))
                {
                    if (J.S(x, "how") != "store") continue;
                    string who = J.S(x, "hero") + " - " + J.S(x, "name");
                    var fr = SeasonDate(x, "from"); var un = SeasonDate(x, "until");
                    if (J.S(x, "source") == "" || !(J.S(x, "url").StartsWith("https://www.marvelrivals.com/") || J.S(x, "url").StartsWith("https://store.steampowered.com/news/app/2767030/"))) bad.Add(who + ": no source post");
                    if (fr == null) bad.Add(who + ": no start date");
                    if (J.S(x, "until") != "" && un == null) bad.Add(who + ": end date unreadable");
                }
                var shown = SkinRows(nowU);
                foreach (var r in shown) if (r.Until != null && r.Until.Value <= nowU) bad.Add(r.Hero + " - " + r.Name + ": shown after its end date");
                if (bad.Count > 0) throw new Exception(string.Join("; ", bad.Take(5)));
                var dd = D as Dictionary<string, object>; if (dd == null) return;
                object keep; dd.TryGetValue("skins", out keep);
                try
                {
                    Func<string, DateTime, DateTime, Dictionary<string, object>> mk = (n, f, u) => new Dictionary<string, object> { { "hero", "Thor" }, { "name", n }, { "how", "store" },
                        { "from", f.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture) }, { "until", u.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture) },
                        { "source", "self-test" }, { "url", "https://store.steampowered.com/news/app/2767030/view/1" } };
                    dd["skins"] = new object[] { mk("Qc Ended Coat", nowU.AddDays(-30), nowU.AddHours(-1)), mk("Qc Live Coat", nowU.AddDays(-3), nowU.AddDays(10)) };
                    var rows = SkinRows(nowU).Where(r => r.Hero == "Thor" && r.Name.StartsWith("Qc ")).Select(r => r.Name).ToList();
                    if (rows.Contains("Qc Ended Coat")) throw new Exception("a bundle that ended an hour ago is still listed");
                    if (!rows.Contains("Qc Live Coat")) throw new Exception("a bundle in the store now is missing");
                    Func<DependencyObject, IEnumerable<DependencyObject>> all = null;
                    all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
                    var live = SkinRows(nowU).First(r => r.Name == "Qc Live Coat");
                    var tile = SkinTile(live, nowU, 248, false);
                    string want = "In store until " + live.Until.Value.ToLocalTime().ToString("ddd MMM d", CultureInfo.InvariantCulture);
                    if (!all(tile).OfType<TextBlock>().Any(t => t.Text == want)) throw new Exception("tile does not say '" + want + "'");
                }
                finally { if (keep == null) dd.Remove("skins"); else dd["skins"] = keep; }
            });
            step(L + "skins: a Short's 9:16 picture is cut to a 16:9 band across the costume; a 16:9 picture is refused", () =>
            {
                var tall = System.Windows.Media.Imaging.BitmapSource.Create(1080, 1920, 96, 96, PixelFormats.Gray8, null, new byte[1080 * 1920], 1080);
                var band = ShortBand(tall);
                if (band == null || band.PixelWidth != 720 || Math.Abs(band.PixelHeight - 405) > 1) throw new Exception("band " + (band == null ? "null" : band.PixelWidth + "x" + band.PixelHeight));
                var wide = System.Windows.Media.Imaging.BitmapSource.Create(320, 180, 96, 96, PixelFormats.Gray8, null, new byte[320 * 180], 320);
                if (ShortBand(wide) != null) throw new Exception("a 16:9 picture was cut");
                if (ShortPic("not-an-id") != null) throw new Exception("bad video id accepted");
            });
        }
        // DueSkinReminders over a given list (the self-test's own skins) instead of SkinRows
        List<KeyValuePair<string, string>> DueFor(List<SkinRow> list, DateTime nowUtc, HashSet<string> heroNames)
        {
            skinRowsOverride = list;
            try { return DueSkinReminders(nowUtc, heroNames); } finally { skinRowsOverride = null; }
        }
        List<SkinRow> skinRowsOverride;
    }
}
