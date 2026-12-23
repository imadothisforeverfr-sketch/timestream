// Timestream - LIVE MATCH section (top of the MATCH tab).
// Copyright (c) 2026 imadothisforeverfr-sketch. All rights reserved. Not open source: see LICENSE.txt.
//
// What it does: shows whether YOU are in a match right now, lists your recent matches with their replay codes (COPY, ★ SAVE),
// and opens any match's scoreboard (both teams' heroes, K/D/A, damage, healing, rank, bans) inside the app.
//
// Where the data comes from: only RivalsVision's PUBLIC pages, the same kind Timestream already reads for your profile:
//   https://rivalsvision.com/player/<your uid>?season=all  -> your presence ("in_game", party size) and your last 25 matches
//   https://rivalsvision.com/match/<match id>              -> that match's replay code and scoreboard
// Both pages carry their data in the page itself (the "vision-boot" block). Never RivalsVision's /api/ paths (robots.txt disallows them),
// never RivalsData, never anything from the game: no memory, files, process, network traffic, screen or overlay.
//
// Manners: one request at a time, at least 1.5 s apart; CHECK NOW at most every 30 s; the automatic check runs only while the
// MATCH tab is open and Timestream is the active window, every 2 minutes; a 403/429 pauses everything for 10 minutes.
//
// Privacy: only YOUR OWN matches' replay codes (plus map, mode, hero, result, K/D/A for the list) are saved, in data\replays.json.
// Other players' names and numbers are shown when you open a scoreboard and are never written to disk.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace RivalsCompanion
{
    public partial class MainWindow
    {
        const string RvBase = "https://rivalsvision.com";

        // ---------------------------------------------------------------- state
        class LiveMatchRow { public string Id, Map, Mode, Hero, Out; public double T, Dur; public int K, D, A; public bool HasReplay; }
        class LiveBoard { public string Code = ""; public int[] Score = new int[2]; public int Winner = -1, MyCamp = -1; public List<object> Players = new List<object>(); public List<object> Bans = new List<object>(); }

        string liveStatus = "", liveErr = ""; int liveParty; bool liveOnline; DateTime liveChecked = DateTime.MinValue, liveBackoff = DateTime.MinValue, livePressed = DateTime.MinValue;
        // 1.6.0 live tracker: when the current match was first seen, when this run of the app started (this session's W/L), and the
        // post-game step (refresh your profile, then show the new game's Impact Score; up to 3 tries while RivalsVision catches up)
        DateTime liveGameStart = DateTime.MinValue, livePostAt = DateTime.MinValue; readonly DateTime liveSessionStart = DateTime.Now; int livePostTries; double livePostAfter; bool livePostWait;
        bool liveBusy, liveWasInGame; List<LiveMatchRow> liveRows; string liveOpen = ""; string liveNote = ""; Brush liveNoteBrush;
        readonly Dictionary<string, LiveBoard> liveBoards = new Dictionary<string, LiveBoard>();   // this session only, never saved
        readonly HashSet<string> liveFetching = new HashSet<string>();
        readonly HashSet<string> liveGone = new HashSet<string>();   // match pages RivalsVision still serves but no longer holds data for (old matches): never asked again this run
        Border liveHost; DispatcherTimer liveTimer;
        static readonly object rvLock = new object(); static DateTime rvLast = DateTime.MinValue;

        string replaysPathTest;   // self-test only: a temp file (Local17.cs marker test), so data\replays.json is never touched
        string ReplaysPath { get { return replaysPathTest ?? System.IO.Path.Combine(root, "data", "replays.json"); } }
        Dictionary<string, object> replays;
        Dictionary<string, object> Replays()
        {
            if (replays != null) return replays;
            replays = (File.Exists(ReplaysPath) ? ReadJson(ReplaysPath) : null) ?? new Dictionary<string, object>();
            foreach (var k in new[] { "codes", "saved" }) if (!(replays.ContainsKey(k) && replays[k] is Dictionary<string, object>)) replays[k] = new Dictionary<string, object>();
            return replays;
        }
        Dictionary<string, object> ReplayCodes { get { return (Dictionary<string, object>)Replays()["codes"]; } }
        Dictionary<string, object> ReplaySaved { get { return (Dictionary<string, object>)Replays()["saved"]; } }
        bool SaveReplays()
        {
            if (SelfTest && replaysPathTest == null) return true;   // the self-test never writes the user's files
            try { WriteJsonFile(ReplaysPath, Replays(), badFiles.Contains(ReplaysPath), true); return true; }
            catch (Exception ex) { SetLiveNote("Couldn't save replays.json: " + ex.Message, P.Red); return false; }
        }
        string CodeFor(string id) { object v; return ReplayCodes.TryGetValue(id, out v) ? Convert.ToString(v, CultureInfo.InvariantCulture) : ""; }

        // ---------------------------------------------------------------- fetching (public pages only)
        static readonly Regex uidOk = new Regex(@"^\d{4,12}$"), matchIdOk = new Regex(@"^[0-9_]{8,80}$");
        static Dictionary<string, object> RvBoot(string html)
        {
            var m = Regex.Match(html ?? "", "id=\"vision-boot\" type=\"application/json\">(.*?)</script>", RegexOptions.Singleline);
            if (!m.Success) return null;
            return new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 512 }.DeserializeObject(m.Groups[1].Value) as Dictionary<string, object>;
        }
        static object RvRead(Dictionary<string, object> boot, Func<string, bool> key)
        {
            var reads = J.G(boot, "reads") as Dictionary<string, object>;
            return reads == null ? null : reads.Where(kv => key(kv.Key)).Select(kv => kv.Value).FirstOrDefault();
        }
        // GET a public RivalsVision page. Returns the HTML, or null with err set ("busy" on 403/429 so the caller backs off).
        static string RvGet(string path, out string err, out bool backoff)
        {
            err = null; backoff = false;
            if (path.StartsWith("/api", StringComparison.OrdinalIgnoreCase)) { err = "not allowed"; return null; }   // belt and braces: never the API
            lock (rvLock)
            {
                double wait = 1500 - (DateTime.UtcNow - rvLast).TotalMilliseconds; if (wait > 0) Thread.Sleep((int)wait);
                try
                {
                    System.Net.ServicePointManager.SecurityProtocol |= (System.Net.SecurityProtocolType)3072;
                    var req = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(RvBase + path);
                    req.UserAgent = "Timestream"; req.Timeout = 20000; req.AllowAutoRedirect = true;
                    using (var r = req.GetResponse()) using (var sr = new StreamReader(r.GetResponseStream(), System.Text.Encoding.UTF8)) return sr.ReadToEnd();
                }
                catch (System.Net.WebException ex)
                {
                    var hr = ex.Response as System.Net.HttpWebResponse; int code = hr == null ? 0 : (int)hr.StatusCode;
                    backoff = code == 403 || code == 429; err = code == 404 ? "not found" : backoff ? "RivalsVision asked us to slow down" : ex.Message; return null;
                }
                catch (Exception ex) { err = ex.Message; return null; }
                finally { rvLast = DateTime.UtcNow; }
            }
        }

        // Your presence + your recent matches, from the boot data of your public player page.
        static void ParsePlayerBoot(Dictionary<string, object> boot, out string status, out bool online, out int party, out List<LiveMatchRow> rows)
        {
            var sum = RvRead(boot, k => k.EndsWith("/summary"));
            var pv = J.G(J.G(sum, "presence"), "value");
            status = J.S(pv, "status"); online = J.G(pv, "online") is bool && (bool)J.G(pv, "online");
            double pn = J.N(pv, "party"); party = double.IsNaN(pn) ? 0 : (int)pn;
            // RivalsVision keeps its own copy of your presence ("fetched_at"); if that copy is old, "in a match" may be long over
            double fa = J.N(J.G(sum, "presence"), "fetched_at");
            if (status == "in_game" && !double.IsNaN(fa) && fa > 0 && (DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds - fa > 360) status = "in_game_old";
            rows = new List<LiveMatchRow>();
            var ms = RvRead(boot, k => k.Contains("/matches"));
            if (sum == null && ms == null) { status = ""; online = false; party = 0; rows = null; return; }   // page format changed: nothing we know how to read
            foreach (var it in J.A(ms, "items"))
            {
                string id = J.S(it, "match_uid"); if (!matchIdOk.IsMatch(id)) continue;
                var pl = J.G(it, "player"); var st = J.G(pl, "stats");
                Func<object, string, int> n = (o, k) => { double v = J.N(o, k); return double.IsNaN(v) ? 0 : (int)v; };
                string hero = J.S(pl, "hero"); if (hero.Length > 4) hero = hero.Substring(0, 4);
                rows.Add(new LiveMatchRow { Id = id, T = J.N(it, "played_at"), Dur = J.N(it, "duration_seconds"), Map = J.S(J.G(it, "map"), "name"), Mode = J.S(it, "mode_name"),
                    Hero = hero, Out = J.S(pl, "outcome"), K = n(st, "kills"), D = n(st, "deaths"), A = n(st, "assists"), HasReplay = J.G(it, "replay") is bool && (bool)J.G(it, "replay") });
            }
        }
        // One match: replay code and scoreboard, from the boot data of its public match page.
        static LiveBoard ParseMatchBoot(Dictionary<string, object> boot, string myUid)
        {
            var m = RvRead(boot, k => k.StartsWith("/api/matches/"));
            if (m == null) return null;
            var b = new LiveBoard { Code = Regex.Replace(J.S(m, "replay_id"), @"[^0-9A-Za-z]", "") };
            var sc = J.G(m, "score"); double s0 = J.N(sc, "0"), s1 = J.N(sc, "1");
            b.Score = new[] { double.IsNaN(s0) ? 0 : (int)s0, double.IsNaN(s1) ? 0 : (int)s1 };
            double w = J.N(m, "winner_camp"); b.Winner = double.IsNaN(w) ? -1 : (int)w;
            b.Players = J.A(m, "players").ToList(); b.Bans = J.A(m, "bans").ToList();
            var me = b.Players.FirstOrDefault(p => J.S(p, "uid") == myUid); double mc = J.N(me, "camp"); b.MyCamp = me == null || double.IsNaN(mc) ? -1 : (int)mc;
            return b;
        }

        // ---------------------------------------------------------------- actions
        void SetLiveNote(string t, Brush b) { liveNote = t; liveNoteBrush = b; RenderLive(); }

        void LiveCheck(bool byUser)
        {
            string uid = J.S(cfg, "player_id");
            if (SelfTest || !RvLiveOn || !uidOk.IsMatch(uid) || liveBusy) return;
            if (DateTime.Now < liveBackoff) { if (byUser) SetLiveNote("RivalsVision asked us to slow down. Trying again after " + liveBackoff.ToString("HH:mm") + ".", P.Orange); return; }
            if (byUser && (DateTime.Now - livePressed).TotalSeconds < 30) { SetLiveNote("Just checked. Wait a few seconds (kind to RivalsVision).", P.Dim); return; }
            if (byUser) livePressed = DateTime.Now;
            liveBusy = true; RenderLive();
            new Thread(() =>
            {
                string err, status = "", note = null; bool back, online = false; int party = 0; List<LiveMatchRow> rows = null;
                var html = RvGet("/player/" + uid + "?season=all", out err, out back);
                try { if (html != null) { var boot = RvBoot(html); if (boot == null) err = "the page didn't load properly"; else { ParsePlayerBoot(boot, out status, out online, out party, out rows); if (rows == null) err = "RivalsVision's page has a new layout, so nothing could be read (an update of Timestream may be needed)"; } } }
                catch (Exception ex) { err = ex.Message; }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    liveBusy = false; liveChecked = DateTime.Now;
                    if (back) liveBackoff = DateTime.Now.AddMinutes(10);
                    if (err != null) { liveErr = err; RenderLive(); return; }
                    liveErr = ""; bool was = liveWasInGame; PartyOnStatus(status, party, was); liveStatus = status; liveOnline = online; liveParty = party; liveWasInGame = status == "in_game";
                    if (rows != null && rows.Count > 0) liveRows = rows;
                    PartyApplyPending();   // 1.6.7: the guessed solo / duo / stack tag, once the game is listed
                    if (was && status != "in_game")
                    {
                        note = "Match over. Getting its replay code as soon as RivalsVision has it.";
                        if (LiveTrackerOn) { note = "Match over. Reading your profile for the new game's Impact Score…"; LivePostGameStart(); }
                    }
                    if (!was && status == "in_game") liveGameStart = DateTime.Now;
                    if (!was && status == "in_game") { planOpen = true; planPickedByYou = false; GuessMyHero(); if (SnapOn && !OnMatches206) Show("match"); }   // a match just started: open PLAN THIS MATCH (and jump to MATCH)
                    if (note != null) { liveNote = note; liveNoteBrush = P.Green; }
                    RenderLive();
                    FetchMissingCodes(3);
                }));
            }) { IsBackground = true }.Start();
        }

        // Fetches the replay codes of the newest few matches that have a replay and no code yet, one page at a time.
        void FetchMissingCodes(int max)
        {
            if (liveRows == null || SelfTest || !RvLiveOn) return;
            foreach (var r in liveRows.Where(r => r.HasReplay && CodeFor(r.Id) == "" && !liveFetching.Contains(r.Id) && !liveGone.Contains(r.Id)).Take(max).ToList()) LoadBoard(r.Id, false);
        }

        // Loads a match page (code + scoreboard). openIt: show the scoreboard when it arrives.
        void LoadBoard(string id, bool openIt)
        {
            if (!matchIdOk.IsMatch(id) || liveFetching.Contains(id) || !RvLiveOn) return;
            if (liveGone.Contains(id)) { if (openIt) SetLiveNote("RivalsVision no longer keeps the scoreboard of that match (older matches expire there).", P.Dim); return; }
            if (openIt) liveOpen = id;
            LiveBoard have; if (liveBoards.TryGetValue(id, out have)) { RenderLive(); return; }
            if (SelfTest || DateTime.Now < liveBackoff) { if (openIt) SetLiveNote(SelfTest ? "" : "RivalsVision asked us to slow down. Try again after " + liveBackoff.ToString("HH:mm") + ".", P.Orange); return; }
            liveFetching.Add(id); RenderLive();
            string uid = J.S(cfg, "player_id");
            new Thread(() =>
            {
                string err; bool back, gone = false; LiveBoard b = null;
                var html = RvGet("/match/" + id, out err, out back);
                try { if (html != null) { var boot = RvBoot(html); b = boot == null ? null : ParseMatchBoot(boot, uid); if (b == null && err == null) { if (boot != null) { err = "not found"; gone = true; } else err = "the match page didn't load properly"; } } }
                catch (Exception ex) { err = ex.Message; }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    liveFetching.Remove(id); if (gone) liveGone.Add(id);
                    if (back) liveBackoff = DateTime.Now.AddMinutes(10);
                    if (b == null)
                    {
                        if (openIt && err == "not found") SetLiveNote("RivalsVision no longer keeps the scoreboard of that match (older matches expire there).", P.Dim);
                        else if (openIt || (err != "not found" && !gone)) SetLiveNote("Couldn't open that match: " + err, P.Orange);
                        else RenderLive();
                        return;
                    }
                    liveBoards[id] = b;
                    if (b.Code != "" && CodeFor(id) != b.Code)
                    {
                        ReplayCodes[id] = b.Code;
                        object sv; if (ReplaySaved.TryGetValue(id, out sv) && sv is Dictionary<string, object>) ((Dictionary<string, object>)sv)["code"] = b.Code;
                        SaveReplays();
                    }
                    RenderLive();
                }));
            }) { IsBackground = true }.Start();
        }

        void CopyCode(string code)
        {
            try { Clipboard.SetText(code); SetLiveNote("Replay code " + code + " copied. In Marvel Rivals: Career → Replays → enter the code.", P.Green); }
            catch { SetLiveNote("Couldn't copy, the clipboard is busy. Try again.", P.Orange); }
        }

        void ToggleSaved(LiveMatchRow r)
        {
            var had206 = J.G(ReplaySaved, r.Id) as Dictionary<string, object>;
            if (had206 != null && J.A(had206, "marks").Any(AutoMark206))   // 2.0.6: the collector's own lines stay with the game either way
            {
                if (KeptByYou206(r.Id)) { had206.Remove("mine"); had206["note"] = ""; had206["tags"] = new object[0]; had206["marks"] = J.A(had206, "marks").Where(AutoMark206).ToArray(); } else had206["mine"] = true;
            }
            else if (had206 != null) ReplaySaved.Remove(r.Id);
            else ReplaySaved[r.Id] = new Dictionary<string, object> { { "code", CodeFor(r.Id) }, { "t", r.T }, { "map", r.Map }, { "mode", r.Mode }, { "hero", r.Hero }, { "out", r.Out }, { "k", r.K }, { "d", r.D }, { "a", r.A }, { "note", "" }, { "tags", new object[0] } };
            SaveReplays(); RenderLive();
        }

        // Rows for the list: the last check's matches, else the matches already saved by the hourly refresh (data.json).
        List<LiveMatchRow> LiveList()
        {
            if (liveRows != null) return liveRows;
            return J.A(J.G(D, "player"), "recent").Where(m => matchIdOk.IsMatch(J.S(m, "id")) || J.S(m, "id").StartsWith("inbox:")).Take(25).Select(LiveRowOf).ToList();
        }
        LiveMatchRow LiveRowOf(object m)
        {
                if (m == null) return null;
                Func<string, int> n = k => { double v = J.N(m, k); return double.IsNaN(v) ? 0 : (int)v; };
                return new LiveMatchRow { Id = J.S(m, "id"), T = J.N(m, "t"), Dur = J.N(m, "dur"), Map = J.S(m, "map"), Mode = J.S(m, "mode"), Hero = J.S(m, "h"), Out = J.S(m, "out"),
                    K = n("k"), D = n("d"), A = n("a"), HasReplay = matchIdOk.IsMatch(J.S(m, "id")) && (!(J.G(m, "rp") is bool) || (bool)J.G(m, "rp")) };
        }

        // Runs every 2 minutes, but only does something while the MATCH tab is open and Timestream is the active window.
        // Live status, replay codes and scoreboards from RivalsVision's public pages. RivalsVision said yes (user, 2026-12-15), so
        // 1.5.1 turns it on for everyone: missing or true = on, false = off (Settings > MATCH). release.py fails if the public
        // config ships it false. "rivalsvision": "off" still stops every RivalsVision page (see HANDOFF).
        // Your build: jump to the MATCH tab when a match starts (config "match_snap", on unless set false). Only with live match on.
        bool SnapOn { get { return RvLiveOn && J.G(cfg, "match_snap") as bool? != false; } }
        bool RvLiveOn { get { var v = J.G(cfg, "rivalsvision_live"); return rvPages206 && WebOn && !(v is bool && !(bool)v) && J.S(cfg, "rivalsvision").ToLowerInvariant() != "off"; } }

        // 1.6.0 live tracker (user, 2026-12-15: on for everyone, Settings > MATCH turns it off): checks your own public profile every
        // 60 s while Marvel Rivals is running (process name only) and every 10 minutes otherwise, from any tab, minimized or not. Only your own profile page, one
        // request per check; a 403/429 still pauses everything for 10 minutes (LiveCheck). Off: the older rule (every 10 minutes since 1.6.2, only
        // while the MATCH tab is open and in front, or while the game is open with "jump to MATCH" on).
        bool LiveTrackerOn { get { return RvLiveOn && J.G(cfg, "live_tracker") as bool? != false && J.G(cfg, "live_auto") as bool? != false; } }
        // REVIEW-1.6 MNW 2 (user's pick): every 60 s while Marvel Rivals is running (the process name only; nothing is read from the game),
        // every 10 minutes otherwise, so a closed game doesn't keep loading RivalsVision's page all day
        static double LiveEvery(bool gameUp) { return gameUp ? 60 : 600; }
        static bool GameUp() { return ProcRunning("Marvel-Win64-Shipping"); }

        void StartLiveTimer()
        {
            if (liveTimer != null || SelfTest || !RvLiveOn) return;
            liveTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
            liveTimer.Tick += (s, e) =>
            {
                if (!RvLiveOn || J.G(cfg, "live_auto") as bool? == false || !uidOk.IsMatch(J.S(cfg, "player_id"))) return;
                LivePostGameTick();
                double since = (DateTime.Now - liveChecked).TotalSeconds;
                if (LiveTrackerOn) { if (since >= LiveEvery(GameUp()) - 2) LiveCheck(false); return; }
                if (since < LiveEvery(false) - 2) return;   // 1.6.2: tracker off waits 10 minutes too (was 2), matching Settings and the GUIDE
                if (OnMatches206 && IsActive && WindowState != WindowState.Minimized) LiveCheck(false);
                else if (SnapOn && GameWindow() != IntPtr.Zero) LiveCheck(false);   // the game is open: watch for the match start from any tab
            };
            liveTimer.Start();
        }

        // ---- post-game: a match just ended. Refresh your profile (the light "save my matches" update: your profile page and the
        // new game's own match page), then say how the game scored. RivalsVision can take a few minutes to list a game, so up to 3 tries,
        // 3 minutes apart; a game counts as new when it ended after the match was first seen.
        void LivePostGameStart()
        {
            livePostTries = 0; livePostAt = DateTime.Now;
            livePostAfter = liveGameStart == DateTime.MinValue ? UnixNow() - 1800 : ToUnix(liveGameStart) - 120;
            RedrawMatch();
        }
        // 1.6.0 (user: MATCH must load properly when the tracker picks up a new match): while the game that just ended isn't in yet,
        // MATCH's LAST GAME card says it's waiting (and which try), so the game before it never passes for the new one
        bool LivePostPending { get { return livePostAt != DateTime.MinValue || livePostWait; } }
        string LivePostWaitText()
        {
            return "Your match just ended. Waiting for RivalsVision to list it" + (livePostTries > 0 ? " (try " + livePostTries + " of 3" : " (first try")
                + (livePostAt != DateTime.MinValue && livePostAt > DateTime.Now ? ", next at " + livePostAt.ToString("HH:mm") : ", now") + "). It usually takes 1 to 5 minutes.";
        }
        void RedrawMatch() { if ((OnMatches206 || page == "matchlog") && !SelfTest) Show(page); }
        static double UnixNow() { return (DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds; }
        static double ToUnix(DateTime local) { return (local.ToUniversalTime() - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds; }
        void LivePostGameTick()
        {
            if (livePostAt == DateTime.MinValue || DateTime.Now < livePostAt || (updater != null && !updater.HasExited)) return;
            if (livePostTries >= 3) { livePostAt = DateTime.MinValue; livePostWait = false; SetLiveNote("Match over. RivalsVision hasn't listed the game yet; the next refresh will pick it up.", P.Dim); RedrawMatch(); return; }
            // the next try is already booked: if the update can't start (no Python...) or finds nothing, the tick tries again (QC 1.6.0)
            livePostTries++; livePostWait = true; livePostAt = DateTime.Now.AddMinutes(3);
            UpdateData(true, true);
        }
        // called after every data reload: if a post-game refresh is waiting, see whether the new game is in
        void LivePostGameLoaded()
        {
            try { if (!SelfTest) AttachPendingNotes(); } catch (Exception ex) { HookError("pending notes", ex); }   // 1.6.9: notes typed during the match join the game
            if (!livePostWait) return;
            livePostWait = false;
            var r = J.G(J.G(D, "mine"), "recap"); double t = J.N(r, "t");
            if (double.IsNaN(t) || t < livePostAfter) { livePostAt = DateTime.Now.AddMinutes(3); RedrawMatch(); return; }
            livePostAt = DateTime.MinValue; planPickedByYou = false; GuessMyHero(); meGuessed = false; RedrawMatch();   // the game just played confirms the hero
            string sum = LivePostGameText(r, J.G(J.G(J.G(D, "player"), "ie"), "session")), tilt = TiltGuardText(J.G(J.G(D, "mine"), "tilt"), J.G(J.G(D, "mine"), "streak"));
            if (tilt != "") sum += "\n" + tilt;
            SetLiveNote(sum, tilt != "" ? (Brush)P.Orange : J.S(r, "win") == "True" ? (Brush)P.Green : P.Orange);
            if (tray != null && !IsActive) { try { tray.ShowBalloonTip(8000, AppName(), sum, System.Windows.Forms.ToolTipIcon.Info); } catch { } }
        }
        static string LivePostGameText(object r, object session = null)
        {
            var g = J.G(r, "ie"); string res = J.S(r, "win") == "True" ? "Win" : J.S(r, "out") == "loss" ? "Loss" : "Game over";
            string s = res + " · " + F1s(J.N(r, "k")) + "/" + F1s(J.N(r, "d")) + "/" + F1s(J.N(r, "a"));
            if (g != null) s += " · Impact " + Math.Round(J.N(g, "s")) + "/100";
            var ps = J.A(g, "pills").Take(3).Select(p => (J.S(p, "good") == "True" ? "✓ " : "✗ ") + J.S(p, "t")).ToList();
            if (ps.Count > 0) s += " · " + string.Join(", ", ps);
            string ses = IeSessionLine(session);
            if (ses != "" && J.N(session, "g") >= 2) s += ". This session: " + ses;
            return s + ". The match page has the details.";
        }
        // Tilt Guard (roadmap 4, Settings > MATCH, on unless set false): after a match, a plain nudge when you've lost 2 or more in a row
        // (Quick Play + Competitive) or your last 3 Impact Scores are 15+ below your usual. Empty when neither, or when switched off.
        bool TiltGuardOn { get { return J.G(cfg, "tilt_guard") as bool? != false; } }
        string TiltGuardText(object tl, object streak)
        {
            if (!TiltGuardOn || tl == null) return "";
            bool lost = J.S(tl, "warn") == "True", drop = J.S(tl, "ieDrop") == "True";
            var fat = J.G(tl, "fatigue");   // 1.6.2: you do worse from game 4 of a session, and this is game 4 or later (the saved games say so)
            if (!lost && !drop && J.S(fat, "tired") == "True" && J.N(fat, "nowIdx") >= J.N(fat, "from"))
                return "Tilt Guard: this is game " + J.S(fat, "nowIdx") + " of your session, and from game " + J.S(fat, "from") + " on you win " + J.S(fat, "late") + "% (" + J.S(fat, "early") + "% before). Take a real break before the next ranked game.";
            if (!lost && !drop) return "";
            string why = lost ? "Tilt Guard: " + J.S(streak, "n") + " losses in a row" : "Tilt Guard: your last 3 games averaged an Impact Score of " + J.S(tl, "ieLast3") + " (usually " + J.S(tl, "ieAll") + ")";
            if (lost && J.N(tl, "ieAfterN") >= 3 && J.N(tl, "ieAfter") < J.N(tl, "ieAll") - 5) why += ", and after losing runs your Impact Score drops to " + J.S(tl, "ieAfter") + " (usually " + J.S(tl, "ieAll") + ")";
            return why + ". Take 10 minutes away before the next ranked game, then play one Quick Play game first.";
        }
        static string F1s(double v) { return double.IsNaN(v) ? "0" : v.ToString("0.#", CultureInfo.InvariantCulture); }

        // ---- in a match: how long, this session's wins and losses, and per-10-minute targets for your usual heroes
        void LiveInGamePanel(StackPanel sp)
        {
            var box = new StackPanel();
            var head = U.T("THIS MATCH", 12, P.Green, FontWeights.Bold);
            box.Children.Add(head);
            var line = new List<string>();
            if (liveGameStart != DateTime.MinValue) line.Add("in it for about " + Math.Max(1, (int)Math.Round((DateTime.Now - liveGameStart).TotalMinutes)) + " min");
            double s0 = ToUnix(liveSessionStart);
            var sess = (liveRows ?? new List<LiveMatchRow>()).Where(r => r.T >= s0).ToList();
            int w = sess.Count(r => r.Out == "win"), l = sess.Count(r => r.Out == "loss");
            line.Add(w + l == 0 ? "first game since you opened " + AppName() : "this session " + w + " won, " + l + " lost");
            box.Children.Add(U.T(string.Join("  ·  ", line), 13, P.Text));
            var pv = LiveProvisionalLine(); if (pv != null) box.Children.Add(pv);   // 1.6.5 ImpactEngine Tier 1: provisional, from your baseline
            var tg = J.A(J.G(D, "player"), "targets");
            if (tg.Length > 0)
            {
                var th = U.T("Targets per 10 minutes", 12, P.Dim, FontWeights.Bold); th.Margin = new Thickness(0, 8, 0, 2); box.Children.Add(th);
                foreach (var t in tg.OrderBy(x => SafeHero(J.S(x, "id")) == SafeHero(meId) ? 0 : 1))
                {
                    var h = Get(J.S(t, "id")); if (h == null) continue;
                    var row = U.Row();
                    if (meGuessed && liveStatus == "in_game" && SafeHero(h.Id) == SafeHero(meId)) row.Children.Add(ProvisionalMark(h));
                    var av = U.Avatar(h, 22); av.Margin = new Thickness(0, 0, 8, 0); row.Children.Add(av);
                    var tx = U.T(h.Name + ":  " + F1s(J.N(t, "tk")) + "+ kills  ·  under " + F1s(J.N(t, "td")) + " deaths" + (J.N(t, "ta") >= 0.5 ? "  ·  " + F1s(J.N(t, "ta")) + "+ assists" : ""), 12.5, P.Text);   // no "0+ assists" target
                    tx.VerticalAlignment = VerticalAlignment.Center; row.Children.Add(tx);
                    row.ToolTip = (J.S(t, "from") == "good" ? "What you average in your good games on " + h.Name + " (Impact Score 60 or more)" : "The better quarter of your games on " + h.Name)
                        + ". Your usual: " + F1s(J.N(t, "k")) + " kills, " + F1s(J.N(t, "d")) + " deaths, " + F1s(J.N(t, "a")) + " assists per 10 minutes, over your last " + J.S(t, "g") + " games.";
                    row.Margin = new Thickness(0, 2, 0, 2); box.Children.Add(row);
                }
            }
            var b = new Border { Child = box, Tag = "live:ingame", Background = P.B("#4CCB92", 0.06), BorderBrush = P.B("#4CCB92", 0.3), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 0, 0, 8) };
            sp.Children.Add(b);
        }

        // 1.6.5: while you're in a match no stats arrive (the public status only says "in a match"), so the live Impact is a labelled
        // projection: your usual score on this hero (or overall), with the confidence of how many games it rests on. It is replaced by
        // the real score once the game is listed (LAST GAME).
        internal static string ProvisionalText(double heroAvg, int heroGames, double allAvg, int allGames, string heroName)
        {
            bool useHero = !double.IsNaN(heroAvg) && heroGames >= 3;
            double v = useHero ? heroAvg : allAvg; int n = useHero ? heroGames : allGames;
            if (double.IsNaN(v) || n < 1) return null;
            string conf = n >= 20 ? "medium" : n >= 8 ? "low" : "rough";
            return "Impact so far: about " + Math.Round(v) + " (PROVISIONAL · your usual" + (useHero ? " on " + heroName : "") + " over " + n + (n == 1 ? " game" : " games") + " · " + conf + " confidence). The real score comes with the game's stats after it ends.";
        }
        UIElement LiveProvisionalLine()
        {
            var ie = J.G(J.G(D, "player"), "ie"); if (ie == null) return null;
            var h = meGuessed ? Get(meId) : null;
            var he = h == null ? null : J.A(ie, "heroes").FirstOrDefault(x => J.S(x, "id") == SafeHero(h.Id));
            string t = ProvisionalText(he == null ? double.NaN : J.N(he, "v"), he == null ? 0 : (int)J.N(he, "g"), J.N(ie, "avg"), (int)J.N(ie, "n"), h == null ? "" : h.Name);
            if (t == null) return null;
            var tb = U.T(t, 12.5, P.Yellow); tb.TextWrapping = TextWrapping.Wrap; tb.Margin = new Thickness(0, 4, 0, 0); tb.Tag = "impact:provisional";
            return tb;
        }

        // ---------------------------------------------------------------- UI
        UIElement LiveCard()
        {
            liveHost = new Border();
            RenderLive();
            StartLiveTimer();
            if (!SelfTest && uidOk.IsMatch(J.S(cfg, "player_id")) && (DateTime.Now - liveChecked).TotalSeconds > 90) Dispatcher.BeginInvoke(new Action(() => LiveCheck(false)), DispatcherPriority.Background);
            var c = U.Card(liveHost); return c;   // the default 7 margin lines it up with the cards below
        }

        static string LiveAgo(double unix)
        {
            if (double.IsNaN(unix) || unix <= 0) return "";
            return AgoText((DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds - unix);
        }

        // Many things ask for a redraw at once (a check starts, ends, three replay codes load, an error note...). Each one rebuilt the
        // whole panel (plan chips, 10 rows), which showed as flicker. Now they are merged into one redraw per burst.
        bool liveRenderQueued;
        void RenderLive()
        {
            if (SelfTest) { RenderLiveNow(); return; }
            if (liveRenderQueued) return;
            liveRenderQueued = true;
            Dispatcher.BeginInvoke(new Action(() => { liveRenderQueued = false; RenderLiveNow(); }), System.Windows.Threading.DispatcherPriority.Background);
        }
        void RenderLiveNow()
        {
            if (OnMatches206) FillGames();
            if (liveHost == null) { FillInspect(); return; }   // 2.1: the GAMES page has only the list and the match page
            // a status check (every 60-120 s) must not rebuild the card while you're typing a bookmark note: hold the redraw until
            // the note box loses focus (QC 1.6.0)
            if (!SelfTest && replayNoteBox != null && replayNoteBox.IsKeyboardFocusWithin) { liveRenderHeld = true; return; }
            replayNoteBox = null;
            var sp = new StackPanel();
            if (!RvLiveOn)   // 2.0.6: no live match = nothing about a match here; what to play is Heroes > Counter pick
            {
                HowToSection(sp); liveHost.Child = sp; FillMatchLists(sp, false); return;
            }
            sp.Children.Add(U.Section("Live match"));
            string uid = J.S(cfg, "player_id");
            if (!uidOk.IsMatch(uid))
            {
                var nu = EmptyState("Add your Marvel Rivals UID", "Your live status, replay codes and scoreboards show here once Timestream knows your UID. Counter pick works without it.", ActUid(), ActCounter()); nu.Margin = new Thickness(0, 0, 0, 8);
                sp.Children.Add(nu); PlanSection(sp); HowToSection(sp);
                liveHost.Child = sp; FillMatchLists(sp, false); return;
            }

            // status line
            string st = liveStatus; Brush dot = P.Dim2; string label;
            if (liveChecked == DateTime.MinValue) label = liveBusy ? "Checking…" : "Not checked yet";
            else if (liveErr != "") { label = "Couldn't check: " + liveErr; dot = P.Orange; }
            else if (st == "in_game") { label = "IN A MATCH" + (liveGameStart != DateTime.MinValue ? "  ·  " + Math.Max(1, (int)Math.Round((DateTime.Now - liveGameStart).TotalMinutes)) + " min" : "") + (liveParty > 1 ? "  ·  party of " + liveParty : ""); dot = P.Green; }
            else if (st == "in_game_old") { label = "Last seen in a match (RivalsVision's status is a few minutes old)"; dot = P.Dim2; }
            else if (st == "in_team") { label = "In a team" + (liveParty > 1 ? " of " + liveParty : "") + ", not in a match"; dot = P.Blue; }
            else if (st == "in_lobby") { label = "In the lobby"; dot = P.Blue; }
            else if (st == "offline" || !liveOnline) { label = "Offline"; }
            else label = st == "" ? "Online" : st.Replace('_', ' ');
            var stRow = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var btns = U.Row();
            btns.Children.Add(U.Button(liveBusy ? "Checking…" : "⟳ Check now", () => LiveCheck(true)));
            var lp = U.Button("Live page ↗", () => Open(RvBase + "/player/" + uid + "/live"));
            lp.ToolTip = "Opens your live match on RivalsVision in your browser (both teams while you're in a match).";
            btns.Children.Add(lp);
            DockPanel.SetDock(btns, Dock.Right); stRow.Children.Add(btns);
            var dotEl = new System.Windows.Shapes.Ellipse { Width = 10, Height = 10, Fill = dot, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            var stText = U.T(label, 15, st == "in_game" && liveErr == "" ? P.Green : P.Text, FontWeights.Bold); stText.VerticalAlignment = VerticalAlignment.Center;
            var when = U.T(liveChecked == DateTime.MinValue ? "" : "   checked " + AgoText((DateTime.Now - liveChecked).TotalSeconds), 11.5, P.Dim2); when.VerticalAlignment = VerticalAlignment.Center;
            stRow.Children.Add(U.Row(dotEl, stText, when));
            sp.Children.Add(stRow);
            string howFull = LiveTrackerOn ? "From your public RivalsVision profile, the same page Timestream already reads. Nothing is read from the game. Checks every 60 seconds while Marvel Rivals is running and every 10 minutes otherwise (Settings > Match turns this off)."
                : "From your public RivalsVision profile, the same page Timestream already reads. Nothing is read from the game. The automatic tracker is off (Settings > Match): it checks only while this tab is open and Timestream is in front, at most every 10 minutes.";
            var how = U.T("ⓘ Public profile only, nothing read from the game · " + (LiveTrackerOn ? "every 60 s while Marvel Rivals runs" : "tracker off: checks while this tab is open"), 11.5, P.Dim2);
            how.ToolTip = howFull; how.Cursor = System.Windows.Input.Cursors.Help; how.Tag = "live:how";
            how.TextWrapping = TextWrapping.Wrap; how.Margin = new Thickness(18, 0, 0, 6); sp.Children.Add(how);
            if (liveNote != "") { var nt = U.T(liveNote, 12.5, liveNoteBrush ?? P.Dim, FontWeights.SemiBold); nt.TextWrapping = TextWrapping.Wrap; nt.Margin = new Thickness(0, 0, 0, 8); sp.Children.Add(nt); }
            LiveSessionStrip(sp);   // 1.6.5: this session at a glance
            if (liveErr != "" || st == "in_game" || st == "in_game_old") LiveNoIdStrip(sp, st);   // 1.6.9: no live match ID yet: a status strip, never empty rows
            if (st == "in_game" && liveErr == "") LiveInGamePanel(sp);

            PlanSection(sp); HowToSection(sp);

            liveHost.Child = sp; FillMatchLists(sp, true);
        }

        // 1.6.8 MATCH overhaul: RECENT MATCHES and SAVED REPLAYS are their own cards (MatchPage makes the hosts); with no host (or
        // live match off / no UID) they still show: both are local data (replays.json, the last refresh's list)
        Border liveRecentHost, liveSavedHost; bool recentListTest;   // 2.1: your games are listed on GAMES only; the old list is drawn for the old live-match self-tests
        void FillMatchLists(StackPanel liveSp, bool live)
        {
            var rsp = liveRecentHost != null ? new StackPanel() : liveSp;
            var ssp = liveSavedHost != null ? new StackPanel() : liveSp;
            if (ReplaySaved.Values.Any(KeptByYou206)) SavedReplaysSection(ssp);
            else if (liveSavedHost != null) { var e = U.T(live ? "Press ☆ Save on a game, or add a ⏱ note, to keep it here with your tags, notes and video." : "Press ☆ Save on a game, or write a note on it, and it stays here.", 12.5, P.Dim); e.TextWrapping = TextWrapping.Wrap; ssp.Children.Add(U.T("Saved games", 15, P.Text, FontWeights.SemiBold, true)); ssp.Children.Add(e); }
            if (liveRecentHost != null) RecentSection(rsp);   // 2.0.6: your saved games, live match or not
            if (liveRecentHost != null) liveRecentHost.Child = rsp;
            if (liveSavedHost != null) liveSavedHost.Child = ssp;
            FillInspect();   // 1.6.9 match breakdown (local data, works with live match off too)
        }
        void RecentSection(StackPanel sp)
        {

            // recent matches
            var list = LiveList();
            var rhd = new DockPanel { Margin = new Thickness(0, 0, 0, 4), Tag = "live:recent" };
            var rh = U.T("Your recent matches", 12, P.Dim, FontWeights.Bold); rh.VerticalAlignment = VerticalAlignment.Center;
            Panel pills = U.Wrap();   // 1.6.8 overhaul: the pills sit under the title, left, at every width
            pills.Margin = new Thickness(0, 0, 0, 4); rhd.Children.Add(rh);
            foreach (var f in new[] { "All", "Ranked", "Quick Play", "Saved", "Solo", "Duo", "Stack" })
            {
                string ff = f; bool on = liveFilter == f;
                var pill = U.SubTab(f + "  " + LiveFilterRows(list, f).Count, on, () => { liveFilter = ff; RenderLive(); }, 11);   // CBI 6
                pill.Margin = new Thickness(0, 0, 6, 4); pill.Tag = "live:filter:" + f; pills.Children.Add(pill);
            }
            sp.Children.Add(rhd);
            sp.Children.Add(pills);
            var shown = LiveFilterRows(list, liveFilter);
            if (list.Count == 0) sp.Children.Add(U.T(liveBusy ? "Loading your matches…" : RvLiveOn ? "No matches yet. Press Check now after a game." : "No matches yet.", 13, P.Dim));
            else if (shown.Count == 0) sp.Children.Add(U.T("None of your recent matches are " + (liveFilter == "Saved" ? "saved (☆ Save keeps one)." : liveFilter == "Solo" || liveFilter == "Duo" || liveFilter == "Stack" ? "tagged " + liveFilter.ToUpperInvariant() + " (the chip on each game sets it)." : liveFilter + "."), 13, P.Dim));
            foreach (var r in shown.Take(liveShowAll ? 25 : 10)) sp.Children.Add(LiveRow(r, false));
            if (shown.Count > 10)   // 1.6.8: SHOW MORE, 10 <-> all 25 RivalsVision lists
            {
                var more = U.Button(liveShowAll ? "Show less" : "Show more (" + Math.Min(25, shown.Count) + ")", () => { liveShowAll = !liveShowAll; RenderLive(); });
                more.Tag = "live:more"; var mr = U.Row(more); mr.Margin = new Thickness(-5, 6, 0, 0); sp.Children.Add(mr);
            }
            var pn = U.T(!RvLiveOn ? "Your own saved games. Other players are never stored." : "Replay codes and scoreboards come from RivalsVision's public match pages. Only your own matches' codes are saved (data\\replays.json); other players' names and numbers are shown, never stored.", 11, P.Dim2);
            pn.TextWrapping = TextWrapping.Wrap; pn.Margin = new Thickness(0, 8, 0, 0); sp.Children.Add(pn);
        }

        // ---- 1.6.5 MATCH tab: filter pills over YOUR RECENT MATCHES, and this session's strip
        string liveFilter = "All"; bool liveShowAll;
        List<LiveMatchRow> LiveFilterRows(List<LiveMatchRow> all, string f)
        {
            if (f == "Ranked") return all.Where(r => r.Mode.IndexOf("ranked", StringComparison.OrdinalIgnoreCase) >= 0 || r.Mode.IndexOf("competitive", StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            if (f == "Quick Play") return all.Where(r => r.Mode.IndexOf("quick", StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            if (f == "Saved") return all.Where(r => KeptByYou206(r.Id)).ToList();
            if (f == "Solo" || f == "Duo" || f == "Stack") return PartyFilterRows(all, f.ToLowerInvariant());
            return all;
        }
        internal static string SessionStripText(int w, int l, int k, int d, int a, double mins)
        {
            int n = w + l; if (n == 0) return "";
            return n + (n == 1 ? " game" : " games") + "  ·  " + w + "W " + l + "L" + "  ·  " + k + "/" + d + "/" + a + " (K/D " + (d > 0 ? ((double)k / d).ToString("0.0", CultureInfo.InvariantCulture) : k.ToString(CultureInfo.InvariantCulture)) + ")"
                + (mins >= 1 ? "  ·  " + Math.Round(mins) + " min played" : "");
        }
        void LiveSessionStrip(StackPanel sp)
        {
            double s0 = ToUnix(liveSessionStart) - 5 * 60;
            var sess = (liveRows ?? new List<LiveMatchRow>()).Where(r => r.T >= s0).ToList();
            string t = SessionStripText(sess.Count(r => r.Out == "win"), sess.Count(r => r.Out == "loss"), sess.Sum(r => r.K), sess.Sum(r => r.D), sess.Sum(r => r.A), sess.Sum(r => double.IsNaN(r.Dur) ? 0 : r.Dur) / 60);
            if (t == "") return;
            var strip = new Border { Background = P.Panel2, CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 0, 8), Tag = "live:session",
                Child = U.Row(U.T("THIS SESSION  ", 11.5, P.Dim, FontWeights.Bold), U.T(t, 12.5, P.Text)) };
            sp.Children.Add(strip);
        }

        // ---- replay bookmarks (roadmap 4): each ☆ SAVE'd code can carry tags and a short note, kept with it in data\replays.json
        // ("tags": [..], "note": ".."). Only on this PC. The filter row shows the tags in use with how many codes have each.
        static readonly string[] ReplayTagSet = { "Good game", "Bad game", "Learn from it", "Clutch", "Throw", "Review later" };
        string replayFilter = "", replayEdit = ""; TextBox replayNoteBox; bool liveRenderHeld;
        static List<string> ReplayTags(object v) { return J.A(v, "tags").Select(o => Convert.ToString(o, CultureInfo.InvariantCulture)).Where(t => t != "").ToList(); }
        void SetReplayTag(string id, string tag, bool on)
        {
            var v = J.G(ReplaySaved, id) as Dictionary<string, object>; if (v == null) return;
            var tags = ReplayTags(v); tags.Remove(tag); if (on) tags.Add(tag);
            v["tags"] = ReplayTagSet.Where(tags.Contains).Cast<object>().ToArray();
            SaveReplays(); RenderLive();
        }
        void SetReplayNote(string id, string note)
        {
            var v = J.G(ReplaySaved, id) as Dictionary<string, object>; if (v == null) return;
            note = (note ?? "").Replace("\r", " ").Replace("\n", " ").Trim(); if (note.Length > 200) note = note.Substring(0, 200);
            v["note"] = note; SaveReplays();
        }
        void SavedReplaysSection(StackPanel sp)
        {
            var head = new DockPanel { Margin = new Thickness(0, 6, 0, 4) };
            var sh = U.T("Saved games", 15, P.Text, FontWeights.SemiBold, true); sh.VerticalAlignment = VerticalAlignment.Center;
            var all = ReplaySaved.Where(kv => KeptByYou206(kv.Value)).OrderByDescending(kv => J.N(kv.Value, "t")).ToList();
            var inUse = ReplayTagSet.Select(t => new { t, n = all.Count(kv => ReplayTags(kv.Value).Contains(t)) }).Where(x => x.n > 0).ToList();
            if (replayFilter != "" && !inUse.Any(x => x.t == replayFilter)) replayFilter = "";
            var filt = U.Wrap(); filt.Tag = "replays:filter";
            if (inUse.Count > 0)
            {
                Action<string, string> fb = (label, tag) =>
                {
                    var b = U.Chip(label, replayFilter == tag ? P.Black : P.Dim, replayFilter == tag ? (Brush)P.Yellow : P.Panel2, null, 11.5);
                    b.Cursor = System.Windows.Input.Cursors.Hand; U.Click(b, () => { replayFilter = tag; RenderLive(); }); filt.Children.Add(b);
                };
                fb("ALL " + all.Count, "");
                foreach (var x in inUse) fb(x.t + " " + x.n, x.t);
            }
            DockPanel.SetDock(sh, Dock.Left); head.Children.Add(sh);
            filt.Margin = new Thickness(12, 0, 0, 0); head.Children.Add(filt);
            sp.Children.Add(head);
            foreach (var kv in all.Where(kv => replayFilter == "" || ReplayTags(kv.Value).Contains(replayFilter)))
            {
                string id = kv.Key; var v = kv.Value;
                var row = new LiveMatchRow { Id = id, T = J.N(v, "t"), Map = J.S(v, "map"), Mode = J.S(v, "mode"), Hero = J.S(v, "hero"), Out = J.S(v, "out"),
                    K = (int)Math.Max(0, J.N(v, "k")), D = (int)Math.Max(0, J.N(v, "d")), A = (int)Math.Max(0, J.N(v, "a")), HasReplay = true };
                sp.Children.Add(LiveRow(row, true));
                // tags + note under the row, and the editor when open
                var tags = ReplayTags(v); string note = J.S(v, "note");
                var line = U.Wrap(); line.Margin = new Thickness(34, 0, 0, 4); line.Tag = "replays:tags";
                foreach (var t in tags) line.Children.Add(U.Chip(t, P.Text, P.Panel2, null, 11));
                if (note != "") { var nt = StampText("“" + note + "”", id, 12, P.Dim); nt.VerticalAlignment = VerticalAlignment.Center; nt.Margin = new Thickness(0, 0, 8, 0); nt.TextWrapping = TextWrapping.Wrap; line.Children.Add(nt); }
                bool editing = replayEdit == id;
                var eb = U.Button(editing ? "Done" : (tags.Count + note.Length == 0 ? "+ Tags / note" : "Edit"), () => { replayEdit = editing ? "" : id; RenderLive(); });
                line.Children.Add(eb);
                sp.Children.Add(line);
                VaultMarksInto(sp, id, replayEdit == id);   // 1.6.5 timestamped notes
                if (editing)
                {
                    var ed = new StackPanel { Margin = new Thickness(34, 0, 0, 8), Tag = "replays:editor" };
                    var tw = U.Wrap();
                    foreach (var t in ReplayTagSet)
                    {
                        string tt = t; bool on = tags.Contains(t);
                        var c = U.Chip((on ? "✓ " : "+ ") + t, P.Text, on ? (Brush)P.Sel : P.Panel2, null, 11.5);
                        c.Cursor = System.Windows.Input.Cursors.Hand; U.Click(c, () => SetReplayTag(id, tt, !on)); tw.Children.Add(c);
                    }
                    ed.Children.Add(tw);
                    var tb = new TextBox { Text = note, FontSize = 13, MaxLength = 200, Padding = new Thickness(6, 4, 6, 4) };
                    replayNoteBox = tb;
                    tb.LostKeyboardFocus += (s0, e0) => { SetReplayNote(id, tb.Text); if (liveRenderHeld) { liveRenderHeld = false; RenderLive(); } };
                    tb.KeyDown += (s0, e0) => { if (e0.Key == System.Windows.Input.Key.Enter) { SetReplayNote(id, tb.Text); replayEdit = ""; RenderLive(); } };
                    var f = U.Field(tb); f.Margin = new Thickness(0, 4, 0, 0); f.Width = 520; f.MaxWidth = 520; f.HorizontalAlignment = HorizontalAlignment.Left;   // looks like an input even when empty
                    ed.Children.Add(U.T("Note (what to watch for in this replay; Enter saves)", 11.5, P.Dim2)); ed.Children.Add(f);
                    sp.Children.Add(ed);
                }
            }
        }

        UIElement LiveRow(LiveMatchRow r, bool savedList)
        {
            var col = new StackPanel { Margin = new Thickness(0, 2, 0, 2) };
            var row = new DockPanel { LastChildFill = true };
            string code = RvLiveOn || ReplaySaved.ContainsKey(r.Id) ? CodeFor(r.Id) : ""; if (code == "" && savedList) code = J.S(J.G(ReplaySaved, r.Id), "code");
            bool fetching = liveFetching.Contains(r.Id), open = liveOpen == r.Id, saved = KeptByYou206(r.Id);
            var right = U.Row();
            if (code != "")
            {
                var ct = U.T(code, 12, P.Dim, FontWeights.SemiBold); ct.FontFamily = P.Mono; ct.VerticalAlignment = VerticalAlignment.Center; ct.Margin = new Thickness(0, 0, 4, 0);
                ct.ToolTip = "Replay code. In Marvel Rivals: Career → Replays → enter the code."; right.Children.Add(ct);
                right.Children.Add(RowAct("Copy", () => CopyCode(code)));
            }
            else if (!r.HasReplay) right.Children.Add(U.T("no replay   ", 12, P.Dim2));
            else if (RvLiveOn) right.Children.Add(RowAct(fetching ? "Getting…" : "Get code", () => LoadBoard(r.Id, false)));
            var star = RowAct(saved ? "★ Saved" : "☆ Save", () => ToggleSaved(r)); star.ToolTip = saved ? "Remove from your saved replays." : "Keep this replay code in your saved list."; right.Children.Add(star);
            if (RvLiveOn || liveBoards.ContainsKey(r.Id)) right.Children.Add(RowAct(open ? "▾ Scoreboard" : "▸ Scoreboard", () => { if (open) { liveOpen = ""; RenderLive(); } else LoadBoard(r.Id, true); }));
            { var bk = RowAct(inspectId == r.Id ? "● Breakdown" : "▸ Breakdown", () => InspectGame(r.Id, "analysis")); bk.Tag = "live:breakdown"; bk.ToolTip = "Open this game: the review, your numbers and your notes."; right.Children.Add(bk); }
            // 1.6.8 overhaul: the code and its small buttons sit right after the game (no wide gap), or on their own line when narrow

            string hsrc; var segs = SegsOf(r.Id, r.Hero, out hsrc);   // 1.6.8: one hero rule for MATCH and STATS (MatchHeroes.cs)
            var h = Get(segs.Count > 0 ? segs[0].Id : r.Hero);
            Brush oc = r.Out == "win" ? P.Green : r.Out == "loss" ? P.Red : P.Dim;
            var left = U.Row();
            if (h != null) { var av = U.Avatar(h, 26); av.Margin = new Thickness(0, 0, 8, 0); left.Children.Add(av); }
            var info = U.Col(
                U.Row(U.T(r.Out == "win" ? "WIN" : r.Out == "loss" ? "LOSS" : r.Out == "" ? "—" : r.Out.ToUpperInvariant(), 12.5, oc, FontWeights.Bold),
                      U.T(h == null && r.K + r.D + r.A == 0 ? "   stats still processing" : "   " + SegsText(segs, hsrc) + "   " + r.K + "/" + r.D + "/" + r.A, 12.5, h == null && r.K + r.D + r.A == 0 ? P.Dim : hsrc == "inferred" ? P.Dim : P.Text),
                      h == null && r.K + r.D + r.A == 0 ? (UIElement)new Border() : HeroEditButton(r.Id),
                      savedList ? (UIElement)new Border() : QuickMarkButton(r.Id),   // 1.6.8 Phase 3 quick timestamped notes
                      PartyChip(r.Id, r.Map, r.T, RenderLive)),   // 1.6.7 solo / duo / stack
                U.Row(U.T((r.Map != "" ? r.Map : "Unknown map") + (r.Mode != "" ? "  ·  " + r.Mode : "") + (r.T > 0 ? "  ·  " + LiveAgo(r.T) : ""), 11.5, P.Dim), RowMarkers(r.Id)));
            if (saved && !savedList)
            {
                var sv = J.G(ReplaySaved, r.Id); var tg = ReplayTags(sv); string nt = J.S(sv, "note");
                if (tg.Count > 0 || nt != "") { var tl = U.T((tg.Count > 0 ? "🏷 " + string.Join(", ", tg) : "") + (nt != "" ? (tg.Count > 0 ? "  ·  " : "") + "“" + nt + "”" : ""), 11.5, P.Yellow); tl.TextTrimming = TextTrimming.CharacterEllipsis; info.Children.Add(tl); }
            }
            left.Children.Add(info);
            var ie = RowImpact(r.Id); if (ie != null) left.Children.Insert(1, ie);
            row.Children.Add(left);
            if (!narrow) { right.Margin = new Thickness(24, 0, 0, 0); right.VerticalAlignment = VerticalAlignment.Center; left.Children.Add(right); }
            col.Children.Add(row);
            { var hl206 = RowHeadline206(r); if (hl206 != null) col.Children.Add(hl206); }   // 2.0.6 (Pass206.cs): its own line, so the buttons stay lined up
            if (heroEdit == r.Id) col.Children.Add(HeroEditor(r.Id, r.Hero));   // 1.6.8 inline hero fix
            if (markAdd == r.Id && !savedList) col.Children.Add(QuickMarks(r.Id));   // 1.6.8 quick notes + your video
            if (narrow) { right.Margin = new Thickness(34, 2, 0, 6); col.Children.Add(right); }
            LiveBoard b;
            if (open && liveBoards.TryGetValue(r.Id, out b)) col.Children.Add(BoardView(b, r.Id));
            else if (open && fetching) col.Children.Add(U.T("      Loading the scoreboard…", 12, P.Dim));
            var wrap = new Border { Child = col, Background = open ? P.Panel2 : null, CornerRadius = new CornerRadius(6), Padding = new Thickness(6, 2, 6, 2), Margin = new Thickness(-6, 0, -6, 0) };
            return wrap;
        }

        static Border RowAct(string text, Action a) { var b = U.SubTab(text, false, a, 11); b.Margin = new Thickness(0, 0, 4, 0); b.VerticalAlignment = VerticalAlignment.Center; return b; }
        // the game's Impact Score from the last build (data.json player.recent[].ie), a small coloured box before the hero
        FrameworkElement RowImpact(string id)
        {
            var rec = J.A(J.G(D, "player"), "recent").FirstOrDefault(x => J.S(x, "id") == id); double v = J.N(rec, "ie");
            if (double.IsNaN(v)) return null;
            var b = new Border { Width = 34, Height = 26, CornerRadius = new CornerRadius(4), Background = P.Panel2, BorderBrush = IeBrush(v), BorderThickness = new Thickness(1.5), Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Top, Tag = "live:ie", ToolTip = "Impact Score " + Math.Round(v) + " / 100 (the match page and You > Stats have the details)",
                Child = new TextBlock { Text = Math.Round(v).ToString(CultureInfo.InvariantCulture), Foreground = IeBrush(v), FontWeight = FontWeights.Bold, FontSize = 13, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            return b;
        }
        // ⏱ notes, ☠ death causes and events you logged on this game
        UIElement RowMarkers(string id)
        {
            var marks = J.A(J.G(ReplaySaved, id), "marks").ToList(); var mom = J.A(LoadMomentsCached(), id).ToList();
            int notes = marks.Count, deaths = marks.Count(x => DeathKinds.Contains(J.S(x, "dc"))) + mom.Count(x => DeathKinds.Contains(J.S(x, "k"))), evs = mom.Count(x => J.N(x, "ev") == 1);
            bool vid = VideoOf(id) != "";
            string t = (notes > 0 ? "   ⏱ " + notes : "") + (deaths > 0 ? "   ☠ " + deaths : "") + (evs > 0 ? "   ⚡ " + evs : "") + (vid ? "   ▶" : "");
            if (t == "") return new Border();
            var tb = U.T(t, 11.5, P.Yellow); tb.Tag = "live:markers"; tb.ToolTip = (notes > 0 ? notes + " timestamped notes. " : "") + (deaths > 0 ? deaths + " deaths tagged. " : "") + (evs > 0 ? evs + " replay events. " : "") + (vid ? "Your video is attached. " : "") + "⏱ opens them.";
            return tb;
        }
        Dictionary<string, object> momentsCache; DateTime momentsCacheAt;
        Dictionary<string, object> LoadMomentsCached() { if (momentsCache == null || (DateTime.Now - momentsCacheAt).TotalSeconds > 5) { momentsCache = LoadMoments(); momentsCacheAt = DateTime.Now; } return momentsCache; }

        UIElement BoardView(LiveBoard b, string id)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 8, 0, 6) };
            int me = b.MyCamp >= 0 ? b.MyCamp : 0, them = 1 - me;
            var head = U.Row(U.T("Score  " + b.Score[me] + " – " + b.Score[them], 13, P.Text, FontWeights.Bold));
            if (b.Bans.Count > 0)
            {
                head.Children.Add(U.T("      Bans  ", 12, P.Dim));
                foreach (var ban in b.Bans)
                {
                    var bh = Get(SafeHero(J.S(ban, "hero_id"))); if (bh == null) continue;
                    var a = U.Avatar(bh, 20); a.Margin = new Thickness(0, 0, 3, 0); a.Opacity = 0.75; ((FrameworkElement)a).ToolTip = bh.Name; head.Children.Add(a);
                }
            }
            sp.Children.Add(head);
            // v1.7 (user): DAMAGE and HEALING use the free width with a thin bar each (scaled to the highest in this match); your row is highlighted.
            // Numbers come only from this board (already loaded, memory only).
            double[] w = { 30, 200, 80, -1, -1, 150 };
            object rv206 = b.MyCamp >= 0 ? ReviewOf206(id) : null; if (J.A(rv206, "all").Length == 0) rv206 = null; string bt206 = boardTab206;   // 2.0.6: the page's three views (Review206.cs)
            string c1 = bt206 == "damage" ? "damage" : bt206 == "healing" ? "healing" : "damage", c2 = bt206 == "damage" ? "damage_taken" : bt206 == "healing" ? "damage_taken" : "healing";
            string[] hd = { "", "PLAYER", bt206 == "damage" ? "FINAL HITS" : bt206 == "healing" ? "ASSISTS" : "K/D/A", c1 == "damage" ? "DAMAGE" : "HEALING", c2 == "healing" ? "HEALING" : "DAMAGE TAKEN", "RANK" };
            bool place206 = J.A(rv206, "all").Any(x => !double.IsNaN(J.N(x, "p"))); if (rv206 != null) { w = w.Concat(place206 ? new double[] { 88, 56 } : new double[] { 88 }).ToArray(); hd = hd.Concat(place206 ? new[] { "FIGHT RATING", "PLACE" } : new[] { "FIGHT RATING" }).ToArray(); }   // ranked games carry no place
            if (rv206 != null && narrow) { w[1] = 140; w[2] = 70; w[5] = 84; w[6] = 62; hd[6] = "RATING"; if (place206) w[7] = 42; }   // a narrow window: the new columns must not squeeze damage and healing out
            var tb206 = U.Wrap(); tb206.Margin = new Thickness(0, 8, 0, 0); foreach (var o in new[] { new[] { "overview", "OVERVIEW" }, new[] { "damage", "DAMAGE" }, new[] { "healing", "HEALING" } }) { string k = o[0]; var x = U.SubTab(o[1], bt206 == k, () => { boardTab206 = k; RenderLive(); }, 11); x.Tag = "board:tab:" + k; tb206.Children.Add(x); }
            sp.Children.Add(tb206);
            Func<Grid> newRow = () => { var g = new Grid { Margin = new Thickness(6, 1, 6, 1) }; foreach (var x in w) g.ColumnDefinitions.Add(new ColumnDefinition { Width = x < 0 ? new GridLength(-x, GridUnitType.Star) : new GridLength(x) }); return g; };
            Func<string, double> maxOf = k => Math.Max(1, b.Players.Select(p => J.N(J.G(p, "stats"), k)).Where(v => !double.IsNaN(v)).DefaultIfEmpty(0).Max());
            double maxDmg = maxOf(c1), maxHeal = maxOf(c2);
            foreach (int camp in new[] { me, them })
            {
                var ps = b.Players.Where(p => (int)Math.Max(-1, J.N(p, "camp")) == camp).ToList(); if (ps.Count == 0) continue;
                var th = U.T((camp == me && b.MyCamp >= 0 ? "YOUR TEAM" : camp == me ? "TEAM 1" : "OTHER TEAM") + (b.Winner == camp ? "  ·  WON" : b.Winner >= 0 ? "  ·  LOST" : ""), 12, camp == me ? P.Blue : P.Red, FontWeights.Bold);
                th.Margin = new Thickness(0, 8, 0, 2); sp.Children.Add(th);
                var hg = newRow(); for (int i = 0; i < hd.Length; i++) { var t = U.T(hd[i], 10.5, P.Dim2, FontWeights.Bold); Grid.SetColumn(t, i); hg.Children.Add(t); }
                sp.Children.Add(new Border { Child = hg, BorderThickness = new Thickness(3, 0, 0, 0), BorderBrush = Brushes.Transparent });
                foreach (var p in ps)
                {
                    var g = newRow(); var st = J.G(p, "stats");
                    var heroIds = J.A(p, "heroes").Select(x => SafeHero(J.S(x, "id"))).Where(x => x != "").Distinct().ToList(); if (heroIds.Count == 0) heroIds.Add(SafeHero(J.S(p, "hero")));
                    var h0 = Get(heroIds[0]);
                    if (h0 != null) { var av = U.Avatar(h0, 22); Grid.SetColumn(av, 0); g.Children.Add(av); }
                    bool isMe = J.S(p, "uid") == J.S(cfg, "player_id");
                    object ln206 = rv206 == null ? null : Review206.LineOf(rv206, camp == me ? 1 : 0, heroIds);
                    string heroNames = string.Join(", ", heroIds.Select(Get).Where(x => x != null).Select(x => x.Name));
                    var nm = U.Col(U.T(J.S(p, "name") + (J.S(p, "award") != "" ? "  · " + J.S(p, "award") : ""), 12.5, isMe ? P.Yellow : P.Text, isMe ? FontWeights.Bold : FontWeights.Normal), heroIds.Count > 1 || J.A(ln206, "hs").Length > 1 ? Heroes206(ln206, heroIds, 18) : U.T(heroNames, 10.5, P.Dim2));   // everyone's swaps, as icons
                    Grid.SetColumn(nm, 1); g.Children.Add(nm);
                    Func<string, string> num = k => { double v = J.N(st, k); return double.IsNaN(v) ? "—" : v.ToString("#,0", CultureInfo.InvariantCulture); };
                    var cells = new[] { bt206 == "damage" ? num("final_hits") : bt206 == "healing" ? num("assists") : num("kills") + "/" + num("deaths") + "/" + num("assists"), num(c1), num(c2), J.S(J.G(p, "rank"), "name") };
                    if (rv206 != null) { double pl206 = J.N(ln206, "p"); cells = cells.Concat(place206 ? new[] { Sg206(J.N(ln206, "i"), "0.00"), double.IsNaN(pl206) ? "—" : "#" + pl206 } : new[] { Sg206(J.N(ln206, "i"), "0.00") }).ToArray(); }
                    Brush barB = isMe ? (Brush)P.Yellow : camp == me && b.MyCamp >= 0 ? (Brush)P.Blue : P.Red;
                    for (int i = 0; i < cells.Length; i++)
                    {
                        var t = U.T(cells[i], 12, i == 4 ? Tone206(J.N(ln206, "i")) : i == 3 ? P.Dim : P.Text, isMe && i < 3 || i == 4 ? FontWeights.SemiBold : FontWeights.Normal); t.VerticalAlignment = VerticalAlignment.Center;
                        FrameworkElement cell = t;
                        if (i == 1 || i == 2)
                        {
                            double v = J.N(st, i == 1 ? c1 : c2);
                            var cc = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0), Tag = "board:bar" }; cc.Children.Add(t);
                            var bar = U.Bar(double.IsNaN(v) ? 0 : v / (i == 1 ? maxDmg : maxHeal), barB, 3); bar.Margin = new Thickness(0, 2, 0, 0); bar.Opacity = isMe ? 1 : 0.75; cc.Children.Add(bar);
                            cell = cc;
                        }
                        Grid.SetColumn(cell, i + 2); g.Children.Add(cell);
                    }
                    // your row: a soft yellow band with a yellow edge; every row has the same border width, so the columns stay aligned
                    var rowB = new Border { Child = g, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(3, 0, 0, 0), Padding = new Thickness(0, 2, 0, 2),
                        BorderBrush = isMe ? (Brush)P.Yellow : Brushes.Transparent, Background = isMe ? P.B("#F1D08A", 0.08) : Brushes.Transparent, Tag = isMe ? "board:me" : "board:row" };
                    sp.Children.Add(rowB);
                }
            }
            var bt = U.Row();
            if (b.Code != "") bt.Children.Add(U.Button("Copy replay code", () => CopyCode(b.Code)));
            // 1.7.0-local: your own data comes first; the website is an explicit fallback (opens your browser, nothing is fetched by Timestream)
            // 2.0: the website link sits behind an opt-in "⋯" toggle (collapsed by default)
            bool rvOpen = boardMoreOpen == id;
            var more = U.Button(rvOpen ? "⋯ LESS" : "⋯", () => { boardMoreOpen = rvOpen ? "" : id; RenderLive(); }); more.Tag = "board:more"; more.Opacity = 0.7;
            more.ToolTip = rvOpen ? "Hide the optional website link" : "More: an optional link to this match's public page (needs internet)";
            if (RvLiveOn) bt.Children.Add(more);
            if (rvOpen && RvLiveOn)
            {
                var rvb = U.Button("View on RivalsVision ↗", () => Open(RvBase + "/match/" + id)); rvb.Opacity = 0.7; rvb.Tag = "board:rvfallback";
                rvb.ToolTip = "Optional, needs internet: opens this match's public page in your browser. Everything above works offline from your own saved data.";
                bt.Children.Add(rvb);
            }
            bt.Margin = new Thickness(-5, 8, 0, 0); sp.Children.Add(bt);
            return sp;
        }
        internal string boardMoreOpen = "";   // 2.0: which scoreboard shows its optional website link
        static string SafeHero(string id) { id = id ?? ""; return id.Length > 4 ? id.Substring(0, 4) : id; }

        // ---------------------------------------------------------------- PLAN THIS MATCH (typed in by you)
        // You click your hero and the enemy heroes you see; it shows their comp, what on their team stops your hero, and who to swap to
        // (your role first). Nothing is read from the game or a website: same click-in data and counter logic as COUNTER PICK / WHO
        // COUNTERS ME, and it shares their lists (meId, enemies), so what you click here is there too.
        bool planOpen, planPickMe, meGuessed;
        // 1.6.0 (user: detect the played hero without pressing anything). Mid-match no allowed source says which hero you're on: the
        // public profile only says "in a match", and the screen capture stays off during matches (it flickered over the game, 2026-12-12).
        // So a match start fills YOU with your last game's hero, marked as a guess; once the game is in, YOU becomes the hero you played.
        void GuessMyHero()
        {
            if (!meGuessed && planPickedByYou) return;
            var rc = J.G(J.G(D, "mine"), "recap"); double rt = J.N(rc, "t");
            if (double.IsNaN(rt) || UnixNow() - rt > 3 * 3600) return;   // 1.6.8: never carry a hero from an old session into a new match
            var hid = SafeHero(J.S(rc, "hero"));
            if (Get(hid) == null) return;
            meId = hid; meGuessed = true;
        }
        bool planPickedByYou;
        // 1.6.1 (user: "keep live hero-specific ... readouts marked as provisional until post-match data confirms the hero")
        FrameworkElement ProvisionalMark(Hero h)
        {
            var b = U.Chip("PROVISIONAL", P.Black, P.Yellow, null, 10);
            b.Tag = "live:provisional"; b.Margin = new Thickness(0, 0, 8, 0); b.VerticalAlignment = VerticalAlignment.Center;
            b.ToolTip = h.Name + " is a guess from your last game: mid-match nothing Timestream may read says which hero you're on. It's confirmed once the game is in (or click YOU and pick your hero).";
            return b;
        }
        void PlanSection(StackPanel sp)
        {
            var me = Get(meId);
            var en = enemies.Select(Get).Where(x => x != null).ToList();
            var hdr = U.Row(U.T((planOpen ? "▾" : "▸") + " PLAN THIS MATCH", 12.5, liveStatus == "in_game" ? P.Yellow : P.Orange, FontWeights.Bold),
                U.T(planOpen ? "   click your hero and the heroes on their team (Tab in game shows them)" : "   your comp vs theirs and who to swap to", 11.5, P.Dim2));
            hdr.Margin = new Thickness(0, 4, 0, 4); U.Click(hdr, () => { planOpen = !planOpen; RenderLive(); });
            sp.Children.Add(hdr);
            if (!planOpen) return;
            var box = new StackPanel { Margin = new Thickness(14, 0, 0, 8) };
            if (meGuessed && me != null)
            {
                var pv = U.Row(ProvisionalMark(me), U.T("Advice for " + me.Name + " below is provisional until this match's data confirms your hero.", 12, P.Yellow));
                pv.Margin = new Thickness(0, 0, 0, 6); box.Children.Add(pv);
            }

            // who: your hero + their team, as small chips; click a chip to change it
            var who = U.Wrap();
            var meChip = U.Slant(U.Row(me != null ? U.Avatar(me, 24) : null, U.H("  YOU: " + (me != null ? me.Name.ToUpperInvariant() : "PICK"), 13, planPickMe ? P.Black : P.Text), meGuessed && me != null && !planPickMe ? U.T("  your last game", 11, P.Dim2) : null),
                planPickMe ? (Brush)P.Hot : P.Panel2, new Thickness(8, 3, 12, 3), -10);
            meChip.Margin = new Thickness(0, 0, 10, 6); U.Click(meChip, () => { planPickMe = true; RenderLive(); }); meChip.ToolTip = meGuessed ? "Filled in from your last game: mid-match nothing Timestream may read says which hero you're on. Click, then click the hero you're playing." : "Click, then click the hero you're playing.";
            who.Children.Add(meChip);
            var theirs = U.Slant(U.H("THEIR TEAM " + en.Count + "/6", 13, !planPickMe ? P.Black : P.Text), !planPickMe ? (Brush)P.Hot : P.Panel2, new Thickness(10, 4, 10, 4), -10);
            theirs.Margin = new Thickness(0, 0, 6, 6); U.Click(theirs, () => { planPickMe = false; RenderLive(); });
            who.Children.Add(theirs);
            foreach (var e in en)
            {
                var a = U.Avatar(e, 28); a.Margin = new Thickness(2, 0, 2, 6); ((FrameworkElement)a).ToolTip = e.Name + " (click to take out)";
                string eid = e.Id; U.Click((FrameworkElement)a, () => { enemies.Remove(eid); RenderLive(); }); who.Children.Add(a);
            }
            if (en.Count > 0) { var clr = U.Button("Clear", () => { enemies.Clear(); RenderLive(); }); clr.Margin = new Thickness(6, 0, 0, 6); who.Children.Add(clr); }
            box.Children.Add(who);

            // compact picker: three role rows of small faces
            foreach (var role in new[] { "Vanguard", "Duelist", "Strategist" })
            {
                var row = U.Wrap(); row.Margin = new Thickness(0, 1, 0, 1);
                var lab = U.T(role == "Vanguard" ? "TANK" : role == "Duelist" ? "DPS" : "SUPPORT", 10.5, P.RoleB(role), FontWeights.Bold); lab.Width = 58; lab.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(lab);
                foreach (var h in heroes.Where(x => x.Is(role)).OrderBy(x => x.Name))
                {
                    bool on = planPickMe ? h.Id == meId : enemies.Contains(h.Id);
                    var av = U.Avatar(h, 26);
                    var b = new Border { Child = av, Padding = new Thickness(2), Margin = new Thickness(1), CornerRadius = new CornerRadius(14), ToolTip = h.Name,
                        Background = on ? P.B(planPickMe ? "#E9BE62" : "#F2636F", 0.30) : Brushes.Transparent, BorderBrush = on ? (planPickMe ? P.Yellow : P.Red) : Brushes.Transparent, BorderThickness = new Thickness(1.5) };
                    string hid = h.Id;
                    U.Click(b, () =>
                    {
                        if (planPickMe) { meId = hid; planPickMe = false; meGuessed = false; planPickedByYou = true; }
                        else if (enemies.Contains(hid)) enemies.Remove(hid);
                        else if (enemies.Count < 6) enemies.Add(hid);
                        RenderLive();
                    });
                    row.Children.Add(b);
                }
                box.Children.Add(row);
            }

            // the plan
            if (en.Count == 0)
            {
                var t = U.T(planPickMe ? "Click the hero you're playing." : "Click the heroes on their team. Suggestions show up as you click.", 12.5, P.Dim); t.Margin = new Thickness(0, 6, 0, 0); box.Children.Add(t);
                sp.Children.Add(box); return;
            }
            var res = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            var rc = Logic.RoleCounts(en);
            var shape = new List<string>();
            int dive = en.Count(e => (e.Tags.Contains("dash") || e.Tags.Contains("flight")) && e.Role != "Strategist");
            if (dive >= 3) shape.Add("dive");
            if (en.Any(e => e.Tags.Contains("anti-heal"))) shape.Add("anti-heal");
            if (rc[2] == 0 && en.Count >= 4) shape.Add("no healer");
            res.Children.Add(U.Row(U.T("THEIR COMP  ", 11.5, P.Dim, FontWeights.Bold),
                U.T(rc[0] + " tank · " + rc[1] + " DPS · " + rc[2] + " support" + (rc[3] > 0 ? " · " + rc[3] + " flex" : "") + (shape.Count > 0 ? "  ·  " + string.Join(", ", shape) : ""), 13, P.Text, FontWeights.SemiBold)));
            if (me != null)
            {
                int hits; Logic.Score(me, en, out hits);
                var threats = en.Select(e => new { e, a = Logic.Answers(e, me) }).Where(x => x.a.Count > 0).ToList();
                res.Children.Add(U.Row(U.T("ON " + me.Name.ToUpperInvariant() + "  ", 11.5, P.Dim, FontWeights.Bold),
                    U.T("you have answers to " + hits + " of " + en.Count, 13, hits * 2 >= en.Count ? P.Green : P.Orange, FontWeights.SemiBold)));
                if (threats.Count > 0)
                {
                    var wt = U.T("Watch out: " + string.Join("  ·  ", threats.Take(4).Select(x => { var at = Logic.AbilityText(x.a, 1, x.e); if (at.Trim() == "" || at.Contains("()")) at = string.Join(", ", x.a.Keys.Take(2).Select(Logic.W)); return x.e.Name + (at == "" ? "" : " (" + at + ")"); })), 12, P.Orange);
                    wt.TextWrapping = TextWrapping.Wrap; res.Children.Add(wt);
                }
            }
            // swaps: your role first, then any role; your pool gets a small nudge like on COUNTER PICK
            Func<Hero, double> sc = c => { int h; double v = Logic.Score(c, en, out h); if (pool.Contains(c.Id)) v += 0.75; return v; };
            string myRole = me != null ? me.Role : "";
            var same = heroes.Where(c => me != null && c.Is(myRole) && c.Id != me.Id).OrderByDescending(sc).Take(3).ToList();
            var any = heroes.Where(c => (me == null || c.Id != me.Id) && !same.Contains(c)).OrderByDescending(sc).Take(3).ToList();
            Action<string, List<Hero>> swapRow = (label, list) =>
            {
                if (list.Count == 0) return;
                var w = U.Wrap(); w.Margin = new Thickness(0, 4, 0, 0);
                var l = U.T(label, 11.5, P.Dim, FontWeights.Bold); l.Width = 150; l.VerticalAlignment = VerticalAlignment.Center; w.Children.Add(l);
                foreach (var c in list)
                {
                    int h; Logic.Score(c, en, out h);
                    var chip = U.Row(U.Avatar(c, 24), U.T("  " + c.Name, 12.5, P.Text, FontWeights.SemiBold), U.T("  " + h + "/" + en.Count + (pool.Contains(c.Id) ? " · pool" : "") + "   ", 11, h * 2 >= en.Count ? P.Green : P.Dim2));
                    chip.Margin = new Thickness(0, 0, 8, 2); chip.ToolTip = c.Name + (en.Any(e => !double.IsNaN(Logic.Rating(c, e))) ? " counters " : " has answers to ") + h + " of their " + en.Count + " heroes" + (double.IsNaN(c.Wr) ? "" : ", " + Pct(c.Wr) + " win rate at " + RankLabel(statRank));
                    w.Children.Add(chip);
                }
                res.Children.Add(w);
            };
            swapRow(me != null ? "SWAP IN YOUR ROLE" : "SWAP TO", me != null ? same : any);
            if (me != null) swapRow("ANY ROLE", any);
            var full = U.Button("Full counter pick →", () => Show("counter")); full.Margin = new Thickness(-5, 8, 0, 0); full.HorizontalAlignment = HorizontalAlignment.Left;
            res.Children.Add(full);
            box.Children.Add(res);
            sp.Children.Add(box);
        }

        // ---------------------------------------------------------------- self-test / screenshots (no network)
        // Pages shaped like RivalsVision's real ones (2026-12): the data sits in <script id="vision-boot" type="application/json">.
        static string LiveSamplePlayerPage(string uid, string matchId)
        {
            return "<html><script id=\"vision-boot\" type=\"application/json\">{\"reads\":{\"/api/players/" + uid + "/summary\":{\"player\":{\"name\":\"Me\"},"
                + "\"presence\":{\"value\":{\"available\":true,\"status\":\"in_game\",\"online\":true,\"party\":6},\"state\":\"fresh\"}},"
                + "\"/api/players/" + uid + "/matches?season=all&limit=25&mode=all\":{\"items\":[{\"match_uid\":\"" + matchId + "\",\"played_at\":1797000000,\"mode_name\":\"Competitive\","
                + "\"map\":{\"name\":\"Krakoa\"},\"duration_seconds\":583,\"player\":{\"uid\":\"" + uid + "\",\"outcome\":\"win\",\"hero\":\"10501\",\"stats\":{\"kills\":11,\"deaths\":1,\"assists\":22}},\"replay\":true},"
                + "{\"match_uid\":\"../api/x\",\"player\":{}}]}}}</script></html>";
        }
        static string LiveSampleMatchPage(string uid, string matchId)
        {
            var ps = new System.Text.StringBuilder();
            for (int i = 0; i < 12; i++)
                ps.Append((i > 0 ? "," : "") + "{\"uid\":\"" + (i == 0 ? uid : (100000 + i).ToString()) + "\",\"name\":\"Player " + i + "\",\"camp\":" + (i < 6 ? 1 : 0)
                    + ",\"hero\":\"" + (1011 + i) + "\",\"heroes\":[{\"id\":\"" + (1011 + i) + "\"}" + (i == 3 ? ",{\"id\":\"10571\"}" : "") + "],\"award\":" + (i == 0 ? "\"MVP\"" : "null")
                    + ",\"rank\":{\"name\":\"Celestial II\"},\"stats\":{\"kills\":" + (i + 2) + ",\"deaths\":3,\"assists\":5,\"damage\":" + (4000 + 500 * i) + ",\"healing\":" + (i % 3 == 0 ? 12000 : 0) + "}}");
            return "<html><script id=\"vision-boot\" type=\"application/json\">{\"reads\":{\"/api/matches/" + matchId + "\":{\"match_uid\":\"" + matchId + "\",\"replay_id\":\"106485119301\","
                + "\"score\":{\"0\":0,\"1\":2},\"winner_camp\":1,\"players\":[" + ps + "],\"bans\":[{\"hero_id\":\"1062\",\"camps\":[0]},{\"hero_id\":\"1055\",\"camps\":[1]}]}}}</script></html>";
        }
        // Fills the LIVE MATCH card from the sample pages (no network, nothing saved). Returns the sample match id.
        string LiveUseSample()
        {
            string uid = J.S(cfg, "player_id"); if (!uidOk.IsMatch(uid)) uid = "1234567890";
            const string mid = "4964513_1796850505_1310373_11001_12";
            string st; bool on; int party; List<LiveMatchRow> rows;
            ParsePlayerBoot(RvBoot(LiveSamplePlayerPage(uid, mid)), out st, out on, out party, out rows);
            liveStatus = st; liveOnline = on; liveParty = party; liveRows = rows; liveChecked = DateTime.Now; liveErr = ""; liveNote = "";
            var b = ParseMatchBoot(RvBoot(LiveSampleMatchPage(uid, mid)), uid);
            liveBoards[mid] = b; ReplayCodes[mid] = b.Code; liveOpen = mid;
            planKeep = Tuple.Create(meId, enemies.ToList());
            rvKeep = J.G(cfg, "rivalsvision_live"); rvKept = true; cfg["rivalsvision_live"] = true;   // memory only, never saved
            meId = "1036"; enemies = new List<string> { "1024", "1029", "1049", "1031", "1037", "1050" }.Where(x => Get(x) != null).ToList(); planOpen = true; planPickMe = false;
            return mid;
        }
        Tuple<string, List<string>> planKeep; object rvKeep; bool rvKept;
        void LiveClearSample()
        {
            liveGameStart = DateTime.MinValue; livePostAt = DateTime.MinValue; livePostTries = 0; livePostWait = false; meGuessed = false; planPickedByYou = false; replayFilter = ""; replayEdit = "";
            liveRows = null; liveStatus = ""; liveChecked = DateTime.MinValue; liveBoards.Clear(); liveOpen = ""; replays = null; liveNote = ""; planOpen = false;
            if (planKeep != null) { meId = planKeep.Item1; enemies = planKeep.Item2; planKeep = null; }
            if (rvKept) { if (rvKeep == null) cfg.Remove("rivalsvision_live"); else cfg["rivalsvision_live"] = rvKeep; rvKept = false; }
        }
    }
}
