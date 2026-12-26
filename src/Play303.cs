// Timestream 3.0.3, third part: trivia for the trainer, a challenge for a friend, and the rank icons.
// A challenge is a short code. The same code gives the same ten questions on another PC with the same game data; nothing is sent anywhere.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace RivalsCompanion
{
    public partial class MainWindow
    {
        // ------------------------------------------------------------ trivia, made from the official numbers and the map list
        internal static double HpOf303(string t) { double sum = 0; foreach (Match m in Regex.Matches(t ?? "", @"\d+(?:\.\d+)?")) sum += double.Parse(m.Value, CultureInfo.InvariantCulture); return sum > 0 ? sum : double.NaN; }
        List<Fact206> Trivia303()
        {
            var l = new List<Fact206>(); Action<string, string, string, IEnumerable<string>, string> add = (id, ask, ans, wrong, why) => { var w = wrong.Where(x => x != ans).Distinct().Take(3).ToArray(); if (w.Length == 3) l.Add(new Fact206 { Id = "trivia|" + id, Kind = "Trivia", Hero = "", Unit = "", Ask = ask, Answer = ans, Wrong = w, Why = why }); };
            var hs = heroes.Where(h => h.Role != "" && h.Id != "1057").OrderBy(h => h.Id, StringComparer.Ordinal).ToList(); int n = hs.Count; if (n < 12) return l; var hp = hs.ToDictionary(h => h.Id, h => HpOf303(J.S(J.G(h.Raw, "off"), "hp")));
            for (int i = 0; i < n; i++)
            {
                var h = hs[i]; Func<Func<Hero, bool>, List<Hero>> others = ok => Enumerable.Range(1, n - 1).Select(k => hs[(i + k * 7) % n]).Where(x => x.Id != h.Id && ok(x)).Distinct().ToList();
                add(h.Id + "|role", "Which of these heroes is a " + h.Role + "?", h.Name, others(x => x.Role != h.Role).Select(x => x.Name), ""); double v = hp[h.Id]; if (double.IsNaN(v)) continue;
                var less = others(x => hp[x.Id] < v).Take(3).ToList(); add(h.Id + "|most", "Who has the most health?", h.Name, less.Select(x => x.Name), h.Name + " " + v.ToString("0", CultureInfo.InvariantCulture) + (less.Count == 3 ? ", " + string.Join(", ", less.Select(x => x.Name + " " + hp[x.Id].ToString("0", CultureInfo.InvariantCulture))) : ""));
                add(h.Id + "|hp", "How much health does " + h.Name + " have, shields included?", v.ToString("0", CultureInfo.InvariantCulture), hp.Values.Where(x => !double.IsNaN(x) && x != v).Distinct().OrderBy(x => Math.Abs(x - v)).ThenBy(x => x).Take(3).Select(x => x.ToString("0", CultureInfo.InvariantCulture)), "");
                if (h.Sub != "") add(h.Id + "|sub", "What kind of " + h.Role + " is " + h.Name + "?", h.Sub, hs.Where(x => x.Role == h.Role).Select(x => x.Sub).Concat(hs.Select(x => x.Sub)).Where(x => x != ""), "");
            }
            var maps = J.A(D, "maps").Where(m => J.S(m, "n") != "" && J.S(m, "mode") != "").OrderBy(m => J.S(m, "id"), StringComparer.Ordinal).ToList(); foreach (var m in maps) add(J.S(m, "id") + "|map", "Which of these maps is " + J.S(m, "mode") + "?", J.S(m, "n"), maps.Where(x => J.S(x, "mode") != J.S(m, "mode")).OrderBy(x => string.CompareOrdinal(J.S(x, "id"), J.S(m, "id")) > 0 ? 0 : 1).Select(x => J.S(x, "n")), ""); return l;
        }

        // ------------------------------------------------------------ challenge a friend
        internal const int Ask303 = 10; const string Abc303 = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";
        static uint Mix303(uint h, string t) { foreach (char c in t) { h ^= c; h *= 16777619; } return h; }
        internal static string Num303(uint v, int len) { var c = new char[len]; for (int i = len - 1; i >= 0; i--) { c[i] = Abc303[(int)(v % 32)]; v /= 32; } return new string(c); }
        // which questions two PCs share: changes when a patch changes an answer
        uint FactMark303(List<Fact206> l) { uint h = 2166136261; foreach (var f in l) h = Mix303(Mix303(h, f.Id), f.Answer); return h; }
        List<Fact206> Sorted303() { return Facts206().OrderBy(f => f.Id, StringComparer.Ordinal).ToList(); }
        internal string NewCode303(uint seed) { return "TS" + Num303(seed % (1u << 20), 4) + Num303(FactMark303(Sorted303()) % (1u << 15), 3); }
        // the ten questions of a code, each with its four answers in order. why = what's wrong with the code
        internal List<KeyValuePair<Fact206, string[]>> Questions303(string code, out string why)
        {
            why = ""; string c = Regex.Replace((code ?? "").ToUpperInvariant(), "[^A-Z0-9]", ""); if (c.Length != 9 || !c.StartsWith("TS") || c.Skip(2).Any(x => Abc303.IndexOf(x) < 0)) { why = "That isn't a challenge code. It looks like TS4K7M2QX."; return null; }
            var all = Sorted303(); if (all.Count < 60) { why = "Needs the hero pages: press Update at the top once."; return null; } if (Num303(FactMark303(all) % (1u << 15), 3) != c.Substring(6)) { why = "Your friend has other game data than you. Both press Update, then make a new code."; return null; }
            uint s = Mix303(2166136261, c.Substring(2, 4)); Func<int, int> roll = max => { s ^= s << 13; s ^= s >> 17; s ^= s << 5; return (int)(s % (uint)max); }; if (s == 0) s = 1; var kinds = all.Select(f => f.Kind).Distinct().OrderBy(k => k, StringComparer.Ordinal).ToList(); var used = new HashSet<string>(); var o = new List<KeyValuePair<Fact206, string[]>>();
            for (int i = 0; o.Count < Ask303 && i < 500; i++)
            {
                string kind = kinds[roll(kinds.Count)]; var l = all.Where(f => f.Kind == kind).ToList(); var q = l[roll(l.Count)]; if (!used.Add(q.Id)) continue; List<string> wrong;
                if (q.Wrong != null) wrong = q.Wrong.ToList(); else if (kind == "Whose" || kind == "Pair") { var names = heroes.Select(h => h.Name).Where(n => n != q.Answer && !q.Ask.Contains(n)).OrderBy(n => n, StringComparer.Ordinal).ToList(); wrong = new List<string>(); while (wrong.Count < 3) { string n = names[roll(names.Count)]; if (!wrong.Contains(n)) wrong.Add(n); } }
                else wrong = all.Where(x => x.Kind == kind && x.Unit == q.Unit && x.V != q.V).Select(x => x.V).Distinct().OrderBy(v => Math.Abs(v - q.V)).ThenBy(v => v).Take(3).Select(v => FactText206(v, q.Unit)).ToList();
                var a = wrong.Concat(new[] { q.Answer }).Distinct().ToList(); if (a.Count != 4) continue; for (int k = 3; k > 0; k--) { int j = roll(k + 1); string t = a[k]; a[k] = a[j]; a[j] = t; } o.Add(new KeyValuePair<Fact206, string[]>(q, a.ToArray()));
            }
            if (o.Count < Ask303) { why = "Not enough questions."; return null; } return o;
        }
        string duelCode303 = ""; int duelAt303, duelRight303; string duelMarks303 = "";
        FrameworkElement ChallengeCard303()
        {
            var host = new StackPanel { Tag = "guide:challenge303" }; Action draw = null; string say = ""; Action<string> begin = c => { string why; if (Questions303(c, out why) == null) { say = why; draw(); return; } duelCode303 = Regex.Replace(c.ToUpperInvariant(), "[^A-Z0-9]", ""); duelAt303 = duelRight303 = 0; duelMarks303 = say = ""; draw(); };
            draw = () =>
            {
                host.Children.Clear(); host.Children.Add(U.Section("Challenge a friend")); string why = ""; var l = duelCode303 == "" ? null : Questions303(duelCode303, out why); if (l == null && duelCode303 != "") { say = why; duelCode303 = ""; }
                if (l == null)
                {
                    host.Children.Add(Line206("You both get the same ten questions. Send your friend the code and compare scores. Nothing goes online.", 12.5, P.Dim)); var r = U.Wrap(); r.Margin = new Thickness(0, 8, 0, 0); var nb = U.Button("New challenge", () => begin(NewCode303((uint)Guid.NewGuid().GetHashCode())), true); nb.Tag = "duel:new"; r.Children.Add(nb);
                    var tb = new TextBox { Background = P.Panel2, Foreground = P.Text, CaretBrush = P.Text, BorderBrush = P.Line, Padding = new Thickness(6, 4, 6, 4), Width = 130, MaxLength = 16, FontSize = 14, Tag = "duel:code", VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 8, 0), ToolTip = "The code your friend sent you" }; r.Children.Add(tb); var pb = U.Button("Play this code", () => begin(tb.Text)); pb.Tag = "duel:play"; r.Children.Add(pb); host.Children.Add(r); if (say != "") host.Children.Add(Line206(say, 12.5, P.Orange, 6)); return;
                }
                if (duelAt303 >= l.Count)
                {
                    string text = "Timestream challenge " + duelCode303 + ": I got " + duelRight303 + " of " + l.Count + "  " + duelMarks303 + "\nPlay it in Timestream: Guide > Challenge a friend."; host.Children.Add(U.T(duelRight303 + " of " + l.Count + " right", 26, P.Yellow, FontWeights.Bold)); host.Children.Add(Line206("Code " + duelCode303 + "   " + duelMarks303, 14, P.Text, 4)); var r = U.Wrap(); r.Margin = new Thickness(0, 8, 0, 0); var note = Line206("", 12.5, P.Dim, 6);
                    var cp = U.Button("Copy for your friend", () => { if (SelfTest) return; try { Clipboard.SetText(text); note.Text = "Copied. Paste it in a chat."; } catch (Exception ex) { note.Text = "Couldn't copy: " + ex.Message; } }, true); cp.Tag = "duel:copy"; r.Children.Add(cp); var ag = U.Button("Done", () => { duelCode303 = ""; draw(); }); ag.Tag = "duel:done"; r.Children.Add(ag); host.Children.Add(r); host.Children.Add(note); return;
                }
                var q = l[duelAt303]; host.Children.Add(Line206("Question " + (duelAt303 + 1) + " of " + l.Count + " · " + duelRight303 + " right", 12.5, P.Dim)); var t = Line206(q.Key.Ask, 15, P.Text, 4); t.FontWeight = FontWeights.SemiBold; t.Tag = "duel:q"; host.Children.Add(t); var row = U.Wrap(); row.Margin = new Thickness(0, 8, 0, 0); var res = Line206("", 12.5, P.Dim, 6); bool answered = false; var nx = U.Button(duelAt303 + 1 == l.Count ? "See your score" : "Next", () => { duelAt303++; draw(); }, true); nx.Tag = "duel:next"; nx.Visibility = Visibility.Collapsed; nx.HorizontalAlignment = HorizontalAlignment.Left; nx.Margin = new Thickness(0, 8, 0, 0);
                for (int i = 0; i < 4; i++) { string a = q.Value[i]; var b = U.Button(a, () => { if (answered) return; answered = true; bool ok = a == q.Key.Answer; if (ok) duelRight303++; duelMarks303 += ok ? "✔" : "✕"; res.Text = (ok ? "Right: " : "No, it's ") + q.Key.Answer + (q.Key.Why == "" ? "" : ".  " + q.Key.Why); res.Foreground = ok ? (Brush)P.Green : P.Orange; nx.Visibility = Visibility.Visible; }); b.Tag = "duel:a" + i; row.Children.Add(b); } host.Children.Add(row); host.Children.Add(res); host.Children.Add(nx);
            }; draw(); return U.Card(host);
        }

        // ------------------------------------------------------------ rank icons: Marvel Rivals' own, one per tier, built into the exe (src\rank\1.png Bronze ... 9.png One Above All).
        // They need no download. The drawn shield below stands in if one can't be read.
        static readonly Dictionary<int, System.Windows.Media.Imaging.BitmapImage> rankBmp303 = new Dictionary<int, System.Windows.Media.Imaging.BitmapImage>();
        internal static System.Windows.Media.Imaging.BitmapImage RankBmp303(int tier)
        {
            System.Windows.Media.Imaging.BitmapImage b; if (rankBmp303.TryGetValue(tier, out b)) return b;
            try
            {
                using (var st = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("rank" + tier + ".png"))
                    if (st != null) { b = new System.Windows.Media.Imaging.BitmapImage(); b.BeginInit(); b.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; b.StreamSource = st; b.EndInit(); b.Freeze(); }
            }
            catch { b = null; }
            rankBmp303[tier] = b; return b;
        }
        internal static FrameworkElement RankIcon303(int level, double size)
        {
            var bmp = RankBmp303(level >= TopLevel ? 9 : Math.Max(1, Math.Min(8, (level - 1) / 3 + 1))); if (bmp == null) return Shield303(level, size);
            var im = new Image { Source = bmp, Width = size, Height = size, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center, Tag = "rankicon303" }; RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality); return im;
        }

        // ------------------------------------------------------------ the stand-in, drawn here: a shield in the rank's colour, one chevron per division (III = 1, I = 3)
        static readonly string[][] CrestCol303 = { new[] { "#B07A4F", "#5E3B22" }, new[] { "#C3CAD4", "#5F6875" }, new[] { "#F2C14E", "#8A5F12" }, new[] { "#66D0D6", "#1F6B78" }, new[] { "#6FA8FF", "#23479A" }, new[] { "#C58BFF", "#5B2A9A" }, new[] { "#FF9F5A", "#9A3E16" }, new[] { "#FF6B8A", "#8A1737" }, new[] { "#FFF0C2", "#B3202E" } };
        internal static FrameworkElement Shield303(int level, double size)
        {
            bool top = level >= TopLevel; int tier = top ? 8 : Math.Max(0, Math.Min(7, (level - 1) / 3)), marks = top || tier == 7 ? 0 : (level - 1) % 3 + 1; var c = new Canvas { Width = 88, Height = 88, Tag = "crest303" }; Func<string, Brush> b = h => P.B(h, 1);
            c.Children.Add(new Path { Data = Geometry.Parse("M44,4 L78,16 L78,44 C78,64 62,77 44,85 C26,77 10,64 10,44 L10,16 Z"), Fill = P.G(90, CrestCol303[tier][0], CrestCol303[tier][1]), Stroke = P.B("#FFFFFF", 0.35), StrokeThickness = 2 }); c.Children.Add(new Path { Data = Geometry.Parse("M44,13 L70,22 L70,44 C70,59 58,69 44,76 C30,69 18,59 18,44 L18,22 Z"), Fill = P.B("#0B0C0F", 0.55) });
            if (marks == 0) c.Children.Add(new Path { Data = Geometry.Parse(top ? "M44,22 L50,37 L66,38 L54,48 L58,64 L44,55 L30,64 L34,48 L22,38 L38,37 Z" : "M44,24 L58,44 L44,66 L30,44 Z"), Fill = b(CrestCol303[tier][0]) });
            for (int i = 0; i < marks; i++) { double y = 44 + (marks - 1) * 7 - i * 14; c.Children.Add(new Polyline { Points = new PointCollection { new Point(29, y + 8), new Point(44, y - 4), new Point(59, y + 8) }, Stroke = b(CrestCol303[tier][0]), StrokeThickness = 6, StrokeLineJoin = PenLineJoin.Miter }); }
            return new Viewbox { Width = size, Height = size, Child = c, HorizontalAlignment = HorizontalAlignment.Center };
        }

        void Play303SelfTests(Action<string, Action> step)
        {
            Action<string, object, object> eq = (n, a, b) => { if (Convert.ToString(a, CultureInfo.InvariantCulture) != Convert.ToString(b, CultureInfo.InvariantCulture)) throw new Exception(n + ": " + a + ", expected " + b); }; Func<DependencyObject, IEnumerable<DependencyObject>> all = null; all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
            step("3.0.3 trainer trivia: four different answers, one of them right, and it's true", () =>
            {
                eq("health", HpOf303("400+300 Regenerative Shield"), 700); eq("none", double.IsNaN(HpOf303("")), true); var l = Trivia303(); if (heroes.Count > 40 && l.Count < 100) throw new Exception("only " + l.Count + " questions"); foreach (var f in l) if (f.Wrong.Concat(new[] { f.Answer }).Distinct().Count() != 4) throw new Exception("not four answers: " + f.Ask);
                foreach (var f in l.Where(x => x.Id.EndsWith("|most"))) { Func<string, double> hp = n => HpOf303(J.S(J.G(heroes.First(h => h.Name == n).Raw, "off"), "hp")); if (f.Wrong.Any(w => hp(w) >= hp(f.Answer))) throw new Exception("not the most: " + f.Answer); } foreach (var f in l.Where(x => x.Id.EndsWith("|role"))) { string r = heroes.First(h => h.Name == f.Answer).Role; if (f.Wrong.Any(w => heroes.First(h => h.Name == w).Role == r)) throw new Exception("two right answers: " + f.Ask); }
            });
            step("3.0.3 challenge: one code gives the same ten questions every time, a wrong code says why, a whole round can be played", () =>
            {
                string why; if (Sorted303().Count < 60) return; string c = NewCode303(12345); var a = Questions303(c, out why); if (a == null) throw new Exception(why); facts206 = null; var b = Questions303(c.ToLowerInvariant().Insert(4, "-"), out why); Func<List<KeyValuePair<Fact206, string[]>>, string> txt = l => string.Join("|", l.Select(q => q.Key.Id + string.Join(",", q.Value))); eq("same", txt(a), txt(b)); eq("ten", a.Select(q => q.Key.Id).Distinct().Count(), 10); foreach (var q in a) if (q.Value.Distinct().Count() != 4 || !q.Value.Contains(q.Key.Answer)) throw new Exception(q.Key.Ask); if (txt(Questions303(NewCode303(999), out why)) == txt(a)) throw new Exception("two codes, one quiz");
                eq("bad", Questions303("hello", out why) == null && why.StartsWith("That isn't"), true); string other = c.Substring(0, 6) + (c.Substring(6) == "222" ? "333" : "222"); eq("other data", Questions303(other, out why) == null && why.Contains("Both press Update"), true);
                string kc = duelCode303; int ka = duelAt303, kr = duelRight303; string km = duelMarks303; try { for (int i = 0; i <= 10; i++) { duelCode303 = c; duelAt303 = i; var e = ChallengeCard303(); if (i == 10 ? !all(e).OfType<FrameworkElement>().Any(x => Equals(x.Tag, "duel:copy")) : !all(e).OfType<TextBlock>().Any(x => x.Text == a[i].Key.Ask)) throw new Exception("question " + i); } } finally { duelCode303 = kc; duelAt303 = ka; duelRight303 = kr; duelMarks303 = km; }
            });
            step("3.0.3 rank icons: all nine are built into the exe, and every rank shows its own", () =>
            {
                for (int t = 1; t <= 9; t++) { var b = RankBmp303(t); if (b == null) throw new Exception("icon " + t + " is missing"); eq("width " + t, b.PixelWidth, 256); eq("height " + t, b.PixelHeight, 256); }
                for (int lv = 1; lv <= TopLevel; lv++) { var im = RankIcon303(lv, 64) as Image; eq("level " + lv, im != null && ReferenceEquals(im.Source, RankBmp303(lv >= TopLevel ? 9 : (lv - 1) / 3 + 1)), true); }
                if (!all(Crest("Gold I", 54, "")).OfType<Image>().Any(x => ReferenceEquals(x.Source, RankBmp303(3)))) throw new Exception("Gold I doesn't show the Gold icon"); if (!all(Crest("One Above All", 54, "")).OfType<Image>().Any(x => ReferenceEquals(x.Source, RankBmp303(9)))) throw new Exception("One Above All doesn't show its icon");
            });
            step("3.0.3 small points: one clock, dark dropdowns, no zeros at the end of a number", () =>
            {
                if (At12("Platinum · 2026-12-24 00:05") != "Platinum · 2026-12-24 12:05 AM" || At12("2026-12-24 21:30 (open)") != "2026-12-24 9:30 PM (open)" || At12("3:40") != "3:40" || Clk12(new DateTime(2026, 1, 1, 12, 0, 0)) != "12:00 PM") throw new Exception("clock: " + At12("Platinum · 2026-12-24 00:05"));
                if (Fmt206(78.0) != "78" || Fmt206(78.25) != "78.3" || Fmt206(1234) != "1,234") throw new Exception("numbers: " + Fmt206(78.0) + ", " + Fmt206(78.25));
                var c = new ComboBox(); c.Items.Add(new ComboBoxItem { Content = "a" }); c.SelectedIndex = 0; var w = new Window { Content = c, ShowInTaskbar = false, WindowStyle = WindowStyle.None, Left = -9000, Top = -9000, Width = 200, Height = 60, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual };
                try { w.Show(); c.ApplyTemplate(); var pop = c.Template.FindName("PART_Popup", c) as System.Windows.Controls.Primitives.Popup; if (pop == null || !(pop.Child is Border) || ((SolidColorBrush)((Border)pop.Child).Background).Color != P.Panel2.Color) throw new Exception("a dropdown in a pop-up isn't dark"); } finally { w.Close(); }
            });
            step("3.0.3 names and ranks: Eternity has no divisions, One Above All is the top 500, maps and modes have one spelling", () =>
            {
                eq("level 21", RankName(21), "Celestial I"); foreach (int lv in new[] { 22, 23, 24 }) eq("level " + lv, RankName(lv), "Eternity"); eq("level 25", RankName(25), "One Above All"); eq("old goal", RankLevel("Eternity II"), 23);
                eq("goals from Celestial I", string.Join(",", GoalsAhead(21)), "Eternity,One Above All"); eq("goals from Eternity", string.Join(",", GoalsAhead(22)), "One Above All"); eq("goals from unranked", GoalsAhead(0).Length, 23); eq("no top 500 from points", RankFromScore204(9000), "Eternity");
                eq("map", MapName("Heart Of Heaven"), "Heart of Heaven"); eq("mode", ModeName("Competitive") + "/" + ModeName("Quick Play"), "Ranked/Quick Play"); eq("picture", string.Join("/", Map2DName("spider-islands-convoy.webp")), "Spider-Islands/Convoy");
                string raw = System.IO.File.Exists(dataPath) ? System.IO.File.ReadAllText(dataPath) : ""; foreach (var bad in new[] { "Hall Of Djalia", "Heart Of Heaven" }) if (raw.Contains(bad)) throw new Exception("data.json still says " + bad);
            });
            step("3.0.3 the drawn stand-in shield: every rank, one to three marks", () => { for (int lv = 1; lv <= TopLevel; lv++) { var e = Shield303(lv, 64); e.Measure(new Size(90, 90)); e.Arrange(new Rect(0, 0, 90, 90)); eq("marks " + lv, all(e).OfType<Polyline>().Count(), lv >= 22 ? 0 : (lv - 1) % 3 + 1); } if (Crest("Gold I", 54, "") == null || Crest("nonsense", 54, "") != null) throw new Exception("crest"); });
        }
    }
}
