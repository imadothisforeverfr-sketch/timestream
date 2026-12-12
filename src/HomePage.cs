// Timestream - HOME: the welcome screen. Days left in the season, the season's new hero, the next one once it's
// officially announced (data\season.json, built into the exe), and your own season from your UID's public profile.
// Nothing here reads the game. 2026-12-12.
using System;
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
            bool hasUid = J.S(cfg, "player_id") != "";
            object cur, next; SeasonNow(out cur, out next, nowUtc);
            var cStart = SeasonDate(cur, "start"); var cEnd = SeasonDate(cur, "end");
            bool endKnown = cEnd.HasValue && J.S(cur, "end_confirmed") == "True";
            TimeSpan left = endKnown ? cEnd.Value - nowUtc : TimeSpan.Zero;

            // ---- banner: welcome + the season clock
            var bg = new Grid { MinHeight = 200, ClipToBounds = true };
            var bb = new Border { CornerRadius = new CornerRadius(16), Margin = new Thickness(7), Background = P.G(15, "#0B1026", "#2A1260", "#8E2DE2", "#FF4D5E"), ClipToBounds = true, Child = bg };
            bg.Children.Add(new Rectangle { Fill = P.Halftone(0.09) });
            var wm = U.H((J.S(cur, "name") != "" ? J.S(cur, "name") : "RIVALS").ToUpperInvariant(), 150, P.B("#FFFFFF", 0.035));
            wm.TextWrapping = TextWrapping.NoWrap; wm.HorizontalAlignment = HorizontalAlignment.Right; wm.Margin = new Thickness(0, -20, -30, 0); bg.Children.Add(wm);
            bg.ColumnDefinitions.Add(new ColumnDefinition()); bg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumnSpan(wm, 2); Grid.SetColumnSpan(bg.Children[0], 2);

            var bl = new StackPanel { Margin = new Thickness(30, 24, 20, 20) };
            var tag = U.Slant(U.H(hasUid ? "WELCOME BACK" : "WELCOME", 13, P.Black), P.Hot, new Thickness(10, 2, 10, 2), -14); tag.HorizontalAlignment = HorizontalAlignment.Left; bl.Children.Add(tag);
            var title = U.H(name != "" ? name : (hasUid ? "AGENT" : AppName().ToUpperInvariant()), 50, Brushes.White);
            title.RenderTransform = new SkewTransform(-8, 0); title.Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 0, Opacity = 0.6 };
            title.TextTrimming = TextTrimming.CharacterEllipsis; bl.Children.Add(title);
            string sub;
            if (!hasUid) sub = "Add your UID with the 👤 PLAYER button and this page becomes yours: rank, goal, pool and what to work on.";
            else if (p == null) sub = "Getting your profile… press UPDATE if this stays empty.";
            else
            {
                var cp = J.G(p, "comp"); string now = J.S(cp, "name") != "" ? J.S(cp, "name") : J.S(p, "rank");
                sub = (now != "" ? now : "Unranked this season") + (CurLevel() < TopLevel ? "  ·  goal " + GoalName() : "") + (J.S(p, "job") != "" ? "  ·  " + J.S(p, "job") : "");
            }
            var st = U.T(sub, 15, P.B("#FFFFFF", 0.88)); st.TextWrapping = TextWrapping.Wrap; bl.Children.Add(st);
            bg.Children.Add(bl);

            // the clock
            var clock = new StackPanel { Margin = new Thickness(20, 24, 34, 20), HorizontalAlignment = HorizontalAlignment.Right, MinWidth = 260 };
            Grid.SetColumn(clock, 1);
            clock.Children.Add(U.T((J.S(cur, "name") != "" ? J.S(cur, "name") : "This season").ToUpperInvariant(), 12, P.B("#FFFFFF", 0.75), FontWeights.Bold));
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

            // ---- heroes: this season's new hero, and the next one once announced
            var hg = U.Cols(1, 1);
            hg.Children.Add(U.At(SeasonHeroCard("NEW THIS SEASON", cur, true, nowUtc), 0));
            hg.Children.Add(U.At(SeasonHeroCard("COMING NEXT", next, false, nowUtc), 1));
            sp.Children.Add(R(hg));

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

            // ---- jump in
            var go = new StackPanel();
            go.Children.Add(U.Section("Jump in"));
            var gw = U.Wrap();
            Action<string, string> jump = (label, pg) => { var b = U.Button(label, () => Show(pg)); b.Margin = new Thickness(0, 0, 8, 8); gw.Children.Add(b); };
            jump("WHO COUNTERS ME", "threats"); jump("COUNTER PICK", "counter"); jump("TIER & META", "meta"); jump("MATCH", "match"); jump("ALL HEROES", "heroes");
            go.Children.Add(gw);
            sp.Children.Add(U.Card(go));
            return U.Scroll(sp);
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
            var row = U.Cols(-84, 1);
            if (h != null) row.Children.Add(U.At(U.Avatar(h, 72), 0));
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
                tiles.Children.Add(Tile("LAST GAME", win ? "WIN" : "LOSS", win ? (Brush)P.Green : P.Red, (rh != null ? rh.Name + " · " : "") + J.S(rec, "map") + " · " + J.S(rec, "k") + "/" + J.S(rec, "d") + "/" + J.S(rec, "a"), double.NaN, null));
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

        static string Cap(string s) { return string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1); }
    }
}
