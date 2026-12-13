// Timestream - Matchup helper: the "YOUR TEAM" half of the COUNTER PICK page.
// Everything here is typed in by the user (clicks on the hero picker). It never reads the game, a live match or any
// enemy pick from anywhere; it only combines data Timestream already has (roles, team-ups, counters, win rates).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace RivalsCompanion
{
    public partial class MainWindow
    {
        List<string> allies = new List<string>();   // your team, typed in by hand (not saved)
        bool pickAllies;                            // the hero picker currently fills YOUR team instead of the enemy team

        // Two buttons above the picker (ENEMY TEAM / MY TEAM) and, when a team is typed in, a row of small slots.
        void MatchupSlots(StackPanel top)
        {
            var row = U.Row();
            row.Margin = new Thickness(0, 10, 0, 0);
            foreach (var mine in new[] { false, true })
            {
                bool on = pickAllies == mine, mm = mine;
                string label = mine ? "MY TEAM" + (allies.Count > 0 ? "  " + allies.Count : "") : "ENEMY TEAM";
                var b = U.Slant(U.H(label, 13, on ? P.Black : P.Dim), on ? (Brush)(mine ? (Brush)P.Green : (Brush)P.Hot) : (Brush)P.Panel2, new Thickness(12, 4, 12, 4), -12);
                b.Margin = new Thickness(0, 0, 8, 0);
                b.ToolTip = mine ? "Click your own team's heroes (optional): you get team balance, team-ups and who to add" : "Click the heroes the enemy team is playing";
                U.Click(b, () => { pickAllies = mm; pickerOpen = true; Show("counter"); });
                row.Children.Add(b);
            }
            if (pickAllies && pickerOpen && allies.Count > 0) row.Children.Add(U.Button("DONE ▲", () => { pickerOpen = false; Show("counter"); }, true));
            top.Children.Add(row);
            if (allies.Count == 0) return;
            var w = U.Wrap(); w.Margin = new Thickness(0, 8, 0, 0);
            foreach (var id in allies.ToList())
            {
                var h = Get(id); if (h == null) continue;
                string hid = h.Id;
                var pill = HeroPill(h); pill.ToolTip = "Click to take " + h.Name + " off your team";
                U.Click(pill, () => { allies.Remove(hid); Show("counter"); });
                w.Children.Add(pill);
            }
            top.Children.Add(w);
        }

        void AddAlly(string id)
        {
            if (allies.Contains(id)) allies.Remove(id);
            else if (allies.Count < 6) { allies.Add(id); if (allies.Count >= 6) pickerOpen = false; }
            Show("counter");
        }

        // Role balance warnings for a team (empty list = nothing to say). Flex heroes (Deadpool) fill one missing role.
        static List<string> RoleWarnings(List<Hero> team)
        {
            var w = new List<string>();
            int n = team.Count; if (n < 3) return w;
            var rc = Logic.RoleCounts(team);
            int flex = rc[3], tank = rc[0], dps = rc[1], sup = rc[2];
            int miss = (tank == 0 ? 1 : 0) + (sup == 0 ? 1 : 0) + (dps == 0 && n >= 4 ? 1 : 0);
            if (miss > flex)
            {
                if (tank == 0) w.Add("No tank: nobody to hold space or take the first hit. Pick a Vanguard.");
                if (sup == 0) w.Add("No healer: nobody keeps the team alive. Pick a Strategist.");
                if (dps == 0 && n >= 4) w.Add("No damage dealer: you can't kill anything. Pick a Duelist.");
            }
            if (n >= 5 && sup + flex == 1 && tank + flex >= 1) w.Add("Only one healer: if they die, the team folds.");
            if (tank >= 3) w.Add(tank + " tanks: lots of health, not much damage.");
            if (dps >= 4) w.Add(dps + " damage dealers: strong, but fragile without a second healer or tank.");
            if (sup >= 4) w.Add(sup + " healers: plenty of healing, very little damage.");
            return w;
        }

        class TeamUp { public string Name, With, For; public bool Rec; public Hero Other; }

        // Team-ups from the hero data: hero "a" gets bonus ability "n" when partner "p" is on the team.
        static List<TeamUp> TeamUpsOf(Hero a, IEnumerable<Hero> all)
        {
            var l = new List<TeamUp>();
            foreach (var t in J.A(a.Raw, "team"))
            {
                string pn = J.S(t, "p");
                var other = all.FirstOrDefault(x => x.Name == pn);
                if (other == null) continue;
                l.Add(new TeamUp { Name = J.S(t, "n"), With = other.Name, For = a.Name, Rec = J.S(t, "rec") == "True", Other = other });
            }
            return l;
        }

        // Score for adding a hero to the typed-in team: fills a missing role, team-ups with the team, beats the enemy team, win rate.
        double Need(Hero c, List<Hero> team, out string role)
        {
            var rc = Logic.RoleCounts(team); role = "";
            double best = -9;
            foreach (var r in c.Roles.Distinct())
            {
                int cnt = r == "Vanguard" ? rc[0] : r == "Duelist" ? rc[1] : rc[2];
                double v = r == "Vanguard" ? (cnt == 0 ? 4 : cnt == 1 ? 1.5 : cnt >= 3 ? -3 : -0.5)
                         : r == "Strategist" ? (cnt == 0 ? 4 : cnt == 1 ? 2 : cnt >= 3 ? -3 : -0.5)
                         : (cnt == 0 ? 3 : cnt <= 2 ? 1 : cnt >= 4 ? -3 : -0.5);
                if (v > best) { best = v; role = r; }
            }
            return best;
        }

        List<KeyValuePair<Hero, string>> AddSuggestions(List<Hero> team, List<Hero> en, int max)
        {
            var res = new List<Tuple<double, Hero, string>>();
            foreach (var c in heroes)
            {
                if (team.Any(x => x.Id == c.Id)) continue;
                string role; double s = Need(c, team, out role);
                var why = new List<string>();
                if (s >= 3) why.Add("fills " + (role == "Vanguard" ? "tank" : role == "Strategist" ? "healer" : "damage"));
                else if (s >= 1.5) why.Add("2nd " + (role == "Vanguard" ? "tank" : role == "Strategist" ? "healer" : "damage"));
                // team-ups in both directions
                var ups = new List<TeamUp>();
                ups.AddRange(TeamUpsOf(c, team).Where(u => team.Contains(u.Other)));
                foreach (var m in team) ups.AddRange(TeamUpsOf(m, heroes).Where(u => u.Other.Id == c.Id));
                var uq = ups.GroupBy(u => u.Name).Select(g => g.First()).ToList();
                if (uq.Count > 0) { s += 1.2 * uq.Count + (uq.Any(u => u.Rec) ? 0.8 : 0); why.Add("team-up: " + string.Join(", ", uq.Take(2).Select(u => u.Name + " (" + u.For + " + " + u.With + ")"))); }
                if (en.Count > 0) { int hits; double sc = Logic.Score(c, en, out hits); s += sc * 0.8; if (hits > 0) why.Add((en.Any(e => !double.IsNaN(Logic.Rating(c, e))) ? "counters " : "answers ") + hits + " of " + en.Count + " enemies"); }
                else if (!double.IsNaN(c.Wr)) s += (c.Wr - 50) / 4;
                if (!double.IsNaN(c.Wr) && why.Count == 0) why.Add(Pct(c.Wr) + " win rate");
                if (pool.Contains(c.Id)) { s += 0.75; why.Add("your pool"); }
                res.Add(Tuple.Create(s, c, string.Join("  ·  ", why)));
            }
            return res.OrderByDescending(x => x.Item1).Take(max).Select(x => new KeyValuePair<Hero, string>(x.Item2, x.Item3)).ToList();
        }

        // The YOUR TEAM card: balance, team-ups, who to add. Shown above the enemy results once a team is typed in.
        void AddMyTeamCard(StackPanel into, List<Hero> en)
        {
            var team = allies.Select(Get).Where(x => x != null).ToList();
            if (team.Count == 0) return;
            var s = new StackPanel();
            s.Children.Add(U.Section("Your team", P.G(90, "#3DDC97", "#3DDC97")));
            var rc = Logic.RoleCounts(team);
            s.Children.Add(U.T(rc[0] + " tank  ·  " + rc[1] + " DPS  ·  " + rc[2] + " support" + (rc[3] > 0 ? "  ·  " + rc[3] + " flex" : "") + "  (" + team.Count + " of 6)", 15, P.Text, FontWeights.SemiBold));
            var warns = RoleWarnings(team);
            if (warns.Count == 0 && team.Count >= 3) { var ok = U.T("Balanced: no role problems.", 13, P.Green); ok.Margin = new Thickness(0, 4, 0, 0); s.Children.Add(ok); }
            foreach (var w in warns) { var t = U.T("⚠ " + w, 13.5, P.Yellow); t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 4, 0, 0); s.Children.Add(t); }

            // team-ups that are already switched on
            var active = new List<TeamUp>();
            foreach (var a in team) active.AddRange(TeamUpsOf(a, heroes).Where(u => team.Any(x => x.Id == u.Other.Id)));
            active = active.OrderByDescending(u => u.Rec).ToList();
            var cols = U.Cols(1, 1); cols.Margin = new Thickness(0, 10, 0, 0);
            var left = new StackPanel { Margin = new Thickness(0, 0, 14, 0) };
            left.Children.Add(U.H("TEAM-UPS ACTIVE", 12, P.Green));
            if (active.Count == 0) left.Children.Add(U.T("None yet.", 12.5, P.Dim));
            foreach (var u in active.Take(5)) { var t = U.T((u.Rec ? "★ " : "") + u.Name + "  ·  " + u.For + " + " + u.With, 13, u.Rec ? P.Yellow : P.Text); t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 2, 0, 0); left.Children.Add(t); }
            cols.Children.Add(U.At(left, 0));

            var right = new StackPanel();
            if (team.Count < 6)
            {
                right.Children.Add(U.H("ADD NEXT", 12, P.HotV));
                foreach (var kv in AddSuggestions(team, en, 5))
                {
                    var c = kv.Key;
                    var nm = U.Row(U.Avatar(c, 30), U.Col(U.T(c.Name, 14, P.Text, FontWeights.SemiBold), U.T(kv.Value, 11.5, P.Dim)));
                    ((FrameworkElement)nm.Children[1]).Margin = new Thickness(8, 0, 0, 0);
                    var rowb = new Border { Child = nm, Padding = new Thickness(4, 3, 4, 3), Margin = new Thickness(0, 2, 0, 2), CornerRadius = new CornerRadius(8), Background = P.B("#1E2135", 0.6), ToolTip = "Click to add " + c.Name + " to your team" };
                    string cid = c.Id;
                    U.Click(rowb, () => { allies.Add(cid); Show("counter"); });
                    right.Children.Add(rowb);
                }
            }
            cols.Children.Add(U.At(right, 1));
            s.Children.Add(R(cols));
            into.Children.Add(U.Card(s));
        }
    }
}
