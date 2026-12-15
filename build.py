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
        # how they play, in RivalsVision's words (overview): shown on the hero page and the Counter Pick enemy cards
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
_unq = lambda s: (s or '').replace('’', "'").replace('�', "'")
PLAIN = {_unq(k): v for k, v in (KIT.get('plain') or {}).items() if not k.startswith('_')}
_byname = {h['name']: h for h in heroes}
_trait = {t: set(v.get('heroes', [])) for t, v in (KIT.get('traits') or {}).items()}
for n in sorted(set(k for k in (KIT.get('subroles') or {}) if not k.startswith('_')) - set(_byname)):
    print('kit-counters.json: no hero called', n, '(subroles)')
for p in KIT.get('pairs') or []:
    if p['by'] not in _byname: print('kit-counters.json: no hero called', p['by'], '(pairs)')
for t, names in _trait.items():
    for n in sorted(names - set(_byname)):
        print('kit-counters.json: no hero called', n, '(trait %s)' % t)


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



# ---------- counter ratings (counterwatch.gg hero pages, update.py fetch_cw_heroes -> raw\cwh\*.json) ----------
# e['vs'][c] = how strongly hero c counters hero e: counterwatch's counter rating from duels and teamfights (positive = c wins
# the matchup; general hero strength is taken out). Ratings from fewer than 150 players are left out.
def _cwkey(n):
    k = re.sub(r'[^a-z0-9]', '', (n or '').lower())
    return {'brucebanner': 'hulk', 'deadpoolvanguard': 'deadpool', 'deadpoolduelist': 'deadpool', 'deadpoolstrategist': 'deadpool'}.get(k, k)


_bykey = {_cwkey(h['name']): h for h in heroes}
_cwd = os.path.join(RAW, 'cwh')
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
for e in heroes:
    e['vs'] = {c: [round(a[0] / a[1], 1), a[1]] for c, a in _vs.get(e['id'], {}).items() if a[1] > 0}
# ---------- official marvelrivals.com stat sheets ----------
KEYMAP = {'mouse-left': 'LMB', 'mouse-right': 'RMB', 'shift': 'Shift', 'space': 'Space', 'passive': 'Passive'}
norm = lambda s: re.sub(r'[^A-Z]', '', s.upper())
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
meta = {}
if mh:
    for it in mh['items']:
        meta[it['id']] = {'wr': round(it['win_rate'] or 0, 1), 'pr': round(it['pick_rate'] or 0, 1),
                          'br': round(it['ban_rate'] or 0, 1), 'g': it['games'],
                          # RivalsVision mutes rates from fewer than 30 known results; ci = its 95% range for the win rate
                          'sm': bool(it.get('small_sample')), 'ci': [round(v, 1) for v in (it.get('interval_95') or [])]}
tl = good('tiers', '/api/tier-lists/official', lambda v: isinstance(v['tiers'], list))
tiers = [{'t': t['name'], 'h': t['heroes']} for t in tl['tiers']] if tl else []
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

# ---------- player ----------
pid = str(CFG.get('player_id') or '')
player = None
s = good('summary', f'/api/players/{pid}/summary', lambda v: isinstance(v['heroes'], list) and isinstance(v['seasons'], list)) if pid else None
an = good('analysis', f'/api/players/{pid}/analysis', lambda v: isinstance(v['summary']['rated'], dict)) if pid else None
if s and an:
    an = an['summary']
    st = (get(f'/api/players/{pid}/verdict') or {}).get('standing', {})
    player = {
        'rank': ((s.get('rank') or {}).get('observed') or {}).get('name'),
        'heroes': [{'n': x['entity']['name'], 'r': x['entity'].get('role', ''), 'g': x['matches'], 'w': x['wins'], 'l': x['losses'], 'kda': round(x['kda'] or 0, 2)} for x in s['heroes'] if (x.get('entity') or {}).get('name')],
        'areas': [{'l': a['label'], 'v': (a.get('rating') or {}).get('text', '')} for a in st.get('areas', [])],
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
    # the in-game name, for HOME's welcome: the public profile page's title (og:title), as anyone sees it
    try:
        _pa = open(os.path.join(RAW, 'player_all.html'), encoding='utf-8').read()
        _m = re.search(r'og:title" content="([^"]{1,40})"', _pa)
        if _m: player['name'] = html.unescape(_m.group(1)).strip()
    except OSError:
        pass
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
                       'prof': ps_.get('fetched_at') or pr_.get('observed_at'), 'built': s.get('generated_at')}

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
                                'id': u, 'rp': m.get('rp')}   # match id + "has a replay" for the LIVE MATCH list (replay codes are fetched by the app)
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
MRC = os.path.join(RAW, 'mrcalc')
if os.path.isdir(MRC):
    try:
        ct = open(os.path.join(MRC, 'common.ts'), encoding='utf-8').read()
        rk = re.findall(r"name: '(\w+)',[^}]*?levelStart: (\d+),\s*levelEnd: (\d+),\s*xpPerLevel: (\d+)", ct, re.S)
        if len(rk) >= 10: prof_calc['ranks'] = [[n, int(a_), int(b_), int(x_)] for n, a_, b_, x_ in rk]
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
            prof_calc['heroes'][m_id.group(1)] = {'ranks': ranks, 'avg': avg.get(m_slug.group(1) if m_slug else '', {})}
# ---------- Timestream's own analysis, from the matches saved in data/history.json ----------
STREAK_MODES = ('Quick Play', 'Competitive')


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
mine = None
if player is not None and hist['matches']:
    SRC_M = 'Timestream: your saved matches (data/history.json, from RivalsVision\'s public match list)'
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
            'recap': recap, 'rankGraph': graph, 'rankStart': next((m.get('rsb') for m in rsc if m.get('scope') == cur_rs), None), 'rankScope': hist['names'].get(cur_rs, cur_rs or ''),
            'streak': cs, 'rankedStreak': streak(rk), 'tilt': tilt, 'streakModes': list(STREAK_MODES), 'streakN': len(sq),
            'maps': by('map'), 'mapModes': by('mm'), 'queues': by('mode'),
            'roles': roles, 'rolesN': len(l20)}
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
    used = set()
    prio = {'store': 0, 'event': 1, 'Pop & Win': 2, 'Twitch drops': 3, 'rank reward': 4}
    for s0 in sorted(skins, key=lambda v: prio.get(v.get('how'), 5)):   # one video per skin; a bundle gets it before a rank reward
        if not s0.get('from'): continue
        f0 = datetime.strptime(s0['from'], '%Y-%m-%dT%H:%M:%SZ').replace(tzinfo=timezone.utc)
        for vid, r in sorted(allrev.items(), key=lambda kv: kv[1]['t'], reverse=True):
            t = datetime.strptime(r['t'], '%Y-%m-%dT%H:%M:%SZ').replace(tzinfo=timezone.utc)
            if vid not in used and r['hero'] == s0['hero'] and f0 - timedelta(days=14) <= t <= f0 + timedelta(days=3):
                s0['video'] = vid; s0['videoTitle'] = r['title']; used.add(vid); break
    new10 = (datetime.now(timezone.utc) - timedelta(days=10)).strftime('%Y-%m-%dT%H:%M:%SZ')
    for vid, r in hist['reveals'].items():
        if vid in used or r['t'] < new10: continue   # a reveal with no patch-notes skin yet = coming soon; older ones are just unmatched
        skins.append({'hero': r['hero'], 'name': '', 'from': None, 'until': None, 'how': 'revealed', 'video': vid, 'videoTitle': r['title'],
                      'source': 'Marvel Rivals on YouTube, ' + r['t'][:10], 'url': f'https://www.youtube.com/watch?v={vid}'})
    return skins


def ranked_maps():
    """The ranked map pool (name, mode) from RivalsVision's public meta page (raw/meta.html). No lane data: none is published."""
    try:
        x = open(os.path.join(RAW, 'meta.html'), encoding='utf-8').read().replace('\\"', '"')
        i = x.index('"maps":[') + 7; depth = 0
        for k in range(i, len(x)):
            if x[k] == '[': depth += 1
            elif x[k] == ']':
                depth -= 1
                if depth == 0: break
        return [{'id': m.get('id'), 'n': m.get('name'), 'mode': m.get('mode')} for m in json.loads(x[i:k + 1]) if m.get('competitive')]
    except Exception as ex:
        print('maps skipped:', ex); return []


def map_stats():
    """Hero win rates on each ranked map from counterwatch.gg (raw/cw/<map>.html, fetched by update.py). All modes, all ranks:
    the public page carries no other cut. Per map: the composition verdict (poke / rush / dive win rates) and every hero's
    win rate, kills / deaths / assists per 10 minutes and the site's own confidence in that number."""
    out = {}
    d = os.path.join(RAW, 'cw')
    if not os.path.isdir(d): return out
    ranked = set(re.sub(r'[^a-z0-9]+', '-', (m.get('n') or '').lower().replace("'", '').replace('\u2019', '')).strip('-') for m in ranked_maps())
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


# never replace good data with an empty build (e.g. the hero pages failed to download)
if len(heroes) < 10 and os.path.exists(OUT):
    raise RuntimeError('only %d heroes built: kept the old data.json' % len(heroes))
save_json(LGF, lastgood)
data = {'sources': sources, 'skins': add_reveals(pn_skins()), 'mine': mine, 'rankMeta': rank_meta, 'profCalc': prof_calc, 'profTiers': prof_tiers, 'pool': pool, 'heroes': heroes, 'tiers': tiers, 'season': (learn.get('meta') or {}).get('balanceSnapshot', {}).get('season', ''),
        'metaMatches': (mh or {}).get('matches'), 'metaDays': ((mh or {}).get('window') or {}).get('days'),
        'metaMin': (mh or {}).get('minimum_samples') or 30,
        'tierUpdated': time.strftime('%Y-%m-%d', time.localtime(tl['updated_at'])) if tl else '',
        'player': player, 'built': time.strftime('%Y-%m-%d %H:%M'), 'maps': ranked_maps(), 'mapStats': map_stats()}
save_hist()  # again: season totals added above
save_json(OUT, data, ensure_ascii=False)
print('built', len(heroes), 'heroes ->', OUT)
