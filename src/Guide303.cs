// Timestream - the Guide page in parts, and the Team comps part (user, 2026-12-23: "make the guide tab easier to consume, split it up").
// One part on screen at a time; every part is still built, so the search on this page covers all of them.
// Win rates are ranked, Season 11.5, looked up 2026-12-24 (rivalstracker, rivalsmeta, by rank rivalsheroes). Sources: docs/guide-update-2.md.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace RivalsCompanion
{
    public partial class MainWindow
    {
        internal static readonly string[][] GuideParts303 = {
            new[] {"start", "Start here"}, new[] {"comps", "Team comps"}, new[] {"roles", "Roles"}, new[] {"fights", "Fights"},
            new[] {"maps", "Maps & ranked"}, new[] {"words", "Words"},
            new[] {"app", "Using Timestream"}, new[] {"review", "Your matches"}, new[] {"scores", "Scores & numbers"}, new[] {"practice", "Practice"} };
        string guidePart303 = "start";      // the part on screen, until Timestream closes
        string guideAdding303 = "";         // the part being built, for the search

        void GuideAdd303(string card, string term, string text) { GuideIndex206.Add(new[] { card, term, text, guideAdding303 }); }

        FrameworkElement GuidePage()
        {
            GuideIndex206.Clear();
            Func<UIElement[], UIElement[], UIElement> cols = (l, r) =>
            {
                var gr = U.Cols(1, 1); var b = U.Col(r); b.Margin = new Thickness(narrow ? 0 : 14, 0, 0, 0);
                gr.Children.Add(U.At(U.Col(l), 0)); gr.Children.Add(U.At(b, 1)); return R(gr);
            };
            var made = new Dictionary<string, UIElement>();
            Action<string, Func<UIElement>> part = (k, f) => { guideAdding303 = k; made[k] = f(); };
            part("start", () => cols(new UIElement[] { GuideStartFold() }, new UIElement[] { GuidePartsCard303() }));
            part("comps", () => { var c = Comps303.Select(CompCard303).ToList(); return U.Col(cols(new UIElement[] { c[0], c[2] }, new UIElement[] { c[1], c[3] }), cols(new UIElement[] { GuideChooseFold303() }, new UIElement[] { GuideStylesFold303() })); });
            part("roles", () => cols(new UIElement[] { GuideTanksFold303(), GuideHealersFold303() }, new UIElement[] { GuideDuelistsFold303() }));
            part("fights", () => cols(new UIElement[] { GuideFightFold303(), GuideDiveFold303() }, new UIElement[] { GuideThreatsFold303(), GuideStopDiveFold303() }));
            part("maps", () => cols(new UIElement[] { GuideMapsFold303() }, new UIElement[] { GuideRankedFold303() }));
            part("words", () => cols(new UIElement[] { GuideWordsFold303() }, new UIElement[] { GuideSayFold303() }));
            part("app", () => cols(new UIElement[] { GuideFirstFold303(), GuideTabsCard(), GuideProblemsFold() }, new UIElement[] { GuideSafeCard(), GuideGamesFold(), GuideSettingsFold303(), GuideShareFold() }));
            part("review", () => cols(new UIElement[] { GuideMatchFold() }, new UIElement[] { GuideWatchFold303(), GuideReviewWordsFold() }));
            part("scores", () => cols(new UIElement[] { GuideScoresFold(), GuideProfFold() }, new UIElement[] { GuideNumbersFold() }));
            part("practice", () => { GuideAdd303("Practice", "Trainer", "Questions about cooldowns, damage, healing, whose ability it is, team-ups, game sense and trivia. Pick a hero, a role and easy, normal or hard."); GuideAdd303("Practice", "Challenge a friend", "You and a friend get the same ten questions from a code. Nothing goes online."); return cols(new UIElement[] { Safe("ability trainer", () => TrainerCard206()) /* 2.0.6 (Extra206.cs) */ }, new UIElement[] { Safe("challenge", () => ChallengeCard303()) /* 3.0.3 (Play303.cs) */ }); });

            var tabs = U.Wrap(); tabs.Tag = "guide:parts"; tabs.Margin = new Thickness(5, 0, 5, 6);
            var body = new StackPanel { Tag = "guide:body" }; ScrollViewer sv = null; TextBox box = null;
            Action<string> open = null; open = k =>
            {
                if (!made.ContainsKey(k)) k = "start";
                guidePart303 = k; tabs.Children.Clear(); body.Children.Clear(); body.Children.Add(made[k]);
                foreach (var p in GuideParts303) { string key = p[0]; var b = U.SubTab(p[1], key == k, () => open(key), 14); b.Tag = "guide:part:" + key; b.Margin = new Thickness(0, 0, 6, 6); tabs.Children.Add(b); }
                if (box != null && box.Text != "") box.Text = "";       // coming from a search result
                if (sv != null) sv.ScrollToTop();
            };
            open(guidePart303);
            var search = GuideSearch206(U.Col(tabs, body), open, out box);
            sv = U.Scroll(U.Col(search.Item1, search.Item2)); return sv;
        }

        internal static string GuidePartName303(string key) { var p = GuideParts303.FirstOrDefault(x => x[0] == key); return p == null ? "" : p[1]; }

        Border GuidePartsCard303()
        {
            return GuideFold("What's in this guide", "The buttons at the top show one part at a time. The search looks through all of them.", new[] {
                new[] {"Team comps", "How many tanks, duelists and strategists to play, with example teams, and how to choose."},
                new[] {"Roles", "What each kind of tank, duelist and strategist does, and which heroes are which."},
                new[] {"Fights", "Winning a fight, what really threatens you, playing dive and stopping one."},
                new[] {"Maps & ranked", "The three kinds of map, ranks, bans and party size."},
                new[] {"Words", "What people mean by peel, CC, Tenacity and the rest."},
                new[] {"Using Timestream", "First steps, every page, getting your games in, settings, updates and common problems."},
                new[] {"Your matches", "What a match page shows, watching a game again, and the words in your review."},
                new[] {"Scores & numbers", "How each score is worked out and what the numbers on the pages mean."},
                new[] {"Practice", "The trainer, and ten questions to challenge a friend with."} }, true);
        }

        // ------------------------------------------------------------ team comps: tanks - duelists - strategists
        internal class Comp303 { public string Split, Name, Rate; public string[][] Items; public string[][] Teams; }   // team = { label, six heroes in role order }
        internal static readonly Comp303[] Comps303 = {
            new Comp303 { Split = "2-2-2", Name = "The standard", Rate = "Wins about 53%", Items = new[] {
                new[] {"Why it works", "Two tanks share the front, two duelists can finish a kill, and two healers cover each other. No job is missing."},
                new[] {"Struggles with", "Nothing by design. It loses when the six play different plans."},
                new[] {"Who fits", "A main tank with an off-tank, a main healer with a flex healer, and two duelists who go for the same target."},
                new[] {"When to play it", "Always a good start. It wins the most at every rank."} },
                Teams = new[] {
                    new[] {"For a dive", "Captain America", "Venom", "Spider-Man", "Black Panther", "Luna Snow", "Mantis"},
                    new[] {"For poke", "Magneto", "Doctor Strange", "Hela", "Phoenix", "Luna Snow", "Invisible Woman"},
                    new[] {"Against divers", "Peni Parker", "The Thing", "Namor", "Winter Soldier", "Loki", "White Fox"} } },
            new Comp303 { Split = "3-1-2", Name = "Three tanks", Rate = "Wins about 42%", Items = new[] {
                new[] {"Why it works", "Lots of health, shields and CC. It takes space together, is hard to push off a point, and gives divers no easy way to your healers."},
                new[] {"Struggles with", "Little damage. Steady shooters and shield breakers wear it down in the open, and Wolverine hurts big tanks most."},
                new[] {"Who fits", "One main tank and two off-tanks, a duelist who deals damage all the time, and healers who can keep three tanks up."},
                new[] {"When to play it", "With a group that moves as one, at high rank. It wins about 52% from Celestial up, but only 37% up to Platinum."} },
                Teams = new[] { new[] {"For example", "Doctor Strange", "Hulk", "The Thing", "Hela", "Luna Snow", "Invisible Woman"} } },
            new Comp303 { Split = "2-1-3", Name = "Three healers", Rate = "Wins about 40%", Items = new[] {
                new[] {"Why it works", "Someone always has healing or a defensive ult ready. Good for long fights on a point and for holding."},
                new[] {"Struggles with", "Few kills. Burst damage beats the healing, and a dive on one healer breaks it. Using two healing ults at once wastes one."},
                new[] {"Who fits", "Two healers who keep the team up, plus a third who also deals damage, like Ultron or Adam Warlock. Your one duelist has to get kills."},
                new[] {"When to play it", "Against a lot of damage, or to hold a point. It gets better as you climb: about 39% up to Diamond, 46% from Celestial up."} },
                Teams = new[] { new[] {"For example", "Magneto", "Captain America", "The Punisher", "Luna Snow", "Cloak & Dagger", "Ultron"} } },
            new Comp303 { Split = "1-3-2", Name = "Three duelists", Rate = "Wins about 45%", Items = new[] {
                new[] {"Why it works", "The most damage. It can win a fight before the other side settles, above all when they play badly together."},
                new[] {"Struggles with", "One tank can't hold the front for long, and nobody is left to protect the healers."},
                new[] {"Who fits", "A tank who can hold alone: Magneto, Doctor Strange or Emma Frost. Not a diving tank. One duelist should stay near the healers."},
                new[] {"When to play it", "Up to Platinum, where it wins about 48%. It drops to 38% from Celestial up, so swap one duelist to tank there."} },
                Teams = new[] { new[] {"For example", "Magneto", "Hela", "Namor", "Winter Soldier", "Luna Snow", "Invisible Woman"} } } };

        UIElement CompCard303(Comp303 c)
        {
            string title = c.Split + ": " + c.Name.ToLowerInvariant();
            var sp = new StackPanel { Tag = "guide:comp:" + c.Split };
            var hd = U.Row(U.Section(title), U.T(c.Rate, 12.5, P.Dim)); ((FrameworkElement)hd.Children[1]).VerticalAlignment = VerticalAlignment.Center; ((FrameworkElement)hd.Children[1]).Margin = new Thickness(12, 1, 0, 9); sp.Children.Add(hd);
            foreach (var t in c.Teams)
            {
                var lb = U.T(t[0], 12.5, P.Dim); lb.Margin = new Thickness(0, 2, 0, 3); sp.Children.Add(lb);
                var row = U.Wrap(); row.Margin = new Thickness(0, 0, 0, 7); string role = null;
                foreach (var n in t.Skip(1))
                {
                    var h = heroes.FirstOrDefault(x => x.Name == n); if (h == null) continue;
                    var av = U.Avatar(h, 40); av.Margin = new Thickness(role != null && role != h.Role ? 12 : 0, 0, 5, 0); role = h.Role; av.ToolTip = n; av.Cursor = Cursors.Hand;
                    string id = h.Id; U.Click(av, () => { SelectHero(id); Show("heroes"); }); row.Children.Add(av);
                }
                sp.Children.Add(row);
                GuideAdd303(title, t[0], string.Join(", ", t.Skip(1)) + ".");
            }
            sp.Children.Add(GuideTerms(c.Items)); foreach (var it in c.Items) GuideAdd303(title, it[0], it[1]);
            return U.Card(sp);
        }

        Border GuideChooseFold303()
        {
            return GuideFold("Choosing a comp", "The numbers count tanks, duelists and strategists, in that order. 3-1-2 is three tanks, one duelist, two strategists.", new[] {
                new[] {"Start with 2-2-2", "Change only when you can say what's missing."},
                new[] {"You can't get kills", "Not a third healer. Go back to two duelists, or swap to one who counters them."},
                new[] {"Your healers keep dying", "First have a tank or duelist turn round. If that fails, a third tank or an anti-dive duelist."},
                new[] {"You melt before you can fight", "A third healer or a third tank, for that fight or that point."},
                new[] {"Nobody wants to tank", "Then the one tank plays close to cover and the healers, and nobody runs ahead."},
                new[] {"Swap together", "One person changing role changes the comp. Say it first."},
                new[] {"About the win rates", "Ranked, Season 11.5, more than 2 million teams, looked up in December 2026. Teams often change comp when they're already losing, which may pull the unusual ones down.", "o"},
                new[] {"Not listed", "Splits like 1-2-3, 2-3-1 or 0-4-2 win 37% or less, so we don't suggest them."} }, true);
        }

        // ------------------------------------------------------------ self-test
        void Guide303SelfTests(Action<string, Action> step)
        {
            Func<DependencyObject, IEnumerable<DependencyObject>> all = null; all = d => new[] { d }.Concat(LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => all(c)));
            Func<string, FrameworkElement> tag = t => all((DependencyObject)Content).OfType<FrameworkElement>().FirstOrDefault(x => (x.Tag as string) == t);
            Action<FrameworkElement> click = el => { el.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent, Source = el }); el.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent, Source = el }); content.UpdateLayout(); };
            Func<string, bool> shows = s => all(tag("guide:body")).OfType<TextBlock>().Any(x => x.Text == s);
            step("guide comps: real heroes, and as many of each role as the name says", () =>
            {
                foreach (var c in Comps303) foreach (var t in c.Teams)
                {
                    var hs = t.Skip(1).Select(n => heroes.FirstOrDefault(h => h.Name == n)).ToList(); if (hs.Contains(null) || hs.Distinct().Count() != 6) throw new Exception(c.Split + " / " + t[0] + ": not six different heroes");
                    string got = string.Join("-", new[] { "Vanguard", "Duelist", "Strategist" }.Select(r => hs.Count(h => h.Role == r))); if (got != c.Split) throw new Exception(c.Split + " / " + t[0] + " is " + got);
                }
            });
            step("guide parts: each button shows its part, the choice stays, a search result opens its part", () =>
            {
                string was = guidePart303;
                try
                {
                    guidePart303 = "start"; Show("guide"); content.UpdateLayout();
                    var first = new Dictionary<string, string> { { "comps", "3-1-2: three tanks" }, { "roles", "Tanks: main tank and off-tank" }, { "fights", "Winning a fight" }, { "maps", "Ranked" }, { "words", "Tenacity" }, { "app", "Find your way around" }, { "review", "Read a match page" }, { "scores", "How the scores work" }, { "practice", "Trainer" }, { "start", "New to Rivals? Start here" } };
                    foreach (var kv in first)
                    {
                        if (shows(kv.Value)) throw new Exception(kv.Value + " shows before its part is open");
                        click(tag("guide:part:" + kv.Key)); if (!shows(kv.Value)) throw new Exception(kv.Key + " doesn't show " + kv.Value);
                        if (guidePart303 != kv.Key) throw new Exception("not remembered: " + kv.Key);
                        if (!GuideIndex206.Any(x => x[3] == kv.Key)) throw new Exception("nothing to search in " + kv.Key);
                    }
                    click(tag("guide:part:comps")); Show("home"); Show("guide"); content.UpdateLayout(); if (!shows("3-1-2: three tanks")) throw new Exception("the part isn't kept");
                    if (GuideIndex206.Any(x => GuidePartName303(x[3]) == "")) throw new Exception("an entry without a part");
                    ((TextBox)tag("guide:search")).Text = "tenacity"; var hit = tag("guide:hit:words"); if (hit == null) throw new Exception("no result from Words"); click(hit);
                    if (guidePart303 != "words" || ((TextBox)tag("guide:search")).Text != "" || !shows("Tenacity") || !tag("guide:body").IsVisible) throw new Exception("the result doesn't open its part");
                }
                finally { guidePart303 = was; }
            });
        }
    }
}
