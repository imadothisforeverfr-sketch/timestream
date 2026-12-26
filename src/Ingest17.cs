// Timestream v1.7 groundwork (user GO, 2026-12-18): docs/INGEST_CONTRACT.md and docs/LOCAL_CV_ENGINE.md.
// STUBS ONLY: nothing here saves anything yet, and nothing runs unless config.json has "external_ingest": true.
// - ExternalIngestSource: watches %AppData%\Timestream\inbox\ for match-ingest.v1 files (FileSystemWatcher, never blocks the UI).
//   Good files move to inbox\done, bad ones to inbox\rejected with a .why.txt. Nothing is deleted.
// - LocalTimelineRecord + CoachsRead: the shapes the local CV engine will fill; Coach's Read returns no lines until it's built.
// Never: game files, memory, logs or process internals; Overwolf; scraping; unofficial endpoints;
// other players' UIDs (a file with one is rejected). LocalCaptureSource (READ MY SCREEN) and manual entry stay the defaults.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Web.Script.Serialization;

namespace RivalsCompanion
{
    // one checked match-ingest.v1 file
    public class IngestResult
    {
        public string File = "", Why = "", Source = "";
        public bool Ok;
        public Dictionary<string, object> Match, Me;
        public int Events, Lobby;
        public object[] EventList;
        public bool Grind;          // 2.0.1: an 18v18 (Lord grind) game: kept out of ranked, Tilt Guard and Impact
        public string Kind = "";    // source.kind
        public Dictionary<string, object> Replay;   // 2.0.6: the whole match, from a replay file you imported (Replay206.cs) or 2.1 the collector's "timeline" (Timeline206.cs)
        public string TimelineWhy = "";   // 2.1: why a "timeline" was left out (never a reason to reject the file)
        public double Confidence = double.NaN; public bool NeedsReview; public Dictionary<string, double> Sure;   // Sure, 3.0.3: how sure each number of your line is (me.confidence or source.confidenceDetail.fields)   // 2.0.2: source.confidence / source.needs_review (never a reason to reject)
        // 2.0.2: optional top-level "proficiency": your own hero proficiency read off the game's proficiency screen.
        // Rows that don't fit (no 4-digit heroId, level outside 1..999, negative points) are skipped, never a reason to reject.
        public List<ProfRow> Proficiency = new List<ProfRow>(); public int ProfSkipped;
    }
    public class ProfRow { public string HeroId = ""; public int Level; public double Points = double.NaN, ToNext = double.NaN; }

    public sealed class ExternalIngestSource : IDisposable
    {
        public const string Schema = "match-ingest.v1";
        public const long MaxBytes = 512 * 1024;
        public readonly string Inbox;
        readonly Action<IngestResult> onFile;
        FileSystemWatcher watcher;
        Timer poll;   // 2.0.2: a safety poll every 30 s (a watcher can miss events when its buffer overflows or the folder is replaced)
        public const int PollMs = 30000;
        readonly object gate = new object();
        readonly HashSet<string> busy = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static string DefaultInbox { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Timestream", "inbox"); } }

        // onFile runs on a worker thread: the caller hands it to the UI thread itself
        public ExternalIngestSource(string inbox, Action<IngestResult> onFile) { Inbox = inbox; this.onFile = onFile; }

        // your own player ID (config.json): a file whose "me" carries another ID is rejected (1.7.0-local)
        public Func<string> OwnUid;

        public bool Running { get { return watcher != null; } }

        public void Start()
        {
            if (watcher != null) return;
            Directory.CreateDirectory(Inbox);
            watcher = new FileSystemWatcher(Inbox, "*.json") { IncludeSubdirectories = false, NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite };
            watcher.Created += (s, e) => Queue(e.FullPath);
            watcher.Renamed += (s, e) => Queue(e.FullPath);   // the contract: write name.json.tmp, then rename to name.json
            watcher.EnableRaisingEvents = true;
            poll = new Timer(_ => { try { foreach (var f in Pending()) Queue(f); } catch { } }, null, PollMs, PollMs);
            ThreadPool.QueueUserWorkItem(_ => { foreach (var f in Pending()) Queue(f); });   // files that arrived while it was off
        }

        public void Stop() { var w = watcher; watcher = null; var t = poll; poll = null; if (t != null) t.Dispose(); if (w != null) { w.EnableRaisingEvents = false; w.Dispose(); } }
        public void Dispose() { Stop(); }

        public IEnumerable<string> Pending()
        {
            if (!Directory.Exists(Inbox)) return new string[0];
            return Directory.GetFiles(Inbox, "*.json").Where(f => !IgnoredName(Path.GetFileName(f))).OrderBy(f => f).ToArray();
        }
        static bool IgnoredName(string n) { return n.StartsWith(".") || n.StartsWith("~") || !n.EndsWith(".json", StringComparison.OrdinalIgnoreCase); }

        void Queue(string path)
        {
            if (IgnoredName(Path.GetFileName(path))) return;
            lock (gate) { if (!busy.Add(path)) return; }
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try { var r = Process(path); if (r != null && onFile != null) onFile(r); }
                catch { }
                finally { lock (gate) busy.Remove(path); }
            });
        }

        // read (with a few retries while the writer still holds the file), check, then move to done\ or rejected\
        public IngestResult Process(string path)
        {
            string text = null; Exception last = null;
            for (int i = 0; i < 10 && text == null; i++)
            {
                try
                {
                    if (!File.Exists(path)) return null;
                    var fi = new FileInfo(path);
                    if (fi.Length > MaxBytes) { text = ""; break; }
                    using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)) using (var sr = new StreamReader(fs, true)) text = sr.ReadToEnd();
                }
                catch (IOException ex) { last = ex; Thread.Sleep(150); }
            }
            IngestResult r = text == null ? new IngestResult { Why = "couldn't read the file: " + (last != null ? last.Message : "unknown") }
                : text == "" ? new IngestResult { Why = "over " + (MaxBytes / 1024) + " KB" } : Validate(text, OwnUid != null ? OwnUid() : "");
            r.File = Path.GetFileName(path);
            try
            {
                string dir = Path.Combine(Inbox, r.Ok ? "done" : "rejected"); Directory.CreateDirectory(dir);
                string to = Path.Combine(dir, r.File); if (File.Exists(to)) to = Path.Combine(dir, Path.GetFileNameWithoutExtension(r.File) + "-" + DateTime.Now.ToString("HHmmssfff") + ".json");
                File.Move(path, to);
                if (!r.Ok) File.WriteAllText(to + ".why.txt", r.Why + "\r\n");
            }
            catch { }
            return r;
        }

        // ---- the contract's checks (docs/INGEST_CONTRACT.md, "Validation")
        // 2.0.1: "ocr" (Windows OCR of your own end-of-match / proficiency screen) and "18v18" (Lord grind) added
        // 2.0.1 (user, 2026-12-18): "external_adapter" = an outside tool's opt-in REST lookup of YOUR OWN post-match history.
        // Timestream itself never calls any API: it only checks the file like any other (own UID, nullable fields).
        public static readonly string[] Kinds = { "screen-capture", "ocr", "manual", "replay-review", "external_adapter", "other" };
        public static readonly string[] Modes = { "Quick Play", "Competitive", "18v18", "Other" };
        public static readonly System.Text.RegularExpressions.Regex GrindName = new System.Text.RegularExpressions.Regex(@"18\s*v(?:s\.?)?\s*18", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        static readonly string[] Results = { "win", "loss", "draw" };
        static readonly string[] MeInts = { "kills", "deaths", "assists", "finalHits", "damageDealt", "damageTaken", "damageBlocked", "healingGiven", "healingReceived", "damageBoostReceived", "rankPointsDelta" };

        public static IngestResult Validate(string json) { return Validate(json, ""); }
        // ownUid: when set, a uid / playerId inside "me" must be it (a file about someone else's account is rejected)
        public static IngestResult Validate(string json, string ownUid)
        {
            var r = new IngestResult();
            Dictionary<string, object> root;
            try { root = new JavaScriptSerializer { MaxJsonLength = (int)MaxBytes * 2 }.DeserializeObject(json) as Dictionary<string, object>; }
            catch (Exception ex) { r.Why = "not JSON: " + ex.Message; return r; }
            if (root == null) { r.Why = "not a JSON object"; return r; }
            if (Str(root, "schema") != Schema) { r.Why = "schema must be \"" + Schema + "\""; return r; }
            var src = root.ContainsKey("source") ? root["source"] as Dictionary<string, object> : null;
            string sname = Str(src, "name");
            if (sname.Length < 1 || sname.Length > 40) { r.Why = "source.name is missing (1-40 characters)"; return r; }
            if (!Kinds.Contains(Str(src, "kind"))) { r.Why = "source.kind must be one of " + string.Join(", ", Kinds); return r; }
            r.Source = sname; r.Kind = Str(src, "kind");
            { object cv; double cd; if (src.TryGetValue("confidence", out cv) && cv != null && Num(cv, out cd) && cd >= 0 && cd <= 1) r.Confidence = cd; object nr; r.NeedsReview = src.TryGetValue("needs_review", out nr) && nr is bool && (bool)nr; r.Sure = Own303.Sure(J.G(J.G(root, "me"), "confidence") ?? J.G(J.G(src, "confidenceDetail"), "fields")); }
            // optional capture metadata: confidence (0-1) and needs_review are read by nobody yet, so they never reject a file
            var m = root.ContainsKey("match") ? root["match"] as Dictionary<string, object> : null;
            if (m == null) { r.Why = "match is missing"; return r; }
            DateTimeOffset ended;
            if (!DateTimeOffset.TryParse(Str(m, "endedAt"), CultureInfo.InvariantCulture, DateTimeStyles.None, out ended)) { r.Why = "match.endedAt is missing or not ISO 8601"; return r; }
            if (ended > DateTimeOffset.Now.AddMinutes(10) || ended < new DateTimeOffset(2024, 12, 1, 0, 0, 0, TimeSpan.Zero)) { r.Why = "match.endedAt is out of range"; return r; }
            if (!Modes.Contains(Str(m, "mode"))) { r.Why = "match.mode must be Quick Play, Competitive, 18v18 or Other"; return r; }
            string mname = Str(m, "modeName");
            if (m.ContainsKey("modeName") && m["modeName"] != null && (!(m["modeName"] is string) || mname.Length > 40)) { r.Why = "match.modeName must be text, up to 40 characters"; return r; }
            r.Grind = Str(m, "mode") == "18v18" || (Str(m, "mode") == "Other" && GrindName.IsMatch(mname));
            if (!Results.Contains(Str(m, "result"))) { r.Why = "match.result must be win, loss or draw"; return r; }
            if (m.ContainsKey("durationSec") && m["durationSec"] != null) { double d; if (!Num(m["durationSec"], out d) || d < 0) { r.Why = "match.durationSec must be a number ≥ 0"; return r; } }
            var me = root.ContainsKey("me") ? root["me"] as Dictionary<string, object> : null;
            if (me == null) { r.Why = "me is missing"; return r; }
            var hs = me.ContainsKey("heroIds") ? me["heroIds"] as object[] : null;
            if (hs == null || hs.Length == 0 || hs.Any(h => !(h is string) || ((string)h).Length != 4 || !((string)h).All(char.IsDigit))) { r.Why = "me.heroIds needs at least one 4-digit hero ID"; return r; }
            foreach (var k in MeInts)
                if (me.ContainsKey(k) && me[k] != null) { double v; if (!Num(me[k], out v) || (v < 0 && k != "rankPointsDelta")) { r.Why = "me." + k + " must be a whole number ≥ 0 or null"; return r; } }
            // other players' UIDs are never taken in: anything named uid / playerId outside "me" rejects the file
            foreach (var kv in me)
            {
                string mk = kv.Key.ToLowerInvariant();
                if (IsUidKey(mk) && kv.Value != null && kv.Value.ToString() != "" && !string.IsNullOrEmpty(ownUid) && kv.Value.ToString().Trim() != ownUid.Trim())
                { r.Why = "me." + kv.Key + " isn't your player ID (files about other accounts aren't accepted)"; return r; }
            }
            string uidAt = FindUid(root, "", true);
            if (uidAt != "") { r.Why = uidAt + ": other players' IDs aren't accepted"; return r; }
            var lobby = root.ContainsKey("lobby") ? root["lobby"] as object[] : null;
            if (root.ContainsKey("lobby") && root["lobby"] != null && lobby == null) { r.Why = "lobby must be a list"; return r; }
            if (lobby != null && lobby.Length > 12) { r.Why = "lobby has more than 12 rows"; return r; }
            var ev = root.ContainsKey("events") ? root["events"] as object[] : null;
            if (root.ContainsKey("events") && root["events"] != null && ev == null) { r.Why = "events must be a list"; return r; }
            if (ev != null && ev.Length > 500) { r.Why = "more than 500 events"; return r; }
            if (ev != null) foreach (var e in ev)
                {
                    var ed = e as Dictionary<string, object>; double at;
                    if (ed == null || !ed.ContainsKey("at") || !Num(ed["at"], out at) || at < 0 || Str(ed, "type") == "") { r.Why = "each event needs \"at\" (seconds ≥ 0) and \"type\""; return r; }
                    // 2.0: optional "pos": {"x", "y"} = YOUR position, normalized 0..1 on the map; anything else is refused
                    if (ed.ContainsKey("pos") && ed["pos"] != null)
                    {
                        var pd = ed["pos"] as Dictionary<string, object>; double px, py;
                        if (pd == null || !pd.ContainsKey("x") || !pd.ContainsKey("y") || !Num(pd["x"], out px) || !Num(pd["y"], out py) || px < 0 || px > 1 || py < 0 || py > 1) { r.Why = "events[].pos needs x and y between 0 and 1 (your own position)"; return r; }
                        string sp = Str(pd, "space"); if (sp != "" && sp != "picture" && sp != "minimap") { r.Why = "events[].pos.space must be \"picture\" or \"minimap\""; return r; }
                    }
                }
            var pr = root.ContainsKey("proficiency") ? root["proficiency"] as object[] : null;
            if (pr != null) foreach (var o in pr.Take(60))
                {
                    var pd = o as Dictionary<string, object>; double lv, pts, nx; string hid = Str(pd, "heroId");
                    if (pd == null || hid.Length != 4 || !hid.All(char.IsDigit) || !pd.ContainsKey("level") || !Num(pd["level"], out lv) || lv < 1 || lv > 999 || lv != Math.Floor(lv)) { r.ProfSkipped++; continue; }
                    var row = new ProfRow { HeroId = hid, Level = (int)lv };
                    if (pd.ContainsKey("points") && pd["points"] != null) { if (!Num(pd["points"], out pts) || pts < 0) { r.ProfSkipped++; continue; } row.Points = pts; }
                    if (pd.ContainsKey("pointsToNext") && pd["pointsToNext"] != null && Num(pd["pointsToNext"], out nx) && nx >= 0) row.ToNext = nx;
                    r.Proficiency.Add(row);
                }
            { object tl; string tw; if (root.TryGetValue("timeline", out tl)) { r.Replay = Timeline206.Clean(tl, out tw); r.TimelineWhy = tw; } if (r.Replay == null || !r.Replay.ContainsKey("lob")) { var bo = Timeline206.FromLobby(lobby); if (bo != null) { if (r.Replay == null) r.Replay = bo; else foreach (var kv in bo) r.Replay[kv.Key] = kv.Value; } } }
            r.Ok = true; r.Match = m; r.Me = me; r.EventList = ev; r.Events = ev != null ? ev.Length : 0; r.Lobby = lobby != null ? lobby.Length : 0;
            return r;
        }
        // uid, playerId, player_id and 2.0.1: anything ending in "uid" (player_uid, mvp_uid, svp_uid ...)
        static bool IsUidKey(string k) { k = k.ToLowerInvariant(); return k == "playerid" || k == "player_id" || k.EndsWith("uid"); }
        static string FindUid(object o, string path, bool top)
        {
            var d = o as Dictionary<string, object>;
            if (d != null)
                foreach (var kv in d)
                {
                    if (top && kv.Key == "me") continue;
                    string k = kv.Key.ToLowerInvariant();
                    if (IsUidKey(k) && kv.Value != null && kv.Value.ToString() != "") return (path == "" ? "" : path + ".") + kv.Key;
                    string f = FindUid(kv.Value, (path == "" ? "" : path + ".") + kv.Key, false); if (f != "") return f;
                }
            var a = o as object[];
            if (a != null) for (int i = 0; i < a.Length; i++) { string f = FindUid(a[i], path + "[" + i + "]", false); if (f != "") return f; }
            return "";
        }
        internal static string Str(Dictionary<string, object> d, string k) { object v; return d != null && d.TryGetValue(k, out v) && v is string ? (string)v : ""; }
        internal static bool Num(object o, out double v)
        {
            v = 0; if (o == null || o is string || o is bool) return false;
            try { v = Convert.ToDouble(o, CultureInfo.InvariantCulture); return !double.IsNaN(v) && !double.IsInfinity(v); } catch { return false; }
        }
    }

    // ---- docs/LOCAL_CV_ENGINE.md: the record the local CV engine and ingest files will fill (stub)
    public class TimelineEvent { public double At; public string Type = "", Data = ""; public double X = double.NaN, Y = double.NaN; public string Space = "picture"; }   // X / Y: your own position, 0..1 on the map (2.0)
    public class LocalTimelineRecord
    {
        public string MatchKey = "", Mode = "", Map = "", Result = "";
        public DateTime? StartedAt, EndedAt;
        public Dictionary<string, object> Me = new Dictionary<string, object>();   // nullable fields, the ingest contract's names
        public List<TimelineEvent> Events = new List<TimelineEvent>();
        public List<string> Sources = new List<string>();
        public bool Confirmed;
        // v1.7 (Engine17.cs fills these from local data): hero, role and sub-role, Impact Score, length, and the context numbers
        // Coach's Read compares against (your usual, the lobby, Tilt Guard). Missing = NaN / "".
        public string HeroId = "", HeroName = "", Role = "", SubRole = "", MapNote = "";
        public double Impact = double.NaN, DurationSec = double.NaN;
        public int MapMarkers;
        public Dictionary<string, double> Ctx = new Dictionary<string, double>();
        public object Review;  // 2.0.6: this game's saved review (Review206.cs), when there is one
        public object Inbox;   // 2.0.2: this game's saved collector record (data\inbox-matches.json), when there is one
        public string Award = "", HeroDont = "";   // 2.0.4: MVP / SVP; the hero's "what not to do" (kit-counters.json play_notes)
        public List<string> HeroTips = new List<string>();   // 2.0.4: how to play this hero (play_notes, then simple_tips)
        // fields only the game's servers know: shown as "Not captured locally" unless an ingest file filled them
        public static readonly string[] ServerOnly = { "healingReceived", "damageBoostReceived", "abilities" };
        public const string NotCaptured = "Not captured locally";
        public double CtxOr(string k) { double v; return Ctx.TryGetValue(k, out v) ? v : double.NaN; }
        public double MeNum(string k)
        {
            object v; if (!Me.TryGetValue(k, out v) || v == null || v is string || v is bool) return double.NaN;
            try { return Convert.ToDouble(v, CultureInfo.InvariantCulture); } catch { return double.NaN; }
        }

        public static LocalTimelineRecord FromIngest(IngestResult r)
        {
            if (r == null || !r.Ok) return null;
            var rec = new LocalTimelineRecord { Mode = (r.Match["mode"] as string) ?? "", Result = (r.Match["result"] as string) ?? "" };
            object mp; if (r.Match.TryGetValue("map", out mp) && mp is string) rec.Map = (string)mp;
            DateTimeOffset end; if (DateTimeOffset.TryParse(r.Match["endedAt"] as string, CultureInfo.InvariantCulture, DateTimeStyles.None, out end)) rec.EndedAt = end.LocalDateTime;
            object id; rec.MatchKey = r.Match.TryGetValue("matchId", out id) && id is string && (string)id != "" ? (string)id : rec.EndedAt.HasValue ? "t:" + new DateTimeOffset(rec.EndedAt.Value).ToUnixTimeSeconds() : "";
            foreach (var kv in r.Me) rec.Me[kv.Key] = kv.Value;
            object du; double dd; if (r.Match.TryGetValue("durationSec", out du) && ExternalIngestSource.Num(du, out dd)) rec.DurationSec = dd;
            if (r.EventList != null) foreach (var e in r.EventList)
                {
                    var ed = e as Dictionary<string, object>; double at; if (ed == null || !ExternalIngestSource.Num(ed["at"], out at)) continue;
                    var te = new TimelineEvent { At = at, Type = ExternalIngestSource.Str(ed, "type"), Data = ExternalIngestSource.Str(ed, "note") };
                    var pd = ed.ContainsKey("pos") ? ed["pos"] as Dictionary<string, object> : null; double px, py;
                    if (pd != null && ExternalIngestSource.Num(pd["x"], out px) && ExternalIngestSource.Num(pd["y"], out py)) { te.X = px; te.Y = py; te.Space = ExternalIngestSource.Str(pd, "space") == "minimap" ? "minimap" : "picture"; }
                    rec.Events.Add(te);
                }
            rec.Sources.Add("inbox:" + r.Source);
            return rec;
        }

        // "Copy structured summary": a fixed plain-text layout, your own data only, — for anything unknown
        public string Summary(IEnumerable<string> coachLines)
        {
            Func<string, string> n = k => { object v; return Me.TryGetValue(k, out v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : ServerOnly.Contains(k) ? NotCaptured.ToLowerInvariant() : "—"; };
            var sb = new System.Text.StringBuilder();
            sb.AppendLine((Result == "" ? "—" : Result.ToUpperInvariant()) + " · " + (Map == "" ? "—" : Map) + " · " + (Mode == "" ? "—" : MainWindow.ModeName(Mode)) + (EndedAt.HasValue ? " · " + EndedAt.Value.ToString("yyyy-MM-dd h:mm tt", CultureInfo.InvariantCulture) : ""));
            sb.AppendLine("K/D/A " + n("kills") + "/" + n("deaths") + "/" + n("assists") + " · damage " + n("damageDealt") + " · taken " + n("damageTaken") + " · healing " + n("healingGiven")
                + " · healing received " + n("healingReceived") + " · damage boost received " + n("damageBoostReceived"));
            if (HeroName != "" || !double.IsNaN(Impact)) sb.AppendLine((HeroName != "" ? HeroName + (Role != "" ? " (" + Role + (SubRole != "" ? ", " + SubRole : "") + ")" : "") : "") + (!double.IsNaN(Impact) ? (HeroName != "" ? " · " : "") + "Impact " + Math.Round(Impact) + " / 100" : ""));
            foreach (var l in coachLines ?? new string[0]) sb.AppendLine("• " + l);
            foreach (var e in Events.OrderBy(x => x.At)) sb.AppendLine(((int)(e.At / 60)).ToString("00") + ":" + ((int)(e.At % 60)).ToString("00") + " " + e.Type + (e.Data != "" ? " " + e.Data : ""));
            return sb.ToString().TrimEnd();
        }
        // the same record as JSON (for pasting into an outside AI review): your own data only, null for unknowns
        public string Json(IEnumerable<string> coachLines)
        {
            var me = new Dictionary<string, object>();
            foreach (var kv in Me) me[kv.Key] = kv.Value;
            foreach (var k in ServerOnly) if (!me.ContainsKey(k) || me[k] == null) me[k] = null;
            var o = new Dictionary<string, object> {
                { "schema", "timestream-summary.v1" },
                { "match", new Dictionary<string, object> { { "key", MatchKey }, { "endedAt", EndedAt.HasValue ? EndedAt.Value.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture) : null }, { "mode", Mode }, { "map", Map }, { "result", Result }, { "durationSec", double.IsNaN(DurationSec) ? (object)null : DurationSec } } },
                { "hero", new Dictionary<string, object> { { "id", HeroId }, { "name", HeroName }, { "role", Role }, { "subRole", SubRole } } },
                { "impact", double.IsNaN(Impact) ? (object)null : Math.Round(Impact) },
                { "me", me },
                { "notCapturedLocally", ServerOnly.Where(k => !Me.ContainsKey(k) || Me[k] == null).ToArray() },
                { "coachRead", (coachLines ?? new string[0]).ToArray() },
                { "events", Events.OrderBy(x => x.At).Select(e => (object)new Dictionary<string, object> { { "at", Math.Round(e.At) }, { "type", e.Type }, { "data", e.Data } }).ToArray() },
                { "sources", Sources.ToArray() } };
            return new JavaScriptSerializer().Serialize(o);
        }
    }

    // Coach's Read: fixed rules, no model, no network (docs/LOCAL_CV_ENGINE.md). The same record always gives the same lines:
    // at most 3 findings (biggest first), then one "Next game" line. A rule whose inputs are missing is skipped, never guessed.
    public class CoachFinding
    {
        public string Tag = "", Text = "", Next = "", Why = "";   // Why: 3.0.3, what it cost (Coach303.cs)
        public double At = double.NaN;   // seconds into the game; NaN = no time saved
        public bool Good;
        internal double Weight; internal int Order;
    }
    public static class CoachsRead
    {
        static string T(double s) { if (double.IsNaN(s) || s < 0) return "—"; int t = (int)Math.Floor(s + 0.001); return (t / 60) + ":" + (t % 60).ToString("00"); }
        public static string Clock(double s) { return T(s); }
        static string N(double v) { return double.IsNaN(v) ? "—" : v.ToString("0.#", CultureInfo.InvariantCulture); }
        static CoachFinding F(string tag, double w, int order, string text, string next, double at = double.NaN, bool good = false)
        { return new CoachFinding { Tag = tag, Weight = w, Order = order, Text = text, Next = next, At = at, Good = good }; }
        // up to 3 findings, biggest first; a rule whose inputs are missing is skipped, never guessed
        public static List<CoachFinding> Findings(LocalTimelineRecord rec)
        {
            var found = new List<CoachFinding>();
            if (rec == null) return found;
            double dur = rec.DurationSec, deaths = rec.MeNum("deaths");
            // 1. deaths per 10 minutes against your usual on this hero (else the lobby for your role)
            if (!double.IsNaN(deaths) && !double.IsNaN(dur) && dur >= 120)
            {
                double d10 = deaths / (dur / 600.0), u = rec.CtxOr("usualD10"); string vs = "your usual";
                if (double.IsNaN(u)) { u = rec.CtxOr("lobbyD10"); vs = "the lobby's " + (rec.Role != "" ? rec.Role.ToLowerInvariant() + "s" : "players"); }
                if (!double.IsNaN(u) && u > 0 && d10 >= u * 1.25 && d10 - u >= 1)
                    found.Add(F("DEATHS", d10 / u, 1, "Deaths spiked: " + N(Math.Round(d10, 1)) + " per 10 min against " + vs + " " + N(Math.Round(u, 1)) + (rec.HeroName != "" ? " on " + rec.HeroName : "") + ".",
                        "Next game: take your first fight with a teammate in range, and back off at half health."));
                else if (!double.IsNaN(u) && u > 0 && d10 <= u * 0.75 && u - d10 >= 1)
                    found.Add(F("SURVIVAL", 0.9 + (u - d10) / u, 8, "Stayed alive: " + N(Math.Round(d10, 1)) + " deaths per 10 min against " + vs + " " + N(Math.Round(u, 1)) + ".",
                        "Next game: keep the same spacing; it's working.", double.NaN, true));
            }
            // 2. first death early, and the death cause you tagged most
            var deathsEv = rec.Events.Where(e => e.Type == "death").OrderBy(e => e.At).ToList();
            if (deathsEv.Count > 0 && deathsEv[0].At >= 0 && deathsEv[0].At < 90)
                found.Add(F("FIRST DEATH", 1.6, 2, "First death at " + T(deathsEv[0].At) + (deathsEv[0].Data != "" ? " (" + deathsEv[0].Data + ")" : "") + ": the fight started a player down.", "Next game: hold the first fight until your team is together.", deathsEv[0].At));
            var causes = deathsEv.Where(e => e.Data != "").GroupBy(e => e.Data).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).FirstOrDefault();
            if (causes != null && causes.Count() >= 2)
                found.Add(F("DEATH CAUSE", 1.0 + causes.Count() / 5.0, 3, "You tagged \"" + causes.Key + "\" on " + causes.Count() + " deaths (" + string.Join(", ", causes.Select(e => T(e.At))) + ").", "Next game: watch for \"" + causes.Key + "\" before you commit.", causes.First().At));
            // 3. Impact against your usual, and the rolling last-3 drop (Tilt Guard's own check)
            double ie = rec.Impact, ieU = rec.CtxOr("ieUsual");
            if (!double.IsNaN(ie) && !double.IsNaN(ieU) && ie <= ieU - 15)
                found.Add(F("IMPACT", 1.0 + (ieU - ie) / 30.0, 4, "Impact " + Math.Round(ie) + ", " + Math.Round(ieU - ie) + " under your usual " + Math.Round(ieU) + (rec.HeroName != "" ? " on " + rec.HeroName : "") + ".", "Next game: check the Analysis tab for the stat that pulled it down and fix that one first."));
            else if (!double.IsNaN(ie) && !double.IsNaN(ieU) && ie >= ieU + 15)
                found.Add(F("IMPACT", 0.8 + (ie - ieU) / 30.0, 9, "Impact " + Math.Round(ie) + ", " + Math.Round(ie - ieU) + " over your usual " + Math.Round(ieU) + (rec.HeroName != "" ? " on " + rec.HeroName : "") + ".", "Next game: queue the same hero while it's working.", double.NaN, true));
            double l3 = rec.CtxOr("ieLast3"), ieAll = rec.CtxOr("ieAll");
            if (!double.IsNaN(l3) && !double.IsNaN(ieAll) && l3 <= ieAll - 15)
                found.Add(F("FORM", 1.0 + (ieAll - l3) / 30.0, 5, "Your last 3 games averaged an Impact Score of " + Math.Round(l3) + " (usually " + Math.Round(ieAll) + ").", "Take 10 minutes away before the next ranked game."));
            // 4. losing run before this game (Tilt Guard)
            double lb = rec.CtxOr("lossesBefore");
            if (!double.IsNaN(lb) && lb >= 2)
                found.Add(F("TILT", 1.2 + lb / 10.0, 6, "This game came after " + lb + " losses in a row.", "After 2 losses in a row, take 10 minutes away before the next ranked game."));
            // 5. ult held while ready (only when ult events exist: ingest files or the future ult hook)
            var ults = rec.Events.Where(e => e.Type == "ult").OrderBy(e => e.At).ToList();
            for (int i = 0; i + 1 < ults.Count; i++)
                if (ults[i].Data.Contains("ready") && ults[i + 1].Data.Contains("used") && ults[i + 1].At - ults[i].At > 60)
                { found.Add(F("ULT", 1.1, 7, "Ult held " + Math.Round(ults[i + 1].At - ults[i].At) + " s while ready (" + T(ults[i].At) + " to " + T(ults[i + 1].At) + ").", "Next game: use your ult within 30 s of it being ready, or plan it for the next fight.", ults[i].At)); break; }
            return found.OrderByDescending(x => x.Weight).ThenBy(x => x.Order).Take(3).ToList();
        }
        // the plain-text read (summary + copy): findings, your first note, one closing next-game line
        public static List<string> Lines(LocalTimelineRecord rec)
        {
            var o = new List<string>();
            if (rec == null) return o;
            var top = Findings(rec);
            foreach (var t in top) o.Add(t.Text);
            var note = rec.Events.Where(e => e.Type == "note" && e.Data != "").OrderBy(e => e.At).FirstOrDefault();
            if (note != null) o.Add("Your note" + (note.At >= 0 ? " at " + T(note.At) : "") + ": " + note.Data);
            var firstBad = top.FirstOrDefault(x => !x.Good);
            o.Add(firstBad != null ? firstBad.Next : top.Count > 0 ? top[0].Next : rec.Me.Count == 0 && double.IsNaN(rec.Impact) ? NoData : CoachRead204.Build(rec).Directives.FirstOrDefault() ?? NoData);   // 2.0.4: a concrete directive, never "nothing stood out"
            return o;
        }
        public const string NoData = "Not enough saved data for this game yet: add a replay file, or read the end-of-match screen and confirm your line.";
    }

    public partial class MainWindow
    {
        ExternalIngestSource ingest;
        // config.json "external_ingest": true turns the inbox on (off by default; Settings gets a switch in v1.7)
        void StartIngestIfOn()
        {
            if (SelfTest || J.S(cfg, "external_ingest") != "True" || ingest != null) return;
            try
            {
                ingest = new ExternalIngestSource(ExternalIngestSource.DefaultInbox, r => Dispatcher.BeginInvoke(new Action(() =>
                    SetLiveNote(r.Ok ? IngestAccepted(r) : "Match file " + r.File + " was rejected: " + r.Why + " (inbox\\rejected)", r.Ok ? (System.Windows.Media.Brush)P.Green : P.Orange))));
                ingest.OwnUid = () => J.S(cfg, "player_id");
                ingest.Start();
            }
            catch (Exception ex) { HookError("external ingest", ex); ingest = null; }
        }

        public const string FreshConfigText = "{\r\n  \"player_id\": \"\",\r\n  \"web_updates\": false\r\n}\r\n";   // 2.0.1: web pages are opt-in   // what a fresh install writes
        void Ingest17SelfTests(Action<string, Action> step)
        {
            step("1.7 ingest stub: contract checks, temp inbox watcher (done / rejected), off by default", () =>
            {
                if (ingest != null) throw new Exception("the inbox watcher runs during the self-test");
                // opt-in: the config a fresh install writes has no external_ingest (your own config.json may turn it on)
                if (FreshConfigText.Contains("external_ingest")) throw new Exception("the default config turns the inbox on (it must be opt-in)");
                string endIso = DateTimeOffset.Now.AddMinutes(-5).ToString("o");
                string ok = "{\"schema\":\"match-ingest.v1\",\"source\":{\"name\":\"selftest\",\"kind\":\"manual\"},\"match\":{\"endedAt\":\"" + endIso + "\",\"mode\":\"Quick Play\",\"result\":\"win\",\"durationSec\":600},"
                    + "\"me\":{\"heroIds\":[\"1036\"],\"kills\":12,\"deaths\":3,\"assists\":4,\"healingReceived\":null,\"damageBoostReceived\":null},\"events\":[{\"at\":61,\"type\":\"kill\",\"data\":{\"byMe\":true}}]}";
                var v = ExternalIngestSource.Validate(ok);
                if (!v.Ok || v.Events != 1 || v.Source != "selftest") throw new Exception("a good file was refused: " + v.Why);
                var rec = LocalTimelineRecord.FromIngest(v);
                string sum = rec.Summary(CoachsRead.Lines(rec));
                if (!sum.StartsWith("WIN · — · Quick Play") || !sum.Contains("K/D/A 12/3/4") || !sum.Contains("healing received not captured locally") || sum.Contains("NaN")) throw new Exception("summary: " + sum);
                foreach (var bad in new[] {
                    ok.Replace("match-ingest.v1", "match-ingest.v9"),
                    ok.Replace("\"heroIds\":[\"1036\"]", "\"heroIds\":[]"),
                    ok.Replace("\"kills\":12", "\"kills\":-1"),
                    ok.Replace("\"events\":[", "\"lobby\":[{\"team\":1,\"uid\":\"123456789\"}],\"events\":["),
                    ok.Replace(endIso, DateTimeOffset.Now.AddDays(2).ToString("o")),
                    "not json" })
                    if (ExternalIngestSource.Validate(bad).Ok) throw new Exception("a bad file was accepted: " + bad.Substring(0, Math.Min(60, bad.Length)));
                // 2.0.1: 18v18 (explicit, or Other + modeName) and source.kind "ocr" with confidence / needs_review are accepted
                string g18 = ok.Replace("\"kind\":\"manual\"", "\"kind\":\"ocr\",\"confidence\":0.72,\"needs_review\":true").Replace("\"mode\":\"Quick Play\"", "\"mode\":\"18v18\"");
                var vg = ExternalIngestSource.Validate(g18); if (!vg.Ok || !vg.Grind || vg.Kind != "ocr") throw new Exception("18v18 + ocr refused: " + vg.Why);
                var vo = ExternalIngestSource.Validate(ok.Replace("\"mode\":\"Quick Play\"", "\"mode\":\"Other\",\"modeName\":\"Lord farm 18 vs 18\""));
                if (!vo.Ok || !vo.Grind) throw new Exception("Other + modeName 18 vs 18 not routed to 18v18: " + vo.Why);
                var va = ExternalIngestSource.Validate(ok.Replace("\"mode\":\"Quick Play\"", "\"mode\":\"Other\",\"modeName\":\"Arcade\""));
                if (!va.Ok || va.Grind) throw new Exception("Other + Arcade");
                if (ExternalIngestSource.Validate(ok).Grind) throw new Exception("Quick Play read as 18v18");
                // 2.0.1: an outside tool's opt-in API lookup of your own history: accepted with null v2 fields, own player_uid only
                string ext = ok.Replace("\"kind\":\"manual\"", "\"kind\":\"external_adapter\"").Replace("\"durationSec\":600}", "\"durationSec\":600,\"replayId\":null}")
                    .Replace("\"heroIds\":[\"1036\"]", "\"player_uid\":\"1111111111\",\"heroIds\":[\"1036\"],\"finalHits\":null,\"damageBlocked\":null");
                var ve = ExternalIngestSource.Validate(ext, "1111111111"); if (!ve.Ok || ve.Kind != "external_adapter") throw new Exception("external_adapter refused: " + ve.Why);
                if (ExternalIngestSource.Validate(ext, "2222222222").Ok) throw new Exception("external_adapter for another account accepted (player_uid)");
                var vx = ExternalIngestSource.Validate(ext.Replace("\"mode\":\"Quick Play\"", "\"mode\":\"Other\",\"modeName\":\"18v18\""), "1111111111"); if (!vx.Ok || !vx.Grind) throw new Exception("external_adapter 18v18 not routed");
                var rx = LocalTimelineRecord.FromIngest(ve); string sx = rx.Summary(CoachsRead.Lines(rx));
                if (!double.IsNaN(rx.MeNum("finalHits")) || !double.IsNaN(rx.MeNum("damageBlocked")) || sx.Contains("NaN")) throw new Exception("null v2 fields not kept as unknown: " + sx);
                if (ExternalIngestSource.Validate(ok.Replace("\"events\":[", "\"mvp_uid\":\"123456789\",\"events\":[")).Ok) throw new Exception("an mvp_uid (another player) was accepted");
                foreach (var bad in new[] { ok.Replace("\"kind\":\"manual\"", "\"kind\":\"memory\""), ok.Replace("\"mode\":\"Quick Play\"", "\"mode\":\"Other\",\"modeName\":18"), ok.Replace("\"mode\":\"Quick Play\"", "\"mode\":\"18v6\"") })
                    if (ExternalIngestSource.Validate(bad).Ok) throw new Exception("a bad mode / kind was accepted");
                // your own ID in "me" is fine; someone else's is not (made-up numbers, never a real UID)
                string withMe = ok.Replace("\"heroIds\":[\"1036\"]", "\"uid\":\"1111111111\",\"heroIds\":[\"1036\"]");
                if (!ExternalIngestSource.Validate(withMe, "1111111111").Ok) throw new Exception("your own uid in me was refused");
                if (ExternalIngestSource.Validate(withMe, "2222222222").Ok) throw new Exception("another account's uid in me was accepted");
                // the watcher, in a temp inbox: one good file, one bad, one half-written .tmp that must be left alone
                string tmp = Path.Combine(Path.GetTempPath(), "timestream-selftest-inbox-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                var got = new List<IngestResult>(); var done = new ManualResetEvent(false);
                var src = new ExternalIngestSource(tmp, r => { lock (got) { got.Add(r); if (got.Count >= 4) done.Set(); } });
                src.OwnUid = () => "1111111111";   // made-up
                try
                {
                    src.Start();
                    File.WriteAllText(Path.Combine(tmp, "a.json.tmp"), ok); File.Move(Path.Combine(tmp, "a.json.tmp"), Path.Combine(tmp, "a.json"));
                    File.WriteAllText(Path.Combine(tmp, "b.json"), "not json");
                    string g18me = g18.Replace("\"heroIds\":[\"1036\"]", "\"uid\":\"1111111111\",\"heroIds\":[\"1036\"]");
                    File.WriteAllText(Path.Combine(tmp, "d.json.tmp"), g18me); File.Move(Path.Combine(tmp, "d.json.tmp"), Path.Combine(tmp, "d.json"));
                    File.WriteAllText(Path.Combine(tmp, "e.json"), g18me.Replace("1111111111", "2222222222"));
                    File.WriteAllText(Path.Combine(tmp, "c.json.tmp"), ok);
                    if (!done.WaitOne(10000)) throw new Exception("the watcher didn't pick the files up within 10 s (" + got.Count + ")");
                    Thread.Sleep(300);
                    if (!File.Exists(Path.Combine(tmp, "done", "a.json"))) throw new Exception("good file not in done\\");
                    if (!File.Exists(Path.Combine(tmp, "rejected", "b.json")) || !File.Exists(Path.Combine(tmp, "rejected", "b.json.why.txt"))) throw new Exception("bad file not in rejected\\ with a reason");
                    if (!File.Exists(Path.Combine(tmp, "c.json.tmp"))) throw new Exception("a half-written .tmp file was touched");
                    if (!File.Exists(Path.Combine(tmp, "done", "d.json"))) throw new Exception("18v18 ocr file (your own uid) not in done\\");
                    if (!File.Exists(Path.Combine(tmp, "rejected", "e.json"))) throw new Exception("18v18 ocr file with another account's uid not in rejected\\");
                    lock (got) if (!got.Any(x => x.File == "d.json" && x.Ok && x.Grind)) throw new Exception("d.json not flagged 18v18");
                }
                finally { src.Dispose(); try { Directory.Delete(tmp, true); } catch { } }
            });
        }
    }
}
