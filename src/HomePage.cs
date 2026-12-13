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
            }
            catch { }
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
                    var m = System.Text.RegularExpressions.Regex.Match(head, "og:title\" content=\"([^\"]{1,40})\"");
                    if (m.Success) profileName = System.Net.WebUtility.HtmlDecode(m.Groups[1].Value).Trim();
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
            try { skinPics = new JavaScriptSerializer().DeserializeObject(File.ReadAllText(System.IO.Path.Combine(root, "skin-pictures.json"))) as Dictionary<string, object>; } catch { }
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
            string name = J.S(p, "name");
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
            var bb = new Border { CornerRadius = new CornerRadius(16), Margin = new Thickness(7), Background = P.G(0, "#090C1E", "#141034", "#2A0E36"), ClipToBounds = true, Child = bg,
                BorderBrush = P.B("#FFFFFF", 0.08), BorderThickness = new Thickness(1) };
            bg.ColumnDefinitions.Add(new ColumnDefinition()); bg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); bg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Action<UIElement> layer = el => { Grid.SetColumnSpan(el, 3); bg.Children.Add(el); };
            // a soft glow behind the hero, and the season's name as a faint watermark
            layer(new Rectangle { Fill = new RadialGradientBrush(Color.FromArgb(90, 255, 77, 94), Color.FromArgb(0, 255, 77, 94)) { Center = new Point(0.9, 0.55), GradientOrigin = new Point(0.9, 0.55), RadiusX = 0.35, RadiusY = 0.9 } });
            if (heroArt != null)
            {
                var img = new Image { Source = heroArt, Height = 300, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, -6, 26, -60) };
                img.OpacityMask = new LinearGradientBrush(new GradientStopCollection { new GradientStop(Colors.Black, 0), new GradientStop(Colors.Black, 0.62), new GradientStop(Colors.Transparent, 0.92) }, 90);
                img.Effect = new DropShadowEffect { BlurRadius = 30, ShadowDepth = 0, Opacity = 0.7, Color = Color.FromRgb(255, 77, 94) };
                img.ToolTip = curHero.Name + ", new this season (art © Marvel / NetEase)";
                Grid.SetColumn(img, 2); bg.Children.Add(img);
            }
            var accent = new Rectangle { Height = 3, VerticalAlignment = VerticalAlignment.Bottom, Fill = P.G(0, "#FFD23F", "#FF4D5E", "#8E2DE2") }; layer(accent);

            var bl = new StackPanel { Margin = new Thickness(32, 26, 20, 20), VerticalAlignment = VerticalAlignment.Center };
            var tag = U.Slant(U.H(hasUid ? "WELCOME BACK" : "WELCOME", 13, P.Black), P.Hot, new Thickness(10, 2, 10, 2), -14); tag.HorizontalAlignment = HorizontalAlignment.Left; bl.Children.Add(tag);
            var title = U.H(name != "" ? name : (hasUid ? "AGENT" : AppName().ToUpperInvariant()), 54, Brushes.White);
            title.RenderTransform = new SkewTransform(-8, 0); title.Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 0, Opacity = 0.6 };
            title.TextTrimming = TextTrimming.CharacterEllipsis; title.Margin = new Thickness(0, 2, 0, 6); bl.Children.Add(title);
            string sub; FrameworkElement crest = null;
            if (!hasUid) sub = "Add your UID with the 👤 PLAYER button and this page becomes yours: rank, goal, pool and what to work on.";
            else if (p == null) sub = "Getting your profile… press UPDATE if this stays empty.";
            else
            {
                var cp = J.G(p, "comp"); string now = J.S(cp, "name") != "" ? J.S(cp, "name") : J.S(p, "rank");
                if (now != "") crest = Crest(now, 46, "");
                sub = (now != "" ? now : "Unranked this season") + (CurLevel() < TopLevel ? "  ·  goal " + GoalName() : "") + (J.S(p, "job") != "" ? "  ·  " + J.S(p, "job") : "");
            }
            var st = U.T(sub, 15.5, P.B("#FFFFFF", 0.9)); st.TextWrapping = TextWrapping.Wrap; st.VerticalAlignment = VerticalAlignment.Center;
            if (crest != null) { crest.Margin = new Thickness(-6, 0, 8, -14); var dp = new DockPanel(); DockPanel.SetDock(crest, Dock.Left); dp.Children.Add(crest); dp.Children.Add(st); bl.Children.Add(dp); }   // DockPanel so the line wraps instead of running off else bl.Children.Add(st);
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
            bg.Children.Add(clock);
            sp.Children.Add(bb);

            // HOME order (user, 2026-12-12: "remap the home list how you think it should be laid out", roadmap at the bottom):
            // what you do now first (jump-in strip, your season), then what's new (skins, this season's heroes), the season roadmap last.
            // ---- jump in: one row of big buttons straight under the banner
            sp.Children.Add(JumpStrip());

            // ---- your season (needs the UID)
            if (p != null) sp.Children.Add(YourSeasonCard(p, endKnown && left.TotalSeconds > 0 ? left : (TimeSpan?)null));
            else
            {
                var c = new StackPanel();
                c.Children.Add(U.Section("Your season"));
                c.Children.Add(U.T(hasUid ? "No profile data yet. Press UPDATE." : "Put in your Marvel Rivals UID and this shows your rank, how many wins a day your goal needs before the season ends, your best heroes and what to work on.", 14, P.Dim));
                if (!hasUid) { var b = U.Button("👤 ADD MY UID", () => ShowSetup(false), true); b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 10, 0, 0); c.Children.Add(b); }
                sp.Children.Add(U.Card(c));
            }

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
        class SkinRow { public string Hero, Name, How, Source, Link, Video, VideoTitle; public DateTime? From, Until; }
        UIElement SkinsCard(DateTime nowUtc, string heroName)
        {
            // two sources: data.json "skins" (build.py: Marvel Rivals' weekly patch notes + costume reveal videos) and season.json "skins"
            // (by hand from the season roadmap). Same hero + name: the first wins.
            var rows = new List<SkinRow>(); var seen = new HashSet<string>();
            foreach (var x in J.A(D, "skins"))
            {
                if (J.S(x, "hero") == "" || !seen.Add((J.S(x, "hero") + "|" + J.S(x, "name") + "|" + J.S(x, "video")).ToLowerInvariant())) continue;
                string v = J.S(x, "video");
                rows.Add(new SkinRow { Hero = J.S(x, "hero"), Name = J.S(x, "name"), From = SeasonDate(x, "from"), Until = SeasonDate(x, "until"), How = J.S(x, "how"), Source = J.S(x, "source"), Link = J.S(x, "url"),
                    Video = System.Text.RegularExpressions.Regex.IsMatch(v, @"^[\w-]{11}$") ? v : "", VideoTitle = J.S(x, "videoTitle") });
            }
            foreach (var x in J.A(SeasonInfo(), "skins"))
            {
                if (J.S(x, "hero") == "" || J.S(x, "source") == "" || !seen.Add((J.S(x, "hero") + "|" + J.S(x, "name") + "|").ToLowerInvariant())) continue;
                var d = J.G(x, "date_confirmed") is bool && (bool)J.G(x, "date_confirmed") ? SeasonDate(x, "date") : null;
                string v = System.Text.RegularExpressions.Regex.Match(J.S(x, "video"), @"[?&]v=([\w-]{11})").Groups[1].Value;
                rows.Add(new SkinRow { Hero = J.S(x, "hero"), Name = J.S(x, "name"), From = d, How = J.S(x, "how"), Source = J.S(x, "source"), Link = J.S(x, "video"), Video = v });
            }
            if (heroName != null) rows = rows.Where(r => r.Hero.Equals(heroName, StringComparison.OrdinalIgnoreCase)).ToList();
            rows = rows.Where(r => r.Until == null || r.Until.Value > nowUtc.AddDays(-2)).ToList();
            if (rows.Count == 0) return null;
            var coming = rows.Where(r => r.From == null || r.From.Value > nowUtc).OrderBy(r => r.From ?? DateTime.MaxValue).ThenBy(r => r.Hero).ToList();
            var now = rows.Where(r => r.From != null && r.From.Value <= nowUtc).OrderBy(r => r.Video == "" ? 1 : 0).ThenBy(r => r.Until ?? DateTime.MaxValue).ThenBy(r => r.Hero).ToList();

            double tw = heroName == null ? (narrow ? 228 : 248) : 300;
            var c = new StackPanel();
            var head = U.Wrap(); head.Children.Add(U.Section(heroName == null ? "Skins" : "Skins for " + heroName));
            c.Children.Add(head);
            Action<string, List<SkinRow>, int> section = (label, list, max) =>
            {
                if (list.Count == 0) return;
                var lh = U.Row(U.H(label, 14, P.Dim), U.T("   " + list.Count, 12.5, P.Dim2, FontWeights.SemiBold)); lh.Margin = new Thickness(2, 6, 0, 6);
                c.Children.Add(lh);
                var wrap = U.Wrap();
                foreach (var r in list.Take(max)) wrap.Children.Add(SkinTile(r, nowUtc, tw));
                c.Children.Add(wrap);
                if (list.Count > max)
                {
                    var more = U.Button("SHOW ALL " + list.Count + " ▼", () => { skinsAll = true; Show(page); }); more.HorizontalAlignment = HorizontalAlignment.Left; more.Margin = new Thickness(0, 4, 0, 0);
                    c.Children.Add(more);
                }
            };
            section("COMING SOON", coming, 99);
            section("AVAILABLE NOW", now, heroName != null || skinsAll ? 99 : 8);
            var note = U.T("From Marvel Rivals' weekly patch notes and official costume reveal videos. Click a skin to watch its showcase on their YouTube channel; right-click for the patch notes.", 11, P.Dim2);
            note.TextWrapping = TextWrapping.Wrap; note.Margin = new Thickness(2, 8, 0, 0); c.Children.Add(note);
            return U.Card(c);
        }

        // One skin as a tile: picture (reveal video thumbnail, else the hero's official card art), status badge, hero, costume, how and when.
        FrameworkElement SkinTile(SkinRow r, DateTime nowUtc, double w)
        {
            var h = heroes.FirstOrDefault(y => y.Name.Equals(r.Hero, StringComparison.OrdinalIgnoreCase));
            Func<DateTime, string> day = t => t.ToLocalTime().ToString("MMM d", CultureInfo.InvariantCulture).ToUpperInvariant();
            double ih = Math.Round(w * 9 / 16);
            var pic = new Grid { Height = ih, ClipToBounds = true };
            System.Windows.Media.Imaging.BitmapSource img = r.Video != "" ? SeasonArt(new Dictionary<string, object> { { "art", "https://i.ytimg.com/vi/" + r.Video + "/mqdefault.jpg" } }) : null;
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
                    Child = U.T("no official picture yet", 10.5, P.B("#FFFFFF", 0.85)) };
                pic.Children.Add(tagNo);
            }
            else pic.Children.Add(new Border { Background = img != null ? (Brush)new ImageBrush(img) { Stretch = Stretch.UniformToFill, AlignmentY = cutOut ? AlignmentY.Top : AlignmentY.Center } : P.Panel2 });
            // status badge
            string badge; Brush bb;
            if (r.From == null) { badge = r.How == "revealed" ? "REVEALED" : "COMING"; bb = P.Hot; }
            else if (r.From.Value > nowUtc) { badge = "COMING " + day(r.From.Value); bb = P.Yellow; }
            else { badge = "OUT NOW"; bb = P.Green; }
            var bdg = U.Slant(U.H(badge, 11.5, P.Black), bb, new Thickness(8, 2, 8, 2), -12);
            bdg.HorizontalAlignment = HorizontalAlignment.Left; bdg.VerticalAlignment = VerticalAlignment.Top; bdg.Margin = new Thickness(8, 8, 0, 0);
            pic.Children.Add(bdg);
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
                : r.Until != null ? "until " + r.Until.Value.ToLocalTime().ToString("ddd MMM d", CultureInfo.InvariantCulture) : "in the store";
            var sub = U.T((how != "" ? how + "  ·  " : "") + when, 12, P.Dim); sub.TextTrimming = TextTrimming.CharacterEllipsis; txt.Children.Add(sub);
            var tile = new Border { Width = w, Margin = new Thickness(0, 0, 12, 12), CornerRadius = new CornerRadius(10), Background = P.Panel2, BorderBrush = P.Line, BorderThickness = new Thickness(1), ClipToBounds = true };
            tile.Child = new Border { CornerRadius = new CornerRadius(10), ClipToBounds = true, Child = U.Col(pic, txt) };
            // click: the official reveal video; no video known yet: a search for this costume on Marvel Rivals' own YouTube channel.
            // Right-click: the patch notes it came from.
            string q = Uri.EscapeDataString((r.Hero + " " + (r.Name != "" ? r.Name : "") + " costume").Replace("  ", " "));
            bool postOk = post.StartsWith("https://www.youtube.com/post/", StringComparison.OrdinalIgnoreCase);
            string link = r.Video != "" ? "https://www.youtube.com/watch?v=" + r.Video : postOk ? post : "https://www.youtube.com/@MarvelRivals/search?query=" + q;
            string notes = r.Link.StartsWith("https://www.marvelrivals.com/", StringComparison.OrdinalIgnoreCase) ? r.Link : "";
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
            double ppw = J.N(cfg, "points_per_win"); if (double.IsNaN(ppw) || ppw <= 0) ppw = 30;
            double wins = Math.Ceiling(togo / ppw);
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
            string perDay = togo > 0 && left.HasValue && left.Value.TotalDays >= 1 ? "  ·  ≈ " + (wins / Math.Ceiling(left.Value.TotalDays)).ToString("0.0", CultureInfo.InvariantCulture) + " net a day" : "";
            s.Children.Add(U.T(Math.Round(score) + " points  ·  " + Math.Ceiling(togo) + " to go" + perDay, 11.5, P.B("#FFFFFF", 0.7)));
            s.Cursor = System.Windows.Input.Cursors.Hand; s.ToolTip = "Open your Ranked plan"; U.Click(s, () => Show("plan"));
            return s;
        }

        UIElement YourSeasonCard(object p, TimeSpan? left)
        {
            var c = new StackPanel();
            c.Children.Add(U.Section("Your season"));
            var tiles = new UniformGrid { Columns = narrow ? 2 : 4 };
            var cp = J.G(p, "comp"); double score = J.N(cp, "score");
            int goal = RankLevel(GoalName());
            if (!double.IsNaN(score) && goal > 0 && CurLevel() < TopLevel)
            {
                int level = (int)Math.Floor((score - 3000) / 100) + 1;
                double goalScore = 3000 + (goal - 1) * 100, togo = Math.Max(0, goalScore - score);
                double ppw = J.N(cfg, "points_per_win"); if (double.IsNaN(ppw) || ppw <= 0) ppw = 30;
                double wins = Math.Ceiling(togo / ppw);
                string perDay = "";
                if (togo > 0 && left.HasValue && left.Value.TotalDays >= 1) perDay = "≈ " + (wins / Math.Ceiling(left.Value.TotalDays)).ToString("0.0", CultureInfo.InvariantCulture) + " net wins a day until the season ends";
                tiles.Children.Add(Tile("YOU ARE", RankName(level), P.Text, Math.Round(score) + " points", double.NaN, null));
                tiles.Children.Add(Tile("TO " + GoalName().ToUpperInvariant(), togo <= 0 ? "DONE" : "≈ " + wins + " wins", togo <= 0 ? (Brush)P.Green : P.HotV, togo <= 0 ? "goal reached" : (perDay != "" ? perDay : Math.Ceiling(togo) + " points to go"), double.NaN, null));
            }
            else tiles.Children.Add(Tile("RANK", J.S(p, "rank") != "" ? J.S(p, "rank") : "Unranked", P.Text, "this season", double.NaN, null));

            var mine = J.G(D, "mine");
            var rec = J.A(p, "recent").FirstOrDefault();
            if (rec != null)
            {
                var rh = Get(J.S(rec, "h")); bool win = J.S(rec, "win") == "True";
                tiles.Children.Add(Tile("LAST GAME", win ? "WIN" : "LOSS", win ? (Brush)P.Green : P.Red, (rh != null ? rh.Name + " · " : "") + J.S(rec, "map") + (rh == null && J.N(rec, "k") == 0 && J.N(rec, "d") == 0 && J.N(rec, "a") == 0 ? "" : " · " + J.S(rec, "k") + "/" + J.S(rec, "d") + "/" + J.S(rec, "a")), double.NaN, null));
            }
            var stk = J.G(mine, "streak");
            if (stk != null && J.S(stk, "n") != "" && J.N(stk, "n") > 0)
            {
                bool w = J.S(stk, "kind") == "win" || J.S(stk, "w") == "True";
                tiles.Children.Add(Tile("STREAK", J.S(stk, "n") + (w ? " win" : " loss") + (J.N(stk, "n") == 1 ? "" : (w ? "s" : "es")), w ? (Brush)P.Green : P.Red, "in a row, all games", double.NaN, null));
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

            // the one thing to work on, from your replays
            var worst = J.A(p, "worst").FirstOrDefault();
            if (worst != null)
            {
                var wl = U.Row(U.T("WORK ON  ", 11.5, P.Dim, FontWeights.Bold), U.T(Cap(J.S(worst, "ph")), 14, P.Orange, FontWeights.SemiBold),
                    U.T("   you " + J.S(worst, "you") + " · typical " + J.S(worst, "typ") + " for " + J.S(p, "vs"), 12.5, P.Dim));
                wl.Margin = new Thickness(0, 10, 0, 0); ((TextBlock)wl.Children[0]).Width = 150; c.Children.Add(wl);
            }
            var best = J.A(p, "best").FirstOrDefault();
            if (best != null)
            {
                var bl = U.Row(U.T("YOU'RE GOOD AT  ", 11.5, P.Dim, FontWeights.Bold), U.T(Cap(J.S(best, "ph")), 14, P.Green, FontWeights.SemiBold),
                    U.T("   you " + J.S(best, "you") + " · typical " + J.S(best, "typ"), 12.5, P.Dim));
                bl.Margin = new Thickness(0, 4, 0, 0); ((TextBlock)bl.Children[0]).Width = 150; c.Children.Add(bl);
            }
            var more = U.Wrap(); more.Margin = new Thickness(0, 12, 0, 0);
            foreach (var t in new[] { new[] { "RANKED PLAN", "plan" }, new[] { "STATS", "stats" }, new[] { "MY POOL", "pool" } })
            { string pg = t[1]; var b = U.Button(t[0] + " →", () => Show(pg)); b.Margin = new Thickness(0, 0, 8, 0); more.Children.Add(b); }
            c.Children.Add(more);
            return U.Card(c);
        }

        // ALL SEASONS: one tile per season (name as NetEase writes it, start month, its new heroes), newest first.
        UIElement SeasonsCard(object cur, object next)
        {
            var list = J.A(SeasonInfo(), "seasons").ToList();
            if (list.Count == 0) return null;
            string curBase = System.Text.RegularExpressions.Regex.Replace(J.S(cur, "name"), @"\.5$", "");
            string nextName = next != null && J.S(next, "start_confirmed") == "True" ? J.S(next, "name") : "";
            var c = new StackPanel();
            c.Children.Add(U.Section("Season roadmap"));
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
    }
}
