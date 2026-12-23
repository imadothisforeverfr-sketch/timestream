# Timestream - Copyright (c) 2026 imadothisforeverfr-sketch. All rights reserved.
# Not open source: see LICENSE.txt. Copying, modifying or redistributing requires written permission.
"""Turns the cached rivalsvision.com pages in data/raw into data/data.json for the app.
Only facts (numbers, keys, cooldowns, ability names) are kept, plus counter tags derived here."""
import html
import re, json, os, time, glob, shutil, sys


def save_json(path, obj, **kw):
    """Write to a temp file, then swap it in, so a crash can never leave a half-written file."""
    tmp = '%s.%d.tmp' % (path, os.getpid())
    with open(tmp, 'w', encoding='utf-8') as fh:
        json.dump(obj, fh, **kw)
    os.replace(tmp, path)


def load_json(path, default):
    """A missing or unreadable file gives the default (the problem is logged), never an abort."""
    if not os.path.exists(path):
        return default
    try:
        with open(path, encoding='utf-8') as fh:
            return json.load(fh)
    except Exception as e:
        print('skipped unreadable file', os.path.basename(path), '-', e)
        return default

HERE = os.path.dirname(os.path.abspath(__file__))
RAW = os.path.join(HERE, 'data', 'raw')
OUT = os.path.join(HERE, 'data', 'data.json')
CFG = json.load(open(os.path.join(HERE, 'config.json'), encoding='utf-8-sig'))


def boot(path):
    t = open(path, encoding='utf-8').read()
    m = re.search(r'id="vision-boot" type="application/json">(.*?)</script>', t, re.S)
    return json.loads(m.group(1))['reads'] if m else {}


def tx(o):
    return (o or {}).get('text', '') if isinstance(o, dict) else (o or '')


# ---------- counter vocabulary ----------
CC = {
    'stun': r'\bstun', 'sleep': r'\bsleep|\basleep', 'freeze': r'\bfreez|\bfrozen', 'hook': r'\bhook',
    'pull': r'\bpull(?:s|ing)? (?:in )?(?:an? |the |all )?(?:enemy|enemies|targets?|them|you|nearby|opponents?|heroes)', 'grab': r'\bgrab', 'launch': r'launch(?:es|ing)? (?:nearby |all |every |the )?(?:enemies|enemy|them|targets?|anyone|everyone)\b|launch(?:es|ed)? (?:\w+ ){0,2}for [\d.]+ ?s|[\d.]+ ?s launch|\b(?:a|and|small|brief|briefly|slight|vertical) (?:\w+ )?launch(?:-up)?\b|get launched|launching on|knock-?up|knocks? (?:enemies|them|targets?) up',
    'knockback': r'knock-?back|knocks? \w+ back|push(?:es)? \w+ back', 'root': r'\broot|immobili',
    'slow': r'\bslow', 'anti-heal': r'healing reduction|reduc\w* \w* ?healing|anti-heal|can\'t be healed|block\w* healing',
    'barrier': r'\bbarrier|(?:creates?|deploys?|raises?|summons?|places?|puts? up|throws?|builds?|forms?) (?:an? |the )?(?:\w+ ){0,2}wall\b', 'shield': r'\bshield', 'cleanse': r'\bcleans', 'invisible': r'invisib|stealth',
    'unstoppable': r'unstoppable', 'invulnerable': r'invulnerab|invincib|untargetable|immune to damage',
    'heal': r'\bheal', 'damage reduction': r'damage reduction|reduc\w* (?:incoming )?damage', 'bonus HP': r'bonus HP',
    'dash': r'\bdash|\bblink|teleport|\bleap|\blunge', 'flight': r'\bfl(?:y|ies|ight)\b|\bhover',
    'burst': r'burst', 'execute': r'below \d+% |low-health|execute',
}
# what we offer when a hero is "stopped by" something
HARD_CC = ['stun', 'sleep', 'freeze', 'hook', 'pull', 'grab', 'root', 'launch', 'knockback', 'slow', 'anti-heal', 'barrier', 'shield']
NEG = re.compile(r"\b(?:don't|doesn't|won't|can't|cannot|isn't|aren't|not|ignore|ignores|only|unless|no longer|immune|unstoppable)\b", re.I)
SAFE_FROM = {'stun': 'stuns', 'sleep': 'sleeps', 'freeze': 'freezes', 'hook': 'hooks', 'pull': 'pulls', 'grab': 'grabs',
             'root': 'roots', 'launch': 'launches', 'knockback': 'knockbacks', 'slow': 'slows'}


# from the Marvel Rivals wiki Control/Status Effects pages: CC the text parser misses
EXTRA_CC = {"Devil's Latch": ['pull'], 'Ruthless Pursuit': ['launch'], 'Psionic Seduction': ['pull'], 'Radioactive Lockdown': ['stun'],
            'Force Physics': ['knockback', 'pull'], "It's Jeff!": ['grab'], 'Mag-Cannon': ['knockback'], 'Southern Brawl': ['launch'],
            'Storm Surge': ['pull'], 'Feast of the Abyss': ['launch', 'anti-heal'], 'Spectral Surge': ['pull'],
            'Daywalker Dash, sword form': ['anti-heal'], 'Bloodline Awakening': ['anti-heal'], 'Explosive Trick': ['anti-heal']}
# checked by hand: the text matches a CC word but the ability doesn't do that to enemies
NOT_CC = {('Moon Knight', 'Moonlight Hook', 'hook'), ('Moon Knight', 'Moonlight Hook', 'pull')}
ENEMY_FX = set(HARD_CC) - {'barrier', 'shield'} | {'anti-heal'}
SKIP_FX = re.compile(r"immun|ignor|doesn't|does not|no launch|back through|can still|still affect|still land|blocks? (?:shots|projectiles|hooks)|\baccept", re.I)
SELF_FX = re.compile(r"(?:launch|launches|anti-heals?|roots?|stuns?|pulls?|knocks?)\s+(?:him|her|you|himself|herself|both of you|[A-Z][a-z]+ (?:roughly|about|up|back|toward|forward|into))\b")


def cats(s, keys=None):
    out = [k for k, p in CC.items() if (keys is None or k in keys) and re.search(p, s, re.I)]
    if keys is None and (SKIP_FX.search(s) or SELF_FX.search(s)):
        out = [k for k in out if k not in ENEMY_FX or (k == 'launch' and 'both of you' in s)]
    return out


def sentences(s):
    return [x for x in re.split(r'(?<=[.!?])\s+', s or '') if x]


NUM = re.compile(r'(\d[\d,.]*\s*(?:%|damage/s|damage|HP/s|HP|m/s|m\b|s\b|rounds|charges?|shots?|hits?)(?:\s+(?:on a headshot|headshot|per (?:shot|bullet|hit|second|swing)))?)')


def nums(s):
    out = []
    for m in NUM.findall(s or ''):
        m = m.strip()
        if m not in out:
            out.append(m)
    return out[:6]


def first_sentence(t, n=200):
    t = (t or '').strip()
    m = re.match(r'(.+?[.!?])(?:\s+[A-Z(]|$)', t)
    t = m.group(1) if m else t
    return t if len(t) <= n else t[:n - 1].rsplit(' ', 1)[0] + '…'


def technique(t):
    """A playbook technique -> {t: title, how: what to press, why: what it gets you, u: payoff unconfirmed, bug}.
    RivalsVision tags each part's status; an 'unverified' payoff is not shown as fact (2026-12-12)."""
    st, be = t.get('steps') or {}, t.get('benefit') or {}
    unconf = be.get('status') == 'unverified' or st.get('status') == 'unverified'
    title = t.get('title', '')
    return {'t': title, 'how': first_sentence(tx(st)), 'why': '' if unconf else first_sentence(tx(be)), 'u': unconf,
            'bug': bool(re.search(r'\bbug\b', title + ' ' + tx(st) + ' ' + tx(be), re.I))}


def speed_text(v):
    """'6m/s', '6 m/s' and '600' (cm/s on newer pages) all become '6 m/s'."""
    v = (v or '').strip()
    m = re.match(r'^([\d.]+)\s*(m/s)?$', v)
    if not m:
        return v
    n = float(m.group(1))
    if not m.group(2) and n >= 100:
        n /= 100
    return ('%g' % n) + ' m/s'


def chain(c, own=()):
    """A playbook combo -> {'t': title, 'c': 'A → B → C', 'd': one short line (damage, time or what it's for)}.
    Combos written as a sentence ("Spear Toss into a group and back off") get their steps from the ability names in it,
    in the order they appear, so no combo shows up empty (2026-12-12)."""
    text = tx(c).strip()
    sents = [x.strip() for x in re.split(r'(?<![Vv]s\.)(?<=[.!?])\s+(?=[A-Z])', text) if x.strip()]   # "Vs. Invisible Woman" is one sentence
    head = sents[0] if sents else text
    if ':' not in head:
        return {'t': head[:70].rstrip('.'), 'c': '', 'd': ''}
    t, rest = head.split(':', 1)
    rest = rest.strip().rstrip('.')
    if '→' in rest and len(rest) < 170:
        d = sents[1] if len(sents) > 1 else ''
        return {'t': t.strip(), 'c': rest, 'd': d if len(d) <= 160 else d[:157].rsplit(' ', 1)[0] + '…'}
    # sentence-style: abilities named in it, in order of appearance (longest name first so "Spirit Rend" beats "Rend")
    # the title counts too ("Brainiac Bounce: three slams ..." is that ability)
    whole = t + ': ' + rest
    low, hits = whole.lower(), []
    for n in sorted({x for x in own if x}, key=len, reverse=True):
        i = low.find(n.lower())
        if i >= 0 and not any(i >= a and i < a + len(m) for a, m in hits):
            hits.append((i, n))
    steps = [n for _, n in sorted(hits)]
    if not steps:  # an ability the hero page doesn't list (a team-up stance's moves): its Capitalized Name from the text
        steps = [m for m in re.findall(r"\b([A-Z][a-z']+(?: [A-Z][a-z']+)+)\b", rest) if not m.startswith(('The ', 'With ', 'All '))][:3]
        steps = [re.sub(r'^(Hold|Tap|Press|Use) ', '', m) for m in steps]
    return {'t': t.strip(), 'c': ' → '.join(steps), 'd': rest if len(rest) <= 160 else rest[:157].rsplit(' ', 1)[0] + '…'}


SENS = {}
for v, ids in (CFG.get('sens') or {}).items():
    for i in ids:
        SENS[i] = float(v)

reads = {}
for f in glob.glob(os.path.join(RAW, '*.html')):
    reads.update({(os.path.basename(f), k): v for k, v in boot(f).items()})
# 1.5.2: your own player data as RivalsVision's page loaded it in your browser (Timestream's browser helper, BrowserBridge.cs)
for f in glob.glob(os.path.join(RAW, 'bridge_*.json')):
    try:
        b = json.load(open(f, encoding='utf-8'))
        reads[(os.path.basename(f), b['key'])] = b['v']
    except Exception as e:
        print('skipped browser copy %s: %s' % (os.path.basename(f), e))


def get(prefix):
    for (f, k), v in reads.items():
        if k == prefix or k.startswith(prefix):
            return v
    return None


# ---------- last good copy of each page: if a raw page is missing or changed shape, build from the last good one ----------
LGF = os.path.join(HERE, 'data', 'lastgood.json')
lastgood = load_json(LGF, {})
if not isinstance(lastgood, dict):
    lastgood = {}
sources = {}  # source -> {'at': last good time, 'stale': True when this build used the saved copy}


def good(name, prefix, ok):
    # the newest good copy wins (a page Timestream fetched, or the same data passed on by your browser)
    hits = sorted(((f, v) for (f, k), v in reads.items() if k == prefix or k.startswith(prefix)),
                  key=lambda x: os.path.getmtime(os.path.join(RAW, x[0])), reverse=True)
    hit, fine = None, False
    for c in hits:
        try:
            if ok(c[1]):
                hit, fine = c, True
                break
        except Exception:
            pass
    if fine:
        at = time.strftime('%Y-%m-%d %H:%M', time.localtime(os.path.getmtime(os.path.join(RAW, hit[0]))))
        lastgood[name] = {'at': at, 'v': hit[1]}
        sources[name] = {'at': at, 'stale': False}
        return hit[1]
    lg = lastgood.get(name)
    sources[name] = {'at': lg['at'] if lg else '', 'stale': True}
    return lg['v'] if lg else None


# 1.6.2 (REVIEW-1.6 MNW 6): every source's parser runs on its own. If it throws (a page changed layout, a rate limit left
# a half page) or its result fails its schema check, that one section falls back to its last good result (lastgood.json,
# 'sec:<name>'), else to an empty default, and the rest of data.json still builds. data['sections'] says what happened.
sections = {}  # name -> {'ok': bool, 'at': time of the data used, 'why': reason when not ok, 'used': 'fresh' | 'lastgood' | 'default'}
_NOW = time.strftime('%Y-%m-%d %H:%M')


_prev_sec = {}   # 1.6.5 patch / meta diff: the last good copy of a section, before this build replaced it
DIFF_SECS = ('tier_list', 'meta_rates', 'maps')


def section(name, fn, ok=lambda v: bool(v), default=None):
    key = 'sec:' + name
    why = ''
    try:
        v = fn()
        if ok(v):
            if name in DIFF_SECS and lastgood.get(key): _prev_sec[name] = lastgood[key]
            lastgood[key] = {'at': _NOW, 'v': v}
            sections[name] = {'ok': True, 'at': _NOW, 'used': 'fresh'}
            return v
        why = 'no usable data (missing page or failed its check)'
    except Exception as e:
        why = '%s: %s' % (type(e).__name__, str(e)[:200])
    lg = lastgood.get(key)
    sections[name] = {'ok': False, 'at': lg['at'] if lg else '', 'why': why, 'used': 'lastgood' if lg else 'default'}
    if not name.startswith('_'): print('skipped %s: %s -> %s' % (name, why, 'last good copy from ' + lg['at'] if lg else 'empty'))
    return json.loads(json.dumps(lg['v'])) if lg else default


def _check_section():   # self-check on every build: a throw or a failed check never stops the build, and the last good copy wins
    global lastgood
    keep = lastgood; lastgood = {}
    try:
        assert section('_t', lambda: [1, 2], ok=lambda v: len(v) == 2) == [1, 2]
        assert section('_t', lambda: 1 / 0, default=[]) == [1, 2] and sections['_t']['used'] == 'lastgood'
        assert section('_t2', lambda: {}, default='d') == 'd' and sections['_t2']['used'] == 'default'
    finally:
        lastgood = keep; sections.pop('_t', None); sections.pop('_t2', None)
_check_section()


learn = good('learn', '/api/learn', lambda v: isinstance(v['heroes'], list))
if not learn:
    print('build stopped: no hero list (no fresh page and no saved copy). Run update.py first.')
    sys.exit(1)
heroes = []
for h in learn['heroes']:
    p = os.path.join(RAW, f"h_{h['slug']}.html")
    if not os.path.exists(p):
        continue
    r = boot(p)
    d = next((v for k, v in r.items() if k.startswith('/api/learn/heroes/')), {})
    if not d:
        continue
    hid = str(d.get('id', h['id']))
    abil, provides = [], {}
    for a in d.get('abilities', []):
        summ = tx(a.get('summary'))
        g = []
        for snt in sentences(summ):
            if re.search(r"\b(?:can't|cannot|doesn't|won't|not)\b", snt):
                continue
            g += [c for c in cats(snt) if c not in g]
        if re.search(r'wall|barrier', a['name'], re.I) and not re.search(r'crawl|runner|firewall', a['name'], re.I) and 'barrier' not in g:
            g.append('barrier')
        g = [c for c in g if (h['name'], a['name'], c) not in NOT_CC]
        g += [c for c in EXTRA_CC.get(a['name'], []) if c not in g]
        for c in g:
            provides.setdefault(c, [])
            if a['name'] not in provides[c]:
                provides[c].append(a['name'])
        abil.append({'n': a['name'], 'k': (a.get('input') or {}).get('label', ''), 'cd': tx(a.get('availability')),
                     'x': nums(summ), 'g': g[:6], 'sec': a.get('section') or ''})
    ult = d.get('ultimate') or {}
    ug = cats(tx(ult.get('summary')))
    ug += [c for c in EXTRA_CC.get(ult.get('name', ''), []) if c not in ug]
    for c in ug:
        provides.setdefault(c, [])
        if ult.get('name') and ult['name'] not in provides[c]:
            provides[c].append(ult['name'] + ' (ult)')
    # ---- what stops this hero ----
    cp = d.get('counterplay') or {}
    stopped, unreliable = [], []
    texts = [tx(x) for x in cp.get('interrupts', [])] + [tx((x or {}).get('body')) for x in d.get('mechanics', [])]
    for t in texts:
        for snt in sentences(t):
            found = cats(snt, HARD_CC)
            if not found:
                continue
            bucket = unreliable if NEG.search(snt) else stopped
            for c in found:
                if c not in bucket:
                    bucket.append(c)
    unreliable = [c for c in unreliable if c not in stopped]
    ult_stop = [c for c in cats(tx(ult.get('counterplay')), HARD_CC) if not NEG.search(tx(ult.get('counterplay')))] or \
        cats(tx(ult.get('counterplay')), HARD_CC)
    # immunity windows: own ability names mentioned + durations
    own = [a['n'] for a in abil] + ([ult['name']] if ult.get('name') else [])
    immune = []
    for t in [tx(x) for x in cp.get('immunities', [])]:
        for snt in sentences(t):
            if re.search(r'\bimmun|unstoppable|invulnerab|invincib|damage reduction|ignore', snt, re.I) and not re.search(r'^Everywhere else|^Otherwise', snt):
                names = list(dict.fromkeys(n for n in own if n.lower() in snt.lower()))
                if not names:
                    continue
                what = [c for c in ['stun', 'displacement', 'launch', 'knockback', 'hook', 'damage', 'CC', 'slow'] if c.lower() in snt.lower()]
                if re.search(r'unstoppable', snt, re.I):
                    what.insert(0, 'unstoppable')
                m = re.search(r'(\d[\d.]*\s*s)\b', snt)
                immune.append({'a': ', '.join(names[:2]), 'd': m.group(1) if m else '', 'w': what[:4]})
    pb = d.get('playbook') or {}
    heroes.append({
        'id': hid, 'slug': d.get('slug', h['slug']), 'name': h['name'], 'role': h.get('primaryRole', ''), 'roles': h.get('roles', []),
        'hp': tx((d.get('health') or {}).get('summary')),
        'abil': abil,
        'ult': {'n': ult.get('name', ''), 'f': [tx(x) for x in ult.get('facts', [])][:5], 'stop': ult_stop},
        'combos': [chain(c, own) for c in pb.get('combos', [])],
        'tech': [t.get('title', '') for t in pb.get('techniques', [])],
        'techs': [technique(t) for t in pb.get('techniques', []) if t.get('title')],
        'keys': [{'n': k['name'], 'k': k.get('inputLabel', ''), 'cd': tx(k.get('availability'))} for k in cp.get('keyAbilities', [])],
        'team': [{'n': t['name'], 'p': t.get('partnerName', ''), 'rec': bool(t.get('recommendedInSnapshot'))} for t in d.get('teamups', [])],
        'mu': sorted({str(m['playingHeroId']) for m in d.get('matchups', [])} - {hid}),
        'tips': {str(m['playingHeroId']): first_sentence(tx((m.get('advice') or [{}])[0]), 220) for m in d.get('matchups', [])
                 if str(m.get('playingHeroId')) != hid and m.get('advice')},
        'provides': provides, 'stopped': stopped, 'unreliable': unreliable, 'immune': immune,
        '_imm': [tx(x) for x in cp.get('immunities', [])],
        'sens': SENS.get(hid[:4]),
        # how they play: replaced by our own text further down (hero-text.json), kept here only to notice changes
        'ov': {k: tx((d.get('overview') or {}).get(s)) for k, s in (('goal', 'goal'), ('play', 'playstyle'), ('strong', 'strengths'), ('weak', 'weaknesses'))},
    })

# ---------- hand-checked "can it be CC'd" table (data/cc_checked.json) ----------
import hashlib
CCF = os.path.join(HERE, 'data', 'cc_checked.json'); FPF = os.path.join(HERE, 'data', 'cc_fingerprint.json')
cc_tab = load_json(CCF, {})
cc_fp = load_json(FPF, {})
for h in heroes:
    srcs = h.pop('_imm', [])
    fp = hashlib.sha1('\n'.join(srcs).encode('utf-8')).hexdigest()[:12]
    if h['name'] in cc_tab and h['name'] not in cc_fp:
        cc_fp[h['name']] = fp
    row = cc_tab.get(h['name'])
    stale = row is None or cc_fp.get(h['name']) != fp
    h['cc'] = {'x': (row or {}).get('x', []), 'none': bool((row or {}).get('none')), 'n': (row or {}).get('n', ''),
               'stale': stale, 'src': srcs if stale else []}
    if row:  # immunity windows for call outs come from the checked table
        h['immune'] = [{'a': e[0], 'd': e[2], 'w': [{'U': 'unstoppable', 'I': 'untouchable', 'D': 'damage', 'P': 'partial'}.get(e[1], '')]}
                       for e in row['x'] if e[1] in ('U', 'I')]
save_json(FPF, cc_fp, ensure_ascii=False, indent=1)

# ---------- natural (kit-based) counters + plain ability words (kit-counters.json next to build.py, hand-written) ----------
# Win rates can't see that The Thing has no shield, so hitscan heroes are good into him: these rules say it outright (2026-12-12).
KIT = load_json(os.path.join(HERE, 'kit-counters.json'), {})


def kit_shape(k, say=print):
    """1.6.2: hand-edited kit-counters.json is checked before use: a wrongly shaped entry is dropped (and printed), never a stopped
    build. A missing or broken file gives empty kit counters, and the hero pages show their plain empty state."""
    if not isinstance(k, dict):
        say('kit-counters.json is not an object: no kit counters this build'); return {}
    out = {x: v for x, v in k.items() if x.endswith('about')}
    for key in ('dps', 'plain', 'traits', 'subroles', 'weak_to', 'simple_tips', 'top_counters'):
        v = k.get(key)
        if v is None: continue
        if not isinstance(v, dict): say('kit-counters.json: "%s" should be an object, skipped' % key); continue
        out[key] = v
    out['traits'] = {t: v for t, v in (out.get('traits') or {}).items() if isinstance(v, dict) and isinstance(v.get('heroes', []), list)}
    for key in ('top_counters', 'weak_to', 'simple_tips'):
        out[key] = {n: v for n, v in (out.get(key) or {}).items() if n.startswith('_') or isinstance(v, list)}
    for key in ('rules', 'pairs'):
        good_ = [r for r in (k.get(key) or []) if isinstance(r, dict) and isinstance(r.get('by'), str) and isinstance(r.get('why'), str) and isinstance(r.get('into'), (str, list))]
        if len(good_) != len(k.get(key) or []): say('kit-counters.json: %d "%s" entries without by / into / why, skipped' % (len(k.get(key) or []) - len(good_), key))
        out[key] = good_
    return out


assert kit_shape({'pairs': [{'by': 'A', 'into': 'x', 'why': 'w'}, {'by': 'B'}], 'dps': [], 'top_counters': {'X': 'oops'}}, say=lambda *a: None) == \
    {'traits': {}, 'top_counters': {}, 'weak_to': {}, 'simple_tips': {}, 'rules': [], 'pairs': [{'by': 'A', 'into': 'x', 'why': 'w'}]}
KIT = kit_shape(KIT)
_unq = lambda s: (s or '').replace('’', "'").replace('�', "'")
PLAIN = {_unq(k): v for k, v in (KIT.get('plain') or {}).items() if not k.startswith('_')}
_byname = {h['name']: h for h in heroes}
for _n, _cs in (KIT.get('top_counters') or {}).items():
    for _c in [_n] + list(_cs):
        if _c not in _byname: print('top_counters: %r is not a hero name' % _c)
_trait = {t: set(v.get('heroes', [])) for t, v in (KIT.get('traits') or {}).items()}
for n in sorted(set(k for k in (KIT.get('subroles') or {}) if not k.startswith('_')) - set(_byname)):
    print('kit-counters.json: no hero called', n, '(subroles)')
for p in KIT.get('pairs') or []:
    if p['by'] not in _byname: print('kit-counters.json: no hero called', p['by'], '(pairs)')
for t, names in _trait.items():
    for n in sorted(names - set(_byname)):
        print('kit-counters.json: no hero called', n, '(trait %s)' % t)


def strip_site(name):
    """A player name without a site name glued on ("Rival · Rivals Vision" -> "Rival")."""
    return re.sub(r'\s*[·|\-–—:]\s*rivals\s*vision\s*$', '', name or '', flags=re.I).strip()


if strip_site('Rival · Rivals Vision') != 'Rival' or strip_site('Rival | RivalsVision') != 'Rival' or strip_site('A-B') != 'A-B':
    raise SystemExit('strip_site self-check failed')


def _short(n):
    # 'Gorr the God Butcher' -> 'Gorr', 'Jeff the Land Shark' -> 'Jeff'; 'The Thing' stays
    return n.split(' the ')[0]


def _has(h, into):
    if into.startswith('role:'):
        return h['role'] == into[5:] or into[5:] in (h.get('roles') or [])
    return h['name'] in _trait.get(into, set())


for e in heroes:
    kit = []
    for r in KIT.get('rules') or []:
        if not _has(e, r['into']):
            continue
        for c in heroes:
            if c['id'] != e['id'] and c['name'] in _trait.get(r['by'], set()) and not any(k['c'] == c['id'] for k in kit):
                kit.append({'c': c['id'], 'w': r['why'].replace('{e}', _short(e['name'])).replace('{c}', _short(c['name']))})
    for p in KIT.get('pairs') or []:
        c = _byname.get(p['by'])
        into = p['into']
        hit = _has(e, into) if isinstance(into, str) else e['name'] in into
        if c and c['id'] != e['id'] and hit and not any(k['c'] == c['id'] for k in kit):
            kit.append({'c': c['id'], 'w': p['why'].replace('{e}', _short(e['name'])).replace('{c}', _short(c['name']))})
    # 1.6.0 (user): KIT['top_counters'] names the counters that go first against a hero ("make wolverine the top counter for Dracula")
    _top = [c for c in (_byname.get(n) for n in (KIT.get('top_counters') or {}).get(e['name'], [])) if c]
    for c in reversed(_top):
        if not any(k['c'] == c['id'] for k in kit):
            print('top_counters: %s has no kit reason against %s, so it stays out' % (c['name'], e['name'])); continue
        kit.sort(key=lambda k: k['c'] != c['id'])   # stable: moves it to the front, the rest keep their order
    e['top'] = [c['id'] for c in _top if any(k['c'] == c['id'] for k in kit)]
    e['kit'] = kit
    e['sub'] = (KIT.get('subroles') or {}).get(e['name'], '')
    e['dps'] = (KIT.get('dps') or {}).get(e['name'], 0)
    e['simple'] = (KIT.get('simple_tips') or {}).get(e['name'], [])
    for c in (KIT.get('weak_to') or {}).get(e['name'], []):
        if c not in e['stopped']:
            e['stopped'].append(c)
        if c in e['unreliable']:
            e['unreliable'].remove(c)
    own = [a['n'] for a in e['abil']] + ([e['ult']['n']] if e['ult'].get('n') else [])
    e['plain'] = {n: PLAIN[_unq(n)] for n in own if _unq(n) in PLAIN}


# ---------- our own hero guide text (hero-text.json next to build.py, hand-written 2026-12-22) ----------
def _txt_key(s): return hashlib.sha1(re.sub(r'[^a-z0-9]', '', s.lower()).encode()).hexdigest()[:8]
def _txt_num(s): return hashlib.sha1(' '.join(sorted(re.findall(r'\d+(?:\.\d+)?', s.replace(',', '')))).encode()).hexdigest()[:6]


def own_text(h, o, names):
    """Puts our own words on a hero in place of the page's (overview, combos, techniques, matchup tips). The page is only used to
    notice a change: if the numbers behind one of our items moved, that item is left out. Returns what needs a new look."""
    gaps = []
    src_c = {_txt_key(c['t'] + c['c']): _txt_num(c['c'] + ' ' + c['d']) for c in h['combos']}
    src_t = {_txt_key(t['t']): _txt_num(t['how'] + ' ' + t['why']) for t in h['techs']}
    src_v = {names.get(k, k): _txt_num(v) for k, v in h['tips'].items()}
    ids = {n: i for i, n in names.items()}

    def keep(items, src, what):
        good = []
        for x in items:
            if src and src.get(x['k']) != x['n']: gaps.append('%s "%s" %s' % (what, x['t'], 'has new numbers' if x['k'] in src else 'is gone from the page')); continue
            good.append(x)
        new = len(set(src) - {x['k'] for x in items})
        if new: gaps.append('%d new %s without our text' % (new, what))
        return good
    combos, techs, tips = o.get('combos') or [], o.get('techs') or [], o.get('tips') or {}
    h['combos'] = [{'t': x['t'], 'c': x['c'], 'd': x['d']} for x in keep(combos, src_c, 'combo')]
    h['techs'] = [{k: x[k] for k in ('t', 'how', 'why', 'u', 'bug')} for x in keep(techs, src_t, 'technique')]
    h['tech'] = [x['t'] for x in h['techs']]
    h['tips'] = {ids[n]: x['x'] for n, x in tips.items() if n in ids and (not src_v or src_v.get(n) == x['n'])}
    gaps += ['tip for %s needs a look' % n for n, v in src_v.items() if (tips.get(n) or {}).get('n') != v]
    h['ov'] = {k: (o.get('ov') or {}).get(k, '') for k in ('goal', 'play', 'strong', 'weak')}
    if not h['ov']['goal']: gaps.append('no overview')
    return gaps


def _check_own_text():   # self-check on every build: ours wins, a changed number drops the item, nothing of the page's text stays
    h = {'combos': [{'t': 'A', 'c': 'X → Y', 'd': '10 damage'}, {'t': 'B', 'c': 'Y → X', 'd': '20 damage'}], 'techs': [{'t': 'T', 'how': 'theirs', 'why': ''}], 'tips': {'1': 'theirs'}, 'ov': {'goal': 'theirs'}}
    o = {'ov': {'goal': 'ours'}, 'combos': [{'t': 'a', 'c': 'X → Y', 'd': 'ours', 'k': _txt_key('AX → Y'), 'n': _txt_num('10')}, {'t': 'b', 'c': 'Y → X', 'd': 'old', 'k': _txt_key('BY → X'), 'n': _txt_num('19')}]}
    g = own_text(h, o, {'1': 'One'})
    assert [c['d'] for c in h['combos']] == ['ours'] and 'theirs' not in json.dumps(h) and len(g) == 3, (h, g)


_check_own_text()
_HT = load_json(os.path.join(HERE, 'hero-text.json'), {})
_HT = (_HT.get('heroes') if isinstance(_HT, dict) else None) or {}
_ht_names = {e['id']: e['name'] for e in heroes}
hero_text_gaps = []
for e in heroes:
    try: _g = own_text(e, _HT.get(e['name']) or {}, _ht_names)
    except Exception as ex:   # a badly edited entry never stops the build and never brings the page's text back
        _g = own_text(e, {}, _ht_names) + ['hero-text.json entry not usable: %s' % ex]
    hero_text_gaps += ['%s: %s' % (e['name'], x) for x in _g]
if hero_text_gaps: print('hero-text.json, %d to write or check: %s' % (len(hero_text_gaps), ' | '.join(hero_text_gaps[:12])))



# ---------- counter ratings (counterwatch.gg hero pages, update.py fetch_cw_heroes -> raw\cwh\*.json) ----------
# e['vs'][c] = how strongly hero c counters hero e: counterwatch's counter rating from duels and teamfights (positive = c wins
# the matchup; general hero strength is taken out). Ratings from fewer than 150 players are left out.
def _cwkey(n):
    k = re.sub(r'[^a-z0-9]', '', (n or '').lower())
    return {'brucebanner': 'hulk', 'deadpoolvanguard': 'deadpool', 'deadpoolduelist': 'deadpool', 'deadpoolstrategist': 'deadpool'}.get(k, k)


_bykey = {_cwkey(h['name']): h for h in heroes}
_cwd = os.path.join(RAW, 'cwh')
def cw_ratings():
    _vs = {}
    for f in (sorted(os.listdir(_cwd)) if os.path.isdir(_cwd) else []):
        try:
            x = json.load(open(os.path.join(_cwd, f), encoding='utf-8'))
        except Exception:
            continue
        e = _bykey.get(_cwkey(x.get('hero')))
        if not e:
            print('counter ratings: no hero called', x.get('hero')); continue
        acc = _vs.setdefault(e['id'], {})
        for r in x.get('threats') or []:
            c = _bykey.get(_cwkey(r.get('n')))
            if not c or c['id'] == e['id'] or (r.get('u') or 0) < 150:
                continue
            a = acc.setdefault(c['id'], [0.0, 0])   # Deadpool's three role pages: average weighted by players
            a[0] += r['s'] * r['u']; a[1] += r['u']
    return _vs


_vs = section('counter_ratings', cw_ratings, ok=lambda v: isinstance(v, dict) and len(v) >= 10, default={})
for e in heroes:
    e['vs'] = {c: [round(a[0] / a[1], 1), a[1]] for c, a in _vs.get(e['id'], {}).items() if a[1] > 0}
# ---------- official marvelrivals.com stat sheets ----------
KEYMAP = {'mouse-left': 'LMB', 'mouse-right': 'RMB', 'shift': 'Shift', 'space': 'Space', 'passive': 'Passive'}
norm = lambda s: re.sub(r'[^A-Z]', '', s.upper())
def off_sheets():
    off = {}
    for f in glob.glob(os.path.join(RAW, 'o_*.json')):
        try:
            o = json.load(open(f, encoding='utf-8'))
            vs = o.get('variants') or [{}]
            vi = next((i for i, v in enumerate(vs) if 'BANNER' not in (v.get('name') or '').upper()), 0) if 'HULK' in o.get('nickname', '').upper() else 0
            v0 = vs[vi]
            vstats = {s['label']: s['value'] for s in v0.get('stats', [])}
            multi = len({s.get('variantIndex', 0) for s in o['skills']}) > 1 and 'DEADPOOL' not in o['nickname']
            oid = os.path.basename(f)[2:-5]
            rel = lambda u: ('assets/' + re.sub(r'^.*?/img/', '', u)) if u and os.path.exists(os.path.join(HERE, 'data', 'assets', *re.sub(r'^.*?/img/', '', u).split('/'))) else ''
            pick = lambda kind: next(('assets/heroes/%s/%s' % (oid, x) for x in sorted(os.listdir(os.path.join(HERE, 'data', 'assets', 'heroes', oid))) if x.startswith(kind + '_')), '') if os.path.isdir(os.path.join(HERE, 'data', 'assets', 'heroes', oid)) else ''
            img = {'portrait': rel(v0.get('portrait')), 'avatar': pick('avatar'), 'card': pick('card-image')}
            tups = [{'n': t.get('name', '').title(), 'ic': rel(t.get('avatar'))} for t in o.get('teamups', [])]
            skills = []
            for s in o['skills']:
                if multi and s.get('variantIndex', 0) != vi:
                    continue
                rows = [[st['label'].title(), (st['value'] + (' ' + st['unit'] if st.get('unit') else '')).strip()]
                        for st in s.get('stats', []) if st.get('value')]
                skills.append({'n': s['name'].title(), 'k': KEYMAP.get(s.get('key', ''), (s.get('key') or '').upper()), 'st': rows,
                               'team': s.get('type') == 'teamup', 'ic': rel(s.get('icon'))})
            off[norm(o['nickname'])] = {'hp': vstats.get('HEALTH', ''), 'speed': speed_text(vstats.get('MOVEMENT SPEED', '')), 'skills': skills, 'img': img, 'tups': tups}
        except Exception as e:
            print('skipped hero sheet', os.path.basename(f), '-', e)
    return off


off = section('official_sheets', off_sheets, ok=lambda v: isinstance(v, dict) and len(v) >= 10, default={})
for h in heroes:
    h['off'] = off.get(norm(h['name']))
    o_ = h['off'] or {}
    h['img'] = o_.get('img') or {}
    icons = {norm(x['n']): x['ic'] for x in o_.get('skills', []) if x.get('ic')}
    for a in h['abil']:
        k = norm(a['n'])
        a['ic'] = icons.get(k) or next((v for kk, v in icons.items() if kk and (kk in k or k in kk)), '')
    tic = {norm(x['n']): x['ic'] for x in o_.get('tups', []) if x.get('ic')}
    for t in h['team']:
        t['ic'] = tic.get(norm(t['n']), '')

mh = good('meta', '/api/meta/heroes?scope=current', lambda v: isinstance(v['items'], list))
def meta_rates():
    meta = {}
    for it in (mh or {}).get('items') or []:
        meta[it['id']] = {'wr': round(it['win_rate'] or 0, 1), 'pr': round(it['pick_rate'] or 0, 1),
                          'br': round(it['ban_rate'] or 0, 1), 'g': it['games'],
                          # RivalsVision mutes rates from fewer than 30 known results; ci = its 95% range for the win rate
                          'sm': bool(it.get('small_sample')), 'ci': [round(v, 1) for v in (it.get('interval_95') or [])]}
    return meta


meta = section('meta_rates', meta_rates, ok=lambda v: isinstance(v, dict) and len(v) >= 10, default={})
tl = good('tiers', '/api/tier-lists/official', lambda v: isinstance(v['tiers'], list))
tiers = section('tier_list', lambda: [{'t': t['name'], 'h': list(t['heroes'])} for t in tl['tiers']], ok=lambda v: isinstance(v, list) and len(v) >= 2, default=[])
tier_of = {i: t['t'] for t in tiers for i in t['h']}
for h in heroes:
    if h['id'] == '1057':
        h['tier'] = '/'.join(tier_of.get(i, '?') for i in ('10571', '10572', '10573'))
        h['meta'] = meta.get('10572')
        h['metaV'] = {VR: meta[v] for v, VR in (('10571', 'Vanguard'), ('10572', 'Duelist'), ('10573', 'Strategist')) if v in meta}
    else:
        h['tier'] = tier_of.get(h['id'], '')
        h['meta'] = meta.get(h['id'])

# ---------- rivalstracker.com: per-rank hero stats ----------
def rank_meta_build():
    rank_meta = {}
    for f in glob.glob(os.path.join(RAW, 'rt_*.html')):
        slug = os.path.basename(f)[3:-5]
        t = open(f, encoding='utf-8').read()
        rows = {}
        for tr in re.findall(r'<tr>(.*?)</tr>', t, re.S):
            m = re.search(r'img_selecthero_(\d+?)001\.png', tr)
            tds = [re.sub(r'<[^>]+>', '', x).strip() for x in re.findall(r'<td[^>]*>(.*?)</td>', tr, re.S)]
            if not m or len(tds) < 5:
                continue
            if len(tds) == 5:
                tds = tds[:4] + ['—'] + tds[4:]
            pct = lambda x: float(x.rstrip('%')) if re.match(r'^[\d.]+%$', x) else None
            hid = m.group(1)
            hid = '1057' if hid == '10572' else hid
            rows[hid] = {'wr': pct(tds[2]), 'pr': pct(tds[3]), 'br': pct(tds[4]), 'g': int(re.sub(r'\D', '', tds[5]) or 0), 't': tds[1]}
        if rows:
            rank_meta[slug] = {'h': rows, 'at': time.strftime('%Y-%m-%d %H:%M', time.localtime(os.path.getmtime(f)))}
    rank_meta = {k: v for k, v in rank_meta.items() if len(v['h']) >= 10}   # a half page (rate limit, changed layout) is dropped...
    prev = (lastgood.get('sec:rank_meta') or {}).get('v') or {}
    for k, v in prev.items():
        if k not in rank_meta: rank_meta[k] = v   # ...and that rank keeps its last good table, with its own date
    return rank_meta


rank_meta = section('rank_meta', rank_meta_build, ok=lambda v: isinstance(v, dict) and len(v) >= 1, default={})


# ---------- 2.0.6: each day's win, pick and ban rate per hero (data/hero-rates.json), so the hero pages can draw a trend ----------
# Public numbers only (rivalstracker.com, ranked, all ranks). The day is the day the page was fetched, so an old copy never counts as a
# new day. Days Timestream didn't run stay missing: nothing is filled in.
RATES_KEEP = 400
def add_rates(days, table, season):
    """days = {day: {'s': season, 'h': {hero: [win, pick, ban]}}}; a later copy of the same day replaces the earlier one."""
    day = str((table or {}).get('at') or '')[:10]
    rows = {h: [r.get('wr'), r.get('pr'), r.get('br')] for h, r in ((table or {}).get('h') or {}).items() if isinstance(r.get('wr'), (int, float))}
    if not re.match(r'^\d{4}-\d\d-\d\d$', day) or len(rows) < 10: return days
    out = dict(days); out[day] = {'s': season or '', 'h': rows}
    return {d: out[d] for d in sorted(out)[-RATES_KEEP:]}


def rate_trend(days, season):
    """{hero: [[day, win, pick, ban], ...]} for this season only: the rates start over with each season."""
    out = {}
    for d in sorted(days):
        if days[d].get('s') != (season or ''): continue
        for h, r in (days[d].get('h') or {}).items(): out.setdefault(h, []).append([d] + list(r))
    return out


def _check_rates():
    t = lambda at, w: {'at': at, 'h': {str(i): {'wr': w, 'pr': 1.0, 'br': None} for i in range(10)}}
    d = add_rates({}, t('2026-01-02 10:00', 50.0), 'S1'); d = add_rates(d, t('2026-01-02 20:00', 51.0), 'S1'); d = add_rates(d, t('2026-01-01 09:00', 49.0), 'S1'); d = add_rates(d, t('2026-01-03 09:00', 40.0), 'S2')
    assert rate_trend(d, 'S1')['3'] == [['2026-01-01', 49.0, 1.0, None], ['2026-01-02', 51.0, 1.0, None]] and len(rate_trend(d, 'S2')['3']) == 1, d
    assert add_rates(d, {'at': '2026-01-04', 'h': {}}, 'S2') is d and add_rates(d, None, 'S2') is d


CUR_SEASON_NAME = (learn.get('meta') or {}).get('balanceSnapshot', {}).get('season', '')
hero_trend = {}
try:
    _check_rates()
    _rf = os.path.join(HERE, 'data', 'hero-rates.json')
    _rd = {}; _rok = True
    if os.path.exists(_rf):
        try: _rd = json.load(open(_rf, encoding='utf-8')).get('days') or {}
        except Exception as ex: _rok = False; print('  hero-rates.json unreadable, left as it is:', ex)   # never overwritten: the days can't be fetched again
    if _rok:
        _rn = add_rates(_rd, rank_meta.get('all'), CUR_SEASON_NAME)
        if _rn != _rd: save_json(_rf, {'days': _rn})
        hero_trend = rate_trend(_rn, CUR_SEASON_NAME)
except Exception as ex:
    print('  skipped daily hero rates:', ex)

# ---------- player ----------
pid = str(CFG.get('player_id') or '')
player = None
an_refresh = {}   # stays empty when there's no replay analysis (a new profile): srcAt.analysis is then None
s = good('summary', f'/api/players/{pid}/summary', lambda v: isinstance(v['heroes'], list) and isinstance(v['seasons'], list)) if pid else None
an = good('analysis', f'/api/players/{pid}/analysis', lambda v: isinstance(v['summary']['rated'], dict)) if pid else None
if s and an:
    an_refresh = (an.get('refresh') or {}) if isinstance(an, dict) else {}   # when RivalsVision last read your replays
    an = an['summary']
    st = (get(f'/api/players/{pid}/verdict') or {}).get('standing', {})
    # 1.6.0 area ratings, best source first (user): 1. the verdict page (no longer arrives), 2. the replay analysis' own rated areas,
    # 3. the last copy that had them (saved in lastgood.json with its date), 4. none: the app falls back to your numbers vs your rank
    try:
        _areas = [{'l': a['label'], 'v': (a.get('rating') or {}).get('text', '')} for a in st.get('areas', [])]
        _grp = ''
        if not _areas:
            _lab = {k: (v or {}).get('label', k) for k, v in (an.get('ratings') or {}).items()}
            for k, v in ((an.get('rated') or {}).get('areas') or {}).items():
                if isinstance(v, dict) and v.get('text'):
                    _areas.append({'l': _lab.get(k, k), 'v': v['text']}); _grp = _grp or ((v.get('group') or {}).get('label') or '')
        if _areas:
            _areas_src = {'src': 'rv', 'grp': _grp, 'at': (an_refresh.get('at') or an_refresh.get('updated_at') or '') if isinstance(an_refresh, dict) else ''}
            lastgood['areas'] = {'at': time.strftime('%Y-%m-%d %H:%M'), 'areas': _areas, 'grp': _grp}
        elif isinstance(lastgood.get('areas'), dict) and lastgood['areas'].get('areas'):
            _areas = lastgood['areas']['areas']; _areas_src = {'src': 'prior', 'grp': lastgood['areas'].get('grp', ''), 'at': lastgood['areas'].get('at', '')}
        else:
            _areas_src = {'src': 'none'}
    except Exception as e:
        print('skipped area ratings:', e); _areas, _areas_src = [], {'src': 'none'}
    player = {
        'rank': ((s.get('rank') or {}).get('observed') or {}).get('name'),
        'heroes': [{'n': x['entity']['name'], 'r': x['entity'].get('role', ''), 'g': x['matches'], 'w': x['wins'], 'l': x['losses'], 'kda': round(x['kda'] or 0, 2)} for x in s['heroes'] if (x.get('entity') or {}).get('name')],
        'areas': _areas,   # 1.6.0: RivalsVision area ratings, a prior saved copy, or none (the app then compares per-10-min numbers with your rank)
        'areasSrc': _areas_src,
        # each rated area: label, your number, typical number for your group, RivalsVision's rating (0 = typical, below 0 = worse)
        'best': [{'l': x['label'], 'you': (x.get('raw') or {}).get('text'), 'typ': (x.get('typical') or {}).get('text'), 'stat': x.get('stat', ''),
                  'ph': x.get('phrase', ''), 'rt': x.get('rating'), 'n': (x.get('sample') or {}).get('games')} for x in an['rated'].get('best', [])],
        'worst': [{'l': x['label'], 'you': (x.get('raw') or {}).get('text'), 'typ': (x.get('typical') or {}).get('text'), 'stat': x.get('stat', ''),
                  'ph': x.get('phrase', ''), 'rt': x.get('rating'), 'n': (x.get('sample') or {}).get('games')} for x in an['rated'].get('worst', [])],
        'vs': (st.get('comparison') or {}).get('label', ''), 'job': (st.get('comparison') or {}).get('job', ''),
        'deaths': {'total': an['deaths']['total'], 'mistake': an['deaths']['mistake'], 'causes': [{'t': c['title'], 'c': c['count']} for c in an['deaths']['causes']]},
        'fights': an['fights'], 'ults': an['ults'], 'games': an.get('analysed'),
    }
if s:
    player = player or {}
    cc = (s.get('current_competitive') or {}).get('value') or {}
    player['comp'] = {'name': cc.get('name') or player.get('rank'), 'level': cc.get('level'), 'score': cc.get('score'),
                      'peak': max([x.get('peak_score') or 0 for x in cc.get('seasons', [])] or [0])}
    hs = {}
    for x in s.get('heroes') or []:
        hid = str(x['hero'])[:4]
        cmp_ = x.get('comparison') or {}
        e = hs.setdefault(hid, {'g': 0, 'w': 0, 'l': 0, 'pt': 0, 'k': 0, 'd': 0, 'a': 0, 'swaps': 0, 'top': None})
        g = x.get('matches') or 0
        e['g'] += g; e['w'] += x.get('wins') or 0; e['l'] += x.get('losses') or 0; e['pt'] += x.get('play_time') or 0; e['swaps'] += x.get('swaps') or 0
        # RivalsVision averages kills/deaths/assists over every stint on the hero (matches + swaps), so the totals are avg x stints
        n = g + (x.get('swaps') or 0)
        e['k'] += (x.get('kills') or 0) * n; e['d'] += (x.get('deaths') or 0) * n; e['a'] += (x.get('assists') or 0) * n
        if cmp_.get('top_half_rate') is not None and x.get('placement_samples'): e['top'] = round(100 * cmp_['top_half_rate'])
    for e in hs.values():  # per-match averages (k x g gives the totals again below)
        e['kda'] = round((e['k'] + e['a']) / max(1, round(e['d'])), 2)
        g = max(1, e['g']); e['k'], e['d'], e['a'] = round(e['k'] / g, 1), round(e['d'] / g, 1), round(e['a'] / g, 1)
    # per 10 minutes on each hero, from this player's own games (the unit proficiency missions are counted in)
    fh = [x for x in ((an or {}).get('seasons') or []) if x.get('kills')]
    fin_ratio = sum(x.get('final_hits') or 0 for x in fh) / max(1, sum(x['kills'] for x in fh)) if fh else None
    for e in hs.values():
        mins = e['pt'] / 60
        if mins >= 20:  # enough time on the hero to trust the rate
            e['kos10'] = round(e['k'] * e['g'] / mins * 10, 2)
            e['ast10'] = round(e['a'] * e['g'] / mins * 10, 2)
            if fin_ratio: e['fin10'] = round(e['kos10'] * fin_ratio, 2)
    player['finRatio'] = round(fin_ratio, 3) if fin_ratio else None
    # the in-game name, for HOME's welcome: the summary's own player name; else the public profile page's title (og:title) with
    # the site's " · Rivals Vision" ending cut off (1.6.0, user: the app looks independent, RivalsVision is a source credit only)
    _nm = str(((s or {}).get('player') or {}).get('name') or '').strip()
    if not _nm:
        try:
            _pa = open(os.path.join(RAW, 'player_all.html'), encoding='utf-8').read()
            _m = re.search(r'og:title" content="([^"]{1,80})"', _pa)
            if _m: _nm = html.unescape(_m.group(1)).strip()
        except OSError:
            pass
    _nm = strip_site(_nm)
    if _nm: player['name'] = _nm
    player['heroStats'] = hs
    player['statsScope'] = (s.get('season') or {}).get('name', '') if isinstance(s.get('season'), dict) else ''
    prof = (s.get('proficiency') or {}).get('heroes') or []
    player['prof'] = sorted([{'id': str(x['hero_id']), 'lv': x.get('level') or 0, 't': x.get('tier') or ''} for x in prof], key=lambda x: -x['lv'])
    # the profile page also carries a level per hero inside its hero stats; if that is higher (newer) than the proficiency list, use it
    byid = {p_['id']: p_ for p_ in player['prof']}
    for x in s.get('heroes') or []:
        pl = (x.get('proficiency') or {}).get('level')
        if not pl: continue
        hid_ = str(x.get('hero'))
        if hid_ not in byid:   # a hero the proficiency list doesn't have yet (e.g. a new hero after the list was last read): add it
            byid[hid_] = {'id': hid_, 'lv': pl, 't': x['proficiency'].get('tier') or ''}; player['prof'].append(byid[hid_])
        elif pl > byid[hid_]['lv']:
            byid[hid_].update(lv=pl, t=(x['proficiency'].get('tier') or ''))
    player['prof'].sort(key=lambda x: -x['lv'])
    # when RivalsVision itself last read this profile (unix seconds), so the app can tell stale source data from an app bug
    cc_ = s.get('current_competitive') or {}; ps_ = s.get('proficiency_status') or {}; pr_ = s.get('proficiency') or {}
    player['srcAt'] = {'profile': cc_.get('fetched_at') or cc_.get('observed_at'), 'profileExpires': cc_.get('expires_at'),
                       'prof': ps_.get('fetched_at') or pr_.get('observed_at'), 'built': s.get('generated_at'),
                       'analysis': an_refresh.get('read_at') or an_refresh.get('finished_at')}

# ---------- rivalstracker profile: every season's ranked totals (raw/rtp_profile.html, fetched by update.py) ----------
RT_LEVELS = [f'{t} {r}' for t in ('Bronze', 'Silver', 'Gold', 'Platinum', 'Diamond', 'Grandmaster', 'Celestial') for r in ('III', 'II', 'I')] + ['Eternity', 'One Above All']


def rt_seasons():
    """{season number: {games (None when unknown), wins, rank, peak, score, peakScore}} for the PC set; {} if the page is missing or changed."""
    out = {}
    try:
        h = open(os.path.join(RAW, 'rtp_profile.html'), encoding='utf-8').read()
        d = json.loads(re.search(r'<script[^>]*id="__NUXT_DATA__"[^>]*>(.*?)</script>', h, re.S).group(1))
        box = next(x for x in d if isinstance(x, dict) and 'rank_game_season' in x)
        rs = d[box['rank_game_season']]
        for k, i in rs.items():
            if not (k.startswith('1001') and len(k) == 7):
                continue
            v = json.loads(d[i]) if isinstance(d[i], str) else None
            if not isinstance(v, dict):
                continue
            n = int(k[4:]); g = v.get('battle_count'); w = v.get('win_count') or 0
            if (g or 0) == 0 and w == 0:
                continue  # not played that season
            lv = lambda x: RT_LEVELS[x - 1] if isinstance(x, int) and 1 <= x <= len(RT_LEVELS) else None
            out[n] = {'games': g, 'wins': w, 'rank': lv(v.get('level')), 'peak': lv(v.get('max_level')) or lv(v.get('level')),
                      'score': round(v.get('rank_score') or 0), 'peakScore': round(v.get('max_rank_score') or 0)}
    except FileNotFoundError:
        pass
    except Exception as e:
        print('rivalstracker seasons skipped:', e)
    return out


# ---------- your pool, per season, built from your own results ----------
HISTF = os.path.join(HERE, 'data', 'history.json')
HIST_LOCKED = False  # set when history.json exists but cannot be read: then it is never overwritten
hist = {}
if os.path.exists(HISTF):
    try:
        hist = json.load(open(HISTF, encoding='utf-8'))
        if not isinstance(hist, dict): raise ValueError('not an object')
    except Exception as e:
        print('history.json unreadable:', e)
        try: shutil.copyfile(HISTF, HISTF + '.bad')
        except Exception: pass
        try:
            hist = json.load(open(HISTF + '.bak', encoding='utf-8'))
            if not isinstance(hist, dict): raise ValueError('not an object')
            print('using history.json.bak instead')
        except Exception:
            hist = {}
            HIST_LOCKED = True
            print('no usable backup: this build will NOT save history (the damaged file is kept as history.json.bad)')


def save_hist():
    if HIST_LOCKED:
        return
    try:
        if os.path.exists(HISTF): shutil.copyfile(HISTF, HISTF + '.bak')
    except Exception:
        pass
    save_json(HISTF, hist)

if hist.get('pid', pid) != pid:
    hist = {}  # different player: start their history fresh
hist['pid'] = pid
hist.setdefault('matches', {}); hist.setdefault('totals', {}); hist.setdefault('names', {})
if s:
    for x in s.get('seasons', []):
        hist['names'][x['scope']] = x['name']
    sc = s.get('season')
    sc = sc.get('scope') if isinstance(sc, dict) else sc
    if sc and s.get('heroes'):
        hist['totals'][sc] = [{'id': str(x['hero']), 'r': (x.get('entity') or {}).get('role', ''), 'g': x['matches'], 'w': x['wins'], 'kda': x.get('kda') or 0} for x in s['heroes']]
mm = good('matches', f'/api/players/{pid}/matches', lambda v: all('match_uid' in i and 'player' in i for i in v['items'])) if pid else None
for it in (mm or {}).get('items', []):
    pl = it.get('player') or {}
    st_ = pl.get('stats') or {}
    pf = pl.get('performance') or {}
    mp = it.get('map') or {}
    sco, camp = it.get('score') or {}, pl.get('camp')
    rs, rd = pl.get('rank_score'), pl.get('rank_delta')
    rec = {'scope': it.get('scope'), 'mode': it.get('mode_name'), 'hero': str(pl.get('hero')),
           'win': pl.get('outcome') == 'win', 'k': st_.get('kills', 0) or 0, 'd': st_.get('deaths', 0) or 0,
           'a': st_.get('assists', 0) or 0, 't': it.get('played_at'),
           'map': mp.get('name', ''), 'dur': it.get('duration_seconds') or 0,
           'aw': pl.get('award') or '', 'out': pl.get('outcome') or '',
           # everything else RivalsVision's match list gives (older saved matches just lack these)
           'role': (pl.get('hero_entity') or {}).get('role') or '', 'mm': mp.get('mode') or '', 'camp': camp,
           'ts': [sco.get(str(camp)), sco.get(str(1 - camp))] if camp in (0, 1) and sco.get(str(camp)) is not None else None,  # team score: yours, theirs
           'rs': rs, 'rd': rd, 'rsb': round(rs - rd, 1) if rs is not None and rd is not None else None,  # rank score after / change / before
           'rl': pl.get('rank_level'), 'rn': (pl.get('rank') or {}).get('name'),
           'rbl': pl.get('rank_before_level'), 'rbn': (pl.get('rank_before') or {}).get('name'),
           'pl': pf.get('placement'), 'sw': pf.get('switched'), 'rp': it.get('replay'), 'tags': it.get('tags') or []}
    rec['rvHero'], rec['rvRole'] = rec['hero'], rec['role']   # 1.6.8: RivalsVision's own pick, kept apart from your fix
    hist['matches'].setdefault(it['match_uid'], {}).update(rec)
# RivalsVision's own review of each analysed match (overall score, deaths, mistakes, notes, job)
hist.setdefault('an', {})
for m in (((an or {}).get('summary') or an or {}).get('matches') or []):
    if not m.get('match_uid'): continue
    hist['an'][m['match_uid']] = {'t': m.get('played_at') or 0, 'mode': m.get('mode'), 'job': m.get('job') or '', 'ov': m.get('overall'),
                                  'vs': m.get('vs_rank_overall'), 'dth': m.get('deaths'), 'mis': m.get('mistakes'),
                                  'share': (m.get('hero') or {}).get('share'),
                                  'notes': [{'k': x.get('kind', ''), 't': x.get('title', ''), 'c': x.get('count') or 1} for x in (m.get('notes') or [])]}
# proficiency pace: remember each hero's level; when it goes up, count the games and minutes played on that hero since
# the last reading. Real numbers from this player's own matches, nothing assumed about how many points a level needs.
hist.setdefault('prof', {})
if s:
    pr = s.get('proficiency') or {}
    seen = pr.get('observed_at') or time.time()
    if isinstance(seen, str):
        try: seen = time.mktime(time.strptime(seen[:19], '%Y-%m-%dT%H:%M:%S'))
        except Exception: seen = time.time()
    for x in pr.get('heroes') or []:
        hid, lv = str(x['hero_id']), x.get('level') or 0
        rec = hist['prof'].get(hid)
        if rec is None:
            hist['prof'][hid] = {'lv': lv, 'at': seen, 'since': seen, 'ups': []}
            continue
        if lv > rec['lv'] and seen > rec['at']:
            ms = [m for m in hist['matches'].values() if (m['hero'] == hid or m['hero'][:4] == hid) and m.get('t') and rec['at'] < m['t'] <= seen]
            if ms:
                rec['ups'].append({'from': rec['lv'], 'to': lv, 'g': len(ms), 'min': round(sum(m.get('dur', 0) for m in ms) / 60, 1), 'at': seen})
            rec['lv'], rec['at'] = lv, seen
        elif seen > rec['at'] and lv == rec['lv']:
            pass  # same level: keep the older reading so the next level-up counts every game since it
        else:
            rec['lv'] = lv
save_hist()
# 2.0.1: 18v18 ("Lord farming") games count for proficiency (above) but are set aside from every other number below:
# Tilt Guard, Ranked Read, Impact, Quick Play stats and season totals never see them. They go back in before the last save.
GRIND_RE = re.compile(r'18\s*v(?:s\.?)?\s*18', re.I)
def is_grind(m):
    return bool(GRIND_RE.search(str(m.get('mode') or '')) or GRIND_RE.search(str(m.get('mm') or '')))
# 2.0.2 (user: "read that collector for all its info"): games a local tool (Timestream-Collector, READ MY SCREEN snapshot ...)
# dropped in the inbox, saved by the app in data/inbox-matches.json (your own line only). They join your saved games for this
# build only, never written into history.json, and only when no saved game already covers them (same id, or same hero
# ending within 120 s): what's already saved wins. A game needs its kills, deaths, assists and length to count.
def inbox_games(entries, matches, role_of):
    out = {}
    for key, e in (entries or {}).items():
        if not isinstance(e, dict): continue
        try:
            t = int(e.get('t') or 0); dur = float(e.get('dur'))
            k, d, a = int(e.get('k')), int(e.get('d')), int(e.get('a'))
        except (TypeError, ValueError):
            continue
        h = str(e.get('hero') or '')[:4]
        if t <= 0 or dur <= 0 or len(h) != 4: continue
        mid = str(e.get('matchId') or '')
        if (mid and mid in matches) or any(abs((m.get('t') or 0) - t) <= 120 and str(m.get('hero') or '')[:4] == h for m in matches.values() if isinstance(m, dict)):
            continue
        # 2.1: a game you typed a time for, found in the match list since (same hero, K/D/A and length within 36 h): the app joins them at its next start
        if e.get('typed') and any(abs((m.get('t') or 0) - t) <= 36 * 3600 and str(m.get('hero') or '')[:4] == h and (m.get('k'), m.get('d'), m.get('a')) == (k, d, a) and abs((m.get('dur') or 0) - dur) <= 20 for m in matches.values() if isinstance(m, dict)):
            continue
        out_ = e.get('out') if e.get('out') in ('win', 'loss', 'draw') else 'loss'
        # 2.0.2 fix: the full saved-game shape (season scope, segs, hero source), or later steps that read m['scope'] fail.
        # Season = the one of your last saved game that ended before it ('' when it's older than everything saved: All seasons only).
        prev = max((m for m in matches.values() if isinstance(m, dict) and (m.get('t') or 0) <= t and m.get('scope')), key=lambda m: m.get('t') or 0, default=None)
        out['inbox:' + str(key)] = {'scope': prev['scope'] if prev else '', 'mode': e.get('mode') or 'Other', 'hero': h, 'role': role_of(h) or '', 'win': out_ == 'win', 'out': out_,
                                    'k': k, 'd': d, 'a': a, 't': t, 'map': e.get('map') or '', 'dur': dur, 'aw': '', 'ts': 'inbox', 'src': 'inbox',
                                    'segs': [{'id': h, 'w': 1.0}], 'heroSrc': 'listed', 'rvHero': h, 'rvRole': role_of(h) or '',
                                    'srcKind': e.get('kind') or '', 'srcName': e.get('name') or ''}
    return out
def inbox_lines(entries, matches):
    """2.0.2: the collector's own stat line ('ln' in data/inbox-matches.json) for each saved game it belongs to, in ocr_lines' shape:
    {match uid: {'src': 'ocr' | 'stats', 'me': {k, d, a, dmg, heal, tk[, fh]}}}. 'stats' only with final hits (a full line).
    Same game = the inbox game itself ('inbox:' + key), the same matchId, or the same hero ending within 120 s. A K/D/A-only
    record gives no line (it stays a K/D/A score). Read only: history.json is never written."""
    out = {}
    for key, e in (entries or {}).items():
        if not isinstance(e, dict) or not isinstance(e.get('ln'), dict): continue
        ln = e['ln']
        if not any(isinstance(ln.get(x), (int, float)) for x in ('dmg', 'heal')): continue
        h = str(e.get('hero') or '')[:4]; t = e.get('t') or 0; mid = str(e.get('matchId') or '')
        u = 'inbox:' + str(key) if 'inbox:' + str(key) in matches else mid if mid and mid in matches else next(
            (u for u, m in matches.items() if isinstance(m, dict) and str(m.get('hero') or '')[:4] == h and abs((m.get('t') or 0) - t) <= 120), None)
        if not u or u in out: continue
        try: me = {'k': float(e['k']), 'd': float(e['d']), 'a': float(e['a'])}
        except (KeyError, TypeError, ValueError): continue
        for a, b in (('dmg', 'dmg'), ('heal', 'heal'), ('tk', 'tk'), ('fh', 'fh')):
            if isinstance(ln.get(a), (int, float)): me[b] = float(ln[a])
        out[u] = {'src': 'stats' if 'fh' in me and 'dmg' in me else 'ocr', 'me': me, 'via': 'inbox'}
    return out
def inbox_shares(entries, matches):
    """3.0.2: {match uid: [{'id', 'w'}]} for the games whose heroes the collector timed ('hs'). Same game = the inbox game itself,
    the same matchId, or a game ending within 120 s that has one of these heroes."""
    out = {}
    for key, e in (entries or {}).items():
        hs = e.get('hs') if isinstance(e, dict) else None
        if not isinstance(hs, list) or len(hs) < 2: continue
        t = e.get('t') or 0; mid = str(e.get('matchId') or ''); ids = {str(x.get('id')) for x in hs if isinstance(x, dict)}
        u = 'inbox:' + str(key) if 'inbox:' + str(key) in matches else mid if mid and mid in matches else next(
            (u for u, m in matches.items() if isinstance(m, dict) and str(m.get('hero') or '')[:4] in ids and abs((m.get('t') or 0) - t) <= 120), None)
        if u and u not in out: out[u] = hs
    return out
def _check_inbox_shares():
    hs = [{'id': '1015', 'w': 0.6}, {'id': '1036', 'w': 0.4}]
    ms = {'inbox:a': {'t': 1}, 'm7': {'t': 8000, 'hero': '1036'}, 'x': {'t': 500, 'hero': '1036'}, 'y': {'t': 900, 'hero': '1048'}}
    assert inbox_shares({'a': {'t': 1, 'hs': hs}, 'b': {'t': 8000, 'matchId': 'm7', 'hs': hs}, 'c': {'t': 560, 'hs': hs}, 'd': {'t': 900, 'hs': hs}, 'e': {'t': 900}}, ms) == {'inbox:a': hs, 'm7': hs, 'x': hs}
_check_inbox_shares()
def _check_inbox_lines():
    ms = {'x': {'t': 1000, 'hero': '1036'}, 'inbox:b': {'t': 5000, 'hero': '1036'}, 'm7': {'t': 8000, 'hero': '1048'}}
    got = inbox_lines({'a': {'t': 1060, 'hero': '1036', 'k': 5, 'd': 2, 'a': 1, 'ln': {'dmg': 9000, 'heal': 0, 'hr': 50}},      # same hero within 120 s: x
                       'b': {'t': 5000, 'hero': '1036', 'k': 5, 'd': 2, 'a': 1, 'ln': {'dmg': 8000, 'fh': 6, 'tk': 4000}},   # the inbox game itself
                       'c': {'t': 8000, 'hero': '1048', 'matchId': 'm7', 'k': 1, 'd': 2, 'a': 3, 'ln': {'acc': 40}},         # no damage / healing: no line
                       'd': {'t': 9999, 'hero': '1036', 'k': 1, 'd': 1, 'a': 1, 'ln': {'dmg': 1}}}, ms)                    # no saved game: nothing
    assert set(got) == {'x', 'inbox:b'}, got
    assert got['x']['src'] == 'ocr' and got['x']['me'] == {'k': 5.0, 'd': 2.0, 'a': 1.0, 'dmg': 9000.0, 'heal': 0.0}, got['x']
    assert got['inbox:b']['src'] == 'stats' and got['inbox:b']['me']['fh'] == 6.0 and got['inbox:b']['me']['tk'] == 4000.0
_check_inbox_lines()
def _check_inbox_games():
    ms = {'x': {'t': 1000, 'hero': '1036', 'k': 1, 'd': 1, 'a': 1, 'scope': 'game-1-s5'}}
    got = inbox_games({'a': {'t': 1050, 'hero': '1036', 'k': 5, 'd': 2, 'a': 1, 'dur': 600, 'out': 'win'},          # covered by x: skipped
                       'b': {'t': 5000, 'hero': '1036', 'k': 5, 'd': 2, 'a': 1, 'dur': 600, 'out': 'win', 'mode': 'Quick Play'},
                       'c': {'t': 9000, 'hero': '1036', 'k': None, 'd': 2, 'a': 1, 'dur': 600},                 # no kills: skipped
                       'd': {'t': 9900, 'hero': '1036', 'k': 1, 'd': 2, 'a': 1, 'dur': 600, 'mode': '18v18'}}, ms, lambda h: 'Duelist')
    assert set(got) == {'inbox:b', 'inbox:d'} and got['inbox:b']['win'] and got['inbox:b']['role'] == 'Duelist', got
    assert got['inbox:b']['scope'] == 'game-1-s5' and got['inbox:b']['segs'] == [{'id': '1036', 'w': 1.0}] and 'heroSrc' in got['inbox:b']
    assert inbox_games({'z': {'t': 10, 'hero': '1036', 'k': 1, 'd': 1, 'a': 1, 'dur': 600}}, ms, lambda h: '')['inbox:z']['scope'] == ''   # older than all saved
    assert is_grind(got['inbox:d']) and not is_grind(got['inbox:b'])
_INBOX_KEYS = []
try:
    _ig = inbox_games(load_json(os.path.join(HERE, 'data', 'inbox-matches.json'), {}), hist.get('matches') or {},
                      lambda h: next((x.get('role') for x in heroes if x.get('id') == h), ''))
    if _ig:
        hist.setdefault('matches', {}).update(_ig); _INBOX_KEYS = list(_ig)
        print('  inbox games added for this build:', len(_ig))
except Exception as ex:
    print('  inbox games skipped:', ex)
_grind = {u: m for u, m in (hist.get('matches') or {}).items() if is_grind(m)}
for _u in _grind: del hist['matches'][_u]
def grind_summary(ms):
    """Pure: per hero {g, w, l, pt (seconds), k, d, a (per game), kda} for 18v18 games, plus totals."""
    out = {}
    for m in ms:
        e = out.setdefault(str(m.get('hero') or '')[:4], {'g': 0, 'w': 0, 'l': 0, 'pt': 0, 'k': 0, 'd': 0, 'a': 0})
        e['g'] += 1; e['w'] += 1 if m.get('win') else 0; e['l'] += 0 if m.get('win') else 1
        e['pt'] += m.get('dur') or 0; e['k'] += m.get('k') or 0; e['d'] += m.get('d') or 0; e['a'] += m.get('a') or 0
    for e in out.values():
        g = max(1, e['g']); e['kda'] = round((e['k'] + e['a']) / max(1, e['d']), 2)
        e['k'], e['d'], e['a'] = round(e['k'] / g, 1), round(e['d'] / g, 1), round(e['a'] / g, 1)
    return {'heroes': out, 'g': sum(e['g'] for e in out.values()), 'pt': sum(e['pt'] for e in out.values())}
if player is not None: player['grind18'] = grind_summary(_grind.values())
def _check_grind():
    assert is_grind({'mode': '18v18'}) and is_grind({'mode': 'Lord Farm 18 vs 18'}) and is_grind({'mode': 'x', 'mm': '18V18'})
    assert not is_grind({'mode': 'Quick Play'}) and not is_grind({'mode': 'Competitive'}) and not is_grind({'mode': '1v1'})
    r = grind_summary([{'hero': '1059001', 'win': True, 'dur': 600, 'k': 30, 'd': 10, 'a': 5}, {'hero': '1059001', 'win': False, 'dur': 300, 'k': 10, 'd': 10, 'a': 5}])
    assert r['g'] == 2 and r['pt'] == 900 and r['heroes']['1059'] == {'g': 2, 'w': 1, 'l': 1, 'pt': 900, 'k': 20.0, 'd': 10.0, 'a': 5.0, 'kda': 2.5}, r
_check_grind()
_check_inbox_games()
if player is not None:
    pace = {}
    for hid, rec in hist['prof'].items():
        ups = rec.get('ups') or []
        lv_gained = sum(u['to'] - u['from'] for u in ups)
        pace[hid] = {'since': time.strftime('%Y-%m-%d', time.localtime(rec.get('since') or time.time())), 'levels': lv_gained,
                     'gpl': round(sum(u['g'] for u in ups) / lv_gained, 2) if lv_gained else None,
                     'mpl': round(sum(u['min'] for u in ups) / lv_gained, 1) if lv_gained else None}
    player['profPace'] = pace
    cur_sc = (s.get('season') or {}).get('scope') if isinstance(s.get('season'), dict) else s.get('season') if s else None
    # Quick Play per hero this season: RivalsVision only totals ranked by hero, so these come from the
    # quick play matches Timestream has saved (every refresh adds the newest ones)
    live_sc = (s.get('live_scope') if s else None) or cur_sc  # the season being played now (ranked totals may be from an older one)
    # the Stats page defaults to the season being played; heroStats stays RivalsVision's latest *ranked* season (rankedScope),
    # which lags behind until you play ranked in the new season
    player['statsScope'] = hist['names'].get(live_sc, '') if live_sc else ''
    player['rankedScope'] = hist['names'].get(cur_sc, '') if cur_sc else ''
    player['qpScope'] = hist['names'].get(live_sc, '') if live_sc else ''
    # RivalsVision's player page lists only your top 5 ranked heroes: add the others from the ranked matches Timestream saved
    rv_games = sum(e['g'] for e in hs.values())
    if cur_sc:
        extra = {}
        for m in hist['matches'].values():
            if m.get('mode') != 'Competitive' or m.get('scope') != cur_sc or m['hero'][:4] in hs:
                continue
            e = extra.setdefault(m['hero'][:4], {'g': 0, 'w': 0, 'l': 0, 'pt': 0, 'k': 0, 'd': 0, 'a': 0, 'top': None, 'src': 'saved'})
            e['g'] += 1; e['w'] += 1 if m.get('win') else 0; e['l'] += 1 if m.get('out') == 'loss' else 0
            e['pt'] += m.get('dur') or 0; e['k'] += m['k']; e['d'] += m['d']; e['a'] += m['a']
        for hid, e in extra.items():
            mins = e['pt'] / 60
            if mins >= 20:
                e['kos10'], e['ast10'] = round(e['k'] / mins * 10, 2), round(e['a'] / mins * 10, 2)
                if fin_ratio: e['fin10'] = round(e['kos10'] * fin_ratio, 2)
            e['kda'] = round((e['k'] + e['a']) / max(1, e['d']), 2)
            g = max(1, e['g']); e['k'], e['d'], e['a'] = round(e['k'] / g, 1), round(e['d'] / g, 1), round(e['a'] / g, 1)
            hs[hid] = e
    sea = s.get('season') if s and isinstance(s.get('season'), dict) else {}
    player['rankedCover'] = {'rv': rv_games, 'saved': sum(e['g'] for e in hs.values() if e.get('src')), 'of': sea.get('matches') or 0}
    qs = {}
    for m in hist['matches'].values():
        if m.get('mode') == 'Competitive' or (live_sc and m.get('scope') != live_sc):
            continue
        e = qs.setdefault(m['hero'][:4], {'g': 0, 'w': 0, 'l': 0, 'pt': 0, 'k': 0, 'd': 0, 'a': 0, 'top': None})
        e['g'] += 1; e['w'] += 1 if m.get('win') else 0; e['l'] += 1 if m.get('out') == 'loss' or (m.get('out') == '' and not m.get('win')) else 0
        e['pt'] += m.get('dur') or 0; e['k'] += m['k']; e['d'] += m['d']; e['a'] += m['a']
    for e in qs.values():
        g, mins = max(1, e['g']), e['pt'] / 60
        if mins >= 20:
            e['kos10'], e['ast10'] = round(e['k'] / mins * 10, 2), round(e['a'] / mins * 10, 2)
            if player.get('finRatio'): e['fin10'] = round(e['kos10'] * player['finRatio'], 2)
        e['kda'] = round((e['k'] + e['a']) / max(1, e['d']), 2)
        e['k'], e['d'], e['a'] = round(e['k'] / g, 1), round(e['d'] / g, 1), round(e['a'] / g, 1)
    player['heroStatsQp'] = qs
    # proficiency counts Quick Play and Competitive alike: per-10-minute rates from both together
    rates = {}
    for hid in set(hs) | set(qs):
        r_, q_ = hs.get(hid) or {}, qs.get(hid) or {}
        mins = ((r_.get('pt') or 0) + (q_.get('pt') or 0)) / 60
        if mins < 20: continue
        kills = (r_.get('k') or 0) * (r_.get('g') or 0) + (q_.get('k') or 0) * (q_.get('g') or 0)
        assists = (r_.get('a') or 0) * (r_.get('g') or 0) + (q_.get('a') or 0) * (q_.get('g') or 0)
        e = {'kos10': round(kills / mins * 10, 2), 'ast10': round(assists / mins * 10, 2), 'min': round(mins)}
        if player.get('finRatio'): e['fin10'] = round(e['kos10'] * player['finRatio'], 2)
        rates[hid] = e
    player['profRates'] = rates
    # ---- every season: account totals + per-hero numbers, kept in history so older seasons stay after they end ----
    hist.setdefault('acct', {}); hist.setdefault('rich', {})
    for x in (s.get('seasons') or []) if s else []:
        hist['acct'].setdefault(x['scope'], {}).update({'matches': x.get('matches') or 0, 'wins': x.get('wins') or 0, 'losses': x.get('losses') or 0,
            'rank': (x.get('rank') or {}).get('name'), 'peak': ((x.get('peak') or {}).get('rank') or {}).get('name')})
    realm = (s.get('player') or {}).get('realm') if s else None
    for x in ((an or {}).get('seasons') or []):
        if realm and x.get('season') is not None:
            hist['acct'].setdefault(f"{realm}-s{x['season']}", {})['an'] = {k: x.get(k) for k in ('games', 'wins', 'minutes', 'kills', 'deaths', 'assists', 'final_hits', 'damage', 'healing', 'damage_taken')}
    # rivalstracker.com: ranked games, wins, rank and peak for EVERY season since Season 0 (RivalsVision's public page starts at 9.5).
    # PC set only ("1001" + season number, the same number as RivalsVision's scope "-s<n>"; checked: Season 11 = 40 games there, 38 on
    # RivalsVision). Seasons before 5 have wins but no game count. Where rivalstracker has more games than RivalsVision, its numbers win.
    rt_realm = realm or 'game-11001'
    _rts = rt_seasons()
    player['rtSeasons'] = len(_rts)   # 0: the Stats page shows how to get them (rivalstracker profile, press Update once)
    for n, v in _rts.items():
        sc = f"{rt_realm}-s{n}"
        a = hist['acct'].setdefault(sc, {})
        a['rt'] = v
        hist['names'].setdefault(sc, 'Season 0' if n == 1 else f"Season {n // 2}" + ('.5' if n % 2 else ''))
        g = v.get('games')
        if g is not None and g > (a.get('matches') or 0):
            a.update({'matches': g, 'wins': v['wins'], 'losses': g - v['wins'], 'src': 'rivalstracker'})
        elif g is None and not a.get('matches'):
            a['winsOnly'] = v['wins']
        if v.get('rank'):
            a['rank'] = a.get('rank') or v['rank']; a['peak'] = a.get('peak') or v.get('peak')
    if cur_sc and hs:
        hist['rich'][cur_sc] = {k: {f: v[f] for f in ('g', 'w', 'l', 'pt', 'k', 'd', 'a', 'kda', 'top') if f in v} for k, v in hs.items()}

    def from_hist(scope, ranked):
        out = {}
        for m in hist['matches'].values():
            if scope and m.get('scope') != scope: continue
            if (m.get('mode') == 'Competitive') != ranked: continue
            e = out.setdefault(m['hero'][:4], {'g': 0, 'w': 0, 'l': 0, 'pt': 0, 'k': 0, 'd': 0, 'a': 0})
            e['g'] += 1; e['w'] += 1 if m.get('win') else 0; e['l'] += 1 if m.get('out') == 'loss' or (m.get('out') == '' and not m.get('win')) else 0
            e['pt'] += m.get('dur') or 0; e['k'] += m['k']; e['d'] += m['d']; e['a'] += m['a']
        for e in out.values():
            g = max(1, e['g']); e['kda'] = round((e['k'] + e['a']) / max(1, e['d']), 2)
            e['k'], e['d'], e['a'] = round(e['k'] / g, 1), round(e['d'] / g, 1), round(e['a'] / g, 1)
        return out

    def ranked_of(sc):
        if sc in hist['rich']: return {k: dict(v) for k, v in hist['rich'][sc].items()}
        if sc in hist['totals']:
            out = {}
            for x in hist['totals'][sc]:
                e = out.setdefault(x['id'][:4], {'g': 0, 'w': 0, 'l': 0, 'kda': 0})
                g0 = e['g']; e['g'] += x['g']; e['w'] += x['w']; e['l'] += x['g'] - x['w']
                e['kda'] = round((e['kda'] * g0 + (x.get('kda') or 0) * x['g']) / max(1, e['g']), 2)
            return out
        return from_hist(sc, True)

    all_sc = sorted(set(hist['names']) | set(hist['acct']) | {m['scope'] for m in hist['matches'].values() if m.get('scope')},
                    key=lambda x: int(re.sub(r'\D', '', x.split('-s')[-1]) or 0), reverse=True)
    slist = []
    for sc in all_sc:
        ac = hist['acct'].get(sc, {})
        slist.append({'scope': sc, 'name': hist['names'].get(sc, sc), 'acct': ac, 'ranked': ranked_of(sc), 'qp': from_hist(sc, False)})

    def merge(dicts):
        out = {}
        for d in dicts:
            for hid, e in d.items():
                o = out.setdefault(hid, {'g': 0, 'w': 0, 'l': 0, 'pt': 0, 'kg': 0, 'k': 0, 'd': 0, 'a': 0, 'kdaw': 0})
                g = e.get('g') or 0
                o['g'] += g; o['w'] += e.get('w') or 0; o['l'] += e.get('l') or 0; o['pt'] += e.get('pt') or 0
                o['kdaw'] += (e.get('kda') or 0) * g
                if 'k' in e: o['kg'] += g; o['k'] += e['k'] * g; o['d'] += e['d'] * g; o['a'] += e['a'] * g
        for o in out.values():
            o['kda'] = round(o.pop('kdaw') / max(1, o['g']), 2); kg = o.pop('kg')
            if kg: o['k'], o['d'], o['a'] = round(o['k'] / kg, 1), round(o['d'] / kg, 1), round(o['a'] / kg, 1)
            else: del o['k'], o['d'], o['a']
            if not o['pt']: del o['pt']
        return out
    counted = [x for x in slist if (x['acct'].get('matches') or 0) > 0]   # seasons with only a win count stay out of the win rate
    tot = {'matches': sum(x['acct']['matches'] for x in counted), 'wins': sum((x['acct'].get('wins') or 0) for x in counted),
           'losses': sum((x['acct'].get('losses') or 0) for x in counted), 'seasons': len(counted),
           'winsOnly': sum((x['acct'].get('winsOnly') or 0) for x in slist)}
    slist.append({'scope': 'all', 'name': 'All seasons', 'acct': tot,
                  'ranked': merge([x['ranked'] for x in slist]), 'qp': merge([x['qp'] for x in slist])})
    player['seasonList'] = slist
    # ---- total time played per hero (STATS, ALL SEASONS): ranked from every season that has hero time (RivalsVision's season
    # pages, its top heroes each season), Quick Play only from the games Timestream saved, so that part says "since <date>" ----
    _qp = [m for m in hist['matches'].values() if m.get('mode') != 'Competitive' and m.get('t')]
    _withpt = [x['name'] for x in slist[:-1] if any((v.get('pt') or 0) > 0 for v in x['ranked'].values())]
    _nopt = [x['name'] for x in slist[:-1] if (x['acct'].get('matches') or 0) > 0 and x['name'] not in _withpt]
    pt_ = {}
    for hid, e in slist[-1]['ranked'].items():
        if e.get('pt'): pt_.setdefault(hid, {})['r'] = round(e['pt'])
    for m in _qp:
        o = pt_.setdefault(m['hero'][:4], {}); o['q'] = o.get('q', 0) + (m.get('dur') or 0)
    player['playTime'] = {'heroes': pt_, 'qpSince': time.strftime('%Y-%m-%d', time.localtime(min(m['t'] for m in _qp))) if _qp else '',
                          'rankedSeasons': _withpt, 'rankedMissing': _nopt}
    # ---- Impact (beta): RivalsVision's per-match impact from replays, kept in history so the last 30 ranked survive refreshes ----
    hist.setdefault('impact', {})
    for m in ((an or {}).get('matches') or []):
        im = m.get('impact') or {}
        if m.get('mode') != 2 or im.get('value') is None: continue
        hist['impact'][m['match_uid']] = {'t': m.get('played_at') or 0, 'h': str((m.get('hero') or {}).get('id') or '')[:4], 'won': bool(m.get('won')),
                                          'v': im['value'], 'f': im.get('fights') or 0, 'job': m.get('job') or im.get('job') or '', 'c': im.get('components') or {},
                                          'rt': ((im.get('rating') or {}).get('rating')), 'grp': (((im.get('rating') or {}).get('group') or {}).get('label') or '')}
    # Timestream's own estimate, from each saved ranked game alone: x = (kills + assists/2 - deaths) per 10 minutes,
    # put on RivalsVision's impact scale with y = a + b*x. a and b are fitted to the games that have both numbers, pulled
    # toward a starting guess while there are few, and the fit is kept in history so the estimate works without RivalsVision.
    avg = lambda xs: round(sum(xs) / len(xs), 2) if xs else None
    rate = lambda m: (m['k'] + 0.5 * m['a'] - m['d']) / (m['dur'] / 600.0)
    ranked_ms = [(u, m) for u, m in hist['matches'].items() if m.get('mode') == 'Competitive' and (m.get('dur') or 0) >= 120]
    pts = [(rate(m), hist['impact'][u]['v']) for u, m in ranked_ms if u in hist['impact']]
    a0, b0, W = -0.6, 0.08, 3.0  # starting guess: about 7.5 net per 10 minutes is typical (0)
    xs = [0.0, 15.0] + [x for x, _ in pts]; ys = [a0, a0 + b0 * 15] + [y for _, y in pts]; ws = [W, W] + [1.0] * len(pts)
    sw = sum(ws); mx = sum(w * x for w, x in zip(ws, xs)) / sw; my = sum(w * y for w, y in zip(ws, ys)) / sw
    sxx = sum(w * (x - mx) ** 2 for w, x in zip(ws, xs))
    fb = sum(w * (x - mx) * (y - my) for w, x, y in zip(ws, xs, ys)) / sxx if sxx else b0
    fit = {'a': round(my - fb * mx, 4), 'b': round(fb, 4), 'n': len(pts)}
    if len(pts) >= (hist.get('impactFit') or {}).get('n', 0): hist['impactFit'] = fit
    fit = hist['impactFit']
    est = lambda m: max(-3.0, min(3.0, fit['a'] + fit['b'] * rate(m)))
    own = sorted(ranked_ms, key=lambda um: -(um[1].get('t') or 0))[:30]
    rv_last = sorted(hist['impact'].values(), key=lambda x: -x['t'])[:30]
    if own or rv_last:
        byh = {}
        for u, m in own: byh.setdefault(m['hero'][:4], []).append(est(m))
        rv_im = (an or {}).get('impact') or {}
        rv_rt = rv_im.get('rating') or {}
        player['impact'] = {
            'n': len(own), 'avg': avg([est(m) for _, m in own]),
            'win': avg([est(m) for _, m in own if m.get('win')]), 'loss': avg([est(m) for _, m in own if not m.get('win')]),
            'seq': [round(est(m), 2) for _, m in reversed(own)],  # oldest first
            'heroes': sorted([{'id': h, 'g': len(v), 'v': avg(v)} for h, v in byh.items()], key=lambda e: -e['g']),
            'fit': fit, 'off': avg([abs(fit['a'] + fit['b'] * x - y) for x, y in pts]),  # how far the estimate is from RivalsVision on shared games
            # RivalsVision's replay scores (the check): plain average of its last 30, its own profile figure and rating
            'rvN': len(rv_last), 'rvAvg': avg([x['v'] for x in rv_last]),
            'rv': rv_im.get('value'), 'rvRating': rv_rt.get('text') or '', 'rvGroup': (rv_rt.get('group') or {}).get('label') or '',
            'meaning': ((an or {}).get('rated') or {}).get('meaning') or ''}
    player['recent'] = sorted([{'h': m['hero'][:4], 't': m.get('t') or 0, 'mode': m.get('mode') or '', 'map': m.get('map', ''), 'win': m.get('win'),
                                'out': m.get('out', ''), 'k': m['k'], 'd': m['d'], 'a': m['a'], 'aw': m.get('aw', ''), 'dur': m.get('dur', 0), 'sc': m.get('scope') or '',
                                'pl': m.get('pl'), 'rd': m.get('rd'), 'ts': m.get('ts') if isinstance(m.get('ts'), list) else None, 'id': u, 'rp': m.get('rp')}   # match id + "has a replay" for the LIVE MATCH list (replay codes are fetched by the app)
                               for u, m in hist['matches'].items()], key=lambda m: -m['t'])[:300]

POOL_MIN_GAMES, POOL_WR, POOL_KDA = CFG.get('pool_min_games', 2), CFG.get('pool_min_winrate', 50), CFG.get('pool_min_kda', 3.5)
byid = {h['id']: h for h in heroes}


# Deadpool is one hero with a version per role; RivalsVision gives each version its own id.
VARIANT_ROLE = {'10571': 'Vanguard', '10572': 'Duelist', '10573': 'Strategist'}


def entry(hid, g, w, kda, mode, played_as=''):
    h = byid.get(hid) or byid.get(hid[:4])
    if not h or not g:
        return None
    wr = round(100 * w / g)
    good = g >= POOL_MIN_GAMES and (wr >= POOL_WR or kda >= POOL_KDA)
    role = h['role']
    if h['id'] == '1057':  # Deadpool: the role RivalsVision says this entry was played as, else the version id
        role = played_as if played_as in ('Vanguard', 'Duelist', 'Strategist') else VARIANT_ROLE.get(hid, role)
    return {'id': h['id'], 'n': h['name'], 'role': role, 'g': g, 'w': w, 'wr': wr, 'kda': round(kda, 2), 'mode': mode, 'pool': good}


def from_matches(scope, mode):
    agg = {}
    for m in hist['matches'].values():
        if m['scope'] != scope or (m['mode'] == 'Competitive') != (mode == 'ranked'):
            continue
        a = agg.setdefault(m['hero'], [0, 0, 0, 0, 0])
        a[0] += 1; a[1] += 1 if m['win'] else 0; a[2] += m['k']; a[3] += m['d']; a[4] += m['a']
    return [entry(hid, a[0], a[1], (a[2] + a[4]) / max(1, a[3]), mode) for hid, a in agg.items()]


seasons = []
scopes = sorted(set(hist['names']) | set(hist['totals']) | {m['scope'] for m in hist['matches'].values() if m['scope']},
                key=lambda x: int(re.sub(r'\D', '', x.split('-s')[-1]) or 0), reverse=True)
for sc in scopes:
    if sc in hist['totals']:  # RivalsVision's top 5 heroes, plus any other hero from your saved ranked matches
        have = {x['id'][:4] for x in hist['totals'][sc]}
        ranked = [entry(x['id'], x['g'], x['w'], x['kda'], 'ranked', x.get('r', '')) for x in hist['totals'][sc]] + \
            [e for e in from_matches(sc, 'ranked') if e and e['id'][:4] not in have]
    else:
        ranked = from_matches(sc, 'ranked')
    qp = from_matches(sc, 'qp')
    ranked = sorted([e for e in ranked if e], key=lambda e: (-e['g'], -e['wr']))
    qp = sorted([e for e in qp if e], key=lambda e: (-e['g'], -e['kda']))
    if ranked or qp:
        seasons.append({'scope': sc, 'name': hist['names'].get(sc, sc), 'ranked': ranked, 'qp': qp,
                        'rankedGames': sum(e['g'] for e in ranked), 'qpGames': sum(e['g'] for e in qp)})
cur = next((x for x in seasons if x['rankedGames'] >= 5), seasons[0] if seasons else None)
pinned = [i for i in CFG.get('my_pool', []) if i in byid]
pool_roles = {}  # hero id -> the roles you have them in your pool as (only differs from the hero's role for Deadpool)
for e in (cur['ranked'] if cur else []):
    if e['pool'] and e['role'] not in pool_roles.setdefault(e['id'], []):
        pool_roles[e['id']].append(e['role'])
pool = {'seasons': seasons, 'from': cur['name'] if cur else '', 'pinned': pinned, 'roles': pool_roles,
        'current': list(dict.fromkeys([e['id'] for e in (cur['ranked'] if cur else []) if e['pool']] + pinned)),
        'rule': f'{POOL_MIN_GAMES}+ games and {POOL_WR}%+ win rate or {POOL_KDA}+ KDA'}

# proficiency tiers and their level ranges, as RivalsVision lists them
prof_tiers = [['Agent', 1, 4], ['Knight', 5, 9], ['Captain', 10, 14], ['Centurion', 15, 19], ['Lord', 20, 24], ['Count', 25, 29],
              ['Colonel', 30, 34], ['Warrior', 35, 39], ['Elite', 40, 44], ['Guardian', 45, 49], ['Champion', 50, 70]]
for f in glob.glob(os.path.join(RAW, 'h_*.html'))[:1]:
    t_ = open(f, encoding='utf-8').read()
    i_ = t_.find('"tiers":[{"name":"Agent"')
    found = re.findall(r'"name":"(\w+)","min_level":(\d+),"max_level":(\d+)', t_[i_:i_ + 8000]) if i_ >= 0 else []
    if len(found) >= 5: prof_tiers = [[n, int(a), int(b)] for n, a, b in found]
# proficiency missions per hero and rank (MR Proficiency Calculator, open source on GitHub; credited in the app)
prof_calc = {'ranks': [['Agent', 1, 4, 125], ['Knight', 5, 9, 240], ['Captain', 10, 14, 400], ['Centurion', 15, 19, 480],
                       ['Lord', 20, 24, 1600], ['Count', 25, 29, 1600], ['Colonel', 30, 34, 1600], ['Warrior', 35, 39, 1600],
                       ['Elite', 40, 44, 1600], ['Guardian', 45, 49, 1600], ['Champion', 50, 70, 3100]], 'heroes': {}}
def prof_missions():
    pc = json.loads(json.dumps(prof_calc))
    MRC = os.path.join(RAW, 'mrcalc')
    if os.path.isdir(MRC):
        try:
            ct = open(os.path.join(MRC, 'common.ts'), encoding='utf-8').read()
            rk = re.findall(r"name: '(\w+)',[^}]*?levelStart: (\d+),\s*levelEnd: (\d+),\s*xpPerLevel: (\d+)", ct, re.S)
            if len(rk) >= 10: pc['ranks'] = [[n, int(a_), int(b_), int(x_)] for n, a_, b_, x_ in rk]
        except Exception:
            pass
        try:
            avg = json.load(open(os.path.join(MRC, 'average-hero-stats.json'), encoding='utf-8'))
        except Exception:
            avg = {}
        for f in glob.glob(os.path.join(MRC, '*.ts')):
            if f.endswith('common.ts'): continue
            t_ = open(f, encoding='utf-8').read()
            m_id, m_slug = re.search(r"internalId: '(\d+)'", t_), re.search(r"\bid: '([\w-]+)'", t_)
            if not m_id: continue
            ranks = {}
            # each challenges list belongs to the last rank named before it (also covers `type: { ...PROFICIENCY_RANKS.champion!, ... }`)
            for cm in re.finditer(r"challenges:\s*\[(.*?)\]", t_, re.S):
                before = re.findall(r"PROFICIENCY_RANKS\.(\w+)", t_[:cm.start()])
                if not before: continue
                ch = [[ty, float(nd), float(rw)] for ty, nd, rw in re.findall(r"type:\s*'(\w+)',\s*needed:\s*([\d.]+),\s*reward:\s*([\d.]+)", cm.group(1))]
                if ch: ranks[before[-1].capitalize()] = ch
            if ranks:
                pc['heroes'][m_id.group(1)] = {'ranks': ranks, 'avg': avg.get(m_slug.group(1) if m_slug else '', {})}
    return pc


_pc_default = json.loads(json.dumps(prof_calc))
prof_calc = section('prof_missions', prof_missions, ok=lambda v: len(v.get('heroes') or {}) >= 10 and len(v.get('ranks') or []) >= 10, default=None) or _pc_default
# ---------- Timestream's own analysis, from the matches saved in data/history.json ----------
STREAK_MODES = ('Quick Play', 'Competitive')


# ---------- 1.6.8 hero + swap segments: ONE rule for every per-hero number (the app's MatchHeroes.cs follows the same rule) ----------
# Order: your own fix in data/my-matches.json ("confirmed") > the hero list on your own public match page, kept by update.py for YOUR
# line only ("inferred": the page has no time per hero, so an even split until you set one) > RivalsVision's one hero ("listed").
def norm_segs(segs):
    """Pure: at most 3 heroes, duplicates merged, weights > 0 that add up to 1 (rounded to 0.01), biggest first."""
    acc = {}
    for x in segs or []:
        if not isinstance(x, dict): continue
        h = str(x.get('id') or '')[:4]; w = x.get('w')
        if not re.fullmatch(r'\d{4}', h): continue
        w = float(w) if isinstance(w, (int, float)) and w > 0 else 0.0
        acc[h] = acc.get(h, 0.0) + w
    if not acc: return []
    if sum(acc.values()) <= 0: acc = {h: 1.0 for h in acc}
    top = sorted(acc.items(), key=lambda kv: (-kv[1], kv[0]))[:3]
    tot = sum(w for _, w in top)
    out = [{'id': h, 'w': round(w / tot, 2)} for h, w in top]
    out[0]['w'] = round(1 - sum(x['w'] for x in out[1:]), 2)
    return out


def hero_segments(m, page_heroes, fix, timed=None):
    """Pure: (segments, src). m = the saved match; page_heroes = your hero ids from your own match page or None; fix = your entry in
    my-matches.json or None; timed = the collector's share per hero or None. src: 'confirmed' | 'measured' | 'inferred' | 'listed' | ''."""
    if isinstance(fix, dict):
        sg = norm_segs(fix.get('heroes'))
        if sg: return sg, 'confirmed'
    sg = norm_segs(timed)
    if len(sg) >= 2: return sg, 'measured'   # 3.0.2
    rv = str((m or {}).get('rvHero') or (m or {}).get('hero') or '')
    ids = [str(h)[:4] for h in (page_heroes or []) if re.fullmatch(r'\d{4}', str(h)[:4])]
    if len(set(ids)) >= 2:
        main = rv[:4] if rv[:4] in ids else ids[0]
        rest = [h for h in dict.fromkeys(ids) if h != main][:2]
        sg = norm_segs([{'id': main, 'w': 1.0}] + [{'id': h, 'w': 1.0} for h in rest])
        sg.sort(key=lambda x: x['id'] != main)   # RivalsVision's pick first when the split is even
        return sg, 'inferred'
    if re.fullmatch(r'\d{4}', rv[:4]): return [{'id': rv[:4], 'w': 1.0}], 'listed'
    return [], ''


def _check_hero_segments():   # 1.6.8 self-check on every build
    a = norm_segs([{'id': '1036', 'w': 3}, {'id': '1065', 'w': 1}, {'id': '1036', 'w': 0}, {'id': 'x', 'w': 5}])
    b = norm_segs([{'id': '1036', 'w': 1}, {'id': '1065', 'w': 1}, {'id': '1059', 'w': 1}, {'id': '1054', 'w': 0.1}])
    s1, r1 = hero_segments({'hero': '1036'}, ['1036', '1065'], {'heroes': [{'id': '1065', 'w': 0.75}, {'id': '1036', 'w': 0.25}]})
    s2, r2 = hero_segments({'rvHero': '1059', 'hero': '1065'}, ['1054', '1059'], None)
    s3, r3 = hero_segments({'hero': '1057001'}, None, {'heroes': []})
    ok = (a == [{'id': '1036', 'w': 0.75}, {'id': '1065', 'w': 0.25}] and [x['id'] for x in b] == ['1036', '1059', '1065'] and abs(sum(x['w'] for x in b) - 1) < 0.001
          and r1 == 'confirmed' and s1[0] == {'id': '1065', 'w': 0.75} and r2 == 'inferred' and s2[0]['id'] == '1059' and s2[0]['w'] == 0.5
          and hero_segments({'hero': '1036'}, ['1036', '1065'], None, [{'id': '1065', 'w': 0.8}, {'id': '1036', 'w': 0.2}]) == ([{'id': '1065', 'w': 0.8}, {'id': '1036', 'w': 0.2}], 'measured')
          and hero_segments({'hero': '1036'}, None, None, [{'id': '1036', 'w': 1.0}])[1] == 'listed'
          and r3 == 'listed' and s3 == [{'id': '1057', 'w': 1.0}] and hero_segments({}, None, None) == ([], ''))
    if not ok: raise SystemExit('hero segments self-check failed: %r %r %r %r %r' % (a, b, (s1, r1), (s2, r2), (s3, r3)))
_check_hero_segments()


def apply_hero_fixes(matches, mstats, fixes, role_of, timed=None):
    """Every saved match: hero = the biggest segment, role = that hero's role, 'segs' / 'heroSrc' for the app. RivalsVision's own
    hero and role stay in 'rvHero' / 'rvRole', so removing a fix puts them back on the next build."""
    n = 0
    for u, m in (matches or {}).items():
        if not isinstance(m, dict): continue
        m.setdefault('rvHero', m.get('hero')); m.setdefault('rvRole', m.get('role'))
        m['hero'], m['role'] = m.get('rvHero'), m.get('rvRole')
        line = ((mstats or {}).get(u) or {}).get('me') or {}
        sg, src = hero_segments(m, line.get('heroes'), (fixes or {}).get(u), (timed or {}).get(u))
        m['segs'], m['heroSrc'] = sg, src
        if src in ('confirmed', 'measured') and sg and sg[0]['id'] != str(m.get('rvHero') or '')[:4]:
            m['hero'] = sg[0]['id']; m['role'] = role_of(sg[0]['id']) or ''; n += 1
    return n


try:
    _mstats0 = load_json(os.path.join(HERE, 'data', 'match-stats.json'), {})
    _fixes0 = load_json(os.path.join(HERE, 'data', 'my-matches.json'), {})
    _nfix = apply_hero_fixes(hist['matches'], _mstats0 if isinstance(_mstats0, dict) else {}, _fixes0 if isinstance(_fixes0, dict) else {},
                             lambda h: (byid.get(h) or {}).get('role'),
                             inbox_shares(load_json(os.path.join(HERE, 'data', 'inbox-matches.json'), {}), hist['matches']))
    if _nfix: print('  hero fixes applied:', _nfix)
except Exception as ex:
    print('  hero fixes skipped:', ex)


def streak_of(lst):
    """The run of wins or losses at the end of a list of matches (oldest first): {'n', 'win'}."""
    if not lst: return {'n': 0, 'win': None}
    w = bool(lst[-1].get('win')); n = 0
    for m in reversed(lst):
        if bool(m.get('win')) != w: break
        n += 1
    return {'n': n, 'win': w}


def _check_streaks():   # 1.4.21 self-check on every build: an arcade game neither breaks nor starts a streak
    W = lambda mode, win: {'mode': mode, 'win': win}
    a = [W('Quick Play', True), W('Competitive', True), W('Doom Match', False), W('Quick Play', True)]
    b = [W('Competitive', False), W('Quick Play', False), W('Conquest', True), W('Arcade', True)]
    ra = streak_of([m for m in a if m['mode'] in STREAK_MODES]); rb = streak_of([m for m in b if m['mode'] in STREAK_MODES])
    if ra != {'n': 3, 'win': True} or rb != {'n': 2, 'win': False}:
        raise SystemExit('streak self-check failed: %r %r' % (ra, rb))
_check_streaks()

# 1.6.7: solo / duo / stack. data/party.json = {match id: {"p": "solo"|"duo"|"stack"|"none", "src": "confirmed"|"session"|"guess"|"none"}}:
# the player's own tag. Teammates are never named or saved. Quick Play + Competitive only, like streaks.
# 1.6.8: only CONFIRMED tags count ("you" is the 1.6.7 name for it); session-carried and guessed tags are counted apart ('unconf').
PARTY_KINDS = ('solo', 'duo', 'stack')
PARTY_MIN = 3
PARTY_CONFIRMED = ('confirmed', 'you')


def party_split(matches, party, scores):
    """Pure: games, win rate, average Impact Score and rank points per game for each party size, confirmed tags only.
    matches: {uid: saved match}; party: {uid: {'p', 'src'}}; scores: {uid: Impact Score 0-100}."""
    groups = {k: [] for k in PARTY_KINDS}; unconf = {k: 0 for k in PARTY_KINDS}
    for u, m in (matches or {}).items():
        t = (party or {}).get(u)
        if not isinstance(t, dict) or t.get('p') not in PARTY_KINDS or not isinstance(m, dict) or m.get('mode') not in STREAK_MODES: continue
        if t.get('src') in PARTY_CONFIRMED: groups[t['p']].append((u, m))
        else: unconf[t['p']] += 1
    out = []
    for k in PARTY_KINDS:
        gs = groups[k]; n = len(gs)
        ie = [scores[u] for u, _ in gs if isinstance((scores or {}).get(u), (int, float))]
        rd = [m['rd'] for _, m in gs if isinstance(m.get('rd'), (int, float))]
        out.append({'p': k, 'n': n, 'unconf': unconf[k], 'need': max(0, PARTY_MIN - n),
                    'wr': round(100.0 * sum(1 for _, m in gs if m.get('win')) / n) if n >= PARTY_MIN else None,
                    'ie': round(sum(ie) / len(ie)) if n >= PARTY_MIN and ie else None,
                    'rp': round(sum(rd) / len(rd), 1) if n >= PARTY_MIN and rd else None, 'rpN': len(rd)})
    return {'groups': out, 'tagged': sum(len(v) for v in groups.values()), 'unconfirmed': sum(unconf.values()), 'min': PARTY_MIN, 'modes': list(STREAK_MODES)}


def _check_party_split():   # 1.6.7 self-check on every build (1.6.8: confirmed only)
    M = lambda mode, win, rd=None: {'mode': mode, 'win': win, 'rd': rd}
    ms = {'a': M('Competitive', True, 30), 'b': M('Competitive', False, -20), 'c': M('Quick Play', True), 'd': M('Doom Match', True),
          'e': M('Quick Play', False), 'f': M('Competitive', True, 28), 'g': M('Quick Play', True), 'h': M('Quick Play', False)}
    pt = {'a': {'p': 'solo', 'src': 'you'}, 'b': {'p': 'solo', 'src': 'confirmed'}, 'c': {'p': 'solo', 'src': 'confirmed'}, 'd': {'p': 'solo', 'src': 'confirmed'},
          'e': {'p': 'duo', 'src': 'confirmed'}, 'f': {'p': 'duo', 'src': 'confirmed'}, 'g': {'p': 'duo', 'src': 'guess'}, 'h': {'p': 'duo', 'src': 'session'},
          'x': {'p': 'stack', 'src': 'confirmed'}, 'a2': 'bad'}
    r = party_split(ms, pt, {'a': 70, 'b': 40, 'c': 64, 'g': 99})
    g = {x['p']: x for x in r['groups']}
    ok = (g['solo']['n'] == 3 and g['solo']['wr'] == 67 and g['solo']['ie'] == 58 and g['solo']['rp'] == 5.0 and g['solo']['unconf'] == 0 and g['solo']['need'] == 0
          and g['duo']['n'] == 2 and g['duo']['unconf'] == 2 and g['duo']['need'] == 1 and g['duo']['wr'] is None and g['stack']['n'] == 0 and g['stack']['need'] == 3
          and r['tagged'] == 5 and r['unconfirmed'] == 2 and party_split({}, {}, {})['tagged'] == 0)
    if not ok: raise SystemExit('party split self-check failed: %r' % r)
_check_party_split()


def rank_name(score):
    """Rank points -> rank name: 3000 = Bronze III, 100 points a division (as RANKED PLAN counts them)."""
    i = int((score - 3000) // 100) if isinstance(score, (int, float)) else -1
    return RT_LEVELS[max(0, min(i, len(RT_LEVELS) - 1))] if i >= 0 else 'Bronze III'


def rank_run(rk):
    """The ranked games still counting toward your current rank score, oldest first: back from the latest game while each game's
    starting score (rsb) picks up where the one before ended (a half-season like 11 -> 11.5 carries the score over; a reset doesn't)."""
    g = [m for m in rk if isinstance(m.get('rd'), (int, float)) and isinstance(m.get('rs'), (int, float))]
    out = []
    for m in reversed(g):
        if out and isinstance(out[-1].get('rsb'), (int, float)) and abs(out[-1]['rsb'] - m['rs']) > 5: break
        out.append(m)
    return list(reversed(out))


def rank_mmr(games, label=None):
    """1.6.4: hidden MMR estimate from your own ranked games (oldest first; each with rs = score after, rd = its change, win).
    Marvel Rivals never shows MMR. What it does show: when wins pay more points than losses cost, the game rates you above your
    rank (and the other way round). So: lean from the gain / loss ratio, estimate = score + 400 x (gain - loss) / (gain + loss),
    capped at 3 divisions, with a range that narrows as games add up. None without at least 3 wins and 3 losses."""
    W = [m['rd'] for m in games if m.get('win') and m['rd'] > 0]
    L = [-m['rd'] for m in games if not m.get('win') and m['rd'] < 0]
    if len(W) < 3 or len(L) < 3: return None
    G, Lo = sum(W) / len(W), sum(L) / len(L)
    ratio = G / Lo
    lean = 'above' if ratio >= 1.15 else 'below' if ratio <= 1 / 1.15 else 'level'
    off = max(-300.0, min(300.0, 400.0 * (G - Lo) / (G + Lo)))
    n = len(games); score = games[-1]['rs']
    sure = 'high' if n >= 40 else 'medium' if n >= 20 else 'low' if n >= 10 else 'rough'
    spread = {'high': 50, 'medium': 75, 'low': 110, 'rough': 150}[sure]
    est = score + off
    out = {'n': n, 'w': len(W), 'l': len(L), 'gain': round(G, 1), 'loss': round(Lo, 1), 'ratio': round(ratio, 2), 'lean': lean,
           'score': round(score), 'rank': rank_name(score), 'est': round(est), 'estRank': rank_name(est),
           'lo': round(est - spread), 'hi': round(est + spread), 'loRank': rank_name(est - spread), 'hiRank': rank_name(est + spread), 'sure': sure}
    # trend: the gain / loss ratio of the last 10 games against the ones before (needs 2 wins and 2 losses on each side)
    def ratio_of(xs):
        w = [m['rd'] for m in xs if m.get('win') and m['rd'] > 0]; l = [-m['rd'] for m in xs if not m.get('win') and m['rd'] < 0]
        return (sum(w) / len(w)) / (sum(l) / len(l)) if len(w) >= 2 and len(l) >= 2 else None
    a, b = ratio_of(games[-10:]), ratio_of(games[:-10])
    out['trend'] = None if a is None or b is None else {'now': round(a, 2), 'before': round(b, 2), 'dir': 'up' if a - b >= 0.1 else 'down' if a - b <= -0.1 else 'flat'}
    # streaks: current, longest win / loss runs, and points per win inside a win streak (2+) against the other wins
    cur = streak_of(games); best_w = best_l = run = 0; prev = None; in_w, out_w = [], []
    for m in games:
        w = bool(m.get('win'))
        run = run + 1 if prev is not None and w == prev else 1
        if w: (in_w if run >= 2 else out_w).append(m['rd'])
        best_w, best_l = (max(best_w, run), best_l) if w else (best_w, max(best_l, run)); prev = w
    out['streak'] = {'n': cur['n'], 'win': cur['win'], 'bestW': best_w, 'bestL': best_l,
                     'inW': round(sum(in_w) / len(in_w), 1) if len(in_w) >= 2 else None, 'outW': round(sum(out_w) / len(out_w), 1) if len(out_w) >= 2 else None}
    # forecast: points per game at your ranked win rate, and games to the next division at that pace
    wr = sum(1 for m in games if m.get('win')) / n
    ppg = wr * G - (1 - wr) * Lo
    nxt = (int((score - 3000) // 100) + 1) * 100 + 3000
    out['wr'] = round(100 * wr); out['ppg'] = round(ppg, 1); out['next'] = rank_name(nxt); out['toNext'] = round(nxt - score)
    # 2.0.6 demotion protection: points one division under the game's own label keep that label, and the next step is the one above it
    if label in RT_LEVELS and rank_name(score) != label and RT_LEVELS.index(label) == RT_LEVELS.index(rank_name(score)) + 1:
        nxt += 100; out['rank'] = label; out['next'] = rank_name(nxt); out['toNext'] = round(nxt - score); out['protected'] = True
    out['games'] = int(-(-(nxt - score) // ppg)) if ppg > 0.5 else None
    return out


def _check_rank_mmr():   # self-check on every build
    assert rank_name(3960) == 'Platinum III' and rank_name(3000) == 'Bronze III' and rank_name(4050) == 'Platinum II' and rank_name(99999) == RT_LEVELS[-1]
    g = []; s0 = 3900.0
    for i, w in enumerate([1, 0, 1, 0, 1, 0, 1, 1]):
        d = 30.0 if w else -20.0; g.append({'win': bool(w), 'rd': d, 'rsb': s0, 'rs': s0 + d}); s0 += d
    r = rank_mmr(g)
    assert r['lean'] == 'above' and r['gain'] == 30 and r['loss'] == 20 and r['est'] == r['score'] + 80 and r['sure'] == 'rough', r
    assert r['streak']['n'] == 2 and r['streak']['win'] and r['streak']['bestW'] == 2 and r['wr'] == 62, r
    assert r['ppg'] == 11.2 and r['next'] == 'Platinum II' and r['toNext'] == 10 and r['games'] == 1, r   # 3990 -> 4000: 10 points at 11.2 a game
    pr = rank_mmr([dict(m, rs=m['rs'] - 100) for m in g], 'Platinum III')   # 3890 points, label Platinum III
    assert pr['rank'] == 'Platinum III' and pr['next'] == 'Platinum II' and pr['toNext'] == 110 and pr['protected'], pr
    assert rank_mmr(g, 'Diamond III')['rank'] == 'Platinum III'   # an old label loses to the points
    assert rank_mmr(g[:4]) is None
    even = [{'win': i % 2 == 0, 'rd': 20.0 if i % 2 == 0 else -20.0, 'rs': 3900.0, 'rsb': 3900.0} for i in range(8)]
    assert rank_mmr(even)['lean'] == 'level' and rank_mmr(even)['games'] is None
    # a season reset (start score doesn't follow on) ends the run; a carried-over half-season doesn't
    run = rank_run([{'rd': 5, 'rs': 3000, 'rsb': 2995}, {'rd': 5, 'rs': 3905, 'rsb': 3900}, {'rd': 5, 'rs': 3910, 'rsb': 3905.2}])
    assert len(run) == 2 and run[0]['rs'] == 3905, run
_check_rank_mmr()
mine = None
try:   # 1.6.2: a bad saved match drops only this analysis, never the data build
    if player is not None and hist['matches']:
        SRC_M = 'your saved games on this PC'
        ms = sorted(hist['matches'].values(), key=lambda m: m.get('t') or 0)  # oldest first
        lost = lambda m: m.get('out') == 'loss' or (m.get('out') == '' and not m.get('win'))
        wrp = lambda w, g: round(100.0 * w / g) if g else None
        rk = [m for m in ms if m.get('mode') == 'Competitive']

        def hrole(m):  # Deadpool counts as the role of the version played
            hid = m.get('hero') or ''
            if hid[:4] == '1057': return VARIANT_ROLE.get(hid) or m.get('role') or 'Duelist'
            h = byid.get(hid[:4])
            return m.get('role') or (h['role'] if h else '')

        def est_of(m):  # the Impact (beta) estimate for a ranked game, same formula as player['impact']
            f_ = hist.get('impactFit')
            if not f_ or m.get('mode') != 'Competitive' or (m.get('dur') or 0) < 120: return None
            return round(max(-3.0, min(3.0, f_['a'] + f_['b'] * (m['k'] + 0.5 * m['a'] - m['d']) / (m['dur'] / 600.0))), 2)
        uid_of = {id(m): u for u, m in hist['matches'].items()}
        # 1. recap of the latest game, next to your usual on that hero (same mode)
        last = ms[-1]
        same = [m for m in ms[:-1] if (m.get('hero') or '')[:4] == (last.get('hero') or '')[:4] and m.get('mode') == last.get('mode')]
        usual = {k: round(sum(m[k] for m in same) / len(same), 1) for k in ('k', 'd', 'a')} if same else None
        ana = hist['an'].get(uid_of.get(id(last)))
        recap = {k: last.get(k) for k in ('hero', 'mode', 'map', 'mm', 'win', 'out', 'k', 'd', 'a', 'dur', 'aw', 'pl', 'sw', 'ts', 'rs', 'rd', 'rn', 't')}
        recap.update({'role': hrole(last), 'usual': usual, 'usualN': len(same), 'est': est_of(last), 'an': ana,
                      'src': SRC_M + ('; review: RivalsVision\'s match analysis' if ana else '')})
        # 2. ranked rank score over time, from the saved rank changes (latest ranked season)
        rsc = [m for m in rk if m.get('rs') is not None]
        _mmr = rank_mmr(rank_run(rk), (player.get('comp') or {}).get('name'))   # 1.6.4: hidden MMR estimate from the ranked games still counting toward your score
        _run_ = rank_run(rk); _mmrNeed = {'w': sum(1 for m in _run_ if m.get('win') and m['rd'] > 0), 'l': sum(1 for m in _run_ if not m.get('win') and m['rd'] < 0), 'min': 3}   # 1.6.5: progress toward the estimate
        cur_rs = rsc[-1].get('scope') if rsc else None
        graph = [{'t': m.get('t') or 0, 'rs': m['rs'], 'rd': m.get('rd'), 'win': bool(m.get('win')), 'rn': m.get('rn') or ''}
                 for m in rsc if m.get('scope') == cur_rs]
        # 3. streaks and tilt: how you do in the game after two or more losses in a row
        streak = streak_of

        def after_losses(lst):
            out, run = [], 0
            for m in lst:
                if run >= 2: out.append(m)
                run = run + 1 if lost(m) else 0
            return out
        # 1.4.21: streaks and the tilt check count only Quick Play and Competitive. RivalsVision's match list knows only these two
        # modes (its filter: 1 = Quick Play, 2 = Competitive, or all); arcade games (Doom Match, Conquest, events...) show up under
        # other names, so a list of allowed names catches every one of them.
        sq = [m for m in ms if m.get('mode') in STREAK_MODES]
        al, alr = after_losses(sq), after_losses(rk)
        ests = [e for e in (est_of(m) for m in alr) if e is not None]
        all_ests = [e for e in (est_of(m) for m in rk) if e is not None]
        tilt = {'g': len(al), 'wr': wrp(sum(1 for m in al if m.get('win')), len(al)), 'allWr': wrp(sum(1 for m in sq if m.get('win')), len(sq)),
                'rg': len(alr), 'rwr': wrp(sum(1 for m in alr if m.get('win')), len(alr)), 'rAllWr': wrp(sum(1 for m in rk if m.get('win')), len(rk)),
                'imp': round(sum(ests) / len(ests), 2) if ests else None, 'allImp': round(sum(all_ests) / len(all_ests), 2) if all_ests else None}
        cs = streak(sq)
        tilt['warn'] = bool(cs['n'] >= 2 and not cs['win'])
        # 4. win rate per map, per map mode and per queue
        def by(key):
            agg = {}
            for m in ms:
                k_ = m.get(key) or ''
                if not k_: continue
                a_ = agg.setdefault(k_, {'n': k_, 'g': 0, 'w': 0, 'rg': 0, 'rw': 0})
                a_['g'] += 1; a_['w'] += 1 if m.get('win') else 0
                if m.get('mode') == 'Competitive': a_['rg'] += 1; a_['rw'] += 1 if m.get('win') else 0
            for a_ in agg.values(): a_['wr'] = wrp(a_['w'], a_['g'])
            return sorted(agg.values(), key=lambda a_: (-a_['g'], a_['n']))
        # 5. role profile over the last 20 games, by time played
        l20 = ms[-20:]; rt = {}
        for m in l20:
            r_ = hrole(m)
            if r_: rt[r_] = rt.get(r_, 0) + (m.get('dur') or 0)
        tot_t = sum(rt.values())
        roles = sorted([{'r': r_, 'min': round(v / 60, 1), 'pct': round(100.0 * v / tot_t) if tot_t else 0} for r_, v in rt.items()], key=lambda x: -x['min'])
        mine = {'n': len(ms), 'since': time.strftime('%Y-%m-%d', time.localtime(ms[0].get('t') or 0)), 'src': SRC_M,
                'recap': recap, 'mmr': _mmr, 'mmrNeed': _mmrNeed, 'rankGraph': graph, 'rankStart': next((m.get('rsb') for m in rsc if m.get('scope') == cur_rs), None), 'rankScope': hist['names'].get(cur_rs, cur_rs or ''),
                'streak': cs, 'rankedStreak': streak(rk), 'qpStreak': streak([m for m in ms if m.get('mode') == 'Quick Play']), 'tilt': tilt, 'streakModes': list(STREAK_MODES), 'streakN': len(sq),
                'maps': by('map'), 'mapModes': by('mm'), 'queues': by('mode'),
                'roles': roles, 'rolesN': len(l20)}
        _party = load_json(os.path.join(HERE, 'data', 'party.json'), {})   # 1.6.7: solo / duo / stack (Impact added below once scored)
        mine['party'] = party_split(hist['matches'], _party if isinstance(_party, dict) else {}, {})
        # 1.6.8: swap games and your hero fixes, for the MATCH rows (the app reads your fixes live; this adds the inferred swaps)
        mine['segs'] = {u: {'s': m['segs'], 'src': m.get('heroSrc')} for u, m in hist['matches'].items() if m.get('heroSrc') in ('confirmed', 'inferred', 'measured')}
except Exception as ex:
    print('skipped my_analysis:', ex); mine = None; sections['my_analysis'] = {'ok': False, 'at': '', 'why': str(ex)[:200], 'used': 'default'}
# ---------- ImpactEngine, match-stats mode (1.6.0): a 0-100 Impact Score per game with its top plus / minus drivers ----------
# Inputs per game: kills, deaths, assists (every saved game) and, where Timestream has read your own public match page
# (data/match-stats.json, update.py fetch_my_match_stats), final hits, damage, damage taken and healing. All per 10 minutes and
# compared with what players of the same role did: first the lobbies of your own read games (other players' per-role averages,
# numbers only), else starting values. Each stat adds weight x log2(yours / typical), capped; dealing lots of damage with few
# final hits (feeding ults, no kills secured) costs extra. Score = 50 + 50 * tanh(sum / 2.2): 50 = a typical player of that role
# in your games. No formula from the game exists: the score is checked against RivalsVision's replay impact and its scoreboard
# score on the games that have them ('check'). Replay-event mode is parked for good (user, 2026-12-16): no allowed source has an event list.
def season_wrapped(matches, scored, scope, name):
    """one season's story from saved games: totals, top heroes, best hero by Impact, streaks, best/worst map, Impact by week"""
    ms = sorted([(u, m) for u, m in matches.items() if m.get('scope') == scope and m.get('mode') in ('Quick Play', 'Competitive') and m.get('t')],
                key=lambda um: um[1]['t'])
    if len(ms) < 5: return None
    won = lambda m: bool(m.get('win'))
    lost = lambda m: m.get('out') == 'loss' or (m.get('out') == '' and not m.get('win'))
    pct = lambda w, g: round(100.0 * w / g, 1) if g else None
    avg = lambda xs: round(sum(xs) / len(xs)) if xs else None
    g = len(ms); w = sum(1 for _, m in ms if won(m)); l = sum(1 for _, m in ms if lost(m))
    out = {'season': name, 'from': ms[0][1]['t'], 'to': ms[-1][1]['t'], 'g': g, 'w': w, 'l': l, 'wr': pct(w, g),
           'h': round(sum((m.get('dur') or 0) for _, m in ms) / 3600.0, 1),
           'modes': {md: {'g': sum(1 for _, m in ms if m.get('mode') == md), 'w': sum(1 for _, m in ms if m.get('mode') == md and won(m))} for md in ('Quick Play', 'Competitive')},
           'mvp': sum(1 for _, m in ms if m.get('aw') in ('MVP', 'SVP'))}
    byh = {}
    for u, m in ms: byh.setdefault((m.get('hero') or '')[:4], []).append((u, m))
    heroes = []
    for hid, gs in byh.items():
        sc = [scored[u]['s'] for u, _ in gs if u in scored]
        heroes.append({'id': hid, 'g': len(gs), 'w': sum(1 for _, m in gs if won(m)), 'wr': pct(sum(1 for _, m in gs if won(m)), len(gs)),
                       'ie': avg(sc), 'ieN': len(sc), 'h': round(sum((m.get('dur') or 0) for _, m in gs) / 3600.0, 1),
                       'q': sum(1 for _, m in gs if m.get('mode') == 'Quick Play'), 'r': sum(1 for _, m in gs if m.get('mode') == 'Competitive')})   # 2.0.1: split, so STATS' counts add up
    out['heroes'] = sorted([e for e in heroes if e['id'] and e['g'] >= 3], key=lambda e: (-e['g'], -(e['ie'] or 0)))[:3]   # 3+ games to count as a top hero
    cand = [e for e in heroes if e['ieN'] >= 5 and e['ie'] is not None]
    out['best'] = max(cand, key=lambda e: e['ie']) if cand else None
    # streaks: wins in a row / losses in a row, in play order (a draw or unknown result ends both)
    bw = bl = cw = cl = 0; bw_end = bl_end = 0
    for _, m in ms:
        cw = cw + 1 if won(m) else 0; cl = cl + 1 if lost(m) else 0
        if cw > bw: bw, bw_end = cw, m['t']
        if cl > bl: bl, bl_end = cl, m['t']
    out['streak'] = {'w': bw, 'wAt': bw_end, 'l': bl, 'lAt': bl_end}
    bym = {}
    for _, m in ms:
        if m.get('map'): bym.setdefault(m['map'], []).append(m)
    maps = [{'n': k, 'g': len(v), 'wr': pct(sum(1 for m in v if won(m)), len(v))} for k, v in bym.items() if len(v) >= 3]
    out['mapBest'] = max(maps, key=lambda e: (e['wr'], e['g'])) if maps else None
    worst = min(maps, key=lambda e: (e['wr'], -e['g'])) if len(maps) >= 2 else None
    out['mapWorst'] = worst if worst and out['mapBest'] and worst['n'] != out['mapBest']['n'] else None
    # Impact Score by week (Monday start, local time), and the best game
    wk = {}
    for u, m in ms:
        if u not in scored: continue
        lt = time.localtime(m['t']); monday = time.mktime((lt.tm_year, lt.tm_mon, lt.tm_mday - lt.tm_wday, 0, 0, 0, 0, 0, -1))
        wk.setdefault(monday, []).append(scored[u]['s'])
    out['weeks'] = [{'wk': time.strftime('%b %d', time.localtime(k)).replace(' 0', ' '), 's': avg(v), 'g': len(v)} for k, v in sorted(wk.items())]
    best_g = max(((u, m) for u, m in ms if u in scored), key=lambda um: scored[um[0]]['s'], default=None)
    out['top'] = {'id': best_g[0], 's': scored[best_g[0]]['s'], 'h': (best_g[1].get('hero') or '')[:4], 'map': best_g[1].get('map', ''), 't': best_g[1]['t'], 'mode': best_g[1].get('mode', ''),
                  'k': best_g[1].get('k', 0), 'd': best_g[1].get('d', 0), 'a': best_g[1].get('a', 0), 'win': won(best_g[1])} if best_g else None
    return out

def _check_wrapped():
    base = 1796000000
    ms = {}
    seq = [True, True, True, False, False, True, True, True, True, False]
    for i, wn in enumerate(seq):
        ms['u%d' % i] = {'scope': 's', 'mode': 'Competitive' if i % 2 else 'Quick Play', 'hero': '1036001' if i < 6 else '1059001', 'win': wn,
                         'out': 'win' if wn else 'loss', 't': base + i * 86400, 'dur': 600, 'map': 'A' if i < 5 else 'B', 'k': i, 'd': 1, 'a': 2, 'aw': 'MVP' if i == 2 else ''}
    ms['other'] = dict(ms['u0'], scope='x')
    sc = {'u%d' % i: {'s': 40 + i * 5} for i in range(10)}
    r = season_wrapped(ms, sc, 's', 'Season T')
    assert r['g'] == 10 and r['w'] == 7 and r['l'] == 3 and r['wr'] == 70.0 and r['h'] == 1.7, r
    assert r['streak']['w'] == 4 and r['streak']['l'] == 2, r['streak']
    assert r['heroes'][0]['id'] == '1036' and r['heroes'][0]['g'] == 6 and r['best']['id'] == '1036', r['heroes']
    assert r['mapBest']['n'] == 'B' and r['mapWorst']['n'] == 'A', (r['mapBest'], r['mapWorst'])
    assert r['top']['s'] == 85 and r['mvp'] == 1 and sum(x['g'] for x in r['weeks']) == 10
    assert season_wrapped(ms, sc, 'nope', '') is None
_check_wrapped()

IE_STATS = ('k', 'd', 'a', 'fh', 'dmg', 'tk', 'heal')
IE_LABEL = {'k': 'Kills', 'd': 'Deaths', 'a': 'Assists', 'fh': 'Final hits', 'dmg': 'Damage', 'tk': 'Damage taken',
            'heal': 'Healing', 'feed': 'Damage without final hits'}
IE_PRIOR = {'Duelist': {'k': 15, 'd': 7.5, 'a': 3, 'fh': 7, 'dmg': 11000, 'tk': 7000, 'heal': 50},
            'Vanguard': {'k': 20, 'd': 6, 'a': 7, 'fh': 8, 'dmg': 13000, 'tk': 22000, 'heal': 1500},
            'Strategist': {'k': 15, 'd': 5.5, 'a': 25, 'fh': 3.5, 'dmg': 6000, 'tk': 8000, 'heal': 18000}}
IE_W = {'Duelist': {'fh': .9, 'k': .5, 'dmg': .5, 'a': .15, 'd': -.9},
        'Vanguard': {'tk': .6, 'k': .4, 'a': .3, 'dmg': .3, 'fh': .3, 'd': -.8},
        'Strategist': {'heal': .9, 'a': .5, 'k': .25, 'dmg': .2, 'd': -.8}}
IE_W_KDA = {'Duelist': {'k': .9, 'a': .2, 'd': -.9}, 'Vanguard': {'k': .6, 'a': .5, 'd': -.8}, 'Strategist': {'a': .8, 'k': .4, 'd': -.8}}
IE_PRIOR_N = 12   # starting values count as 12 lobby players


def ie_base(mstats, mode=None, modes=None):
    """Typical per-10-minute numbers per role: the other players in your read games, pulled toward the starting values.
    1.6.8: with mode (and modes = {match uid: mode}), lobbies of that mode count fully and the other mode's half: your ranked
    games are measured against your ranked lobbies (your rank), Quick Play against Quick Play."""
    out = {}
    for role, pr in IE_PRIOR.items():
        n = IE_PRIOR_N; acc = {k: v * IE_PRIOR_N for k, v in pr.items()}; real = 0
        for u, g in mstats.items():
            L = ((g or {}).get('lobby') or {}).get(role)
            if not L or not L.get('n'): continue
            wt = 1.0 if not mode or (modes or {}).get(u) == mode else 0.5
            n += L['n'] * wt; real += L['n'] * wt
            for k in IE_STATS: acc[k] += (L.get(k) or 0) * L['n'] * wt
        out[role] = {k: round(acc[k] / n, 2) for k in IE_STATS}
        out[role]['n'] = int(round(real))
    return out


# ---------- 1.6.8 Phase 4: sub-role benchmarks (subroles.json, hand-checked heroes only) + swap games weighted by share ----------
def load_subroles(path):
    return parse_subroles(load_json(path, {}), lambda h: (byid.get(h) or {}).get('role') if 'byid' in globals() else None)


def parse_subroles(raw, role_of):
    """{hero id: {role: (factor dict, 'Role/sub')}} for the heroes YOU checked. A draft value is a sub-role name, or (1.6.8, for
    Deadpool's one version per role) {role: sub-role}. Factors are clamped to 0.8-1.25; a bad entry is dropped."""
    if not isinstance(raw, dict): return {}
    fac = raw.get('factors') if isinstance(raw.get('factors'), dict) else {}
    draft = raw.get('draft') if isinstance(raw.get('draft'), dict) else {}
    out = {}
    for h in raw.get('checked') or []:
        h = str(h)[:4]; sub = draft.get(h); role = role_of(h)
        if not sub or not role: continue
        per = sub if isinstance(sub, dict) else {role: sub}
        for r, sb in per.items():
            f = fac.get('%s/%s' % (r, sb)) if isinstance(sb, str) else None
            if not isinstance(f, dict): continue
            out.setdefault(h, {})[r] = ({k: max(0.8, min(1.25, float(v))) for k, v in f.items() if k in IE_STATS and isinstance(v, (int, float))}, '%s/%s' % (r, sb))
    return out


def _check_subroles():   # 1.6.8: one sub-role per hero, Deadpool's per version, unknown names and unchecked heroes ignored
    raw = {'factors': {'Duelist/dive': {'d': 1.15, 'k': 3}, 'Vanguard/dive': {'tk': 0.85}, 'Strategist/flex': {'heal': 0.85}},
           'draft': {'1036': 'dive', '1057': {'Vanguard': 'dive', 'Duelist': 'dive', 'Strategist': 'flex'}, '1059': 'hitscan', '1014': 'weird'},
           'checked': ['1036', '1057', '1014', '9999']}
    p = parse_subroles(raw, lambda h: {'1036': 'Duelist', '1057': 'Duelist', '1059': 'Duelist', '1014': 'Duelist'}.get(h))
    assert set(p) == {'1036', '1057'} and p['1036']['Duelist'] == ({'d': 1.15, 'k': 1.25}, 'Duelist/dive'), p
    assert set(p['1057']) == {'Vanguard', 'Duelist', 'Strategist'} and p['1057']['Strategist'][1] == 'Strategist/flex', p
    mx = ie_mix([{'id': '1057', 'w': 1.0}], lambda h: 'Strategist', p)
    assert mx == [('Strategist', {'heal': 0.85}, 1.0, 'Strategist/flex')], mx


def ie_mix(segs, role_of, subroles):
    """[(role, sub-role factors, weight, 'Role/sub' or '')] for a game's hero segments; None when no segment has a role."""
    out = []
    for x in segs or []:
        r = role_of(x.get('id'))
        if r not in IE_W: continue
        f, key = ((subroles or {}).get(str(x.get('id'))[:4]) or {}).get(r, ({}, ''))
        out.append((r, f, float(x.get('w') or 0), key))
    tot = sum(w for _, _, w, _ in out)
    return [(r, f, w / tot, k) for r, f, w, k in out] if tot > 0 else None


def ie_score(m, line, role, base, mix=None):
    """One game: m = the saved match (k, d, a, dur), line = your own stat line from its match page or None.
    1.6.8: mix = ie_mix(...) blends the benchmark and the weights by each hero's share of the game and its checked sub-role.
    Returns {'s': 0-100, 'src': 'stats' | 'kda', 'drv': [{'k', 'p', 'x', 'b', 'r'}...] biggest first} or None."""
    import math
    dur = (line or {}).get('dur') or m.get('dur') or 0
    if mix: role = max(mix, key=lambda e: e[2])[0]
    if dur < 120 or role not in IE_W: return None
    mins10 = dur / 600.0
    src = ((line or {}).get('src') or 'stats') if line and line.get('me') else 'kda'
    me = line['me'] if src in ('stats', 'ocr') else {'k': m.get('k') or 0, 'd': m.get('d') or 0, 'a': m.get('a') or 0}
    x = {k: (me.get(k) or 0) / mins10 for k in IE_STATS if k in me}
    WT = IE_W if src in ('stats', 'ocr') else IE_W_KDA
    if mix:
        b = {k: round(sum(w * base[r][k] * f.get(k, 1.0) for r, f, w, _ in mix), 2) for k in IE_STATS}
        W = {}
        for r, f, w, _ in mix:
            for k, v in WT[r].items(): W[k] = W.get(k, 0) + w * v
    else:
        b = base[role]; W = WT[role]
    drv = []
    for k, w in W.items():
        if k not in x or not b.get(k): continue
        r = (x[k] + 0.15 * b[k]) / (1.15 * b[k])
        c = w * max(-1.5, min(1.5, math.log2(r)))
        drv.append({'k': k, 'c': c, 'x': round(x[k], 2), 'b': b[k], 'r': round(x[k] / b[k], 2)})
    if src == 'stats' and role in ('Duelist', 'Vanguard') and b.get('dmg') and b.get('fh') and x.get('dmg') and 'fh' in x:
        eff = (x['fh'] / x['dmg']) / (b['fh'] / b['dmg'])
        if x['dmg'] / b['dmg'] > 1.1 and eff < 0.65:
            drv.append({'k': 'feed', 'c': -min(0.8, 1.2 * (0.65 - eff)), 'x': round(x['fh'] / x['dmg'] * 10000, 2),
                        'b': round(b['fh'] / b['dmg'] * 10000, 2), 'r': round(eff, 2)})
    S = sum(d['c'] for d in drv)
    for d in drv: d['p'] = round(25 * d.pop('c'), 1)   # roughly score points each stat moved the game
    drv.sort(key=lambda d: -abs(d['p']))
    out = {'s': int(round(50 + 50 * math.tanh(S / 2.2))), 'src': src, 'drv': drv}
    if mix: out['bm'] = [{'r': r, 'sub': k.split('/', 1)[1] if k else '', 'w': round(w, 2)} for r, f, w, k in mix]
    return out


# 1.6.8 Phase 4: how much to trust one game's score: data completeness + sample size -> High / Medium / Low, with the reasons
def ie_conf(src, hero_src, notes, hero_games, base_n):
    pts = {'stats': 2, 'ocr': 1}.get(src, 0); why = []
    why.append({'stats': 'full stat line from your match page', 'ocr': 'your end-of-match screen (no final hits)'}.get(src, 'kills, deaths, assists only'))
    if hero_src == 'confirmed': pts += 1; why.append('hero confirmed by you')
    elif hero_src == 'inferred': pts -= 1; why.append('hero swap with an unknown split')
    if notes: pts += 1; why.append('your notes or moments on this game')
    if hero_games >= 5: pts += 1; why.append('%d scored games on this hero' % hero_games)
    else: why.append('only %d scored game%s on this hero' % (hero_games, '' if hero_games == 1 else 's'))
    if base_n >= 24: pts += 1
    else: why.append('few lobby players to compare with yet (%d)' % base_n)
    lvl = 'high' if pts >= 4 else 'medium' if pts >= 2 else 'low'
    if src == 'kda' and lvl == 'high': lvl = 'medium'   # never High on kills, deaths, assists alone
    return lvl, why


def _pearson(pairs):
    if len(pairs) < 4: return None
    xs, ys = [a for a, _ in pairs], [b for _, b in pairs]
    mx, my = sum(xs) / len(xs), sum(ys) / len(ys)
    sx = sum((a - mx) ** 2 for a in xs) ** .5; sy = sum((b - my) ** 2 for b in ys) ** .5
    return round(sum((a - mx) * (b - my) for a, b in pairs) / (sx * sy), 2) if sx and sy else None


def _check_ie():   # self-check on every build: a typical game is ~50, a great one higher, a feeding one lower, deaths hurt
    base = {r: dict(v, n=0) for r, v in IE_PRIOR.items()}
    typ = ie_score({'k': 15, 'd': 7.5, 'a': 3, 'dur': 600}, None, 'Duelist', base)
    great = ie_score({'k': 30, 'd': 3, 'a': 6, 'dur': 600}, None, 'Duelist', base)
    bad = ie_score({'k': 6, 'd': 14, 'a': 1, 'dur': 600}, None, 'Duelist', base)
    feed = ie_score({'dur': 600}, {'dur': 600, 'me': {'k': 15, 'd': 7.5, 'a': 3, 'fh': 2, 'dmg': 16000, 'tk': 7000, 'heal': 0}}, 'Duelist', base)
    clean = ie_score({'dur': 600}, {'dur': 600, 'me': {'k': 15, 'd': 7.5, 'a': 3, 'fh': 7, 'dmg': 16000, 'tk': 7000, 'heal': 0}}, 'Duelist', base)
    ok = (45 <= typ['s'] <= 55 and great['s'] > 75 and bad['s'] < 25 and feed['s'] < clean['s']
          and any(d['k'] == 'feed' for d in feed['drv']) and ie_score({'k': 1, 'd': 0, 'a': 0, 'dur': 60}, None, 'Duelist', base) is None)
    if not ok: raise SystemExit('ImpactEngine self-check failed: %r %r %r %r %r' % (typ, great, bad, feed, clean))
    # 1.6.8 Phase 4: a one-role mix with no sub-role scores exactly like before; deaths still count against you in a mix; a swap
    # game is measured against both roles; a dive sub-role (more deaths expected) is kinder to deaths; confidence levels; gates.
    one = [('Duelist', {}, 1.0, '')]
    assert ie_score({'k': 15, 'd': 7.5, 'a': 3, 'dur': 600}, None, 'Duelist', base, one)['s'] == typ['s']
    lo = ie_score({'k': 15, 'd': 12, 'a': 3, 'dur': 600}, None, 'Duelist', base, one)['s']; hi = ie_score({'k': 15, 'd': 4, 'a': 3, 'dur': 600}, None, 'Duelist', base, one)['s']
    assert hi > typ['s'] > lo, ('deaths polarity', hi, typ['s'], lo)
    sw = ie_score({'dur': 600}, {'dur': 600, 'me': {'k': 15, 'd': 6, 'a': 14, 'fh': 5, 'dmg': 8500, 'tk': 7500, 'heal': 9000}}, 'Duelist', base,
                  [('Duelist', {}, .5, ''), ('Strategist', {}, .5, '')])
    pure = ie_score({'dur': 600}, {'dur': 600, 'me': {'k': 15, 'd': 6, 'a': 14, 'fh': 5, 'dmg': 8500, 'tk': 7500, 'heal': 9000}}, 'Duelist', base)
    assert sw['s'] != pure['s'] and sw['bm'][1]['r'] == 'Strategist' and abs(sum(e['w'] for e in sw['bm']) - 1) < .01, (sw, pure)
    dv = ie_score({'k': 15, 'd': 9, 'a': 3, 'dur': 600}, None, 'Duelist', base, [('Duelist', {'d': 1.15}, 1.0, 'Duelist/dive')])['s']
    assert dv > ie_score({'k': 15, 'd': 9, 'a': 3, 'dur': 600}, None, 'Duelist', base)['s']
    assert ie_conf('stats', 'listed', False, 8, 40)[0] == 'high' and ie_conf('kda', 'confirmed', True, 9, 40)[0] == 'medium'
    assert ie_conf('kda', 'inferred', False, 1, 5)[0] == 'low' and ie_conf('ocr', 'listed', False, 6, 30)[0] == 'medium'
_check_ie()
_check_subroles()


IE_HABIT = {'Died a lot': 'Keep one escape for the way out, and stay where a healer can see you.', 'Bad trades': 'Take fights only when your tank is in or their escape is used.', 'Damage not converting': 'After each hit, switch to the lowest enemy in reach, not their tank.', 'Low healing': 'Stand where you can see your frontline, and heal before you shoot.', 'Not taking space': 'Walk forward with your shield up when your team is ready to follow.', 'Low damage': 'Take an angle near cover where you can see the enemy, not behind your tank.'}


def ie_pills(m, line, role, base):
    """Insight pills (1.6.0, roadmap 2): short green / red notes for one game, from per-10-minute efficiency ratios compared with
    the same role's typical (role-normalized). Each: {'t': short text, 'good': bool, 'd': detail}. Only clear differences count:
    a stat within about +-30% of typical makes no pill."""
    dur = (line or {}).get('dur') or m.get('dur') or 0
    if dur < 120 or role not in base: return []
    b = base[role]; t10 = dur / 600.0
    me = (line or {}).get('me') or {'k': m.get('k') or 0, 'd': m.get('d') or 0, 'a': m.get('a') or 0}
    x = {k: (me.get(k) or 0) / t10 for k in IE_STATS if k in me}
    f1 = lambda v: ('%.1f' % v).rstrip('0').rstrip('.')
    fk = lambda v: f1(v / 1000) + 'k' if v >= 1000 else str(int(round(v)))
    out = []

    def add(good, t, d, r, k=''):   # k: the Impact driver this pill covers (its ▲/▼ line is then left out)
        p_ = {'t': t, 'good': good, 'd': d, 'r': round(r, 2), 'k': k}
        if not good and t in IE_HABIT: p_['h'] = IE_HABIT[t]   # one habit to practise, in the red pill's tooltip (coaching session, 1.6.0)
        out.append(p_)
    # deaths per 10 minutes (every role)
    if b.get('d'):
        r = x['d'] / b['d']
        if r <= 0.7: add(True, 'Stayed alive', f"{f1(x['d'])} deaths per 10 min (typical {f1(b['d'])})", r, 'd')
        elif r >= 1.35: add(False, 'Died a lot', f"{f1(x['d'])} deaths per 10 min (typical {f1(b['d'])})", r, 'd')
    # what each death bought: eliminations (kills + assists) per death
    kpd, bkpd = (x['k'] + x['a']) / max(x['d'], 0.6), (b['k'] + b['a']) / max(b['d'], 0.6)
    if bkpd:
        r = kpd / bkpd
        if r >= 1.4: add(True, 'Traded well', f"{f1(kpd)} kills + assists per death (typical {f1(bkpd)})", r)
        elif r <= 0.65: add(False, 'Bad trades', f"{f1(kpd)} kills + assists per death (typical {f1(bkpd)})", r)
    if line and line.get('me'):
        # final hits per damage: damage that finished enemies (Duelist / Vanguard)
        if role in ('Duelist', 'Vanguard') and x.get('dmg', 0) > 0 and 'fh' in x and b.get('dmg') and b.get('fh'):   # 2.0.2: a screen / collector line may have no final hits
            e, be = x['fh'] / x['dmg'] * 10000, b['fh'] / b['dmg'] * 10000
            r = e / be
            if r >= 1.3: add(True, 'Finished fights', f"{f1(e)} final hits per 10k damage (typical {f1(be)})", r, 'fh')
            elif r <= 0.65 and x['dmg'] >= 0.8 * b['dmg']: add(False, 'Damage not converting', f"{f1(e)} final hits per 10k damage (typical {f1(be)}): damage spread out or feeding ults", r, 'fh')
        if role == 'Strategist' and b.get('heal') and 'heal' in x:   # 2.1: a number nobody read is not a 0
            r = x.get('heal', 0) / b['heal']
            if r >= 1.3: add(True, 'Big healing', f"{fk(x.get('heal', 0))} healing per 10 min (typical {fk(b['heal'])})", r, 'heal')
            elif r <= 0.7: add(False, 'Low healing', f"{fk(x.get('heal', 0))} healing per 10 min (typical {fk(b['heal'])})", r, 'heal')
            hpd, bhpd = x.get('heal', 0) / max(x['d'], 0.6), b['heal'] / max(b['d'], 0.6)
            r = hpd / bhpd
            if r >= 1.5: add(True, 'Healing per life', f"{fk(hpd)} healing per death (typical {fk(bhpd)})", r)
        if role == 'Vanguard' and b.get('tk') and 'tk' in x:
            r = x.get('tk', 0) / b['tk']
            if r >= 1.3: add(True, 'Soaked damage', f"{fk(x.get('tk', 0))} damage taken per 10 min (typical {fk(b['tk'])})", r, 'tk')
            elif r <= 0.7: add(False, 'Not taking space', f"{fk(x.get('tk', 0))} damage taken per 10 min (typical {fk(b['tk'])})", r, 'tk')
        if role in ('Duelist', 'Vanguard') and b.get('dmg') and 'dmg' in x:
            r = x.get('dmg', 0) / b['dmg']
            if r >= 1.35: add(True, 'High damage', f"{fk(x.get('dmg', 0))} damage per 10 min (typical {fk(b['dmg'])})", r, 'dmg')
            elif r <= 0.65: add(False, 'Low damage', f"{fk(x.get('dmg', 0))} damage per 10 min (typical {fk(b['dmg'])})", r, 'dmg')
    if m.get('aw') in ('MVP', 'SVP'): add(True, m['aw'], 'the game named you ' + m['aw'], 2.0)
    # strongest first, at most 3 good and 3 bad
    good = sorted([p for p in out if p['good']], key=lambda p: -max(p['r'], 1 / max(p['r'], 0.01)))[:3]   # 'Stayed alive' is strongest at a SMALL r (QC 1.6.0)
    bad = sorted([p for p in out if not p['good']], key=lambda p: (p['r'] if p['r'] < 1 else 1 / p['r']))[:3]
    return good + bad


def _check_pills():
    base = {r: dict(v, n=0) for r, v in IE_PRIOR.items()}
    g = ie_pills({'k': 30, 'd': 3, 'a': 6, 'dur': 600, 'aw': 'MVP'}, None, 'Duelist', base)
    b = ie_pills({'dur': 600}, {'dur': 600, 'me': {'k': 8, 'd': 14, 'a': 2, 'fh': 2, 'dmg': 12000, 'tk': 7000, 'heal': 0}}, 'Duelist', base)
    s = ie_pills({'dur': 600}, {'dur': 600, 'me': {'k': 15, 'd': 5.5, 'a': 25, 'fh': 3, 'dmg': 6000, 'tk': 8000, 'heal': 30000}}, 'Strategist', base)
    names = lambda ps: {p['t'] for p in ps}
    ok = ({'Stayed alive', 'Traded well', 'MVP'} <= names(g) and all(p['good'] for p in g)
          and {'Died a lot', 'Bad trades', 'Damage not converting'} <= names(b) and not any(p['good'] for p in b) and all(p.get('h') for p in b) and not any('h' in p for p in g)
          and 'Big healing' in names(s) and ie_pills({'dur': 60}, None, 'Duelist', base) == []
          and [p['t'] for p in g].index('Stayed alive') < [p['t'] for p in g].index('MVP'))   # deaths 0.4x typical (strength 2.5) beats MVP (2.0)
    if not ok: raise SystemExit('insight pills self-check failed: %r %r %r' % (g, b, s))
_check_pills()


# ---------- 1.6.2: local analytics from your own saved games only (history.json, match-stats.json, prof-readings.json) ----------
# These need no replay breakdown and no other site: they keep STATS, RANKED PLAN and Tilt Guard useful on their own.
# ---------- 1.6.5 ImpactEngine, two tiers ----------
# Tier 1 (always on): per-10-minute stats against your role, from the best line Timestream has for each game:
#   'stats' = your public match page (full line), 'ocr' = your own end-of-match screen read in MATCH (no final hits), 'kda' = the match list.
#   Deaths count against you (negative weight): fewer deaths per 10 minutes = a higher score.
# Tier 2 (opt-in): moments. Ones you type on a game (MATCH > LAST GAME > + MOMENT) and the moments RivalsVision's review of YOUR
#   game lists (passed on by your browser), each worth a few points on top of the Tier 1 score, capped. Nothing is read from the game.
IE_CONF = {'stats': 'high', 'ocr': 'medium', 'kda': 'low'}
MOMENT_W = {'pick': 3, 'ult_win': 3, 'fight_win': 2, 'save': 2, 'fight_loss': -1, 'ult_waste': -2, 'first_death': -3, 'note': 0,
            # 1.6.8 Phase 5: your own death causes (tagged on a moment or a timestamped replay note). 'first_death' = picked first.
            'dc_staggered': -2, 'dc_traded': 0, 'dc_ult': -1, 'dc_position': -2, 'dc_caught': -2, 'dc_cooldowns': -1}
DEATH_KINDS = ('first_death', 'dc_staggered', 'dc_traded', 'dc_ult', 'dc_position', 'dc_caught', 'dc_cooldowns')
DEATH_MIN = 3   # tagged games before the top cause gets a tip (same gate as a ledger verdict)
MOMENT_CAP = 12
_RV_BAD = re.compile(r"hit nobody|got nothing|wasted|walked into|caught|alone|overextend|dove|died|feed|out of position|no follow", re.I)
_RV_GOOD = re.compile(r"opening pick|first pick|team ?wipe|won the fight|saved|clutch|multi.?kill|turned the fight", re.I)


def ocr_lines(screen, matches, name):
    """Your own row of each saved end-of-match screen (data/screen-matches.json), matched to a saved game: read within 20 minutes of
    the game's end, same hero. {match uid: {'me': {k, d, a, dmg, heal, tk}, 'src': 'ocr'}}. Other players' rows are never kept here."""
    import datetime as _dt
    out = {}; nm = (name or '').strip().lower()
    if not nm: return out
    for e in (screen or {}).get('matches') or []:
        try: at = _dt.datetime.strptime(e.get('at') or '', '%Y-%m-%d %H:%M').timestamp()
        except Exception: continue
        me = next((p for p in e.get('players') or [] if (p.get('name') or '').strip().lower() == nm), None)
        if not me: continue
        best = None
        for u, m in matches.items():
            hs = {str(x.get('id'))[:4] for x in (m.get('segs') or []) if isinstance(x, dict)} | {str(m.get('hero') or '')[:4]}
            if u in out or str(me.get('hero') or '')[:4] not in hs: continue
            gap = abs(at - (m.get('t') or 0))
            if gap <= 20 * 60 and (best is None or gap < best[0]): best = (gap, u)
        if best:
            n_ = lambda k: float(me.get(k) or 0)
            out[best[1]] = {'src': 'ocr', 'me': {'k': n_('k'), 'd': n_('d'), 'a': n_('a'), 'dmg': n_('damage'), 'heal': n_('healing'), 'blk': n_('blocked')}}   # 2.1: blocked is not damage taken
    return out


def own_line(rv, ocr):
    """1.6.8 self-sustaining: your own end-of-match screen is the primary source for your own numbers. With both, RivalsVision's
    match page line is kept for what the screen doesn't show (final hits, accuracy, the lobby, duration) and your screen's
    K/D/A, damage, healing and damage blocked replace its numbers. With one, that one; with neither, None."""
    if not rv: return ocr or None
    if not ocr: return rv
    out = dict(rv); me = dict(rv.get('me') or {})
    for k in ('k', 'd', 'a', 'dmg', 'heal', 'blk'):
        v = (ocr.get('me') or {}).get(k)
        if isinstance(v, (int, float)) and (k in ('k', 'd', 'a') or v > 0): me[k] = v   # an unread (0) damage cell never wipes a real number
    out['me'] = me; out['own'] = 'screen'
    return out


def _check_own_line():
    rv = {'dur': 600, 'lobby': {'x': 1}, 'me': {'k': 10, 'd': 5, 'a': 3, 'dmg': 9000, 'heal': 0, 'tk': 100, 'fh': 4}}
    oc = {'src': 'ocr', 'me': {'k': 12, 'd': 4, 'a': 3, 'dmg': 0, 'heal': 0, 'blk': 900}}
    o = own_line(rv, oc)
    assert o['me'] == {'k': 12, 'd': 4, 'a': 3, 'dmg': 9000, 'heal': 0, 'tk': 100, 'blk': 900, 'fh': 4} and o['lobby'] == {'x': 1} and o['own'] == 'screen', o
    assert rv['me']['k'] == 10, 'the RivalsVision line was changed in place'
    assert own_line(rv, None) is rv and own_line(None, oc) is oc and own_line(None, None) is None
_check_own_line()
def _check_pills_no_fh():
    # 2.0.2: a screen read / collector line with damage but no final hits must not break the pills (it did: KeyError 'fh')
    b = {'Duelist': dict(IE_PRIOR['Duelist'], n=30)}
    ie_pills({'dur': 600, 'k': 5, 'd': 2, 'a': 1}, {'src': 'ocr', 'me': {'k': 5, 'd': 2, 'a': 1, 'dmg': 30000, 'heal': 0}}, 'Duelist', b)
_check_pills_no_fh()
def _check_pills_unread():
    # 2.1: a line without damage, healing or damage taken (a screen doesn't show the last) says nothing about them
    for role in ('Vanguard', 'Strategist', 'Duelist'):
        b = {role: dict(IE_PRIOR[role], n=30)}
        t = [p['t'] for p in ie_pills({'dur': 600, 'k': 15, 'd': 6, 'a': 8}, {'src': 'ocr', 'me': {'k': 15, 'd': 6, 'a': 8}}, role, b)]
        assert not set(t) & {'Not taking space', 'Low healing', 'Low damage', 'Soaked damage'}, (role, t)
_check_pills_unread()


def moment_adjust(mine_, rv, marks=None):
    """Tier 2: mine_ = moments you typed on one game [{at, k, n}], rv = RivalsVision's review moments of that game [{t, title}],
    marks = your timestamped replay notes [{at, n, dc}] (1.6.8: a note tagged with a death cause counts like a moment).
    1.6.8 Phase 5: your own moments replace RivalsVision's: when you logged any, RivalsVision's are listed but not counted.
    Returns {'d': points added (capped), 'n': count, 'list': [{at, k, n, p, src}]} or None when the game has none."""
    lst = []
    for x in mine_ or []:
        k = x.get('k') if x.get('k') in MOMENT_W else 'note'
        lst.append({'at': x.get('at') or '', 'k': k, 'n': (x.get('n') or '')[:200], 'p': MOMENT_W[k], 'src': 'you'})
    for x in marks or []:
        if isinstance(x, dict) and x.get('dc') in DEATH_KINDS:
            lst.append({'at': x.get('at') or '', 'k': x['dc'], 'n': (x.get('n') or '')[:200], 'p': MOMENT_W[x['dc']], 'src': 'note'})
    own = bool(lst)
    for x in rv or []:
        t = x.get('title') or ''
        p = -2 if _RV_BAD.search(t) else 2 if _RV_GOOD.search(t) else 0
        sec = x.get('t'); at = '%d:%02d' % (int(sec) // 60, int(sec) % 60) if isinstance(sec, (int, float)) else ''
        lst.append({'at': at, 'k': 'rv', 'n': t[:200], 'p': 0 if own else p, 'src': 'rv', 'off': own})
    if not lst: return None
    d = max(-MOMENT_CAP, min(MOMENT_CAP, sum(x['p'] for x in lst)))
    return {'d': d, 'n': len(lst), 'list': lst}


def death_causes(moments, saved, matches):
    """1.6.8 Phase 5: how YOU die, from your own tags only (moments.json + death causes on your replay notes), Quick Play and
    Competitive games. {'g': tagged games, 'n': tagged deaths, 'causes': [{'k', 'c', 'pct'}] most first, 'min', 'top' once g >= min}."""
    cnt, games = {}, set()
    for u, m in (matches or {}).items():
        if (m or {}).get('mode') not in STREAK_MODES: continue
        ks = [x.get('k') for x in ((moments or {}).get(u) or []) if isinstance(x, dict) and x.get('k') in DEATH_KINDS]
        ks += [x.get('dc') for x in (((saved or {}).get(u) or {}).get('marks') or []) if isinstance(x, dict) and x.get('dc') in DEATH_KINDS]
        if ks: games.add(u)
        for k in ks: cnt[k] = cnt.get(k, 0) + 1
    n = sum(cnt.values())
    causes = sorted(({'k': k, 'c': c, 'pct': round(100 * c / n)} for k, c in cnt.items()), key=lambda e: (-e['c'], e['k']))
    return {'g': len(games), 'n': n, 'causes': causes, 'min': DEATH_MIN, 'top': causes[0]['k'] if causes and len(games) >= DEATH_MIN else ''}


def _check_deaths():
    ms = {'a': {'mode': 'Quick Play'}, 'b': {'mode': 'Competitive'}, 'c': {'mode': 'Competitive'}, 'x': {'mode': 'Practice'}}
    mo = {'a': [{'k': 'dc_staggered'}, {'k': 'pick'}], 'x': [{'k': 'dc_traded'}]}
    sv = {'b': {'marks': [{'at': '1:00', 'dc': 'dc_staggered'}, {'at': '2:00', 'dc': 'bogus'}]}, 'c': {'marks': [{'at': '3:00', 'dc': 'first_death'}]}}
    r = death_causes(mo, sv, ms)
    assert r['g'] == 3 and r['n'] == 3 and r['causes'][0] == {'k': 'dc_staggered', 'c': 2, 'pct': 67} and r['top'] == 'dc_staggered', r
    assert death_causes(mo, {}, ms)['top'] == '' and death_causes(None, None, None)['g'] == 0
_check_deaths()


def _check_ie_tiers():   # self-check on every build
    ms_ = {'a': {'t': 1000000, 'hero': '1059001'}, 'b': {'t': 1000000 + 3600, 'hero': '1059001'}}
    import datetime as _dt
    at = _dt.datetime.fromtimestamp(1000000 + 300).strftime('%Y-%m-%d %H:%M')
    sc = {'matches': [{'at': at, 'players': [{'name': 'Rival', 'hero': '1059', 'k': 10, 'd': 2, 'a': 3, 'damage': 9000, 'healing': 0, 'blocked': 4000},
                                             {'name': 'Someone', 'hero': '1011', 'k': 1, 'd': 9, 'a': 0}]}]}
    o = ocr_lines(sc, ms_, 'rival')
    assert list(o) == ['a'] and o['a']['me']['k'] == 10 and o['a']['me']['blk'] == 4000 and 'tk' not in o['a']['me'] and o['a']['src'] == 'ocr', o
    assert ocr_lines(sc, ms_, '') == {} and ocr_lines(sc, ms_, 'nobody') == {}
    a = moment_adjust([{'at': '1:10', 'k': 'pick'}, {'at': '3:00', 'k': 'first_death'}, {'k': 'bogus', 'n': 'x'}], [{'t': 554.5, 'title': 'Walked into a locked lane'}])
    assert a['d'] == 0 and a['n'] == 4 and a['list'][2]['k'] == 'note' and a['list'][3]['at'] == '9:14' and a['list'][3]['off'], a   # yours replace RV's
    assert moment_adjust(None, [{'t': 554.5, 'title': 'Walked into a locked lane'}])['d'] == -2   # RV's only count when you logged none
    b_ = moment_adjust(None, [{'title': 'Won the fight'}], [{'at': '2:10', 'n': 'x', 'dc': 'dc_staggered'}, {'at': '3:00', 'n': 'plain note'}])
    assert b_['d'] == -2 and b_['n'] == 2 and b_['list'][0]['src'] == 'note', b_
    assert moment_adjust([{'k': 'pick'}] * 9, None)['d'] == MOMENT_CAP and moment_adjust(None, None) is None
    # deaths count against you: the same game with more deaths scores lower
    base = {'Duelist': {'k': 15, 'd': 7.5, 'a': 3, 'fh': 7, 'dmg': 11000, 'tk': 7000, 'heal': 50}}
    g1 = ie_score({'dur': 600, 'k': 15, 'd': 3, 'a': 3}, None, 'Duelist', base)['s']
    g2 = ie_score({'dur': 600, 'k': 15, 'd': 12, 'a': 3}, None, 'Duelist', base)['s']
    assert g1 > 50 > g2, (g1, g2)
    oc = ie_score({'dur': 600}, {'src': 'ocr', 'me': {'k': 15, 'd': 7.5, 'a': 3, 'dmg': 11000, 'tk': 7000, 'heal': 50}}, 'Duelist', base)
    assert oc['src'] == 'ocr' and 45 <= oc['s'] <= 55, oc


# ---------- 1.6.5 local 7-area grader + personal ledger ----------
# The same seven areas RivalsVision rates, graded by Timestream from YOUR saved games only: each game's per-10-minute line
# against a blended baseline = 60% the same role in your own lobbies (players at your rank) + 40% your own rolling median on
# that role (last 30 games). Deaths and (except Vanguards) damage taken count against you. The grade is your last 10 games.
GRADE_AREAS = [('aim', 'Aim'), ('target', 'Target priority'), ('fights', 'Fight contribution'), ('ults', 'Ultimates'),
               ('utility', 'Abilities and utility'), ('pos', 'Positioning'), ('surv', 'Survival')]
GRADE_MIN = 5          # games with a full stat line before an area is graded
LEDGER_MIN = 3         # games before a ledger row gets a verdict
assert LEDGER_MIN == 3, 'the user\'s gate: 3 games for a verdict'   # 1.6.8 Phase 4 keeps the sample gates


def _area_val(area, role, me, mins10):
    """Your value for one area in one game, and whether lower is better. None when the game has no number for it."""
    p10 = lambda k: (me.get(k) or 0) / mins10 if k in me else None
    if area == 'aim': return (me.get('acc'), False) if isinstance(me.get('acc'), (int, float)) and me.get('acc') > 0 else None
    if area == 'target': return (p10('fh'), False) if 'fh' in me else None
    if area == 'fights': return ((me.get('k') or 0) / mins10 + (me.get('a') or 0) / mins10, False)
    if area == 'utility':
        k = {'Strategist': 'heal', 'Vanguard': 'tk'}.get(role, 'dmg')
        return (p10(k), False) if k in me else None
    if area == 'pos':
        if 'tk' not in me: return None
        if role == 'Vanguard': return ((me.get('tk') or 0) / max(1.0, me.get('d') or 0), False)   # damage soaked per death
        return (p10('tk'), True)
    if area == 'surv': return (p10('d'), True)
    return None


def _peer_val(area, role, L):
    if not L: return None
    if area == 'aim': return L.get('acc') or None
    if area == 'target': return L.get('fh') or None
    if area == 'fights': return (L.get('k') or 0) + (L.get('a') or 0) or None
    if area == 'utility': return L.get({'Strategist': 'heal', 'Vanguard': 'tk'}.get(role, 'dmg')) or None
    if area == 'pos': return (L.get('tk') or 0) / max(0.5, L.get('d') or 0) if role == 'Vanguard' else L.get('tk') or None
    if area == 'surv': return L.get('d') or None
    return None


def _rv_num(v):
    try: return float(str(v).replace('\u2212', '-').replace('+', ''))
    except Exception: return None


def local_grades(games, base, rv_areas=None, ults=None):
    """games: newest first, [{'role', 'dur', 'me': {...}, 'lobby': {role: per-10 line}}]. Returns per area
    {'k', 'l', 'score' 0-100 or None, 'grade', 'n', 'src', 'rv', 'agree'}."""
    import math
    def _median(xs):   # no statistics module: the public build ships a trimmed Python
        xs = sorted(xs); n = len(xs)
        return None if n == 0 else xs[n // 2] if n % 2 else (xs[n // 2 - 1] + xs[n // 2]) / 2.0
    out = []
    rvmap = {(_x.get('l') or '').lower(): _rv_num(_x.get('v')) for _x in (rv_areas or []) if isinstance(_x, dict)}
    for key, label in GRADE_AREAS:
        rv = rvmap.get(label.lower())
        row = {'k': key, 'l': label, 'score': None, 'grade': '', 'n': 0, 'src': 'local', 'rv': rv, 'agree': None}
        if key == 'ults':   # no allowed local source records ult use: RivalsVision's own review is the only number
            u = ults or {}
            if u.get('used'):
                row.update(score=int(round(100 * (1 - (u.get('nothing') or 0) / u['used']))), n=u['used'], src='rv')
            out.append(row); continue
        vals = []   # (value, lower_better, role, peer)
        for g in games:
            mins10 = (g.get('dur') or 0) / 600.0
            if mins10 < 0.2: continue
            av = _area_val(key, g['role'], g['me'], mins10)
            if not av or av[0] is None: continue
            peer = _peer_val(key, g['role'], (g.get('lobby') or {}).get(g['role'])) or _peer_val(key, g['role'], base.get(g['role']))
            if not peer: continue
            vals.append((av[0], av[1], g['role'], peer))
        row['n'] = len(vals)
        if len(vals) >= GRADE_MIN:
            own = {}
            for r in set(v[2] for v in vals):
                xs = [v[0] for v in vals if v[2] == r][:30]
                own[r] = _median(xs) if xs else None
            lg = []
            for v, lower, r, peer in vals[:10]:
                bl = 0.6 * peer + 0.4 * (own.get(r) or peer)
                if bl <= 0: continue
                ratio = (v + 0.1 * bl) / (1.1 * bl)
                z = math.log2(max(0.05, ratio)); lg.append(-z if lower else z)
            if lg:
                sc = int(round(50 + 50 * math.tanh(1.3 * sum(lg) / len(lg))))
                row['score'] = sc
        if row['score'] is not None:
            sc = row['score']
            row['grade'] = 'A' if sc >= 75 else 'B' if sc >= 60 else 'C' if sc >= 45 else 'D' if sc >= 30 else 'F'
            if rv is not None: row['agree'] = (abs(rv) < 0.3 and 40 <= sc <= 60) or (rv >= 0.3 and sc >= 50) or (rv <= -0.3 and sc <= 50)
        out.append(row)
    return out


def ledger(matches, scored, screen=None, name=''):
    """Your own results: per hero, per map, hero on map, and (from YOUR saved end-of-match screens only) per enemy hero faced.
    Rows under LEDGER_MIN games keep their numbers but no verdict."""
    def bump(d, key, win, ie, sh=1.0):
        e = d.setdefault(key, {'g': 0, 'w': 0, 'ie': []}); e['g'] += sh; e['w'] += sh if win else 0
        if ie is not None and sh >= 0.5: e['ie'].append(ie)
    H, M, HM, E = {}, {}, {}, {}
    for u, m in matches.items():
        if m.get('mode') not in STREAK_MODES: continue
        h = (m.get('hero') or '')[:4]; mp = m.get('map') or ''; ie = (scored.get(u) or {}).get('s'); win = bool(m.get('win'))
        segs = [x for x in (m.get('segs') or []) if isinstance(x, dict) and x.get('id')] or ([{'id': h, 'w': 1.0}] if h else [])
        for x in segs: bump(H, x['id'], win, ie, x['w'])   # 1.6.8: a swap game counts for each hero by its share
        if mp: bump(M, mp, win, ie)
        for x in segs:
            if mp: bump(HM, x['id'] + '|' + mp, win, ie, x['w'])
    nm = (name or '').strip().lower()
    for e in (screen or {}).get('matches') or []:
        ps = e.get('players') or []
        me = next((p for p in ps if nm and (p.get('name') or '').strip().lower() == nm), None)
        res = e.get('result') or ''
        if not me or res not in ('Victory', 'Defeat'): continue
        for p in ps:
            if p.get('team') != me.get('team') and (p.get('hero') or ''):
                bump(E, str(p['hero'])[:4], res == 'Victory', None)   # the enemy hero only: no names kept
    def rows(d, kind):
        out = []
        for k, e in d.items():
            wr = round(100 * e['w'] / e['g']); ie = round(sum(e['ie']) / len(e['ie'])) if e['ie'] else None
            v = '' if e['g'] < LEDGER_MIN else 'strong' if wr >= 60 or (ie or 0) >= 62 else 'weak' if wr <= 40 or (ie is not None and ie <= 40) else 'even'
            _n = lambda x: int(x) if float(x).is_integer() else round(x, 1)   # 1.6.8: swap shares make part-games
            r = {'g': _n(e['g']), 'w': _n(e['w']), 'wr': wr, 'ie': ie, 'v': v}
            if kind == 'hm': r['h'], r['m'] = k.split('|', 1)
            elif kind == 'map': r['m'] = k
            else: r['h'] = k
            out.append(r)
        return sorted(out, key=lambda r: (-r['g'], r.get('h', ''), r.get('m', '')))
    return {'min': LEDGER_MIN, 'heroes': rows(H, 'hero'), 'maps': rows(M, 'map'), 'heroMaps': rows(HM, 'hm'), 'enemies': rows(E, 'enemy'), 'enemySrc': 'screens'}


def _check_grades_ledger():
    base = {'Duelist': {'k': 15, 'd': 8, 'a': 3, 'fh': 8, 'dmg': 12000, 'tk': 8000, 'heal': 50, 'acc': 0.3}}
    good = {'role': 'Duelist', 'dur': 600, 'me': {'k': 22, 'd': 4, 'a': 4, 'fh': 12, 'dmg': 16000, 'tk': 6000, 'heal': 0, 'acc': 0.4}, 'lobby': {'Duelist': base['Duelist']}}
    bad = {'role': 'Duelist', 'dur': 600, 'me': {'k': 8, 'd': 14, 'a': 1, 'fh': 4, 'dmg': 7000, 'tk': 12000, 'heal': 0, 'acc': 0.2}, 'lobby': {'Duelist': base['Duelist']}}
    g1 = {r['k']: r for r in local_grades([good] * 6, base, [{'l': 'Survival', 'v': '+1.6'}], {'used': 10, 'nothing': 2})}
    g2 = {r['k']: r for r in local_grades([bad] * 6, base)}
    assert g1['surv']['score'] > 50 > g2['surv']['score'], (g1['surv'], g2['surv'])      # fewer deaths = better (inverted)
    assert g1['pos']['score'] > 50 > g2['pos']['score'] and g1['aim']['grade'] in 'AB' and g2['aim']['grade'] in 'DF'
    assert g1['surv']['agree'] is True and g1['ults']['score'] == 80 and g1['ults']['src'] == 'rv'
    assert local_grades([good] * 4, base)[0]['score'] is None                                # under GRADE_MIN games: no grade
    ms = {'a': {'mode': 'Competitive', 'hero': '1059001', 'map': 'Krakoa', 'win': True}, 'b': {'mode': 'Competitive', 'hero': '1059001', 'map': 'Krakoa', 'win': False},
          'c': {'mode': 'Quick Play', 'hero': '1059001', 'map': 'Midtown', 'win': True}, 'd': {'mode': 'Custom', 'hero': '1011001', 'map': 'X', 'win': True}}
    L = ledger(ms, {'a': {'s': 70}}, {'matches': [{'result': 'Victory', 'players': [{'name': 'Me', 'team': 0, 'hero': '1059'}, {'name': 'X', 'team': 1, 'hero': '1011'}]}]}, 'me')
    assert L['heroes'][0] == {'g': 3, 'w': 2, 'wr': 67, 'ie': 70, 'v': 'strong', 'h': '1059'}, L['heroes']
    assert L['maps'][0]['m'] == 'Krakoa' and L['maps'][0]['v'] == '' and L['enemies'] == [{'g': 1, 'w': 1, 'wr': 100, 'ie': None, 'v': '', 'h': '1011'}]


def ie_trend(seq):
    """seq = Impact Scores newest first. The last 10 against the (up to 20) before them; None with too few games."""
    now, before = seq[:10], seq[10:30]
    if len(now) < 5 or len(before) < 5: return None
    a, b = round(sum(now) / len(now)), round(sum(before) / len(before))
    return {'now': a, 'before': b, 'd': a - b, 'dir': 'up' if a - b >= 5 else 'down' if a - b <= -5 else 'flat', 'n': len(now), 'pn': len(before)}


def role_form(games, base, min_games=3):
    """games = [(match, role, score)] newest first. Per role: your kills, deaths, assists per 10 minutes against the role's
    typical (base, from your own lobbies) and your average Impact Score. Most-played role first."""
    acc = {}
    for m, role, sc in games:
        if role not in base or (m.get('dur') or 0) < 120: continue
        a = acc.setdefault(role, {'g': 0, 'sec': 0.0, 'k': 0, 'd': 0, 'a': 0, 's': []})
        a['g'] += 1; a['sec'] += m['dur']; a['s'].append(sc)
        for k in ('k', 'd', 'a'): a[k] += m.get(k) or 0
    out = []
    for role, a in acc.items():
        if a['g'] < min_games: continue
        t10 = a['sec'] / 600.0
        you = {k: round(a[k] / t10, 1) for k in ('k', 'd', 'a')}
        typ = {k: base[role].get(k) for k in ('k', 'd', 'a')}
        out.append({'r': role, 'g': a['g'], 'min': round(a['sec'] / 60), 'you': you, 'typ': typ,
                    'ratio': {k: round(you[k] / typ[k], 2) if typ[k] else None for k in you}, 'ie': round(sum(a['s']) / len(a['s']))})
    return sorted(out, key=lambda e: -e['g'])


def session_fatigue(lst, score_of, gap=45 * 60, late_from=4):
    """lst = Quick Play + Competitive games, oldest first. Splits them into sessions (under 45 minutes between one game's end and
    the next game's start) and compares games 1-3 of a session with game 4 onwards: win rate and Impact Score."""
    early, late, idx, prev_end = [], [], 0, None
    for m in lst:
        t = m.get('t') or 0; start = t - (m.get('dur') or 0)
        idx = idx + 1 if prev_end is not None and start - prev_end <= gap else 1
        prev_end = t
        (late if idx >= late_from else early).append(m)
    wr = lambda xs: round(100.0 * sum(1 for m in xs if m.get('win')) / len(xs)) if xs else None
    av = lambda xs: (lambda v: round(sum(v) / len(v)) if v else None)([x for x in (score_of(m) for m in xs) if x is not None])
    return {'early': wr(early), 'earlyN': len(early), 'late': wr(late), 'lateN': len(late), 'ieEarly': av(early), 'ieLate': av(late),
            'from': late_from, 'nowIdx': idx,
            'tired': bool(len(late) >= 5 and len(early) >= 5 and wr(late) is not None and wr(late) <= wr(early) - 8)}


def after_result(lst):
    """Win rate in the game right after a win and right after a loss (Quick Play + Competitive, oldest first)."""
    aw, al = [], []
    for p_, m in zip(lst, lst[1:]):
        (aw if p_.get('win') else al).append(bool(m.get('win')))
    wr = lambda xs: round(100.0 * sum(xs) / len(xs)) if xs else None
    return {'afterWin': wr(aw), 'afterWinN': len(aw), 'afterLoss': wr(al), 'afterLossN': len(al)}


def hero_pace(matches, now, days=14):
    """{hero id (4 digits): {'min': minutes played in the last `days` days, 'days': days with a game, 'perDay': minutes a day}}"""
    out = {}
    for m in matches:
        t = m.get('t') or 0
        if m.get('mode') not in STREAK_MODES or t < now - days * 86400 or t > now + 3600: continue
        h = (m.get('hero') or '')[:4]
        if not h: continue
        e = out.setdefault(h, {'sec': 0, 'd': set()})
        e['sec'] += m.get('dur') or 0; e['d'].add(time.strftime('%Y-%m-%d', time.localtime(t)))
    return {h: {'min': round(e['sec'] / 60), 'days': len(e['d']), 'perDay': round(e['sec'] / 60 / days, 1), 'span': days} for h, e in out.items() if e['sec'] >= 300}


def _check_local_analytics():   # self-check on every build
    assert ie_trend([60] * 10 + [50] * 20)['dir'] == 'up' and ie_trend([50] * 4) is None and ie_trend([40] * 10 + [50] * 10)['d'] == -10
    base = {'Duelist': {'k': 15, 'd': 7.5, 'a': 3}}
    f = role_form([({'dur': 600, 'k': 3, 'd': 1, 'a': 0}, 'Duelist', 70)] * 3 + [({'dur': 600}, 'Nobody', 1)], base)
    assert len(f) == 1 and f[0]['you'] == {'k': 3.0, 'd': 1.0, 'a': 0.0} and f[0]['ratio']['k'] == 0.2 and f[0]['ie'] == 70, f
    # two sessions of 6 games (3 h apart): games 1-3 all won, games 4-6 all lost -> tired
    g = []
    for s0 in (0, 3 * 3600 + 6 * 900):
        for i in range(6): g.append({'t': s0 + (i + 1) * 900, 'dur': 800, 'win': i < 3})
    sf = session_fatigue(g, lambda m: 60 if m['win'] else 40)
    assert sf['earlyN'] == 6 and sf['lateN'] == 6 and sf['early'] == 100 and sf['late'] == 0 and sf['tired'] and sf['ieLate'] == 40 and sf['nowIdx'] == 6, sf
    ar = after_result([{'win': True}, {'win': True}, {'win': False}, {'win': False}, {'win': True}])
    assert ar == {'afterWin': 50, 'afterWinN': 2, 'afterLoss': 50, 'afterLossN': 2}, ar
    hp = hero_pace([{'t': 1000000, 'dur': 1200, 'hero': '1036001', 'mode': 'Competitive'}, {'t': 1000000 - 20 * 86400, 'dur': 1200, 'hero': '1036001', 'mode': 'Competitive'},
                    {'t': 1000000, 'dur': 1200, 'hero': '1036001', 'mode': 'Doom Match'}], 1000000 + 60)
    assert hp == {'1036': {'min': 20, 'days': 1, 'perDay': 1.4, 'span': 14}}, hp
_check_local_analytics()

try:   # 1.6.2: the Impact Score, targets and Tilt Guard numbers drop on their own if a saved game is malformed
    if player is not None and hist['matches']:
        try:
            _ms = json.load(open(os.path.join(HERE, 'data', 'match-stats.json'), encoding='utf-8'))
            if not isinstance(_ms, dict): _ms = {}
        except Exception:
            _ms = {}
        _ms = {u: g for u, g in _ms.items() if isinstance(g, dict) and g.get('me')}
        _base = ie_base(_ms)
        _modes = {u: (hist['matches'].get(u) or {}).get('mode') for u in _ms}
        _bases = {md: ie_base(_ms, md, _modes) for md in STREAK_MODES}   # 1.6.8: ranked vs ranked lobbies, QP vs QP
        _subr = load_subroles(os.path.join(HERE, 'subroles.json'))
        _role_of = lambda h: VARIANT_ROLE.get(h) if str(h)[:4] == '1057' and h in VARIANT_ROLE else (byid.get(str(h)[:4]) or {}).get('role')
        try: _rsaved = (load_json(os.path.join(HERE, 'data', 'replays.json'), {}) or {}).get('saved') or {}
        except Exception: _rsaved = {}
        _check_ie_tiers()
        # 1.6.5 Tier 1: your end-of-match screens fill in games with no match page read
        try: _ocr = ocr_lines(load_json(os.path.join(HERE, 'data', 'screen-matches.json'), {}), hist['matches'], player.get('name') or CFG.get('player_name') or '')
        except Exception as ex: print('  screen reads skipped:', ex); _ocr = {}
        # 2.0.2: the collector's stat line fills games no screen read covers (the screen you confirmed still wins)
        try:
            for _u, _l in inbox_lines(load_json(os.path.join(HERE, 'data', 'inbox-matches.json'), {}), hist['matches']).items(): _ocr.setdefault(_u, _l)
        except Exception as ex: print('  inbox lines skipped:', ex)
        # 1.6.5 Tier 2: moments you typed (data/moments.json) and RivalsVision's review moments of your own games
        _mom = load_json(os.path.join(HERE, 'data', 'moments.json'), {})
        if not isinstance(_mom, dict): _mom = {}
        _rvm = {}
        for x in (((an or {}).get('summary') or an or {}).get('moments') or []):
            if isinstance(x, dict) and x.get('match_uid'): _rvm.setdefault(x['match_uid'], []).append(x)
        _scored = {}
        for u, m in hist['matches'].items():
            if m.get('mode') not in STREAK_MODES: continue
            h_ = byid.get((m.get('hero') or '')[:4])
            role_ = VARIANT_ROLE.get(m.get('hero') or '') if (m.get('hero') or '')[:4] == '1057' else (m.get('role') or (h_['role'] if h_ else ''))
            line_ = own_line(_ms.get(u), _ocr.get(u))   # 1.6.8: your own screen first, RivalsVision's page fills the rest
            _b = _bases.get(m.get('mode')) or _base
            _segs = m.get('segs') or ([{'id': (m.get('hero') or '')[:4], 'w': 1.0}] if m.get('hero') else [])
            _mx = ie_mix(_segs, lambda h, _r=role_: _r if str(h)[:4] == '1057' else _role_of(h), _subr)   # Deadpool: the version played
            if _mx and len(_mx) == 1 and not _mx[0][3] and _mx[0][0] == role_: _mx = None   # one hero, no checked sub-role: as before
            sc_ = ie_score(m, line_, role_, _b, _mx)
            if sc_: sc_['pills'] = ie_pills(m, line_, role_, _b)
            if sc_:
                sc_['segs'] = _segs
                _rs = _rsaved.get(u) if isinstance(_rsaved.get(u), dict) else {}
                _notes = bool(_rs.get('marks') or _rs.get('note') or (isinstance(_mom.get(u), list) and _mom.get(u)))
                _hg = sum(1 for v in hist['matches'].values() if v.get('mode') in STREAK_MODES and (v.get('hero') or '')[:4] == (m.get('hero') or '')[:4])
                sc_['conf'], sc_['confWhy'] = ie_conf(sc_['src'], m.get('heroSrc') or 'listed', _notes, _hg, (_b.get(sc_.get('bm', [{}])[0].get('r') if sc_.get('bm') else role_) or {}).get('n') or 0)
                sc_['bmMode'] = m.get('mode') if m.get('mode') in _bases else ''
                ma_ = moment_adjust(_mom.get(u) if isinstance(_mom.get(u), list) else None, _rvm.get(u),
                                    (_rsaved.get(u) or {}).get('marks') if isinstance(_rsaved.get(u), dict) else None)
                if ma_: sc_['mom'] = ma_; sc_['sm'] = max(0, min(100, sc_['s'] + ma_['d']))
            if sc_: sc_['r'] = role_; sc_['t'] = m.get('t') or 0; sc_['h'] = (m.get('hero') or '')[:4]; sc_['win'] = bool(m.get('win')); sc_['mode'] = m.get('mode'); _scored[u] = sc_
        _last = sorted(_scored.items(), key=lambda kv: -kv[1]['t'])[:30]
        _avg = lambda xs: round(sum(xs) / len(xs)) if xs else None
        if _last:
            _byh = {}
            for u, g in _last:
                for x_ in g.get('segs') or [{'id': g['h'], 'w': 1.0}]: _byh.setdefault(str(x_.get('id'))[:4], []).append((g['s'], float(x_.get('w') or 0)))   # 1.6.8: by share
            _rv = [(g['s'], hist['impact'][u]['v']) for u, g in _scored.items() if u in hist.get('impact', {})]
            _pf = [(g['s'], _ms[u]['me']['perf']) for u, g in _scored.items() if u in _ms and isinstance(_ms[u]['me'].get('perf'), (int, float))]
            player['ie'] = {'n': len(_last), 'avg': _avg([g['s'] for _, g in _last]),
                            'win': _avg([g['s'] for _, g in _last if g['win']]), 'loss': _avg([g['s'] for _, g in _last if not g['win']]),
                            'seq': [g['s'] for _, g in reversed(_last)], 'statsN': sum(1 for _, g in _last if g['src'] == 'stats'),
                            # 2.0.2: what each bar is (hover tooltip on STATS); display only, the scores above are unchanged
                            'seqInfo': [{'id': u, 't': g['t'], 'h': g['h'], 'mode': g.get('mode') or '', 'map': (hist['matches'].get(u) or {}).get('map') or '',
                                         'out': (hist['matches'].get(u) or {}).get('out') or ('win' if g['win'] else 'loss'),
                                         'k': (hist['matches'].get(u) or {}).get('k'), 'd': (hist['matches'].get(u) or {}).get('d'), 'a': (hist['matches'].get(u) or {}).get('a'),
                                         's': g['s']} for u, g in reversed(_last)],
                            'heroes': sorted([{'id': h, 'g': (lambda t: int(t) if float(t).is_integer() else t)(round(sum(w for _, w in v), 1)),
                                              'v': round(sum(s * w for s, w in v) / sum(w for _, w in v)) if sum(w for _, w in v) > 0 else None}
                                             for h, v in _byh.items() if sum(w for _, w in v) > 0], key=lambda e: -e['g']),
                            'check': {'rvN': len(_rv), 'rvR': _pearson(_rv), 'perfN': len(_pf), 'perfR': _pearson(_pf)},
                            'base': _base, 'all': len(_scored)}
            player['ie']['bench'] = {'sub': len(_subr), 'subDraft': len(((load_json(os.path.join(HERE, 'subroles.json'), {}) or {}).get('draft') or {})),
                                     'modes': {md: {r: v.get('n') for r, v in b_.items()} for md, b_ in _bases.items()},
                                     'conf': {lv: sum(1 for g in _scored.values() if g.get('conf') == lv) for lv in ('high', 'medium', 'low')}}
            player['ie']['mode'] = {'used': 'stats10', 'statsN': sum(1 for g in _scored.values() if g['src'] == 'stats'), 'ocrN': sum(1 for g in _scored.values() if g['src'] == 'ocr'),
                                    'kdaN': sum(1 for g in _scored.values() if g['src'] == 'kda'), 'momN': sum(1 for g in _scored.values() if g.get('mom')), 'events': True}
            # 1.6.2 local analytics: the trend of your last 10 scores, and per role your per-10-minute line against the role's typical
            player['ie']['trend'] = ie_trend([g['s'] for _, g in _last])
            # 1.6.5 local 7-area grader and personal ledger
            try:
                _check_grades_ledger()
                _gg = []
                for u, g in sorted(_scored.items(), key=lambda kv: -kv[1]['t']):
                    ln_ = own_line(_ms.get(u), _ocr.get(u))
                    if ln_ and ln_.get('me') and g.get('r'): _gg.append({'role': g['r'], 'dur': ln_.get('dur') or hist['matches'][u].get('dur') or 0, 'me': ln_['me'], 'lobby': ln_.get('lobby')})
                player['grades'] = {'areas': local_grades(_gg, _base, player.get('areas'), player.get('ults')), 'games': len(_gg), 'min': GRADE_MIN}
                player['ledger'] = ledger(hist['matches'], _scored, load_json(os.path.join(HERE, 'data', 'screen-matches.json'), {}), player.get('name') or CFG.get('player_name') or '')
            except Exception as ex: print('  skipped grades / ledger:', ex)
            player['ie']['roles'] = role_form([(hist['matches'][u], g.get('r') or '', g['s']) for u, g in sorted(_scored.items(), key=lambda kv: -kv[1]['t'])[:60]], _base)
            # 1.6.0 (user): latest session from the live tracker's snapshots. The 60 s polls only say online / in a match; stats arrive per
            # finished game, so the session is game-to-game swings (no rounds or moments: no allowed source has them, see TODO.md).
            try:
                _ses = []
                for u, g in sorted(_scored.items(), key=lambda kv: -kv[1]['t']):
                    if _ses:   # 't' is when a match ENDED (played_at = start + duration): the gap runs from this game's end to the newer game's start
                        _nu, _ng = _ses[-1]; _newer_start = _ng['t'] - (hist['matches'][_nu].get('dur') or 0)
                        if _newer_start - g['t'] > 45 * 60: break
                    _ses.append((u, g))
                if _ses:
                    import math as _m
                    _ss = [g['s'] for _, g in _ses]
                    _rds = [hist['matches'][u].get('rd') for u, _ in _ses if isinstance(hist['matches'][u].get('rd'), (int, float))]
                    _rat = {}
                    for _, g in _ses:
                        for d_ in g.get('drv') or []:
                            if d_.get('k') in IE_STATS and isinstance(d_.get('r'), (int, float)) and d_['r'] > 0: _rat.setdefault(d_['k'], []).append(d_['r'])
                    _st = []
                    for k_, rs_ in _rat.items():
                        gm = _m.exp(sum(_m.log(x) for x in rs_) / len(rs_))
                        if abs(_m.log(gm)) >= _m.log(1.2): _st.append({'k': k_, 'r': round(gm, 2), 'n': len(rs_), 'good': (gm < 1) if k_ in ('d', 'tk') else (gm > 1)})
                    _st.sort(key=lambda e: -abs(_m.log(e['r'])))
                    _t0 = _ses[-1][1]['t'] - (hist['matches'][_ses[-1][0]].get('dur') or 0); _t1 = _ses[0][1]['t']
                    player['ie']['session'] = {'g': len(_ses), 'w': sum(1 for _, g in _ses if g['win']), 'avg': _avg(_ss), 'usual': player['ie']['avg'],
                                               'last': _ss[0], 'prev': _ss[1] if len(_ss) > 1 else None, 'from': _t0, 'to': _t1,
                                               'rank': round(sum(_rds), 1) if _rds else None, 'rankN': len(_rds), 'stats': _st[:2], 'seq': list(reversed(_ss))}
            except Exception as e:
                print('  session summary skipped:', e)
        for r_ in player.get('recent') or []:
            if r_.get('id') in _scored: r_['ie'] = _scored[r_['id']]['s']
        # ---- 1.6.0 (user): RivalsVision's ranked Impact, laid out like its own card: the rating, areas of play, fights, ults, how you died,
        # moments. From YOUR replay analysis, which your browser passes on (bridge) or the last good copy. Your own games only.
        try:
            _ra = an or {}
            _imp = _ra.get('impact') or {}; _rt = _imp.get('rating') or {}; _rated = _ra.get('rated') or {}
            _areas = []
            for k, a_ in ((_rated.get('areas') or {}).items()):
                if not isinstance(a_, dict) or a_.get('rating') is None: continue
                m_ = (_ra.get('ratings') or {}).get(k) or {}
                _areas.append({'k': k, 'l': m_.get('label') or k.capitalize(), 'r': a_['rating'], 't': a_.get('text') or '',
                               'mean': m_.get('mean'), 'g': (a_.get('sample') or {}).get('games') or m_.get('games'), 'note': (a_.get('sample') or {}).get('note') or ''})
            _order = ['aim', 'priority', 'impact', 'ultimates', 'utility', 'positioning', 'survival']
            _areas.sort(key=lambda x: _order.index(x['k']) if x['k'] in _order else 99)
            _seq = [round(x['v'], 2) for x in sorted(hist.get('impact', {}).values(), key=lambda x: x['t'])][-30:]
            _dc = (_ra.get('deaths') or {})
            player['rvRanked'] = {
                'rating': _rt.get('rating'), 'text': _rt.get('text') or '', 'group': (_rt.get('group') or {}).get('label') or '',
                'players': (_rt.get('group') or {}).get('players'), 'meaning': _rated.get('meaning') or '', 'games': (_rt.get('sample') or {}).get('games') or _imp.get('games'),
                'note': (_rt.get('sample') or {}).get('note') or '', 'seq': _seq, 'areas': _areas,
                'fights': _ra.get('fights') or {}, 'ults': _ra.get('ults') or {},
                'deaths': {'total': _dc.get('total'), 'mistake': _dc.get('mistake'),
                           'causes': [{'id': c.get('id', ''), 't': c.get('title', ''), 'c': c.get('count') or 0,
                                       'ex': [{'u': e.get('match_uid', ''), 't': e.get('t')} for e in (c.get('examples') or [])[:3]]} for c in (_dc.get('causes') or [])[:8]]},
                'moments': [{'u': m.get('match_uid', ''), 'at': m.get('played_at'), 'h': str((m.get('hero') or {}).get('id') or ''), 't': m.get('t'), 'title': m.get('title', ''),
                             'kind': m.get('kind', '')} for m in (_ra.get('moments') or [])[:8]],
                'read': sources.get('analysis', {}).get('at', '') if isinstance(sources, dict) else ''} if _rt.get('text') else None
        except Exception as ex:
            print('ranked impact skipped', ex); player['rvRanked'] = None
        # ---- roadmap 7: Season Wrapped. The season being played, from the games Timestream saved (Quick Play + Competitive) ----
        try:
            _ws = live_sc
        except NameError:
            _ws = None
        try:   # a bad saved match only drops Season Wrapped, never the data build
            player['wrapped'] = season_wrapped(hist['matches'], _scored, _ws, hist['names'].get(_ws, '') if _ws else '') if _ws else None
        except Exception as ex:
            print('season wrapped skipped', ex); player['wrapped'] = None
        # live tracker (roadmap 3): per-10-minute targets for the heroes you play most lately, shown while you're in a match.
        # Target = what you average in your GOOD games on that hero (Impact Score 60+), else the better quarter of your games.
        _rec = sorted([(u, m) for u, m in hist['matches'].items() if m.get('mode') in STREAK_MODES and (m.get('dur') or 0) >= 120],
                      key=lambda um: -(um[1].get('t') or 0))[:60]
        _byh2 = {}
        for u, m in _rec: _byh2.setdefault((m.get('hero') or '')[:4], []).append((u, m))
        _tg = []
        for h, gs in sorted(_byh2.items(), key=lambda kv: -len(kv[1]))[:3]:
            if len(gs) < 3 or h not in byid: continue
            r10 = lambda m, k: (m.get(k) or 0) / (m['dur'] / 600.0)
            good = [m for u, m in gs if u in _scored and _scored[u]['s'] >= 60]
            if len(good) >= 2:
                tk, td, ta = [sum(r10(m, k) for m in good) / len(good) for k in ('k', 'd', 'a')]; frm = 'good'
            else:
                q = lambda k, hi: sorted(r10(m, k) for _, m in gs)[int((len(gs) - 1) * (0.75 if hi else 0.25))]
                tk, td, ta, frm = q('k', True), q('d', False), q('a', True), 'quarter'
            _tg.append({'id': h, 'g': len(gs), 'k': round(sum(r10(m, 'k') for _, m in gs) / len(gs), 1), 'd': round(sum(r10(m, 'd') for _, m in gs) / len(gs), 1),
                        'a': round(sum(r10(m, 'a') for _, m in gs) / len(gs), 1), 'tk': round(tk, 1), 'td': round(td, 1), 'ta': round(ta, 1), 'from': frm,
                        'ie': _avg([_scored[u]['s'] for u, _ in gs if u in _scored])})
        player['targets'] = _tg
        if mine:
            # Tilt Guard (roadmap 4): Impact Score right after a losing run vs your usual, and your last 3 games
            _sc_of = lambda m: (_scored.get(uid_of.get(id(m))) or {}).get('s')
            _aft = [x for x in (_sc_of(m) for m in after_losses(sq)) if x is not None]
            _l3 = [x for x in (_sc_of(m) for m in sq[-3:]) if x is not None]
            _all = [g['s'] for g in _scored.values()]
            mine['tilt'].update({'ieAfter': _avg(_aft), 'ieAfterN': len(_aft), 'ieAll': _avg(_all), 'ieLast3': _avg(_l3) if len(_l3) == 3 else None})
            mine['tilt']['ieDrop'] = bool(len(_l3) == 3 and _all and _avg(_l3) <= _avg(_all) - 15)
            # 1.6.2: long sessions (game 4 onwards vs games 1-3) and the game right after a win / a loss, from your own saved games
            mine['tilt']['fatigue'] = session_fatigue(sq, _sc_of)
            mine['tilt'].update(after_result(sq))
            # 1.6.10: the same checks on ranked games only, for RANKED PLAN (which shows ranked and nothing else)
            _rk_aft = [x for x in (_sc_of(m) for m in after_losses(rk)) if x is not None]
            _rk_l3 = [x for x in (_sc_of(m) for m in rk[-3:]) if x is not None]
            _rk_all = [x for x in (_sc_of(m) for m in rk) if x is not None]
            _rt = {'ieAfter': _avg(_rk_aft), 'ieAfterN': len(_rk_aft), 'ieAll': _avg(_rk_all), 'ieLast3': _avg(_rk_l3) if len(_rk_l3) == 3 else None,
                   'ieDrop': bool(len(_rk_l3) == 3 and _rk_all and _avg(_rk_l3) <= _avg(_rk_all) - 15), 'fatigue': session_fatigue(rk, _sc_of)}
            _rt.update(after_result(rk))
            _rs = mine.get('rankedStreak') or {}
            _rt['warn'] = bool((_rs.get('n') or 0) >= 2 and not _rs.get('win'))
            mine['tilt']['ranked'] = _rt
            _party = load_json(os.path.join(HERE, 'data', 'party.json'), {})
            mine['party'] = party_split(hist['matches'], _party if isinstance(_party, dict) else {}, {u: g['s'] for u, g in _scored.items()})
            mine['deaths'] = death_causes(_mom, _rsaved, hist['matches'])   # 1.6.8 Phase 5: how you die, your own tags only
            _lu = uid_of.get(id(ms[-1]))
            if _lu in _scored:
                g = _scored[_lu]
                mine['recap']['ie'] = {'s': g['s'], 'src': g['src'], 'conf': g.get('conf'), 'confWhy': g.get('confWhy') or [], 'bm': g.get('bm'), 'bmMode': g.get('bmMode') or '', 'mom': g.get('mom'), 'sm': g.get('sm'), 'uid': _lu, 'drv': g['drv'], 'pills': g.get('pills') or [],
                                       'usual': _avg([x['s'] for u, x in _scored.items() if u != _lu and x['h'] == g['h'] and x['src'] == g['src']])}   # same kind of score only (QC 1.6.0)
except Exception as ex:
    print('skipped impact_score:', ex); sections['impact_score'] = {'ok': False, 'at': '', 'why': str(ex)[:200], 'used': 'default'}


def steam_html(t):
    """A Steam news post (BBCode) in the same shape as a marvelrivals.com patch-notes page: <h2>/<h3> headings, lines split by <br>,
    times written "09:00:00" (Steam writes "09 : 00 : 00")."""
    t = re.sub(r'\[(/?)h([1-6])\]', r'<\1h\2>', t)
    t = re.sub(r'\[/p\]', '<br>', t)
    t = re.sub(r'\[/?(?:p|b|u|i|url|list|\*|img|previewyoutube)(?:[ =][^\]]*)?\]', '', t)
    t = t.replace('\n', '<br>')
    return re.sub(r'(\d{1,2})\s*:\s*(\d{2})\s*:\s*(\d{2})', r'\1:\2:\3', t)


# ---------- skins from Marvel Rivals' own patch notes (raw/pn_*.html + raw/steam_news.json, fetched by update.py) ----------
def pn_skins():
    import html as _h
    from datetime import datetime, timezone
    names = sorted((h['name'] for h in heroes), key=len, reverse=True)
    nowz = time.strftime('%Y-%m-%dT%H:%M:%SZ', time.gmtime())
    # the posts: marvelrivals.com (raw/pn_<date>_<id>.html) and, 1.4.21, the same patch notes on Steam (raw/steam_news.json)
    posts = []   # (post date yyyymmdd, html, source name, link)
    for f in sorted(glob.glob(os.path.join(RAW, 'pn_*.html'))):
        try:
            d, pid = re.match(r'pn_(\d{8})_(\d+_\d+)\.html', os.path.basename(f)).groups()
            posts.append((d, open(f, encoding='utf-8').read(), f'Marvel Rivals patch notes, {d[:4]}-{d[4:6]}-{d[6:]}',
                          f'https://www.marvelrivals.com/gameupdate/{d}/{pid}.html'))
        except Exception as e:
            print('patch notes skipped:', os.path.basename(f), e)
    try:
        sn = json.load(open(os.path.join(RAW, 'steam_news.json'), encoding='utf-8'))
        cut = time.time() - 70 * 86400   # 10 weeks back: catches month-long (and longer) bundles
        for it in (sn.get('appnews') or {}).get('newsitems') or []:
            if 'patch notes' not in (it.get('title') or '').lower() or (it.get('date') or 0) < cut: continue
            d = time.strftime('%Y%m%d', time.gmtime(it['date']))
            posts.append((d, steam_html(it.get('contents') or ''), f'Marvel Rivals patch notes on Steam, {d[:4]}-{d[4:6]}-{d[6:]}',
                          f"https://store.steampowered.com/news/app/2767030/view/{it.get('gid')}"))
    except FileNotFoundError:
        pass
    except Exception as e:
        print('Steam patch notes skipped:', e)
    if not posts:
        # no patch notes downloaded yet (fresh install, or both sites were down): keep the list we had (the installer ships one), minus ended skins
        try:
            old = json.load(open(os.path.join(HERE, 'data', 'data.json'), encoding='utf-8')).get('skins') or []
            return [v for v in old if v.get('how') != 'revealed' and (not v.get('until') or v['until'] > nowz)]
        except Exception:
            return []
    def hero_of(x):
        x = x.strip()
        return next((n for n in names if x.lower() == n.lower()), None)
    def when(t):
        m = re.search(r'([A-Z][a-z]+) (\d{1,2})(?:st|nd|rd|th)?,? (\d{4}),? (?:at )?(\d{1,2}:\d{2}:\d{2})', t)
        if not m: return None
        try: return datetime.strptime(f'{m.group(1)} {m.group(2)} {m.group(3)} {m.group(4)}', '%B %d %Y %H:%M:%S').replace(tzinfo=timezone.utc).strftime('%Y-%m-%dT%H:%M:%SZ')
        except ValueError: return None
    def span(t):
        parts = re.split(r'\bto\b', t, maxsplit=1)
        return when(parts[0]), (when(parts[1]) if len(parts) > 1 else None)
    out = {}
    skip = re.compile(r'Chroma|Emoji|Accessory|Spray|Nameplate|MVP|Emote|animation|Take a Seat|Lore', re.I)
    # oldest post first, so a newer post's dates win; same day: Steam first, so the marvelrivals.com post (the official site) wins
    posts.sort(key=lambda p_: (p_[0], 'steampowered' not in p_[3]))
    for d, h, src, url in posts:
        try:
            post = f'{d[:4]}-{d[4:6]}-{d[6:]}T00:00:00Z'
            for sec in re.findall(r'<h3>(.*?)</h3>(.*?)(?=<h[23]>|$)', h, re.S):
                title = _h.unescape(re.sub(r'<[^>]+>', '', sec[0])).strip()
                body = _h.unescape(re.sub(r'<br\s*/?>', '\n', sec[1]))
                text = re.sub(r'<[^>]+>', '', body).replace('\xa0', ' ')
                def add(hero, name, how, fr, un):
                    hn = hero_of(hero)
                    if not hn or not name or skip.search(name): return
                    name = re.sub(r'\s+Bundle$', '', name.strip())
                    k_ = (hn, name.lower()); was = out.get(k_)
                    rec = {'hero': hn, 'name': name, 'from': fr or post, 'until': un, 'how': how, 'source': src, 'url': url}
                    if was:   # 1.4.21: the same bundle in both sources (or a re-listing): merged by name, no date lost
                        if not rec['until'] and was.get('until') and was.get('from') == rec['from']: rec['until'] = was['until']
                        rec['seen'] = sorted(set((was.get('seen') or [was['source']]) + [src]))
                        # the same bundle and dates a day later on Steam: keep pointing at the official site's post
                        if 'steampowered' in url and 'marvelrivals.com' in was['url'] and was['until'] == rec['until'] and abs(int(was['from'][8:10]) - int(rec['from'][8:10])) <= 2:
                            rec.update({'from': was['from'], 'source': was['source'], 'url': was['url']})
                    out[k_] = rec
                if title.lower() == 'new in store':
                    pend = []
                    for line in text.split('\n'):
                        line = line.strip()
                        m = re.match(r'-\s*(.+?)\s+-\s+(.+)$', line)
                        if m: pend.append((m.group(1), m.group(2))); continue
                        if re.match(r'(Availability|Available From)', line, re.I):
                            fr, un = span(line)
                            for hero, nm in pend: add(hero, nm, 'store', fr, un)
                            pend = []
                elif title.lower().startswith('new event') or title.lower() in ('rank rewards', 'twitch drops') or (title.lower().startswith('pop & win') and 'combo' not in title.lower()):
                    tl = title.lower()
                    how = 'event' if tl.startswith('new event') else 'rank reward' if tl == 'rank rewards' else 'Pop & Win' if tl.startswith('pop') else 'Twitch drops'
                    pm = re.search(r'(?:Event|Drops) (?:Period|Duration):\s*(.+)', text); fr, un = span(pm.group(1)) if pm else (post, None)
                    for n in names:
                        for m in re.finditer(re.escape(n) + r"'s ([A-Z][\w'’\- ]+?) costume", text): add(n, m.group(1), how, fr, un)
                        for m in re.finditer(re.escape(n) + r" - ([A-Z][\w'’\- ]+?)(?: costume|\.|,| along| with| and| to )", text): add(n, m.group(1), how, fr, un)
        except Exception as e:
            print('patch notes skipped:', src, e)
    # 1.4.21: past its end date: gone (was: 2 days later). No end date (permanent store items, rank rewards): shown for 3 weeks from their start.
    ago21 = time.strftime('%Y-%m-%dT%H:%M:%SZ', time.gmtime(time.time() - 21 * 86400))
    keep = [v for v in out.values() if (v['until'] > nowz if v['until'] else (v['from'] or '') > ago21)]
    return sorted(keep, key=lambda v: (v['from'] or '', v['hero']))


# ---------- costume reveal videos from the official Marvel Rivals YouTube channel (raw/yt_feed.xml) ----------
def add_reveals(skins):
    """Gives each skin its official reveal video (picture = the video's thumbnail). Reveals with no patch-notes entry yet are the
    skins coming next: they are added with no date. Reveals are kept in history.json because the feed only holds 15 videos."""
    from datetime import datetime, timezone, timedelta
    import html as _h
    hist.setdefault('reveals', {})
    names = sorted((h['name'] for h in heroes), key=len, reverse=True)
    first = {}
    for n in names:
        f0 = re.split(r'[ -]', n)[0]
        if len(f0) > 3: first.setdefault(f0, []).append(n)
    alias = [(n, n) for n in names] + [(a, l[0]) for a, l in first.items() if len(l) == 1 and a not in names]
    def hero_in(title):
        # the part that says "costume" names the hero: "Rogue's New Costume Reveal", "New Human Torch Costume Reveal", "Moon Knight - Eternity Knight costume"
        parts = [p for p in title.split('|') if 'costume' in p.lower()] or [title]
        for part in parts + [title]:
            for a, n in alias:
                if re.search(r'(?<![\w])' + re.escape(a) + r"(?:['’]s)?(?![\w])", part, re.I): return n
        return None
    for fn in ('yt_feed.xml', 'yt_shorts.xml'):   # the channel's uploads and its Shorts (costume reveals are usually Shorts)
        try:
            x = open(os.path.join(RAW, fn), encoding='utf-8').read()
        except FileNotFoundError:
            continue
        try:
            for e in re.findall(r'<entry>(.*?)</entry>', x, re.S):
                vid = re.search(r'<yt:videoId>([\w-]{11})</yt:videoId>', e); tt = re.search(r'<title>(.*?)</title>', e); pub = re.search(r'<published>(.*?)</published>', e)
                if not (vid and tt and pub): continue
                title = _h.unescape(tt.group(1))
                if 'costume' not in title.lower(): continue
                hero = hero_in(title)
                if hero: hist['reveals'][vid.group(1)] = {'hero': hero, 'title': title, 't': pub.group(1)[:19] + 'Z'}
        except Exception as ex:
            print('official videos skipped:', ex)
    old = (datetime.now(timezone.utc) - timedelta(days=45)).strftime('%Y-%m-%dT%H:%M:%SZ')
    for k in [k for k, v in hist['reveals'].items() if v['t'] < old]: del hist['reveals'][k]
    # plus the ones found by hand (skin-videos.json next to build.py, updated with each release)
    seedv = {}
    try:
        seedv = {k: v for k, v in json.load(open(os.path.join(HERE, 'skin-videos.json'), encoding='utf-8')).items() if not k.startswith('_')}
    except Exception:
        pass
    allrev = dict(seedv); allrev.update(hist['reveals'])
    # 1.6.6: a trailer's thumbnail is often another hero (the Doomsday event trailer for Nightcrawler opens on Cyclops), so only a
    # costume REVEAL's thumbnail is used as the skin's picture; a trailer keeps its video link and the tile shows the hero's own art.
    # skin-videos.json "_no_pic": video ids whose picture was checked by eye and is wrong.
    try: _nopic = set(json.load(open(os.path.join(HERE, 'skin-videos.json'), encoding='utf-8')).get('_no_pic') or [])
    except Exception: _nopic = set()
    pic_ok = lambda vid, title: vid not in _nopic and not re.search(r'\btrailer\b', title or '', re.I)
    used = set()
    prio = {'store': 0, 'event': 1, 'Pop & Win': 2, 'Twitch drops': 3, 'rank reward': 4}
    for s0 in sorted(skins, key=lambda v: prio.get(v.get('how'), 5)):   # one video per skin; a bundle gets it before a rank reward
        if not s0.get('from'): continue
        f0 = datetime.strptime(s0['from'], '%Y-%m-%dT%H:%M:%SZ').replace(tzinfo=timezone.utc)
        for vid, r in sorted(allrev.items(), key=lambda kv: kv[1]['t'], reverse=True):
            t = datetime.strptime(r['t'], '%Y-%m-%dT%H:%M:%SZ').replace(tzinfo=timezone.utc)
            if vid not in used and r['hero'] == s0['hero'] and f0 - timedelta(days=14) <= t <= f0 + timedelta(days=3):
                s0['video'] = vid; s0['videoTitle'] = r['title']; s0['videoPic'] = pic_ok(vid, r['title']); used.add(vid); break
    new10 = (datetime.now(timezone.utc) - timedelta(days=10)).strftime('%Y-%m-%dT%H:%M:%SZ')
    for vid, r in hist['reveals'].items():
        if vid in used or r['t'] < new10: continue   # a reveal with no patch-notes skin yet = coming soon; older ones are just unmatched
        skins.append({'hero': r['hero'], 'name': '', 'from': None, 'until': None, 'how': 'revealed', 'video': vid, 'videoTitle': r['title'], 'videoPic': pic_ok(vid, r['title']),
                      'source': 'Marvel Rivals on YouTube, ' + r['t'][:10], 'url': f'https://www.youtube.com/watch?v={vid}'})
    return skins


def ranked_maps():
    """The ranked map pool (name, mode) from RivalsVision's public meta page (raw/meta.html). No lane data: none is published.
    Throws when the page is missing or changed: section('maps') then keeps the last good list."""
    x = open(os.path.join(RAW, 'meta.html'), encoding='utf-8').read().replace('\\"', '"')
    i = x.index('"maps":[') + 7; depth = 0
    for k in range(i, len(x)):
        if x[k] == '[': depth += 1
        elif x[k] == ']':
            depth -= 1
            if depth == 0: break
    return [{'id': m.get('id'), 'n': m.get('name'), 'mode': m.get('mode')} for m in json.loads(x[i:k + 1]) if m.get('competitive')]


def map_stats(pool=None):
    """Hero win rates on each ranked map from counterwatch.gg (raw/cw/<map>.html, fetched by update.py). All modes, all ranks:
    the public page carries no other cut. Per map: the composition verdict (poke / rush / dive win rates) and every hero's
    win rate, kills / deaths / assists per 10 minutes and the site's own confidence in that number."""
    out = {}
    d = os.path.join(RAW, 'cw')
    if not os.path.isdir(d): return out
    ranked = set(re.sub(r'[^a-z0-9]+', '-', (m.get('n') or '').lower().replace("'", '').replace('\u2019', '')).strip('-') for m in (pool or []))
    import html as H
    roles = ('Vanguard', 'Duelist', 'Strategist')
    for f in sorted(os.listdir(d)):
        if not f.endswith('.html'): continue
        if ranked and f[:-5] not in ranked: continue   # a map that left the ranked pool: its old page is ignored
        try:
            s = open(os.path.join(d, f), encoding='utf-8').read()
            t = re.sub(r'<script.*?</script>', '', s, flags=re.S); t = H.unescape(re.sub(r'<[^>]+>', '\n', t))
            L = [x.strip() for x in t.split('\n') if x.strip()]
            i = next(k for k, x in enumerate(L) if x.lower() == 'map composition rating')
            name, verdict, why = L[i + 1], L[i + 3], L[i + 4]
            comp = {}
            for k in range(i, i + 20):
                if L[k] in ('Poke', 'Rush', 'Dive') and L[k + 2] == '%': comp[L[k].lower()] = float(L[k + 1])
            upd = re.search(r'updated ([A-Z][a-z]{2} \d{1,2}, \d{4})', ' '.join(L[:i]))
            heroes, seen = [], set()
            for k in range(i, len(L) - 7):
                if L[k + 1] in roles and L[k + 3] == '%' and L[k] not in seen:
                    try:
                        heroes.append({'n': L[k], 'role': L[k + 1], 'wr': float(L[k + 2]), 'k': float(L[k + 4]), 'd': float(L[k + 5]), 'a': float(L[k + 6]), 'conf': L[k + 7]})
                        seen.add(L[k])
                    except ValueError: pass
            if len(heroes) >= 10 and len(comp) == 3:
                out[f[:-5]] = {'n': name, 'verdict': verdict, 'why': why, 'comp': comp, 'heroes': heroes, 'updated': upd.group(1) if upd else '',
                             'fetched': time.strftime('%Y-%m-%d', time.localtime(os.path.getmtime(os.path.join(d, f))))}
        except Exception as ex:
            print('map stats skipped', f, ex)
    return out


# ---- roadmap 6: team-up win rates (rivalstracker.com/heroes/team-ups, public page; current season, Competitive, all ranks) ----
def tu_key(n):
    import unicodedata
    n = unicodedata.normalize('NFKD', html.unescape(n or '')).encode('ascii', 'ignore').decode().lower()
    return re.sub(r'[^a-z0-9]', '', n)

def parse_teamups(t):
    rows = {}
    for tr in re.findall(r'<tr class="team-up-row"[^>]*>(.*?)</tr>', t, re.S):
        nm = re.search(r'<strong class="team-up-name">(.*?)</strong>', tr, re.S)
        tds = [re.sub(r'<[^>]+>', '', x).strip() for x in re.findall(r'<td[^>]*>(.*?)</td>', tr, re.S)]
        if not nm or len(tds) < 4: continue
        try:
            wr, pr, n = float(tds[1].rstrip('%')), float(tds[2].rstrip('%')), int(tds[3].replace(',', ''))
        except ValueError:
            continue
        name = html.unescape(re.sub(r'<[^>]+>', '', nm.group(1)).strip())
        rows[tu_key(name)] = {'n': name, 'tier': tds[0], 'wr': wr, 'pr': pr, 'm': n,
                              'heroes': sorted(set(re.findall(r'img_selecthero_(\d{4})\d+\.png', tr)))}
    sel = re.findall(r'<option[^>]*selected[^>]*>([^<]*)', t)
    return {'season': sel[0].strip() if sel else '', 'mode': sel[1].strip() if len(sel) > 1 else '', 'rows': rows}

def _check_teamups():
    t = ('<option selected>Season 11.5</option><option selected>Competitive</option><tr class="team-up-row" data-team-up-id="1"><th>'
         '<strong class="team-up-name">Ragnar&#246;k</strong><img src="/x/img_selecthero_1014001.png"><img src="/x/img_selecthero_1024001.png"></th>'
         '<td><span>S</span></td><td>60.65%</td><td>0.84%</td><td>5,548</td></tr>')
    r = parse_teamups(t)
    assert r['season'] == 'Season 11.5' and r['mode'] == 'Competitive', r
    e = r['rows'][tu_key('Ragnarok')]
    assert e['wr'] == 60.65 and e['m'] == 5548 and e['heroes'] == ['1014', '1024'] and e['tier'] == 'S', e
_check_teamups()
_tuf = os.path.join(RAW, 'teamups_rt.html')


def team_ups_build():
    if not os.path.exists(_tuf): return None
    tu = parse_teamups(open(_tuf, encoding='utf-8', errors='replace').read())
    tu['fetched'] = time.strftime('%Y-%m-%d', time.localtime(os.path.getmtime(_tuf)))
    return tu


team_ups = section('team_ups', team_ups_build, ok=lambda v: isinstance(v, dict) and len(v.get('rows') or {}) >= 10, default=None)

# ---- roadmap 5: proficiency pace learned from this player's own games (no invented formula) ----
# Two kinds of reading: exact points the player typed or read off a screenshot in the app (data/prof-readings.json:
# {hero: [{lv, pts, at}]}), and RivalsVision's level-only readings (hist['prof'] ups). Points gained between two readings,
# divided by the minutes played on that hero in between (saved matches, Quick Play + Competitive), give points per 10 min.
PROF_READ = os.path.join(os.path.dirname(OUT), 'prof-readings.json')

def prof_cum(lv, pts, ranks):
    """points from level 1 to (lv, pts) with the per-level points of each tier"""
    tot = 0.0
    for n_, a_, b_, x_ in ranks:
        for l_ in range(a_, b_ + 1):
            if l_ >= lv: return tot + pts
            tot += x_
    return tot + pts

def prof_xp(lv, ranks):
    for n_, a_, b_, x_ in ranks:
        if a_ <= lv <= b_: return x_
    return ranks[-1][3] if ranks else 0

def prof_learn(readings, ups, matches, ranks):
    """{pp10, lo, hi, min, pts, n, src, lv, sure} or None. lo/hi: the range the level-only readings allow."""
    gained = lo = hi = mins = 0.0; n = 0; src = set(); last_lv = 0
    rs = sorted([r for r in readings or [] if isinstance(r, dict) and r.get('at') and r.get('lv')], key=lambda r: r['at'])
    for r1, r2 in zip(rs, rs[1:]):
        g = prof_cum(r2['lv'], r2.get('pts') or 0, ranks) - prof_cum(r1['lv'], r1.get('pts') or 0, ranks)
        mn = sum((m.get('dur') or 0) for m in matches if m.get('t') and r1['at'] < m['t'] <= r2['at']) / 60
        if mn < 1 or g < 0: continue
        gained += g; lo += g; hi += g; mins += mn; n += 1; src.add('points'); last_lv = r2['lv']
    first_read = rs[0]['at'] if len(rs) >= 2 else None
    for u in ups or []:
        if not u.get('min') or u['to'] <= u['from']: continue
        # a level-up read after the points readings began covers games the points pairs already counted: skip it
        if first_read is not None and (u.get('at') or 0) > first_read: continue
        g = prof_cum(u['to'], 0, ranks) - prof_cum(u['from'], 0, ranks)
        # unknown points into the level at both readings: anywhere from one level less to one level more
        lo += max(0, g - prof_xp(u['from'], ranks)); hi += g + prof_xp(u['to'], ranks); gained += g
        mins += u['min']; n += 1; src.add('levels'); last_lv = max(last_lv, u['to'])
    if mins < 1 or gained <= 0: return None
    pp10 = gained / mins * 10
    width = (hi - lo) / gained if gained else 9
    sure = 'high' if mins >= 90 and n >= 2 and width <= 0.35 else 'medium' if mins >= 30 and width <= 0.7 else 'low'
    return {'pp10': round(pp10, 1), 'lo': round(lo / mins * 10, 1), 'hi': round(hi / mins * 10, 1), 'min': round(mins),
            'pts': round(gained), 'n': n, 'src': '+'.join(sorted(src)), 'lv': last_lv, 'sure': sure}

def _check_prof_learn():
    rk = [['Agent', 1, 4, 125], ['Knight', 5, 9, 240], ['Lord', 10, 24, 1600]]
    assert prof_cum(1, 0, rk) == 0 and prof_cum(2, 10, rk) == 135 and prof_cum(5, 0, rk) == 500
    ms = [{'t': 150, 'dur': 600}, {'t': 250, 'dur': 1200}, {'t': 999, 'dur': 600}]
    # 300 points over 30 minutes = 100 per 10 min, exact
    a = prof_learn([{'lv': 6, 'pts': 0, 'at': 100}, {'lv': 7, 'pts': 60, 'at': 300}], [], ms, rk)
    assert a and a['pp10'] == 100 and a['lo'] == a['hi'] == 100 and a['min'] == 30 and a['sure'] == 'medium', a
    b = prof_learn([], [{'from': 6, 'to': 7, 'g': 3, 'min': 20}], [], rk)
    assert b and b['pp10'] == 120 and b['lo'] == 0 and b['hi'] == 240 and b['sure'] == 'low', b
    # the same span from both sources counts once
    c = prof_learn([{'lv': 6, 'pts': 0, 'at': 100}, {'lv': 7, 'pts': 60, 'at': 300}], [{'from': 6, 'to': 7, 'g': 2, 'min': 30, 'at': 300}], ms, rk)
    assert c['n'] == 1 and c['pp10'] == 100, c
    assert prof_learn([], [], ms, rk) is None
    assert prof_learn([{'lv': 6, 'pts': 0, 'at': 100}], [], ms, rk) is None
_check_prof_learn()

if player is not None:
    try:
        reads = json.load(open(PROF_READ, encoding='utf-8')) if os.path.exists(PROF_READ) else {}
        if not isinstance(reads, dict): reads = {}
    except Exception:
        reads = {}
    learn_p = {}
    for hid in set(reads) | set(hist.get('prof') or {}):
        ms_ = [m for m in hist['matches'].values() if str(m.get('hero', ''))[:4] == hid[:4]]
        lp = prof_learn(reads.get(hid), (hist.get('prof') or {}).get(hid, {}).get('ups'), ms_, prof_calc['ranks'])
        if lp: learn_p[hid] = lp
    player['profLearn'] = learn_p
    player['heroPace'] = hero_pace(list(hist['matches'].values()), time.time())   # 1.6.2: minutes a day per hero (last 14 days), for the proficiency ETA in days

# never replace good data with an empty build (e.g. the hero pages failed to download)
if len(heroes) < 10 and os.path.exists(OUT):
    raise RuntimeError('only %d heroes built: kept the old data.json' % len(heroes))
_maps = section('maps', ranked_maps, ok=lambda v: isinstance(v, list) and len(v) >= 3, default=[])
# 1.6.5: which layout each ranked map shows, by fallback order: its own picture (DotGG, data/maps2d), else for the maps whose own
# picture is their rounds stacked on top of each other (never shown) the rounds' pictures, else the arcade layout of a round,
# else none (the MAPS page then says so instead of a blank box). Mirrors MapsPage.cs Map2D / MapRounds / CombinedMaps.
MAP_ROUNDS = {'hell-s-heaven': ["Super-Soldier Factory", "Frozen Airfield", "Eldritch Monument"], 'krakoa': ["Cradle", "The Grove", "Carousel"],
              'birnin-t-challa': ["Imperial Institute of Science", "Warrior Falls", "Stellar Spaceport"],
              'god-quarry': ["Confessional Eternity", "Halls of All-Knowing", "House of Ideas"], 'celestial-husk': ["Celestial Codex", "Celestial Hand", "Celestial Vault"]}


def _mslug(n): return re.sub(r'[^a-z0-9]+', '-', (n or '').lower()).strip('-')


def map_layouts(maps, files):
    """files = the picture names in data/maps2d. Sets m['layout'] = {'src': own | rounds | arcade | none, 'n': pictures}."""
    files = sorted(f[:-5] for f in files if f.endswith('.webp'))
    pick = lambda sl: next(iter(sorted((f for f in files if f.startswith(sl + '-')), key=len)), None)
    for m in maps or []:
        sl = _mslug(m.get('n'))
        if sl in MAP_ROUNDS:
            got = [pick(_mslug(r)) for r in MAP_ROUNDS[sl]]; got = [g for g in got if g]
            arcade = any(not g.endswith('-domination') for g in got)
            m['layout'] = {'src': ('arcade' if arcade else 'rounds') if got else 'none', 'n': len(got)}
        else:
            f = pick(sl); m['layout'] = {'src': 'own' if f else 'none', 'n': 1 if f else 0}
    return maps


def _check_map_layouts():
    ms = [{'n': "Hell's Heaven"}, {'n': 'Arakko'}, {'n': 'Nowhere'}]
    map_layouts(ms, ['super-soldier-factory-domination.webp', 'eldritch-monument-clone-rumble.webp', 'arakko-convoy.webp', 'hell-s-heaven-domination.webp'])
    assert ms[0]['layout'] == {'src': 'arcade', 'n': 2} and ms[1]['layout'] == {'src': 'own', 'n': 1} and ms[2]['layout']['src'] == 'none', ms


_check_map_layouts()
try:
    _md = os.path.join(HERE, 'data', 'maps2d')
    map_layouts(_maps, os.listdir(_md) if os.path.isdir(_md) else [])
    _nolay = [m['n'] for m in _maps if (m.get('layout') or {}).get('src') == 'none']
    if _nolay and os.path.isdir(_md) and os.listdir(_md): print('  maps with no layout picture yet:', ', '.join(_nolay))
except Exception as ex: print('  map layouts skipped:', ex)
_map_stats = section('map_stats', lambda: map_stats(_maps), ok=lambda v: isinstance(v, dict) and len(v) >= 1, default={})
_skins = section('skins', lambda: add_reveals(pn_skins()), ok=lambda v: isinstance(v, list) and len(v) >= 1, default=[])


def _tier_updated():
    try: return time.strftime('%Y-%m-%d', time.localtime(tl['updated_at'])) if tl else ''
    except Exception: return ''


# ---------- 1.6.5 patch / meta diff: what changed since the last good copy of the tier list, hero rates and map pool ----------
def meta_diff(prev, tiers_now, rates_now, maps_now):
    """prev = {section: {'at', 'v'}} (the copies this build replaced). Tier moves, win-rate moves of 1.5 points or more (pick rate 3+),
    maps in and out of the ranked pool. Empty lists when nothing moved or there was no earlier copy."""
    out = {'tiers': [], 'rates': [], 'mapsIn': [], 'mapsOut': [], 'since': ''}
    pt = (prev.get('tier_list') or {}).get('v')
    if pt and tiers_now:
        old = {h: t['t'] for t in pt for h in t.get('h') or []}; new = {h: t['t'] for t in tiers_now for h in t.get('h') or []}
        order = [t['t'] for t in tiers_now]
        rank = lambda x: order.index(x) if x in order else 99
        for h, t in new.items():
            if h in old and old[h] != t: out['tiers'].append({'h': h, 'from': old[h], 'to': t, 'up': rank(t) < rank(old[h])})
        out['since'] = prev['tier_list'].get('at') or ''
    pr = (prev.get('meta_rates') or {}).get('v')
    if pr and rates_now:
        for h, r in rates_now.items():
            o = pr.get(h)
            if not o or not isinstance(r, dict): continue
            dw = (r.get('wr') or 0) - (o.get('wr') or 0); dp = (r.get('pr') or 0) - (o.get('pr') or 0)
            if abs(dw) >= 1.5 or abs(dp) >= 3: out['rates'].append({'h': h, 'wr0': o.get('wr'), 'wr1': r.get('wr'), 'pr0': o.get('pr'), 'pr1': r.get('pr')})
        out['rates'].sort(key=lambda x: -abs((x['wr1'] or 0) - (x['wr0'] or 0)))
        out['since'] = out['since'] or prev['meta_rates'].get('at') or ''
    pm = (prev.get('maps') or {}).get('v')
    if pm and maps_now:
        a = {m.get('n') for m in pm}; b = {m.get('n') for m in maps_now}
        out['mapsIn'] = sorted(x for x in b - a if x); out['mapsOut'] = sorted(x for x in a - b if x)
    return out


def _check_meta_diff():
    prev = {'tier_list': {'at': 'x', 'v': [{'t': 'S', 'h': ['1']}, {'t': 'A', 'h': ['2']}]}, 'meta_rates': {'at': 'x', 'v': {'1': {'wr': 50, 'pr': 10}, '2': {'wr': 50, 'pr': 10}}},
            'maps': {'at': 'x', 'v': [{'n': 'A'}, {'n': 'B'}]}}
    d = meta_diff(prev, [{'t': 'S', 'h': ['2']}, {'t': 'A', 'h': ['1']}], {'1': {'wr': 52, 'pr': 10}, '2': {'wr': 50.5, 'pr': 11}}, [{'n': 'B'}, {'n': 'C'}])
    assert {x['h']: x['up'] for x in d['tiers']} == {'1': False, '2': True} and [x['h'] for x in d['rates']] == ['1'] and d['mapsIn'] == ['C'] and d['mapsOut'] == ['A'], d
    assert meta_diff({}, [], {}, []) == {'tiers': [], 'rates': [], 'mapsIn': [], 'mapsOut': [], 'since': ''}


try:
    _check_meta_diff()
    _md_ = meta_diff(_prev_sec, (lastgood.get('sec:tier_list') or {}).get('v'), (lastgood.get('sec:meta_rates') or {}).get('v'), _maps)
    if _md_['tiers'] or _md_['rates'] or _md_['mapsIn'] or _md_['mapsOut']:
        _md_['at'] = _NOW; lastgood['diff'] = _md_            # kept until the next change, so the card doesn't vanish on the next build
    _diff = lastgood.get('diff')
except Exception as ex:
    print('  skipped meta diff:', ex); _diff = None
save_json(LGF, lastgood)
data = {'teamUps': team_ups, 'sources': sources, 'sections': sections, 'skins': _skins, 'mine': mine, 'rankMeta': rank_meta, 'profCalc': prof_calc, 'profTiers': prof_tiers, 'pool': pool, 'heroes': heroes, 'tiers': tiers, 'season': CUR_SEASON_NAME,
        'metaMatches': (mh or {}).get('matches'), 'metaDays': ((mh or {}).get('window') or {}).get('days'),
        'metaMin': (mh or {}).get('minimum_samples') or 30,
        'tierUpdated': _tier_updated(),
        'player': player, 'built': time.strftime('%Y-%m-%d %H:%M'), 'maps': _maps, 'mapStats': _map_stats, 'diff': _diff, 'heroTextGaps': hero_text_gaps, 'heroTrend': hero_trend}
_bad = [n for n, v in sections.items() if not v['ok']]
if _bad: print('sections on last good / empty data:', ', '.join(_bad))
hist.setdefault('matches', {}).update(_grind)   # 18v18 games back in, so history keeps them
for _u in _INBOX_KEYS: hist['matches'].pop(_u, None)   # 2.0.2: inbox games stay in data/inbox-matches.json only
save_hist()  # again: season totals added above
save_json(OUT, data, ensure_ascii=False)
print('built', len(heroes), 'heroes ->', OUT)
