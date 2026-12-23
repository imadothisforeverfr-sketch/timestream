// Timestream - text and small helpers for the Guide page (safety box, the pages, adding games, scores, words, common problems).
// Rewritten for 2.0.6 (user, 2026-12-22): short entries, today's page names, nothing about features that are switched off.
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
            foreach (var it in items) GuideIndex206.Add(new[] { title, it[0], it[1] });   // for the search on this page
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
            var items = new[] {
                new[] {"What it reads", "Public web pages, the way a browser does, and files and pictures on this PC. Your UID is only used to open your own public profile page. Settings > Web turns every web page off."},
                new[] {"The screen reader", "Off until you use it. It looks at a picture of your screen to copy the end-of-match scoreboard, using Windows' own text reader. The picture stays in memory and is then thrown away."},
                new[] {"What it never does", "It never reads or changes the game's files or memory, never adds anything to the game, never draws over it, and never presses a key for you. The enemy team in Counter pick is only what you click."},
                new[] {"The honest part", "Timestream is made by a fan. NetEase and Marvel haven't checked or approved it, so nobody can promise what they will decide. It is built to stay well outside the game."} };
            c.Children.Add(GuideTerms(items)); foreach (var it in items) GuideIndex206.Add(new[] { "Is this OK for my account?", it[0], it[1] });
            var b = U.Card(c); b.BorderBrush = P.B("#4CCB92", 0.55); return b;
        }

        Border GuideTabsCard()
        {
            return GuideFold("Find your way around", "Five pages at the top. The small icons beside them open everything else.", new[] {
                new[] {"Home", "Your last game, one thing to work on, your form over your last games, and how far your rank goal is. Below that: this season's roadmap, new and coming skins, new heroes and every past season."},
                new[] {"Matches", "\"This session\" has the games of your latest sitting with their totals, and keeps them until you start a new one. \"Games\" is the library: all your saved games in a list, and the game you pick next to it. Filter by Ranked, Quick Play, Reviewed, Saved, Solo, Duo or Stack. \"Read & saved\" at the top holds the games you saved, your notes and the screen reader."},
                new[] {"You", "One long page about your own play: Overview, Stats, Hero pool and Proficiency. The buttons at the top jump to each part."},
                new[] {"Heroes", "A page for all 56 heroes: how to play them, combos, techniques, abilities, team-ups, how to beat them, and their best maps and matchups. Next to it: Counter pick, Who counters me and the Tier list."},
                new[] {"Ranked", "Your road to the rank you want: points to go, wins needed, your rank score over the season, and what to fix first."},
                new[] {"Counter pick", "Click the enemy heroes and the best answers show at once, your own heroes first. Add your own team to see what it's missing and which team-ups are one hero away."},
                new[] {"Who counters me", "Pick the hero you play. You get the enemies that give you trouble, why, and what to do about it."},
                new[] {"The icons at the top", "Update (what's old and what's new), your player and rank goal, notes, feedback, settings, and ? for this guide, the maps and the patch notes. The pin keeps Timestream above other windows."},
                new[] {"Maps", "Behind the ?. Pick a map at the top to see its layout, the routes, who does well there, and how your own heroes did on it."},
                new[] {"Keys", "F8 shows or hides Timestream over the game. Esc goes back to the game. F9 reads the scoreboard. F5 updates everything. Ctrl+F searches, and so does just typing a hero's name. Alt+Left goes back."} }, true);
        }

        Border GuideGamesFold()
        {
            return GuideFold("Get your games in", "Timestream lists your games by itself once it knows your UID. That gives kills, deaths, assists and the result. For fights, deaths and ults, add one of these.", new[] {
                new[] {"Your match list", "Read from your public profile while Timestream is open. A game can take a few minutes to show up there."},
                new[] {"A replay file", "The most detail, and it works for games you already played. Open your own game in RivalsData's replay viewer, press Export with every box ticked, then use \"+ Replay\" on the game or \"+ Add\" above the list. If the game isn't listed yet, Timestream asks when it ended and who won. Files named replay….json in your Downloads folder are picked up by themselves; Settings > Collector turns that off."},
                new[] {"The collector", "A separate, optional program that reads your screen while you play and hands Timestream a file after each match. Press Install the collector in Settings > Collector (about 20 MB, nothing else to set up): it then starts when the game opens and stops when you close it. Press Tab once or twice during the match and leave the end scoreboard up for about 10 seconds."},
                new[] {"The screen reader", "Press F9 while the end-of-match scoreboard is showing. Fix anything it misread, then save. Play in Borderless so the screen can be copied. With two screens it reads the one the game is on."},
                new[] {"Other players", "Kept only as heroes and numbers from replay files and collector files, never by name. A scoreboard you read and save yourself keeps the names on it, on this PC only."},
                new[] {"Fix a hero", "The ✎ on a game sets the hero you really played, or a swap and how much of the game each one got. Your stats follow in a few seconds."},
                new[] {"Solo, Duo, Stack", "\"+ Party\" on a game says how many you queued with. It's only the number, never who. After 3 games of each, You > Stats compares them."} }, false);
        }

        Border GuideMatchFold()
        {
            return GuideFold("Read a match page", "What you see depends on what was saved for that game. A game with only a scoreboard line says so.", new[] {
                new[] {"Full review", "The whole game: what went wrong and right first, then the fights, your deaths, your ults and who killed whom. The buttons at the top jump to a part. Click a fight to see every kill in it."},
                new[] {"Objective, damage and ults", "With a replay file: how far each team got, damage per minute, and every ult with the kills it brought. Some modes don't write the objective into the file; then that part is left out."},
                new[] {"Where you went", "Your track from above, in metres, one round at a time. Click a finding or a death to see that moment on it."},
                new[] {"Scoreboard", "All 12 players, when the game has a replay file or the collector read the end scoreboard."},
                new[] {"Watched only in part", "The collector missed some of the match. A line at the top says which part it saw, and time it didn't see is grey. If it saw under 80% of the kills, the match score and the first kills are left out."},
                new[] {"Analysis", "Your numbers for this game next to your usual on that hero and the average of the lobby."},
                new[] {"Coach & map", "What to do next game, a checklist for watching the replay, a timeline of your deaths and ults, and the map. You can add your own markers and attach your own recording."},
                new[] {"Notes", "Everything you wrote about this game. The ⏱ adds a note with a time. If you attached a video, clicking the time opens it there."},
                new[] {"A fight", "Kills less than 15 seconds apart. It counts as won when your team is 2 or more kills ahead."},
                new[] {"Players alive", "A dead player counts as down until the file shows them on the map again. That is read every 5 seconds, so it can be off for a moment."},
                new[] {"\"Wrong\" on a finding", "Press it when a finding isn't true for that game. It goes away, costs nothing in your score, and after three of the same kind that kind stops leading a game."} }, false);
        }

        Border GuideScoresFold()
        {
            return GuideFold("How the scores work", "These are Timestream's own scores. The game doesn't have or show them.", new[] {
                new[] {"Impact Score (0 to 100)", "How your numbers in one game compare with other players of your role in your own games. 50 is typical, 75 or more is a big game, under 25 is a rough one. It uses kills, deaths and assists per 10 minutes, plus final hits, damage, damage taken and healing when they were saved. A lot of damage with few final hits costs extra.", "o"},
                new[] {"Confidence", "How far to trust an Impact Score. High needs the full stat line and enough games on that hero. A score from kills, deaths and assists alone is never High."},
                new[] {"The green and red tags", "One number that was clearly better or worse than usual for your role, by about 30% or more. Point at a tag to see it."},
                new[] {"Match score", "Points per 10 minutes in four parts, compared with your own usual on that hero. Needs a replay file or the collector.", "o"},
                new[] {"Match score: Kills", "Final hit 1, a kill you helped with 0.5, assist 0.25. A kill in a fight you won gives 0.5 more."},
                new[] {"Match score: Staying alive", "A death costs 1. It costs 1 more if you died before getting a kill and the fight was lost, and 0.5 more right after coming back. A death that got a kill back returns 0.5."},
                new[] {"Match score: Ults", "An ult in a fight you won gives 1, and each kill in it 0.5. An ult with no kill costs 1. Holding it too long, or dying with it ready, costs 0.5."},
                new[] {"Match score: Damage or healing", "1 point for every 10% above or below your usual, 5 at most."},
                new[] {"Game impact", "Who did most in one match, for all 12 players. It counts like the match score: kills, assists and fights won, minus deaths. Damage and healing are compared with the same role in that match. Needs a replay file or a match the collector watched.", "o"},
                new[] {"Moments", "Something you add to a game yourself with \"+ Moment\", like a big save or a wasted ult. All of them together can move the Impact Score by 12 at most."},
                new[] {"Tilt Guard", "Shows on Ranked after 2 losses in a row. It also compares how you play after a losing run with how you usually play."},
                new[] {"Estimated rating", "A guess at how the game rates you, from how many points your wins give and your losses cost. The game never shows this number. Under 20 ranked games it is a rough guess, and it never replaces your rank.", "o"} }, false);
        }

        Border GuideReviewWordsFold()
        {
            return GuideFold("Words in your match review", "The short reasons beside a death or an ult, and what to do about each.", new[] {
                new[] {"First to die", "You died before getting a kill, and the fight was lost. Let your tank or a teammate make first contact, then go in."},
                new[] {"Died alone", "No teammate was near when you died. Stay a short walk from someone who can help."},
                new[] {"Back-to-back deaths", "You died again right after coming back. Wait for a teammate before you go in."},
                new[] {"Stayed too long", "The fight was already lost when you died. When two teammates are down, leave and regroup."},
                new[] {"Deaths for nothing", "Most of your deaths got no kill back. If you can't finish the target, leave before your last escape is gone."},
                new[] {"Same killer", "One enemy keeps getting you. Look them up in Counter pick, and know where they are before you go in."},
                new[] {"Ult held", "Your ult sat ready for a long time. Plan it for the next fight as soon as it's charged."},
                new[] {"Ult, no kill", "It got nothing for you or your team. Wait until an enemy is low or a teammate has started the fight."},
                new[] {"Ult too late", "You used it when the fight was already lost. Use it while the numbers are even, or keep it."},
                new[] {"Died with ult", "You died with your ult ready. If you're about to go down and it can still help, press it."},
                new[] {"Opening kill", "You or your team got the first kill of a fight. Push together right away."} }, false);
        }

        Border GuideNumbersFold()
        {
            return GuideFold("Words on hero and ranked pages", "", new[] {
                new[] {"Tier (S, A, B, C, D)", "How strong a hero is right now. Timestream works it out from ranked win, pick and ban rates at the rank chosen on the Tier list page, so it moves as the season goes. It's a guide, not a rule: play what you're good at."},
                new[] {"Win, pick and ban rate", "How often a hero wins, is picked or is banned. From rivalstracker.com. Heroes with under 300 matches are faded, because small samples jump around."},
                new[] {"Counter rating (+ or −)", "How a hero does against another in duels and teamfights, from counterwatch.gg. Above 0 wins the matchup. It is not a win rate. Ratings from under 100 players are left out of the hero page."},
                new[] {"Best and worst maps", "A hero's win rate on a map, and how many points that is above or below their own average over all ranked maps. From counterwatch.gg, all modes and ranks. \"you 3-1\" is your own record there."},
                new[] {"Per 10 minutes", "Kills, deaths and assists as if every game lasted 10 minutes, so short and long games compare fairly. Yours turns green or red when it's 15% or more from the average player on that hero."},
                new[] {"Day by day", "A hero's ranked win, pick and ban rate for each day Timestream ran this season. A day it didn't run stays missing."},
                new[] {"Yes / Some / —", "Yes: they can stop or naturally beat that enemy. Some: they only soak the damage. A dash: no direct answer."},
                new[] {"Hero pool", "The heroes you do well on. By default that means 2 or more games, and a 50% win rate or a KDA of 3.5. Change it in Settings > Advanced."},
                new[] {"KDA", "Kills plus assists, divided by deaths."},
                new[] {"Wins needed", "Points to go, divided by what a win gives you on average. Losses aren't in it, so real life takes longer.", "o"},
                new[] {"eDPI and cm per 360°", "Your sensitivity times your mouse DPI, and how far you move the mouse for a full turn. Type yours on a hero's page to compare it with pros on that kind of hero. The pro list was typed in by hand and we haven't checked it."} }, false);
        }

        Border GuideProfFold()
        {
            return GuideFold("Proficiency", "", new[] {
                new[] {"Level", "Each hero's level goes up as you play them. The game decides it, Timestream only shows it. It says how much you played a hero, not how well."},
                new[] {"Level out of date?", "Set it by hand with − and +, or paste your RivalsData page: the steps are on the Proficiency part of You. You see every change before you press Apply."},
                new[] {"Points", "Come from repeatable missions: time played, damage, healing, damage blocked, final hits, KOs and assists. Arcade's daily missions aren't counted."},
                new[] {"Time to the next level", "Worked out from the missions and your own numbers. Type your points now and again and it learns your real pace. The line under it says how sure it is.", "o"} }, false);
        }

        Border GuideShareFold()
        {
            return GuideFold("Backups and sharing", "All of this is in Settings > More. Nothing is ever uploaded.", new[] {
                new[] {"Back up my files", "Saves your games, notes, markers and settings in one zip file on this PC. \"Restore a backup\" puts them back."},
                new[] {"Share", "Saves your map markers, coaching cues or a snapshot of your numbers as a file you can pass on yourself. A snapshot never holds your name, UID, replay codes or anything about other players."},
                new[] {"Import", "Shows what a file would add before anything changes. Merging only adds, it never overwrites yours."} }, false);
        }

        Border GuideProblemsFold()
        {
            return GuideFold("Common problems", "", new[] {
                new[] {"\"Windows protected your PC\"", "Windows shows this for new programs it hasn't seen often. If you got Timestream from its own GitHub page, click More info, then Run anyway."},
                new[] {"My antivirus flags it", "That can happen to small programs without a paid signature. If you're not sure, don't run it."},
                new[] {"My new game isn't there", "Your public profile can be a few minutes behind. Press Update at the top. If nothing ever shows, check your UID under the player icon."},
                new[] {"Some data says Old", "A website didn't answer or changed. Timestream keeps the last good copy, says so, and tries again."},
                new[] {"A game has no fights or deaths", "Only its scoreboard line was saved. Press \"+ Replay\" on the game to add the rest."},
                new[] {"\"Hero not recognized\"", "The collector didn't know the portrait, often because of a new skin. The player's numbers still count."},
                new[] {"The screen reader got it wrong", "Play in Borderless and press F9 while the whole scoreboard is showing. Boxes it isn't sure about are orange. It learns hero icons as you save games."},
                new[] {"I can't see Timestream over the game", "Set Marvel Rivals to Borderless, not Fullscreen, then press F8."} }, false);
        }
    }
}
