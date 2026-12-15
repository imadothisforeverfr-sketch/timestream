// Timestream - text and small helpers for the GUIDE tab (what each tab does, safety box, glossary, common problems).
// Honesty rule: a term the sources do not define is marked "our reading" (our best guess at what it means), never
// presented as an official definition. Keep it short, plain and friendly.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace RivalsCompanion
{
    public partial class MainWindow
    {
        bool guideOpenAll;   // --shots draws the open version too

        // item = { term, text } or { term, text, "o" } (the "o" adds a small "our reading" tag)
        UIElement GuideTerms(string[][] items)
        {
            var c = new StackPanel();
            foreach (var it in items)
            {
                var r = new StackPanel { Margin = new Thickness(0, 6, 0, 2) };
                var head = new StackPanel { Orientation = Orientation.Horizontal };
                head.Children.Add(U.T(it[0], 14.5, P.Yellow, FontWeights.SemiBold));
                if (it.Length > 2 && it[2] == "o")
                {
                    var tag = U.T("our reading", 11, P.Orange, FontWeights.SemiBold); tag.Margin = new Thickness(8, 3, 0, 0); tag.FontStyle = FontStyles.Italic;
                    head.Children.Add(tag);
                }
                r.Children.Add(head);
                var x = U.T(it[1], 13, P.Text); x.TextWrapping = TextWrapping.Wrap; x.Margin = new Thickness(0, 1, 0, 0); r.Children.Add(x);
                c.Children.Add(r);
            }
            return c;
        }

        // a card whose body opens and closes when you click its title
        Border GuideFold(string title, string note, string[][] items, bool open)
        {
            var sp = new StackPanel();
            var body = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
            if (note != "") { var n = U.T(note, 12.5, P.Dim); n.TextWrapping = TextWrapping.Wrap; n.Margin = new Thickness(0, 0, 0, 2); body.Children.Add(n); }
            body.Children.Add(GuideTerms(items));
            bool isOpen = open || guideOpenAll;
            var arrow = U.T(isOpen ? "▾" : "▸", 16, P.Dim, FontWeights.Bold); arrow.Margin = new Thickness(0, 0, 8, 0); arrow.VerticalAlignment = VerticalAlignment.Center;
            var hd = new StackPanel { Orientation = Orientation.Horizontal, Background = Brushes.Transparent, Cursor = Cursors.Hand };
            hd.Children.Add(arrow); hd.Children.Add(U.Section(title));
            body.Visibility = isOpen ? Visibility.Visible : Visibility.Collapsed;
            hd.MouseLeftButtonUp += (s, e) => { bool v = body.Visibility != Visibility.Visible; body.Visibility = v ? Visibility.Visible : Visibility.Collapsed; arrow.Text = v ? "▾" : "▸"; };
            sp.Children.Add(hd); sp.Children.Add(body);
            return U.Card(sp);
        }

        Border GuideSafeCard()
        {
            var c = new StackPanel(); c.Children.Add(U.Section("Is this OK for my account?", P.Green));
            c.Children.Add(GuideTerms(new[] {
                new[] {"What Timestream does", "It opens public web pages (rivalsvision.com, rivalstracker.com, marvelrivals.com, plus the official season trailer's picture from YouTube) the way a browser would, and shows them in its own window. It never uses RivalsVision's private /api/. Your UID is only used to open your public profile page."},
                new[] {"The optional screen reader", "The MATCH tab can look at a picture of your screen, with Windows' own text reader, to copy the end-of-match scoreboard. It only looks at pixels. The picture stays in memory and is thrown away."},
                new[] {"What it never does", "It does not touch Marvel Rivals' memory or process: nothing injected or hooked, and no game files read or changed. It draws nothing inside the game and never shows anything the game hides (like enemy picks). LIVE MATCH only reads your own public RivalsVision profile and public match pages, the same pages anyone can open in a browser. Heroes you type into Counter Pick are only what you click."},
                new[] {"The honest part", "Timestream is a fan-made, unofficial tool. It is not made, checked or approved by NetEase or Marvel, so we can't speak for them or promise what they will decide. We built it to stay well outside the game."} }));
            var b = U.Card(c); b.BorderBrush = P.B("#3DDC97", 0.55); return b;
        }

        Border GuideTabsCard()
        {
            return GuideFold("What each tab does", "Keys 1 to 9 jump between tabs. Typing anywhere searches heroes.", new[] {
                new[] {"HOME", "Where Timestream opens: days left in the season, the season's new hero and the next one once it's officially announced. With your UID it's your page: your rank, the wins your goal needs before the season ends, your last game, your top heroes and the one thing to work on. At the bottom: ALL SEASONS, every season's name and the heroes it added, with WATCH THE TRAILER for the next one."},
                new[] {"HEROES", "One page per hero: combos, abilities, ult, what stops them, team-ups and what to call out. \"Learn advanced tech\" also has Twitch buttons for players who are great on that hero. Only channels we could confirm are listed, so it grows slowly."},
                new[] {"COUNTERS · WHO COUNTERS ME", "COUNTERS has two pages, picked with the switch at the top. Pick the hero you play. It lists the enemy heroes that cause you trouble and why."},
                new[] {"COUNTERS · COUNTER PICK", "ENEMY TEAM: click the hero you want to beat and the picks show at once. Press + to add more of their team (up to 6) and everything updates. QUICK LOOK under the enemies gives the top 3 picks, your best pool hero and the one thing to watch; FULL BREAKDOWN and CALL OUTS jump down to the details. MY TEAM: click your own team (typed by hand, nothing is read from the game) to see what it is missing, which team-ups you already have and who to add next."},
                new[] {"TIER & META", "RivalsVision's tier list, plus win, pick and ban rates by rank from rivalstracker.com."},
                new[] {"MY POOL", "The heroes you play most, with advice on what to play. Needs your UID."},
                new[] {"STATS · PROFICIENCY", "STATS has two pages too (STATS and PROFICIENCY). Your in-game hero levels, from your public profile. If they are out of date, set a level by hand, or use \"Paste from RivalsData\": 1) press OPEN MY RIVALSDATA (it opens in your web browser), 2) click the word Proficiency on that page, 3) click once on an empty part of the page, 4) hold Ctrl and press A (the page turns blue), 5) hold Ctrl and press C (copies it), 6) come back to Timestream: the levels show up by themselves, then press APPLY. If nothing shows, click in the box and hold Ctrl and press V to paste. Pasting the link alone doesn't work: RivalsData doesn't allow apps to read its pages, so it needs your copy. For 10 minutes Timestream watches for that copy; anything else you copy is ignored and not kept. You see every change before you press APPLY. Timestream never downloads or reads RivalsData itself: your browser shows the page and you copy it."},
                new[] {"STATS · YOUR STATS", "Your numbers on one hero, your saved games, and a proficiency goal: how long to the next level."},
                new[] {"RANKED PLAN", "Your road to a rank goal, with rank crests, a score graph, and a checklist built from your own replays' numbers. Crests are small pictures fetched on UPDATE; if one is missing you just see the rank name."},
                new[] {"SENS", "Mouse sensitivity sheet, from your own sens list."},
                new[] {"MATCH: LIVE MATCH", "Top of the MATCH tab. Shows whether you're in a match (from your public RivalsVision profile, checked every 2 minutes while the tab is open), your last 10 matches with their replay codes (COPY, ☆ SAVE to keep a code), and ▸ SCOREBOARD for both teams' heroes, K/D/A, damage, healing, ranks and bans. ▸ PLAN THIS MATCH: click your hero and their heroes to see their comp, what stops you and who to swap to (you click it in; nothing is read from the game). Replay codes go into Marvel Rivals under Career → Replays. Only your own codes are saved (data\\replays.json); other players are shown, never stored. If live match is switched off in Settings, the card says so: PLAN THIS MATCH still works, and the match reader below reads the Replay ID off your end-of-match screen. ▸ HOW TO (under it) explains everything, including the browser helper that passes your replay analysis from your RivalsVision tab to Timestream."},
                new[] {"MATCH: SECOND SCREEN", "Keep Timestream on your other monitor: READ MY SCREEN NOW (and the hotkey) reads the screen Marvel Rivals is on, found by its window title (the game itself is never touched). With two or more screens, GAME SCREEN lets you pick AUTO or a screen number. Play in Borderless so the game stays on its screen when you click over to Timestream."},
                new[] {"MATCH (beta)", "Press F9 on the end-of-match scoreboard. Timestream reads the 12 players from a picture of your screen; you fix any mistakes and save it. It is a beta: it can miss or misread, which is why you check it. Automatic mode is OFF unless you switch it on (setup window or Settings). When on, only while Marvel Rivals is the window in front, it takes a small picture every few seconds to look for the scoreboard headings \"Medals\" and \"Final Hits\". Only if both are there does it read the board and tell you from the tray. It never saves or sends that picture, and it never clicks or presses anything in the game."},
                new[] {"GUIDE", "This page. Its PATCH NOTES switch (top of the page) lists what changed in every version."},
                new[] {"The PLAYER menu", "Top bar. Change your UID, rank goal and permissions (the setup window) and open your RivalsVision, RivalsData and Tracker.gg profiles."},
                new[] {"What's new", "Bottom-right link, or GUIDE › PATCH NOTES: the patch notes for every version. A small note also shows once after an update."},
                new[] {"F8 and F9", "F8 shows or hides Timestream over the game (play in Borderless so it can show). Esc goes back to the game. F9 reads the scoreboard."} }, true);
        }

        Border GuideStatsFold()
        {
            return GuideFold("Glossary: your stats", "These come from RivalsVision's replay review of your games. RivalsVision doesn't explain most of them, so \"our reading\" is our best guess, not an official meaning. \"Typical\" is RivalsVision's average for players at your rank.", new[] {
                new[] {"In a dead lane", "How often you were in a \"dead lane\" during fights. Not defined by RivalsVision. We read it as being cut off from where the fight is happening. A small number for most players.", "o"},
                new[] {"Exposed without healer sight", "Fights where you were somewhere a healer could not see or reach you.", "o"},
                new[] {"Focus with team", "How much of your damage goes on the same enemy your team is hitting.", "o"},
                new[] {"Shot the low target / Damage that finished", "Did you go for the enemy who was already low, and how much of your damage ended up finishing kills.", "o"},
                new[] {"Time to damage", "How quickly you start dealing damage once a fight starts. Lower is faster.", "o"},
                new[] {"Caught in crossfire", "How often you were hit from two sides at once.", "o"},
                new[] {"Punished after a cooldown", "Dying soon after you used an escape or big ability and it was still recharging.", "o"},
                new[] {"On target while firing / Accuracy / Crosshair placement", "Aim numbers. Crosshair placement looks like the angle between your crosshair and where enemies are; smaller is better.", "o"},
                new[] {"Fight swings", "Fights where you changed who was winning.", "o"},
                new[] {"Ults that got something / Kills during ult / Advantage gained in ult / Died with ult up", "How useful your ults were, and how often you died with one ready. \"+0.9 players\" means roughly one more player on your side after the ult.", "o"},
                new[] {"Opening kill → fight won", "When you or your team got the first kill of a fight, how often that fight was won.", "o"},
                new[] {"Avoidable deaths", "Deaths RivalsVision's review marks as mistakes, with a reason such as \"dove without follow-up\" or \"overextended\".", "o"},
                new[] {"Died after the fight was lost", "Deaths that came after the fight was already decided, so staying cost you.", "o"} }, false);
        }

        Border GuideNumbersFold()
        {
            return GuideFold("Glossary: tiers, ranks and numbers", "", new[] {
                new[] {"Tier list (S+, S, A, B…)", "RivalsVision's ranking of heroes from strongest to weakest. It moves with patches and with what players do. A guide, not a rule. Pick what you play well.", "o"},
                new[] {"Win rate, pick rate, ban rate", "Share of games a hero won, was picked in, or was banned in. Rows with fewer than 300 matches are faded because small samples jump around."},
                new[] {"Counter: YES / SOME / -", "YES: a hard counter. SOME: only soaks damage, doesn't beat them. -: no direct answer. Ranked by win rate."},
                new[] {"Team shape", "Whether your team has a tank and healer and not too many damage heroes, and which enemy ults you can interrupt."},
                new[] {"Rank score, points to go, net wins", "Points inside your rank. \"Net wins needed\" is wins minus losses, an estimate that assumes about the same points per win each time. Real games vary.", "o"},
                new[] {"KDA", "(kills + assists) ÷ deaths. If you had no deaths it divides by 1."},
                new[] {"Impact (beta)", "Timestream's own number, not the game's. Per 10 minutes: kills + half your assists − deaths, adjusted to line up with RivalsVision's replay score where both exist. Above 0 is better than break-even.", "o"},
                new[] {"Tilt check", "A nudge after two or more losses in a row, comparing recent games with your usual. Just a hint to take a break.", "o"},
                new[] {"\"saved\" on a hero", "Numbers from games you saved in the MATCH tab, not from RivalsVision."} }, false);
        }

        Border GuideProfFold()
        {
            return GuideFold("Glossary: proficiency and missions", "", new[] {
                new[] {"Proficiency", "Each hero has a level that goes up as you earn points playing it. The game decides the levels; Timestream just shows them."},
                new[] {"Missions", "Repeatable tasks that give points. Types: time played, damage, healing, damage + healing, damage blocked, final hits (the killing blow), KOs, and KOs + assists. Arcade's daily missions aren't counted."},
                new[] {"Time to next level", "Our estimate from the mission list and your own numbers per 10 minutes. If a mission has no numbers yet, the time shows longer than it really is.", "o"} }, false);
        }

        Border GuideProblemsFold()
        {
            return GuideFold("Common problems", "", new[] {
                new[] {"Windows says \"Windows protected your PC\"", "That is SmartScreen. It shows this for any new program it hasn't seen many times. Click More info, then Run anyway, only if you got Timestream from where you meant to."},
                new[] {"My antivirus flags it", "Small unsigned programs sometimes get flagged by mistake. You can check the file yourself or skip it. If you're unsure, don't run it."},
                new[] {"Stats aren't updating", "Press UPDATE (top bar). The sites update on their own schedule, so a game can take a while to show. Check that your UID is right in the PLAYER menu. If a page changed shape, Timestream keeps the last good copy and says the data is old."},
                new[] {"The match reader missed or got something wrong", "It's a beta. Play in Borderless, press F9 while the full scoreboard is showing, then fix the names and numbers by hand. It gets better at hero icons as you save games."},
                new[] {"Can't see Timestream over the game", "Play Marvel Rivals in Borderless, not Fullscreen, then press F8."} }, false);
        }
    }
}
