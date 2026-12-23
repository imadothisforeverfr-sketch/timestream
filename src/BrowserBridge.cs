// Timestream - BROWSER HELPER: your own RivalsVision data, passed on by your browser.
// Copyright (c) 2026 imadothisforeverfr-sketch. All rights reserved. Not open source: see LICENSE.txt.
//
// Why: since 2026-12-14 RivalsVision's replay analysis (impact, game reviews, how you died) is only loaded by its site's own
// scripts, behind Cloudflare, which turns apps away. Timestream never knocks on that door. Instead, a small userscript
// (Tampermonkey) runs ONLY while you have rivalsvision.com open in your browser: when the page loads your player data for you,
// it hands a copy of that same data to Timestream on this PC. It sends no requests to RivalsVision of its own.
//
// What it passes on: only YOUR player's summary, analysis and match list (UID from config.json; anything else is refused).
// Where: http://127.0.0.1:<port>/rv on this PC only (TcpListener on the loopback address, never the network).
// Safety: every post needs the secret key in data\bridge.key (made on this PC, never published); the key is only inside the
// userscript this app serves, and that file is refused to <script> tags and page scripts (Sec-Fetch-Dest) and served as plain
// text with nosniff, so a web page can't load it and read the key. Host must be 127.0.0.1 (no DNS rebinding). Bodies up to 8 MB.
// What happens then: saved as data\raw\bridge_<kind>.json, then build.py runs (update.py --build); build.py takes the newest
// copy of each part, page or browser.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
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
        TcpListener bridge; Thread bridgeThread; DispatcherTimer bridgeBuildTimer; bool bridgeBuildDue;
        internal string bridgeRawDir;   // self-test only: a temp folder instead of data\\raw
        internal DateTime bridgeLast = DateTime.MinValue; internal string bridgeLastKinds = "";
        int BridgePort { get { var v = J.N(cfg, "bridge_port"); return double.IsNaN(v) || v < 1024 || v > 65535 ? 47615 : (int)v; } }
        bool BridgeOn { get { return RvLiveOn && J.G(cfg, "browser_bridge") as bool? != false; } }
        internal string BridgeScriptUrl { get { return "http://127.0.0.1:" + BridgePort + "/timestream-rivalsvision.user.js"; } }
        static readonly Regex bridgePath = new Regex(@"^/api/players/(\d{1,18})/(summary|analysis|matches)(\?[A-Za-z0-9_=&%.,-]*)?$");

        // 2.0.6: one match's review, or the comparison numbers for one hero (Review206.cs). Checked for your own ID before anything is kept.
        static readonly Regex reviewPath = new Regex(@"^/api/(?:matches/([0-9_]{8,80})/analysis|breakdown/averages\?hero=(\d{4,5}))$");

        string BridgeKey()
        {
            string f = System.IO.Path.Combine(root, "data", "bridge.key");
            try { if (File.Exists(f)) { var k = File.ReadAllText(f).Trim(); if (Regex.IsMatch(k, "^[0-9a-f]{32}$")) return k; } } catch { }
            var b = new byte[16]; using (var r = RandomNumberGenerator.Create()) r.GetBytes(b);
            string key = string.Concat(b.Select(x => x.ToString("x2")));
            try { File.WriteAllText(f, key); } catch (Exception ex_) { HookError("bridge.key write", ex_); }
            return key;
        }

        void StartBridge()
        {
            if (bridge != null || SelfTest || !BridgeOn) return;
            try { bridge = new TcpListener(IPAddress.Loopback, BridgePort); bridge.Start(); }
            catch (Exception ex)
            {
                bridge = null;
                bool busy = ex is SocketException && ((SocketException)ex).SocketErrorCode == SocketError.AddressAlreadyInUse;   // REVIEW-1.6 MNW 9
                SetStatus(busy ? "Browser helper: port " + BridgePort + " is in use by another program. Restart Timestream; if it stays busy, set \"bridge_port\" in config.json to another number and reinstall the helper from MATCH > ▸ HOW TO. The clipboard and imports folder still work."
                    : "Browser helper could not start on port " + BridgePort + " (" + ex.Message + "); the clipboard and imports folder still work"); StartClipboardWatch(); StartHarWatch(); return; }
            string key = BridgeKey();
            bridgeThread = new Thread(() =>
            {
                while (true)
                {
                    TcpClient c;
                    try { c = bridge.AcceptTcpClient(); } catch { return; }   // Stop() ends the loop
                    ThreadPool.QueueUserWorkItem(_ => { try { using (c) BridgeServe(c, key); } catch { } });
                }
            }) { IsBackground = true, Name = "browser-helper" };
            bridgeThread.Start();
            Closed += (s, e) => StopBridge();
            StartClipboardWatch(); StartHarWatch();
        }
        void StopBridge() { try { if (bridge != null) bridge.Stop(); } catch { } bridge = null; }

        // One request per connection: a small HTTP/1.1 reader, enough for the userscript's posts and the script download.
        void BridgeServe(TcpClient c, string key)
        {
            c.ReceiveTimeout = 10000; c.SendTimeout = 10000;
            var ns = c.GetStream();
            var head = new MemoryStream(); uint last4 = 0;
            while (true)
            {
                if (head.Length >= 16384) return;
                int b = ns.ReadByte(); if (b < 0) return;
                head.WriteByte((byte)b); last4 = (last4 << 8) | (uint)b;
                if (last4 == 0x0D0A0D0Au) break;   // blank line: end of the headers
            }
            var lines = Encoding.ASCII.GetString(head.ToArray()).Split(new[] { "\r\n" }, StringSplitOptions.None);
            var first = lines[0].Split(' '); if (first.Length < 2) return;
            string method = first[0], target = first[1];
            var h = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var l in lines.Skip(1)) { int i = l.IndexOf(':'); if (i > 0) h[l.Substring(0, i).Trim()] = l.Substring(i + 1).Trim(); }
            Func<string, string> hv = n => h.ContainsKey(n) ? h[n] : "";
            if (hv("Host") != "127.0.0.1:" + BridgePort) { BridgeReply(ns, 403, "wrong host"); return; }   // DNS rebinding

            if (method == "GET" && target == "/timestream-rivalsvision.user.js")
            {
                string dest = hv("Sec-Fetch-Dest").ToLowerInvariant();
                if (dest != "" && dest != "document") { BridgeReply(ns, 403, "open this address in the browser's address bar"); return; }
                string uid = J.S(cfg, "player_id");
                if (!uidOk.IsMatch(uid)) { BridgeReply(ns, 409, "Set your player ID in Timestream first (the player icon at the top)."); return; }
                BridgeReply(ns, 200, BridgeUserScript(key, uid, BridgePort), "text/plain; charset=utf-8");
                return;
            }
            if (method != "POST" || target != "/rv") { BridgeReply(ns, 404, "not here"); return; }
            if (!FixedEq(hv("X-Timestream-Key"), key)) { BridgeReply(ns, 403, "wrong key: reinstall the userscript from Timestream"); return; }
            int len; if (!int.TryParse(hv("Content-Length"), out len) || len <= 0 || len > 8 * 1024 * 1024) { BridgeReply(ns, 413, "too big"); return; }
            var body = new byte[len]; int got = 0;
            while (got < len) { int n = ns.Read(body, got, len - got); if (n <= 0) return; got += n; }
            string err = BridgeTake(hv("X-Timestream-Path"), Encoding.UTF8.GetString(body));
            BridgeReply(ns, err == null ? 200 : 422, err ?? "ok");
        }
        static bool FixedEq(string a, string b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            int d = 0; for (int i = 0; i < a.Length; i++) d |= a[i] ^ b[i]; return d == 0;
        }
        static void BridgeReply(Stream ns, int code, string text, string type = "text/plain; charset=utf-8")
        {
            var b = Encoding.UTF8.GetBytes(text);
            string reason = code == 200 ? "OK" : code == 404 ? "Not Found" : code == 403 ? "Forbidden" : "Error";
            var hd = Encoding.ASCII.GetBytes("HTTP/1.1 " + code + " " + reason + "\r\nContent-Type: " + type + "\r\nContent-Length: " + b.Length +
                "\r\nX-Content-Type-Options: nosniff\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n");
            ns.Write(hd, 0, hd.Length); ns.Write(b, 0, b.Length); ns.Flush();
        }

        // Checks and saves one piece of player data; returns null when kept, else why not. Runs off the UI thread.
        internal string BridgeTake(string path, string json)
        {
            var rm = reviewPath.Match(path ?? "");
            if (rm.Success) return rm.Groups[1].Success ? TakeReview206("review", rm.Groups[1].Value, json) : TakeReview206("averages", rm.Groups[2].Value.Substring(0, 4), json);
            var m = bridgePath.Match(path ?? "");
            if (!m.Success) return "not a player data address";
            if (m.Groups[1].Value != J.S(cfg, "player_id")) return "not your player";
            string kind = m.Groups[2].Value, q = m.Groups[3].Value;
            if (kind == "matches" && !(q.Contains("season=all") && q.Contains("mode=all"))) return "only the all-seasons, all-modes match list is kept";
            if (kind != "matches" && q != "") return "only the plain " + kind + " is kept";
            object v;
            try { v = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(json); } catch { return "not JSON"; }
            var d = v as IDictionary<string, object>; if (d == null) return "not a JSON object";
            if (kind == "analysis" && !(J.G(J.G(d, "summary"), "rated") is IDictionary<string, object>)) return "analysis without ratings";
            if (kind == "summary" && !(J.G(d, "heroes") is object[])) return "summary without heroes";
            if (kind == "matches" && !(J.G(d, "items") is object[])) return "match list without items";
            double now = (DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            string file = System.IO.Path.Combine(bridgeRawDir ?? System.IO.Path.Combine(root, "data", "raw"), "bridge_" + kind + ".json");
            string tmp = file + ".tmp";
            File.WriteAllText(tmp, "{\"key\":" + new JavaScriptSerializer().Serialize(path) + ",\"at\":" + now.ToString("0", CultureInfo.InvariantCulture) + ",\"v\":" + json + "}", new UTF8Encoding(false));
            if (File.Exists(file)) File.Delete(file);
            File.Move(tmp, file);
            Dispatcher.BeginInvoke(new Action(() => BridgeGot(kind)));
            return null;
        }

        void BridgeGot(string kind)
        {
            bridgeLast = DateTime.Now;
            if (!bridgeLastKinds.Contains(kind)) bridgeLastKinds = (bridgeLastKinds + " " + kind).Trim();
            if (SelfTest) return;
            bridgeBuildDue = true;
            if (bridgeBuildTimer == null)
            {
                // the page loads summary, matches and analysis within a second or two: wait 4 s, then one rebuild for all of them
                bridgeBuildTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
                bridgeBuildTimer.Tick += (s, e) =>
                {
                    if (!bridgeBuildDue) { bridgeBuildTimer.Stop(); return; }
                    if (updater != null && !updater.HasExited) return;   // an update is running: try again in 4 s
                    bridgeBuildDue = false; bridgeBuildTimer.Stop();
                    string kinds = bridgeLastKinds; bridgeLastKinds = "";
                    UpdateData(true, false, true, "Got your " + kinds.Replace(" ", ", ").Replace("analysis", "replay analysis") + " from RivalsVision in your browser ✔");
                };
            }
            bridgeBuildTimer.Stop(); bridgeBuildTimer.Start();
        }

        // ---- Safeguard 1: the clipboard. The userscript copies {"timestream":"rv1","items":[{path, body}]} when it can't reach the
        // app (or from its menu). Timestream checks the clipboard's change counter every 1.5 s (cheap) and reads the text only
        // when it changed; anything without that marker is never looked at again.
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();
        DispatcherTimer clipTimer; uint clipSeq;
        void StartClipboardWatch()
        {
            if (clipTimer != null || SelfTest || !BridgeOn) return;
            clipSeq = GetClipboardSequenceNumber();
            clipTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
            clipTimer.Tick += (s, e) =>
            {
                uint n = GetClipboardSequenceNumber(); if (n == clipSeq) return; clipSeq = n;
                string t; try { if (!Clipboard.ContainsText()) return; t = Clipboard.GetText(); } catch { return; }
                if (t.Length < 30 || t.Length > 30 * 1024 * 1024 || !t.StartsWith("{\"timestream\":\"rv1\"")) return;
                string msg = BridgeTakeBundle(t);
                SetStatus(msg);
            };
            clipTimer.Start();
        }
        internal string BridgeTakeBundle(string text)
        {
            object v; try { v = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(text); } catch { return "Browser copy: not readable"; }
            var items = J.G(v, "items") as object[]; if (items == null) return "Browser copy: nothing in it";
            int ok = 0; string why = "";
            foreach (var it in items) { string e = BridgeTake(J.S(it, "path"), J.S(it, "body")); if (e == null) ok++; else why = e; }
            return ok > 0 ? "Read " + ok + " part" + (ok == 1 ? "" : "s") + " of your RivalsVision data from the clipboard ✔" : "Clipboard had RivalsVision data Timestream couldn't use: " + why;
        }

        // ---- Safeguard 2: a .har network log dropped in the imports folder (browser DevTools > Network > Export HAR, after
        // opening your profile on RivalsVision). Only your own summary / analysis / match list is taken (newest of each), the
        // same checks as above. A HAR file can hold your browser's cookies, so it's deleted once imported; one with nothing
        // usable is renamed *.not-imported.har and the status says why.
        FileSystemWatcher harWatch; readonly HashSet<string> harBusy = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        internal string ImportsDir { get { return System.IO.Path.Combine(root, "imports"); } }
        void StartHarWatch()
        {
            if (harWatch != null || SelfTest || !BridgeOn) return;
            try
            {
                Directory.CreateDirectory(ImportsDir);
                harWatch = new FileSystemWatcher(ImportsDir, "*.har") { NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size };
                FileSystemEventHandler h = (s, e) => HarSoon(e.FullPath);
                harWatch.Created += h; harWatch.Changed += h; harWatch.Renamed += (s, e) => HarSoon(e.FullPath);
                harWatch.EnableRaisingEvents = true;
                foreach (var f in Directory.GetFiles(ImportsDir, "*.har")) if (!f.EndsWith(".not-imported.har", StringComparison.OrdinalIgnoreCase)) HarSoon(f);   // dropped while the app was closed
            }
            catch (Exception ex) { SetStatus("Imports folder watcher could not start: " + ex.Message); }
        }
        void HarSoon(string f)
        {
            if (f.EndsWith(".not-imported.har", StringComparison.OrdinalIgnoreCase)) return;
            lock (harBusy) { if (!harBusy.Add(f)) return; }
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    // wait until the browser has finished writing it (same size twice, and it opens without sharing)
                    long last = -1;
                    for (int i = 0; i < 120; i++)
                    {
                        Thread.Sleep(1000);
                        if (!File.Exists(f)) return;
                        long len = new FileInfo(f).Length;
                        if (len == last && len > 0) { try { using (File.Open(f, FileMode.Open, FileAccess.Read, FileShare.None)) { } break; } catch { } }
                        last = len;
                    }
                    string msg = HarImport(f);
                    Dispatcher.BeginInvoke(new Action(() => SetStatus(msg)));
                }
                catch (Exception ex) { Dispatcher.BeginInvoke(new Action(() => SetStatus("HAR import failed: " + ex.Message))); }
                finally { lock (harBusy) harBusy.Remove(f); }
            });
        }
        internal string HarImport(string f)
        {
            string name = System.IO.Path.GetFileName(f);
            if (new FileInfo(f).Length > 300L * 1024 * 1024) return HarReject(f, "over 300 MB");
            object v; try { v = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 256 }.DeserializeObject(File.ReadAllText(f)); }
            catch { return HarReject(f, "not a HAR file"); }
            var entries = J.G(J.G(v, "log"), "entries") as object[]; if (entries == null) return HarReject(f, "no network entries in it");
            var best = new Dictionary<string, Tuple<string, string, string>>();   // kind -> (time, path, body)
            foreach (var en in entries)
            {
                Uri u; if (!Uri.TryCreate(J.S(J.G(en, "request"), "url"), UriKind.Absolute, out u)) continue;
                if (u.Host != "rivalsvision.com" || u.Scheme != "https") continue;
                var m = bridgePath.Match(u.PathAndQuery); bool rv6 = reviewPath.IsMatch(u.PathAndQuery); if (!m.Success && !rv6) continue;
                var resp = J.G(en, "response"); if (J.N(resp, "status") != 200) continue;
                var ct = J.G(resp, "content"); string body = J.S(ct, "text"); if (body == "") continue;
                if (J.S(ct, "encoding") == "base64") { try { body = Encoding.UTF8.GetString(Convert.FromBase64String(body)); } catch { continue; } }
                string kind = rv6 ? u.PathAndQuery : m.Groups[2].Value, at = J.S(en, "startedDateTime");
                Tuple<string, string, string> was;
                if (!best.TryGetValue(kind + m.Groups[3].Value, out was) || string.CompareOrdinal(at, was.Item1) > 0) best[kind + m.Groups[3].Value] = Tuple.Create(at, u.PathAndQuery, body);
            }
            int ok = 0; string why = "no RivalsVision player data in it (open your profile on RivalsVision with the Network tab recording, then export)";
            foreach (var b in best.Values) { string e = BridgeTake(b.Item2, b.Item3); if (e == null) ok++; else why = e; }
            if (ok == 0) return HarReject(f, why);
            try { File.Delete(f); } catch { }
            return "Imported " + ok + " part" + (ok == 1 ? "" : "s") + " of your RivalsVision data from " + name + " ✔ (file deleted: it can hold your browser cookies)";
        }
        static string HarReject(string f, string why)
        {
            string to = f.Substring(0, f.Length - 4) + ".not-imported.har";
            try { if (File.Exists(to)) File.Delete(to); File.Move(f, to); } catch (Exception ex_) { HookError("imports move", ex_); }
            return "Couldn't import " + System.IO.Path.GetFileName(f) + ": " + why + ". Renamed it .not-imported.har; delete it when done (it can hold your browser cookies).";
        }

        // ---- MATCH tab: "▸ HOW TO" drop-down, under PLAN THIS MATCH. Where your games come from, step by step.
        bool howOpen;
        void HowToSection(StackPanel sp)
        {
            var hdr = U.Row(U.T((howOpen ? "▾" : "▸") + " HOW TO", 12.5, P.Orange, FontWeights.Bold),
                U.T("   where your games come from", 11.5, P.Dim2));
            hdr.Margin = new Thickness(0, 4, 0, 4); hdr.Tag = "match:howto"; U.Click(hdr, () => { howOpen = !howOpen; RenderLive(); });
            sp.Children.Add(hdr);
            if (!howOpen) return;
            var box = new StackPanel { Margin = new Thickness(14, 0, 0, 8) };
            Action<string> head = t => { var x = U.H(t, 13.5, P.Yellow); x.Margin = new Thickness(0, 10, 0, 3); box.Children.Add(x); };
            Action<string> line = t => { var x = U.T(t, 12.5, P.Text); x.TextWrapping = TextWrapping.Wrap; x.Margin = new Thickness(0, 1, 0, 1); box.Children.Add(x); };
            Action<string> small = t => { var x = U.T(t, 11.5, P.Dim2); x.TextWrapping = TextWrapping.Wrap; x.Margin = new Thickness(0, 2, 0, 2); box.Children.Add(x); };

            head("1. LOCAL FIRST (on this PC, nothing sent anywhere)");
            line("• The collector (optional, off by default): a separate program that saves a file after each match. Turn it on in Settings > Collector. A file Timestream can't use is set aside with the reason." + (ingest != null ? "  It is on now." : "  It is off now."));
            line("• A replay file: export your own game from RivalsData's replay viewer and use \"+ Replay\" on the game. It gives the most detail.\n• The screen reader: press the hotkey on the end-of-match scoreboard, check your line, then save.");
            line("• Your own recording: attach it to a saved game under Coach & map. Every time you click there opens the video at that moment.");
            small("You > Stats lists which numbers are missing and what fills them.");

            head("2. AFTER A MATCH");
            line("• A new collector file shows up in Matches and You within a few seconds, without a click.");
            line("• A scoreboard gives your numbers next to your usual. A replay file, or the collector's in-match reading, adds the fights, who killed you, and what your ults got.");
            line("• Next game: Heroes > Counter pick shows what to play into their team.");
            small(InboxStatus());
            sp.Children.Add(box);
        }

        internal static string BridgeUserScript(string key, string uid, int port)
        {
            return @"// ==UserScript==
// @name         Timestream: RivalsVision to the app
// @namespace    timestream
// @version      1.1
// @description  While rivalsvision.com is open, passes YOUR player data (as the page loads it for you) to Timestream on this PC. Sends nothing to RivalsVision.
// @match        https://rivalsvision.com/*
// @run-at       document-start
// @grant        GM_xmlhttpRequest
// @grant        GM_setClipboard
// @grant        GM_registerMenuCommand
// @grant        unsafeWindow
// @connect      127.0.0.1
// ==/UserScript==
(function () {
  'use strict';
  var KEY = '" + key + @"', UID = '" + uid + @"', TO = 'http://127.0.0.1:" + port + @"/rv';
  var want = /^\/api\/players\/(\d+)\/(summary|analysis|matches)(\?.*)?$/;
  var want2 = /^\/api\/(matches\/[0-9_]+\/analysis|breakdown\/averages\?hero=\d+)$/;   // a match you open, and the comparison numbers for its hero
  var seen = {};   // newest copy of each part, for the clipboard way
  function toClipboard() {
    var items = Object.keys(seen).map(function (k) { return seen[k]; });
    if (!items.length) return false;
    GM_setClipboard(JSON.stringify({ timestream: 'rv1', items: items }), 'text');
    return true;
  }
  function send(path, text) {
    var k = want.exec(path); seen[k ? k[2] : path.indexOf('averages') > 0 ? 'averages' : 'review'] = { path: path, body: text };
    var fail = function () { toClipboard(); };   // the app isn't listening (closed, or blocked): Timestream reads the clipboard instead
    GM_xmlhttpRequest({ method: 'POST', url: TO, data: text, timeout: 8000, onerror: fail, ontimeout: fail,
      onload: function (r) { if (r.status !== 200 && r.status !== 422) fail(); },
      headers: { 'Content-Type': 'application/json', 'X-Timestream-Key': KEY, 'X-Timestream-Path': path } });
  }
  GM_registerMenuCommand('Copy my data for Timestream', function () {
    if (!toClipboard()) alert('Timestream: open your RivalsVision profile first, then try again.');
  });
  // a match page: only when you played in it; every other player's name and ID is taken out here, before it leaves the page
  function mine(text) {
    var d = JSON.parse(text), a = d.analysis, ps = a && a.players; if (!Array.isArray(ps)) return null;
    if (!ps.some(function (p) { return String(p.uid) === UID; })) return null;
    ps.forEach(function (p) { delete p.name; delete p.serverTruth; if (String(p.uid) !== UID) delete p.uid; });
    delete a.serverTruth; delete a.projection; delete a.roleReview; delete d.record; delete d.tags;
    return JSON.stringify(d, function (k, v) { return k === 'explain' || k === 'evidence' || k === 'title' || k === 'text' ? undefined : v; });
  }
  function check(url, text) {
    try {
      var u = new URL(url, location.href);
      if (u.origin !== location.origin) return;
      var p = u.pathname + u.search, m = want.exec(p);
      if (m && m[1] === UID) send(p, text);
      if (want2.test(p)) { var t = p.indexOf('averages') > 0 ? text : mine(text); if (t) send(p, t); }
    } catch (e) { }
  }
  var w = unsafeWindow, own = w.fetch;
  w.fetch = function (input, init) {
    var pr = own.apply(this, arguments);
    try {
      var url = typeof input === 'string' ? input : (input && input.url) || String(input);
      var q = new URL(url, location.href); if (want.test(q.pathname) || want2.test(q.pathname + q.search)) pr.then(function (r) { if (r.ok) r.clone().text().then(function (t) { check(url, t); }); }, function () { });
    } catch (e) { }
    return pr;
  };
  document.addEventListener('DOMContentLoaded', function () {
    var b = document.getElementById('vision-boot'); if (!b) return;
    try { var reads = JSON.parse(b.textContent).reads || {}; Object.keys(reads).forEach(function (k) { check(k, JSON.stringify(reads[k])); }); } catch (e) { }
  });
})();
";
        }
    }
}
