# Timestream - Copyright (c) 2026 imadothisforeverfr-sketch. All rights reserved.
# Not open source: see LICENSE.txt. Copying, modifying or redistributing requires written permission.
"""Turns the public pages saved in data/raw (marvelrivals.com, rivalstracker.com, counterwatch.gg) and your own saved games into
data/data.json for the app. Only facts (numbers, keys, cooldowns, ability names) are kept, plus counter tags derived here."""
import calendar
import datetime
import html
from collections import Counter
import re, json, os, time, glob, shutil, sys, hashlib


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


def tx(o):
    return (o or {}).get('text', '') if isinstance(o, dict) else (o or '')


# ---------- counter vocabulary ----------
CC = {
    'stun': r'\bstun', 'sleep': r'\bsleep|\basleep', 'freeze': r'\bfreez|\bfrozen', 'hook': r'\bhook',
    'pull': r'\bpull(?:s|ing)? (?:in )?(?:an? |the |all )?(?:enemy|enemies|targets?|them|you|nearby|opponents?|heroes)', 'grab': r'\bgrab', 'launch': r'launch(?:es|ing)? (?:nearby |all |every |the )?(?:enemies|enemy|them|targets?|anyone|everyone)\b|launch(?:es|ed)? (?:\w+ ){0,2}for [\d.]+ ?s|[\d.]+ ?s launch|\b(?:a|and|small|brief|briefly|slight|vertical) (?:\w+ )?launch(?:-up)?\b|get launched|launching on|knock-?up|knocks? (?:enemies|them|targets?) up',
    'knockback': r'knock-?back|knocks? \w+ back|push(?:es)? \w+ back', 'root': r'\broot|immobili',
    'slow': r'\bslow(?!ly|-fall)', 'anti-heal': r'healing reduction|reduc\w* \w* ?healing|anti-heal|can\'t be healed|block\w* healing',
    'barrier': r'\bbarrier|(?:creates?|deploys?|raises?|summons?|places?|puts? up|throws?|builds?|forms?) (?:an? |the )?(?:\w+ ){0,2}wall\b', 'shield': r'\bshield', 'cleanse': r'\bcleans', 'invisible': r'invisib|stealth',
    'unstoppable': r'unstoppable', 'invulnerable': r'invulnerab|invincib|untargetable|immune to damage',
    'heal': r'\bheal', 'damage reduction': r'damage reduction|reduc\w* (?:incoming )?damage', 'bonus HP': r'bonus HP',
    'dash': r'\bdash|\bblink|teleport|\bleap|\blunge', 'flight': r'\bfl(?:y|ies|ight)\b|\bhover',
    'burst': r'burst', 'execute': r'below \d+% |low-health|execute',
}
# what we offer when a hero is "stopped by" something
HARD_CC = ['stun', 'sleep', 'freeze', 'hook', 'pull', 'grab', 'root', 'launch', 'knockback', 'slow', 'anti-heal', 'barrier', 'shield']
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


SENS = {}
for v, ids in (CFG.get('sens') or {}).items():
    for i in ids:
        SENS[i] = float(v)

# ---------- last good copies: if a page is missing or changed shape, its section is built from the last good one ----------
LGF = os.path.join(HERE, 'data', 'lastgood.json')
lastgood = load_json(LGF, {})
if not isinstance(lastgood, dict):
    lastgood = {}


for _k in ('learn', 'meta', 'tiers', 'analysis', 'areas', 'summary', 'matches'): lastgood.pop(_k, None)   # copies older versions kept


# 1.6.2 (REVIEW-1.6 MNW 6): every source's parser runs on its own. If it throws (a page changed layout, a rate limit left
# a half page) or its result fails its schema check, that one section falls back to its last good result (lastgood.json,
# 'sec:<name>'), else to an empty default, and the rest of data.json still builds. data['sections'] says what happened.
# 3.5.1: a new install has no saved pages and, with web updates off, never gets any: its first rebuild used to empty the tier list, rates,
# counters and maps it came with. The sections as they were at release (public pages only, written by release.py) stand in; the newer copy wins.
SEED = load_json(os.path.join(HERE, 'seed-sections.json'), {})
if not isinstance(SEED, dict): SEED = {}


def season_file(seed=None, path=None):
    """The season dates: data/season.json, else the copy in seed-sections.json. 3.5.2: the download never had the file (the app has it built in),
    so on every other PC the games had no season: Quick Play still counted, but the ranked chart and ranked hero numbers stayed empty."""
    own = load_json(path or os.path.join(HERE, 'data', 'season.json'), {})
    if isinstance(own, dict) and (own.get('current') or {}).get('start'): return own
    s = (SEED if seed is None else seed).get('season.json')
    return s if isinstance(s, dict) else {}


assert season_file({'season.json': {'current': {'name': 'Season 1'}}}, os.path.join(HERE, 'no-such-file.json')) == {'current': {'name': 'Season 1'}} and season_file({}, os.path.join(HERE, 'no-such-file.json')) == {}


def saved_section(key):
    c = [x for x in (lastgood.get(key), SEED.get(key)) if isinstance(x, dict) and 'v' in x]
    return max(c, key=lambda x: str(x.get('at') or '')) if c else None   # the same age: your own


sections = {}  # name -> {'ok': bool, 'at': time of the data used, 'why': reason when not ok, 'used': 'fresh' | 'lastgood' | 'default'}
_NOW = time.strftime('%Y-%m-%d %H:%M')


_prev_sec = {}   # 1.6.5 patch / meta diff: the last good copy of a section, before this build replaced it
DIFF_SECS = ('tiers_v2', 'rt_rates', 'maps')   # 2026-12-23: new names, so the first build doesn't compare our numbers with RivalsVision's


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
    lg = saved_section(key)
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


# ---------- hero list and ability facts: the official hero pages plus our own table (hero-kit.json), 2026-12-23 ----------
# The sheets (data/raw/o_*.json, marvelrivals.com) give health, keys, cooldowns and numbers. hero-kit.json is ours: hero ids, which
# ability does what (stun, launch, ...), what stops a hero, forms, and the few moves the sheets leave out. Every ability in it has a
# fingerprint of the sheet's numbers from the day we checked it, so a patch shows up by itself (see changed_abilities).
import hashlib
KITF = os.path.join(HERE, 'hero-kit.json')
HK = load_json(KITF, {})
HK = HK if isinstance(HK, dict) and isinstance(HK.get('heroes'), dict) else {'heroes': {}}
KEYMAP = {'mouse-left': 'LMB', 'mouse-right': 'RMB', 'shift': 'Shift', 'space': 'Space', 'passive': 'Passive'}
norm = lambda s: re.sub(r'[^A-Z]', '', (s or '').upper().replace('Ö', 'O').replace('É', 'E'))
key_of = lambda s: KEYMAP.get((s.get('key') or '').lower(), (s.get('key') or '').upper())
CC_WORDS = re.compile(r'immun|unstoppable|invincib|invulnerab|untarget|damage reduction', re.I)


def titled(t):
    """BAST'S DESCENT -> Bast's Descent (str.title() alone makes it Bast'S)"""
    return re.sub(r"(?<=\w)(['’])S\b", r'\1s', t.title())


assert titled("BAST'S DESCENT") == "Bast's Descent" and titled("IT'S JEFF") == "It's Jeff" and titled('SHIELD S') == 'Shield S'


def hero_sheets():
    """{norm(nickname): the official page's facts}, without pictures and links."""
    out = {}
    for f in sorted(glob.glob(os.path.join(RAW, 'o_*.json'))):
        o = load_json(f, None)
        if not isinstance(o, dict) or not o.get('nickname') or not isinstance(o.get('skills'), list): continue
        out[norm(o['nickname'])] = {'nick': o['nickname'], 'jobs': [titled(j) for j in o.get('jobs') or []],
            'vars': [{'n': v.get('name') or '', 'hp': next((s['value'] for s in v.get('stats') or [] if s.get('label') == 'HEALTH'), '')} for v in o.get('variants') or []],
            'skills': [{'n': s.get('name') or '', 'key': s.get('key') or '', 'type': s.get('type') or '', 'd': s.get('description') or '', 'v': s.get('variantIndex') or 0,
                        'st': [[r.get('label') or '', ((r.get('value') or '') + (' ' + r['unit'] if r.get('unit') else '')).strip()] for r in s.get('stats') or []]} for s in o['skills']]}
    return out


def own_skills(sh): return [s for s in (sh or {}).get('skills', []) if s['type'] not in ('teamup', 'unused')]   # 'unused' = team-up abilities


def ability_prints(sh):
    """{ability: fingerprint of its key and numbers}; forms with the same name share one."""
    by = {}
    for s in own_skills(sh): by.setdefault(norm(s['n']), []).append(key_of(s) + '|' + ';'.join(l + '=' + ' '.join(re.findall(r'\d+(?:\.\d+)?', v)) for l, v in s['st']))
    return {k: hashlib.sha1('\n'.join(sorted(v)).encode('utf-8')).hexdigest()[:6] for k, v in by.items()}


def immunity_print(sh):
    """Fingerprint of every sentence about immunity on the sheet: when it moves, our checked immunity table needs a new look."""
    x = [norm(s['n']) + '|' + y for s in own_skills(sh) for y in sentences(s['d']) + [l + '=' + v for l, v in s['st']] if CC_WORDS.search(y)]
    return hashlib.sha1('\n'.join(sorted(x)).encode('utf-8')).hexdigest()[:10]


def changed_abilities(kit, sh):
    """Abilities whose numbers or key moved, came or went since we checked them. No sheet at all = nothing known, so nothing changed."""
    if not sh or not kit.get('fp'): return set()
    now, was = ability_prints(sh), kit['fp']
    return {k for k in set(now) | set(was) if now.get(k) != was.get(k)}


def tidy(v):
    """'12s' -> '12 s', '5m spherical radius' -> '5 m radius'"""
    v = re.sub(r'(\d)(m/s|m|s)\b', r'\1 \2', v.strip().rstrip('.'))
    return re.sub(r'\bspherical radius\b', 'radius', re.sub(r'(?<=\d) ?/ ?sec\b', '/s', v))


def sheet_cd(s):
    st = dict(reversed(s['st']))
    n = re.match(r'^\d+$', st.get('CHARGES', '')); per = re.match(r'^([\d.]+) ?s per (?:charge|shot|strike)', st.get('RECHARGE SPEED') or st.get('CHARGE SPEED') or '') or re.match(r'^([\d.]+) ?s$', st.get('COOLDOWN', ''))
    if n and int(n.group(0)) > 1 and per and (float(per.group(1)) >= 2): return '%s charges, %s s each' % (n.group(0), per.group(1))   # "6 s" alone hides that there are two
    for l, f in (('COOLDOWN', '%s'), ('AMMO', '%s rounds'), ('ENERGY COST', '%s energy'), ('CHARGES', '%s charges')):
        v = tidy(st.get(l, ''))
        m = re.match(r'^(\d+) charges?, (?:with each charge taking (?:approximately )?([\d.]+) ?s to recharge|([\d.]+) ?s recharge each)', v)
        if m: t = m.group(2) or m.group(3); return t + ' s' if m.group(1) == '1' else '%s charges, %s s each' % (m.group(1), t)
        if v and len(v) <= 24 and re.match(r'\d', v): return v if re.search(r'round|energy|charge', v) else f % v
    return ''


CHIP_SKIP = re.compile(r'COOLDOWN|FALLOFF|SPEED|ENERGY COST|CRITICAL|CROSSHAIR|TEAM-UP|^KEY|^AMMO|^CASTING|ANGLE|SPREAD|NEEDED|FORTUNE|'
                       # how one number turns into another, your own cost, and what has to happen first: not what the ability does to anyone
                       r'CONVERSION|(?<!LIFESTEAL )\bRATIO\b|RELOAD|ENERGY (?:GAIN|CONSUMPTION|ON RECALL)|REQUIRED|TO TRIGGER|THRESHOLD|DETECTION INTERVAL|FREQUENCY|BONUS RANGE|INCREASE|TOLERANCE|'
                       r'^SELF SLOW|SLOW RATE WHILE|MINIMUM|^CD$|^FIREWORK CLUSTER$')
CHIP_WORD = ((r'LIFESTEAL', 'lifesteal'), (r'CHARGE TIME', 'to charge'), (r'SLOW (?:RATE|EFFECT)', 'slow'), (r'SLOW', 'slowed'), (r'BLIND', 'blinded'), (r'CHARM DURATION', 'charm'), (r'SEDATION', 'sleep'),
             (r'IMPRISON', 'trapped'), (r'KNOCK ?DOWN (?:DURATION|TIME)', 'knocked down'), (r'TAUNT', 'taunt'), (r'BLEED', 'bleeding'), (r'INVINCIB', 'invincible'), (r'VULNERABILITY DURATION', 'vulnerable'),
             (r'ANTI-HEAL', 'less healing for'), (r'(?:GENERAT|BETWEEN (?:TWO FIELDS|VOLLEYS|MISSILES)|LAUNCH-UP).*INTERVAL|INTERVAL BETWEEN (?:TWO FIELDS|VOLLEYS|MISSILES)', 'apart'),
             (r'CAST INTERVAL|BETWEEN USES', 'between uses'), (r'(?:FIRE|SHOOTING) INTERVAL', 'between shots'), (r'STUN', 'stun'), (r'IMMOBILI', 'root'), (r'HEALING REDUCTION|REDUCED? HEALING', 'less healing'), (r'HEALING BOOST (?:DURATION)', 'long'), (r'HEALING BOOST', 'more healing'), (r'REDUCTION', 'less damage'),
             (r'DAMAGE BOOST', 'more damage'), (r'DAMAGE', 'damage'), (r'SUMMONS?\b.*HEALTH|^MAXIMUM HEALTH', 'health'), (r'BONUS|MAX(?:IMUM)? HEALTH|SHIELD VALUE', 'bonus HP'), (r'RADIUS', 'radius'), (r'RANGE|DISTANCE', 'range'),
             (r'INTERVAL', 'between hits'), (r'DURATION|TIME\b', 'long'), (r'HEAL(?!TH)', 'healing'), (r'HEALTH', 'health'))


CHIP_UNIT = {'lifesteal': r'%', 'more healing': r'%', 'to charge': r's', 'slowed': r's', 'blinded': r's', 'charm': r's', 'sleep': r's', 'trapped': r's', 'knocked down': r's', 'taunt': r's', 'bleeding': r's', 'invincible': r's',
             'vulnerable': r's', 'less healing for': r's', 'apart': r's', 'between uses': r's', 'between shots': r's', 'long': r's', 'between hits': r's', 'stun': r's', 'root': r's', 'radius': r'm', 'range': r'm', 'slow': r'%', 'less healing': r'%', 'less damage': r'%', 'more damage': r'%',
             'damage': r'%|/s|', 'healing': r'%|/s|', 'bonus HP': r'%|/s|', 'health': r'', '': r'%|/s|m/s|m|s'}   # what a number must be measured in to go with the word


def sheet_chips(s, most=6):
    """The sheet's numbers as short chips: '45 damage', '8 m radius', '2 s stun'. A sentence, or a number whose unit doesn't fit its label,
    gives only the numbers that carry their own unit."""
    out = []
    for l, v in s['st']:
        if CHIP_SKIP.search(l) or not re.search(r'\d', v) or re.search(r'^each point', v, re.I): continue
        v = tidy(v); word = next((w for p, w in CHIP_WORD if re.search(p, l)), '')
        if re.search(r'SLOW|REDUCTION|BOOST', l) and re.match(r'^-?0?\.\d+$', v): v = '%g%%' % round(abs(float(v)) * 100)
        two = re.match(r'^(\d[\d.]*) per hit, (\d+) hits(?: in total)?$', v) if word == 'damage' else None
        if two: out.append('%s damage, %s hits' % two.groups()); continue
        run = re.match(r'^First \d+ hits: ([\d.]+)(%?)[^;]* each; \w+ hit: ([\d.]+)', v)   # a run of hits with a bigger last one
        if run: out.append('%s%s, last hit %s%s' % (run.group(1), '% max health' if run.group(2) else ' damage', run.group(3), run.group(2))); continue
        if l == 'FIRE RATE' and re.match(r'^[\d.]+ ?s\b', v): word, v = 'between shots', re.match(r'^[\d.]+ ?s\b', v).group(0)
        v = v.lstrip('-'); m = re.match(r'^(\d[\d.]*) ?(%|/s|m/s|m|s|)(?: (?:per|a) (?:round|hit|shot|card|strike|slash|punch|kick)| (damage|healing|radius|range|slow))?$', v, re.I)
        if m and m.group(3): word = m.group(3).lower()
        if m and (m.group(2) or word in ('damage', 'healing', 'bonus HP', 'health')) and re.match('^(?:%s)$' % CHIP_UNIT[word], m.group(2)):
            n = m.group(1) + (' ' if m.group(2) in ('m', 's', 'm/s') else '') + m.group(2); c = [('less healing for ' + n) if word == 'less healing for' else (n + ' ' + word).strip()]
        else: c = [x for x in (tidy(y) for y in nums(v)) if re.search(r'\d ?(?:%|/s|m/s|m|s)\b|\d%|[A-Za-z]{2}', x)][:2]
        lab = re.sub(r'^(?:SPECIAL|OTHER)\b.*', '', l).lower().replace('maximum', 'max').replace('minimum', 'min').strip()
        for x in c:
            if not re.search(r'[a-z]{3}', x, re.I):   # a bare '8 m' says nothing: name it after its line on the sheet, or leave it out
                if not m or word or not lab or len(lab) > 24: continue
                x += ' ' + lab
            if x not in out: out.append(x)
    out = [re.sub(r'^1 (round|hit|shot)s\b', r'1 \1', x) for x in out]
    return sorted(out, key=lambda x: not re.search(r'[a-z]{3}', x))[:most]   # the ones that say what they are come first


def kit_chips(n, x):
    """Numbers we wrote down ourselves for a move the sheet leaves out: the same rule, a bare '12 m' or '4 s' says nothing. A reload's seconds and a melee's reach explain themselves."""
    if re.match(r'(?:reload|weapon swap)', n, re.I): return list(x)
    reach, out = bool(re.match(r'(?:melee|whip|tail swipe|lightning claw|spinning claw)', n, re.I)), []
    for v in x:
        if re.match(r'^[\d.–-]+ ?(?:m/s|/s|m|s|%)$', v):
            if not (reach and v.endswith(' m')): continue
            v += ' range'; reach = False
        out.append(v)
    return out


def sheet_hp(vs):
    """'325+300 Regenerative Shield' -> '325 HP + 300 shield'; forms with different health are all named."""
    one = lambda v: re.sub(r'^(\d+)(?: Health)?(?: ?\+ ?(\d+) .*)?$', lambda m: m.group(1) + ' HP' + (' + %s shield' % m.group(2) if m.group(2) else ''), v.strip())
    seen = []
    for v in vs:
        h = one(v['hp'])
        if v['hp'] and h not in [x[1] for x in seen]: seen.append((v['n'], h))
    if len(seen) < 2: return seen[0][1] if seen else ''
    return ', '.join('%s: %s' % (titled(n), h) for n, h in seen) if len({n for n, _ in seen}) > 1 else ' or '.join(h for _, h in seen)


def find_skill(sh, a):
    """The sheet entry of one of our abilities: by its sheet name(s), the one on the same key first."""
    names = [norm(x) for x in (a.get('s') or [a['n']])]
    hits = [s for s in own_skills(sh) if norm(s['n']) in names]
    form = next((i for i, v in enumerate((sh or {}).get('vars') or []) if a.get('sec') and v['n'] == a['sec']), None)   # Hero Hulk and Monster Hulk share names, not numbers
    hits.sort(key=lambda s: s['v'] != form)
    return next((s for s in hits if key_of(s) and key_of(s).lower() in (a.get('k') or '').lower()), hits[0] if hits else None)


def tags_of(s):
    """Tags read from the official wording: only for an ability our table doesn't know yet."""
    g = []
    for y in sentences(s['d']): g += [c for c in cats(y) if c not in g]
    return g


def build_hero(name, kit, sh, hid):
    changed = changed_abilities(kit, sh)
    abil, provides, used = [], {}, set()

    def give(tags, label):
        for c in tags:
            if label not in provides.setdefault(c, []): provides[c].append(label)
    for a in kit.get('abil', []):
        s = find_skill(sh, a)
        used |= {norm(x) for x in (a.get('s') or [a['n']])}
        if s is None and sh and any(norm(x) in changed for x in (a.get('s') or [a['n']])): continue   # the sheet had it and doesn't any more
        old = norm(s['n']) in changed if s else bool(changed)   # a move the sheet leaves out keeps our numbers until anything on the hero moves
        k = a.get('k') or ''
        if s and old and key_of(s) and key_of(s).lower() not in k.lower(): k = key_of(s)
        give(a.get('g', []), a['n'])
        scd = sheet_cd(s) if s else ''
        if s and not old and a.get('cd') and dict(s['st']).get('CHARGES') and 'each' not in scd: scd = a['cd']   # the sheet doesn't say how fast they come back; ours, checked against this very sheet, does
        abil.append({'n': a['n'], 'k': k, 'cd': scd or ('' if old else a.get('cd', '')), 'x': (sheet_chips(s) if s else []) or ([] if old else kit_chips(a['n'], a.get('x', []))),
                     'g': a.get('g', [])[:6], 'sec': a.get('sec') or ''})
    u = kit.get('ult') or {}
    if not u:
        s = next((s for s in own_skills(sh) if key_of(s) == 'Q'), None)
        if s: u = {'n': titled(s['n']), 'g': tags_of(s)}
    used |= {norm(x) for x in (u.get('s') or [u.get('n', '')])}
    for s in own_skills(sh):   # an ability our table doesn't have: straight from the sheet
        if norm(s['n']) in used or s['n'] in kit.get('skip', []): continue
        used.add(norm(s['n'])); g = tags_of(s); give(g, titled(s['n']))
        abil.append({'n': titled(s['n']), 'k': key_of(s), 'cd': sheet_cd(s), 'x': sheet_chips(s), 'g': g[:6], 'sec': ''})
    us = find_skill(sh, dict(u, k='Q')) if u else None
    for c in u.get('g', []):
        if u['n'] not in provides.setdefault(c, []): provides[c].append(u['n'] + ' (ult)')
    by = {norm(a['n']): a for a in reversed(abil)}
    keys = [{f: (by.get(norm(k['n'])) or k).get(f, '') for f in ('n', 'k', 'cd')} for k in kit.get('keys', []) if norm(k['n']) in by or not changed]
    row = kit.get('cc'); stale = row is None or bool(sh and kit.get('ccfp') and kit['ccfp'] != immunity_print(sh))
    row = row or {}
    roles = kit.get('roles') or [j for j in (sh or {}).get('jobs', []) if j in ('Vanguard', 'Duelist', 'Strategist')]
    return {'id': hid, 'slug': kit.get('slug') or re.sub(r'[^a-z0-9]+', '-', name.lower()).strip('-'), 'name': name, 'role': roles[0] if roles else '', 'roles': roles,
            'hp': sheet_hp(sh['vars']) if sh else '', 'abil': abil, 'ult': {'n': u.get('n', ''), 'f': sheet_chips(us, 5) if us else [], 'stop': list(u.get('stop', []))},
            'keys': keys, 'team': [dict(t) for t in kit.get('team', [])], 'mu': [], 'provides': provides,
            'stopped': list(kit.get('stopped', [])), 'unreliable': list(kit.get('unreliable', [])), 'sens': SENS.get(hid[:4]),
            # immunity windows for call outs come from the checked table
            'immune': [{'a': e[0], 'd': e[2], 'w': [{'U': 'unstoppable', 'I': 'untouchable', 'D': 'damage', 'P': 'partial'}.get(e[1], '')]} for e in row.get('x', []) if e[1] in ('U', 'I')],
            'cc': {'x': row.get('x', []), 'none': bool(row.get('none')), 'n': row.get('n', ''), 'stale': stale,
                   'src': sorted({titled(s['n']) for s in own_skills(sh) if CC_WORDS.search(s['d'] + ' ' + ' '.join(l + ' ' + v for l, v in s['st']))}) if stale else []},
            '_chg': changed}


def _check_heroes():   # self-check on every build: today's sheet shows, a moved number is noticed, a new ability and a new hero come in by themselves
    sk = lambda n, k, st, d='': {'n': n, 'key': k, 'type': 'ability', 'd': d, 'v': 0, 'st': st}
    sh = {'nick': 'TEST', 'jobs': ['Duelist'], 'vars': [{'n': 'T', 'hp': '150+100 Regenerative Shield'}], 'skills': [sk('ZAP', 'E', [['DAMAGE', '45'], ['COOLDOWN', '12s'], ['RANGE', '5m spherical radius']]), sk('BIG ONE', 'Q', [['DURATION', '4s']])]}
    kit = {'id': '1', 'roles': ['Duelist'], 'abil': [{'n': 'Zap', 'k': 'E', 'g': ['stun']}, {'n': 'Melee', 'k': 'V', 'x': ['30 damage'], 'g': []}], 'ult': {'n': 'Big One', 'g': ['pull'], 'stop': ['stun']}, 'fp': ability_prints(sh), 'cc': {'x': []}, 'ccfp': immunity_print(sh)}
    h = build_hero('Test', kit, sh, '1')
    assert h['hp'] == '150 HP + 100 shield' and h['abil'][0] == {'n': 'Zap', 'k': 'E', 'cd': '12 s', 'x': ['45 damage', '5 m radius'], 'g': ['stun'], 'sec': ''} and h['abil'][1]['x'] == ['30 damage'] and not h['_chg'] and not h['cc']['stale'], h
    assert h['ult'] == {'n': 'Big One', 'f': ['4 s long'], 'stop': ['stun']} and h['provides'] == {'stun': ['Zap'], 'pull': ['Big One (ult)']}, h
    sh2 = json.loads(json.dumps(sh)); sh2['skills'][0]['st'][0][1] = '50'; sh2['skills'].append(sk('NEW MOVE', 'F', [], 'Stun enemies. Become Unstoppable.'))
    h = build_hero('Test', kit, sh2, '1')
    assert h['_chg'] == {'ZAP', 'NEWMOVE'} and h['abil'][0]['x'][0] == '50 damage' and h['abil'][1]['x'] == [] and h['abil'][2]['n'] == 'New Move' and 'stun' in h['abil'][2]['g'] and h['cc']['stale'], h
    two = {'vars': [{'n': 'Small', 'hp': '1'}, {'n': 'Big', 'hp': '2'}], 'skills': [dict(sk('HIT', 'LMB', [['DAMAGE', '10']]), v=0), dict(sk('HIT', 'LMB', [['DAMAGE', '20']]), v=1)]}   # each form its own numbers
    assert [find_skill(two, {'n': 'Hit', 'k': 'LMB', 'sec': x})['st'][0][1] for x in ('Small', 'Big', '')] == ['10', '20', '10']
    assert sheet_cd(sk('A', 'E', [['COOLDOWN', '6s'], ['CHARGES', '2']])) == '2 charges, 6 s each' and sheet_cd(sk('A', 'E', [['CHARGES', '3'], ['RECHARGE SPEED', '5s per charge']])) == '3 charges, 5 s each'
    lab = lambda l, v: sheet_chips({'st': [[l, v]]})
    assert [lab(*x) for x in (('REDUCED DAMAGE-BACKLASH ENERGY CONVERSION RATIO', '0.6'), ('RELOAD TIME REDUCTION', '70%'), ('LIFESTEAL RATIO', '10%'), ('MAXIMUM CHARGE TIME', '1.7s'), ('SLOW DURATION', '1s'), ('SELF REDUCE HEALING PROPORTION', '25%'),
            ('HEALING BOOST', '0.15'), ('HEALING BOOST DURATION', '4s'), ('SPIDER-DRONE GENERATE INTERVAL', '3s'), ('MELEE DAMAGE', '20 per hit, 2 hits'), ('FIRE RATE', '0.5s per round'), ('BITE DAMAGE', 'First 4 hits: 15 each; 5th hit: 30'), ('SUMMON MAXIMUM HEALTH', '150'), ('STUN DURATION', '0.3s'))] == \
        [[], [], ['10% lifesteal'], ['1.7 s to charge'], ['1 s slowed'], ['25% less healing'], ['15% more healing'], ['4 s long'], ['3 s apart'], ['20 damage, 2 hits'], ['0.5 s between shots'], ['15 damage, last hit 30'], ['150 health'], ['0.3 s stun']]   # a number never gets a word its line doesn't mean
    assert kit_chips('Melee', ['30 damage', '2 m', '0.8 s']) == ['30 damage', '2 m range'] and kit_chips('Reload', ['1.6 s']) == ['1.6 s'] and kit_chips('Zap', ['12 m', '20 damage']) == ['20 damage']
    assert [sheet_cd({'st': [['COOLDOWN', v]]}) for v in ('2 charges, with each charge taking 8s to recharge', '1 charges, with each charge taking 8s to recharge', '2 charges, 10s recharge each.', '12s')] == ['2 charges, 8 s each', '8 s', '2 charges, 10 s each', '12 s']
    h = build_hero('Test', kit, None, '1'); assert h['abil'][1]['x'] == ['30 damage'] and h['hp'] == '' and not h['cc']['stale'], h
    h = build_hero('New Hero', {}, sh, '99'); assert h['role'] == 'Duelist' and h['ult']['n'] == 'Big One' and h['slug'] == 'new-hero' and h['cc']['stale'], h
_check_heroes()

sheets = section('hero_sheets', hero_sheets, ok=lambda v: isinstance(v, dict) and len(v) >= 10, default={})


def hero_ids():
    """{norm(name): id} from rivalstracker's hero table: only needed for a hero our own table doesn't have yet."""
    out = {}
    for f in glob.glob(os.path.join(RAW, 'rt_all.html')):
        for tr in re.findall(r'<tr>(.*?)</tr>', open(f, encoding='utf-8').read(), re.S):
            m = re.search(r'img_selecthero_(\d{4})\d*?001\.png', tr); td = re.search(r'<td[^>]*>(.*?)</td>', tr, re.S)
            if m and td: out[norm(html.unescape(re.sub(r'<[^>]+>', '', td.group(1))))] = m.group(1)
    return out


if '--kit-checked' in sys.argv:   # after a patch, once hero-kit.json and hero-text.json are right again: python build.py --kit-checked [hero ...]
    who = [norm(x) for x in sys.argv[sys.argv.index('--kit-checked') + 1:]]
    for n, k in HK['heroes'].items():
        if sheets.get(norm(n)) and (not who or norm(n) in who): k['fp'] = ability_prints(sheets[norm(n)]); k['ccfp'] = immunity_print(sheets[norm(n)])
    save_json(KITF, HK, ensure_ascii=False, indent=1); print('hero-kit.json: checked', ', '.join(who) or 'every hero'); sys.exit(0)
heroes = [build_hero(n, k, sheets.get(norm(n)), str(k['id'])) for n, k in HK['heroes'].items()]
if not heroes:
    print('build stopped: no hero list (hero-kit.json is missing or unreadable).')
    sys.exit(1)
_known = {norm(n) for n in HK['heroes']}
_ids = hero_ids() if set(sheets) - _known else {}
for k_ in sorted(set(sheets) - _known):   # a new hero shows up by itself, with the sheet's facts, until our table has it
    if _ids.get(k_): heroes.append(build_hero(titled(sheets[k_]['nick']), {}, sheets[k_], _ids[k_])); print('new hero, not in hero-kit.json yet:', titled(sheets[k_]['nick']))
    else: print('new hero without an id yet, left out:', sheets[k_]['nick'])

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
def own_text(h, o, ids):
    """Puts our own words on a hero (overview, combos, techniques, matchup tips). When a patch moved the numbers of an ability
    (h['_chg']), every item that names it and has a number in it is left out until we checked it; so is one naming an ability that
    is gone. Returns what needs a new look."""
    gaps, chg = [], h.get('_chg') or set()
    here = {norm(a['n']) for a in h.get('abil', [])} | {norm((h.get('ult') or {}).get('n'))}

    def keep(items, what, words):
        good = []
        for x in items:
            w = words(x); hit = [c for c in chg if c in norm(w)]
            if hit and (re.search(r'\d', w) or any(c not in here for c in hit)): gaps.append('%s "%s" names a changed ability' % (what, x.get('t') or x.get('x')))
            else: good.append(x)
        return good
    combos = keep(o.get('combos') or [], 'combo', lambda x: x['t'] + ' ' + x['c'] + ' ' + x['d'])
    techs = keep(o.get('techs') or [], 'technique', lambda x: x['t'] + ' ' + x['how'] + ' ' + x['why'])
    h['combos'] = [{k: x[k] for k in ('t', 'kind', 'src', 'c', 'dmg', 'per', 'd') if k in x} for x in combos]
    h['techs'] = [{k: x[k] for k in ('t', 'how', 'why', 'src', 'u', 'bug') if k in x} for x in techs]
    h['tech'] = [x['t'] for x in h['techs']]
    tips = keep([dict(x, who=n) for n, x in (o.get('tips') or {}).items() if n in ids], 'tip', lambda x: x['x'])
    h['tips'] = {ids[x['who']]: x['x'] for x in tips}
    h['ov'] = {k: (o.get('ov') or {}).get(k, '') for k in ('goal', 'play', 'strong', 'weak')}
    if not h['ov']['goal']: gaps.append('no overview')
    if chg: gaps.append('the official page changed: ' + ', '.join(sorted(titled(c) for c in chg)))
    return gaps


def _check_own_text():   # self-check on every build: a changed number drops the items that quote it, the rest stay
    h = {'abil': [{'n': 'X'}, {'n': 'Spin Kick'}], 'ult': {'n': 'U'}, '_chg': {'SPINKICK', 'GONE'}}
    o = {'ov': {'goal': 'ours'}, 'combos': [{'t': 'a', 'c': 'X', 'd': '10'}, {'t': 'b', 'c': 'Spin Kick → X', 'd': '20 damage'}, {'t': 'c', 'c': 'Spin Kick → X', 'd': 'safe'}, {'t': 'd', 'c': 'Gone → X', 'd': ''}]}
    g = own_text(h, o, {'One': '1'})
    assert [c['t'] for c in h['combos']] == ['a', 'c'] and len(g) == 3, (h, g)


_check_own_text()
_HT = load_json(os.path.join(HERE, 'hero-text.json'), {})
_HT = (_HT.get('heroes') if isinstance(_HT, dict) else None) or {}
_ht_names = {e['name']: e['id'] for e in heroes}
hero_text_gaps = []
for e in heroes:
    try: _g = own_text(e, _HT.get(e['name']) or {}, _ht_names)
    except Exception as ex:   # a badly edited entry never stops the build and never brings the page's text back
        _g = own_text(e, {}, _ht_names) + ['hero-text.json entry not usable: %s' % ex]
    hero_text_gaps += ['%s: %s' % (e['name'], x) for x in _g]; e.pop('_chg', None)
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
ANSWERS = load_json(os.path.join(HERE, 'hero-answers.json'), {})   # ours: after an enemy's escape, and what each team-up does
teamup_gaps = []


def teamup_text(t):
    """{'a': alone, 'b': with the partner} in our own words, or {} when the official text isn't the one we wrote them for."""
    d = ' '.join(x.get('description') or '' for x in t.get('tiers') or []); w = (ANSWERS.get('teamups') or {}).get(t.get('name', '')) or {}
    if w and w.get('fp') == hashlib.md5(re.sub(r'\W+', '', d).lower().encode()).hexdigest()[:8]: return {'a': w['a'], 'b': w['b']}
    if d: teamup_gaps.append(titled(t.get('name', '')))
    return {}


FORM_NAMES = {'MAGIK': ['', 'Darkchild']}   # the page calls both forms Magik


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
            tups = [dict({'n': titled(t.get('name', '')), 'ic': rel(t.get('avatar'))}, **teamup_text(t)) for t in o.get('teamups', [])]
            skills, seen = [], set(); key = lambda s: json.dumps([s['name'], s.get('stats')]); count = Counter(key(s) for s in o['skills'])
            names = [titled(v.get('name') or '') for v in vs]; forms = names if len(set(names)) > 1 else FORM_NAMES.get(o['nickname'], [''] * len(vs))
            for s in sorted(o['skills'], key=lambda s: multi and s.get('variantIndex', 0) != vi):   # the main form first; what is the same in every form is listed once
                same = key(s); form = forms[s.get('variantIndex', 0)] if multi and count[same] == 1 and s.get('variantIndex', 0) < len(forms) else ''
                if multi and same in seen: continue
                seen.add(same)
                rows = [[titled(st['label']), (st['value'] + (' ' + st['unit'] if st.get('unit') else '')).strip()]
                        for st in s.get('stats', []) if st.get('value')]
                skills.append({'n': titled(s['name']), 'k': KEYMAP.get(s.get('key', ''), (s.get('key') or '').upper()), 'st': rows,
                               'team': s.get('type') == 'teamup', 'ic': rel(s.get('icon')), 'f': form})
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
        w = next((x for x in o_.get('tups', []) if norm(x['n']) == norm(t['n'])), {})
        if w.get('a'): t['a'], t['b'] = w['a'], w['b']
    # after an enemy uses it: our line, with the cooldown as it is now
    h['after'] = []
    for x in (ANSWERS.get('escapes') or {}).get(h['name'], []):
        a = next((a for a in h['abil'] if norm(a['n'].split(',')[0]) == norm(x['n'])), None)
        if a: h['after'].append({'n': re.sub(r'\s*\(.*\)$', '', x['n']), 'k': a['k'], 'cd': a['cd'], 't': x['t'], 'ic': a.get('ic', '')})
        else: teamup_gaps.append(h['name'] + ': ' + x['n'])
if teamup_gaps: print('  our lines left out until checked (hero-answers.json):', ', '.join(teamup_gaps))

# ---------- rivalstracker.com: per-rank hero stats ----------
def rate_rows(t):
    """{hero id: {'wr', 'pr', 'br', 'g', 't'}} out of one of rivalstracker's hero tables. Early seasons have no ban column."""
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
    return rows


def rank_meta_build():
    rank_meta = {}
    for f in glob.glob(os.path.join(RAW, 'rt_*.html')):
        slug = os.path.basename(f)[3:-5]
        t = open(f, encoding='utf-8').read()
        rows = rate_rows(t)
        if rows:
            rank_meta[slug] = {'h': rows, 'at': time.strftime('%Y-%m-%d %H:%M', time.localtime(os.path.getmtime(f)))}
    rank_meta = {k: v for k, v in rank_meta.items() if len(v['h']) >= 10}   # a half page (rate limit, changed layout) is dropped...
    prev = (saved_section('sec:rank_meta') or {}).get('v') or {}
    for k, v in prev.items():
        if k not in rank_meta: rank_meta[k] = v   # ...and that rank keeps its last good table, with its own date
    return rank_meta


rank_meta = section('rank_meta', rank_meta_build, ok=lambda v: isinstance(v, dict) and len(v) >= 1, default={})


def rates_of(r):
    """3.0.3: a hero's win, pick and ban rate from rivalstracker's all-ranks table, in the shape of meta_rates. ci = the 95% range of
    the win rate (Wilson); sm = too few games to show a rate. None = no usable row."""
    g = (r or {}).get('g') or 0
    if not g or r.get('wr') is None: return None
    p, z = r['wr'] / 100, 1.96
    mid = (p + z * z / (2 * g)) / (1 + z * z / g); half = z * (p * (1 - p) / g + z * z / (4 * g * g)) ** .5 / (1 + z * z / g)
    return {'wr': round(r['wr'], 1), 'pr': round(r.get('pr') or 0, 1), 'br': round(r.get('br') or 0, 1), 'g': g, 'sm': g < 30, 'ci': [round(100 * (mid - half), 1), round(100 * (mid + half), 1)]}


assert rates_of({'wr': 50.0, 'pr': 5, 'br': None, 'g': 10000}) == {'wr': 50.0, 'pr': 5, 'br': 0, 'g': 10000, 'sm': False, 'ci': [49.0, 51.0]} and rates_of({}) is None
# one source for hero rates everywhere: the all-ranks table. Deadpool has a row per role; 1057 is his Duelist row.
def meta_rates(): return {('10572' if k == '1057' else k): v for k, v in ((k, rates_of(r)) for k, r in (((rank_meta.get('all') or {}).get('h')) or {}).items()) if v}


meta = section('rt_rates', meta_rates, ok=lambda v: isinstance(v, dict) and len(v) >= 10, default={})
rates_src = 'rt'
meta_matches = round(sum(v['g'] for v in meta.values()) / 12)   # twelve players a match
# ---------- the tier list: ours, eight tiers, from ranked play at Celestial and above (docs/META_SNAPSHOT.md) ----------
# Half win rate, a quarter pick rate, a quarter ban rate, each as its distance from the average hero. A win rate from few games is pulled toward
# 50%, a pick rate is held against the hero's own role, and square roots keep one huge number from deciding everything. (2026-12-24; before, Eternity
# and above: about 2,700 matches, 24 heroes under 300 games, and win rates that hardly counted.)
TIER_RANK = 'celestial-plus'
TIER_SIZE = (('BIS', 3), ('S', 10), ('A', 10), ('B', 14), ('C', 8), ('D', 6), ('F', 4), ('WIS', 3))   # of 58 entries (Deadpool counts three times)
TIER_ROLES = ('Vanguard', 'Duelist', 'Strategist')
TIER_MIN, TIER_PULL = 300, 200   # fewer games than this: not listed; the win rate counts as if it had this many extra games at 50%


def tier_scores(rows, roles, rare_pick=1):
    """({hero: score}, [heroes hardly anyone picks or bans]). A hero under TIER_MIN games is in neither."""
    ok = [k for k, r in rows.items() if r.get('wr') is not None and (r.get('g') or 0) >= TIER_MIN and roles.get(k) in TIER_ROLES]
    rare = [k for k in ok if (rows[k].get('pr') or 0) < rare_pick and (rows[k].get('br') or 0) < 5]   # a hero banned a lot is picked less for that reason
    ok = [k for k in ok if k not in rare]

    def dist(ks, f):
        v = [f(rows[k]) for k in ks]
        if not v: return {}
        m = sum(v) / len(v); sd = (sum((x - m) ** 2 for x in v) / len(v)) ** .5
        return {k: (x - m) / sd if sd > 1e-9 else 0.0 for k, x in zip(ks, v)}
    win = dist(ok, lambda r: 50 + (r['wr'] - 50) * r['g'] / (r['g'] + TIER_PULL))
    ban = dist(ok, lambda r: (r.get('br') or 0) ** .5)
    pick = {}
    for ro in TIER_ROLES: pick.update(dist([k for k in ok if roles[k] == ro], lambda r: (r.get('pr') or 0) ** .5))
    return {k: .5 * win[k] + .25 * pick[k] + .25 * ban[k] for k in ok}, rare


def tier_list(rows, roles, rare_pick=1):
    """[{'t': tier, 'h': [heroes, best first]}]. BIS = best in slot: the top hero of each role."""
    sc, rare = tier_scores(rows, roles, rare_pick)
    ids = sorted(sc, key=lambda k: (-sc[k], k))
    bis = [k for k in (next((i for i in ids if roles[i] == ro), None) for ro in TIER_ROLES) if k]
    rest = [k for k in ids if k not in bis] + sorted(rare, key=lambda k: (-rows[k]['wr'], k))
    out, seen, full = [{'t': 'BIS', 'h': sorted(bis, key=lambda k: (-sc[k], k))}], 0, sum(n for _, n in TIER_SIZE[1:])
    for t_, n in TIER_SIZE[1:]:
        a = round(seen * len(rest) / full); seen += n
        out.append({'t': t_, 'h': rest[a:round(seen * len(rest) / full)]})
    return out


def _check_tiers():
    ro = {str(i): TIER_ROLES[i % 3] for i in range(61)}; row = lambda wr, pr, br, g=5000: {'wr': wr, 'pr': pr, 'br': br, 'g': g}
    t = tier_list({str(i): row(45 + i / 6, 5, 2) for i in range(58)}, ro)
    assert [len(x['h']) for x in t] == [n for _, n in TIER_SIZE] and t[0]['h'] == ['57', '56', '55'] and t[-1]['h'][-1] == '0', t
    # one per role, also when one role is weak; every hero once, also with another number of heroes
    t = tier_list({str(i): row(45 + i / 6 - (8 if i % 3 == 0 else 0), 5, 2) for i in range(61)}, ro)
    assert sorted(ro[k] for k in t[0]['h']) == sorted(TIER_ROLES) and len({k for x in t for k in x['h']}) == sum(len(x['h']) for x in t) == 61, t
    # 52% with 40% bans beats 54% nobody touches; 90% from 310 games beats nothing big; too few games = not listed; rarely picked = last
    base = {str(i): row(46 + i / 6, 3 + i % 9, i % 7) for i in range(48)}
    sc, rare = tier_scores(dict(base, **{'48': row(52, 8, 40), '51': row(54, 1, 1), '54': row(60, 5, 2, 299), '57': row(60, .5, 1)}), ro)
    assert sc['48'] > sc['51'] and '54' not in sc and rare == ['57'], (sc, rare)
    a, _ = tier_scores(dict(base, **{'48': row(60, 5, 2, 300), '51': row(60, 5, 2, 9000)}), ro); assert a['51'] > a['48'], a
    assert tier_list(dict(base, **{'57': row(60, .5, 1)}), ro)[-1]['h'][-1] == '57' and tier_list({}, {})[0]['h'] == []


_check_tiers()
_roles = dict({h['id']: h['role'] for h in heroes}, **{'10571': 'Vanguard', '10572': 'Duelist', '10573': 'Strategist'})
tiers = section('tiers_v2', lambda: tier_list({('10572' if k == '1057' else k): r for k, r in rank_meta[TIER_RANK]['h'].items()}, _roles),
                ok=lambda v: sum(len(x['h']) for x in v or []) >= 40, default=[])
tier_of = {i: x['t'] for x in tiers for i in x['h']}
for h in heroes:
    if h['id'] == '1057':
        h['tier'] = '/'.join(tier_of.get(i, '?') for i in ('10571', '10572', '10573'))
        h['meta'] = meta.get('10572')
        h['metaV'] = {VR: meta[v] for v, VR in (('10571', 'Vanguard'), ('10572', 'Duelist'), ('10573', 'Strategist')) if v in meta}
    else:
        h['tier'] = tier_of.get(h['id'], '')
        h['meta'] = meta.get(h['id'])


# ---------- the site gaps of 2026-12-24: balance posts, 180 days of rates, wins against every hero, earlier seasons ----------
WORSE = re.compile(r'cooldown|cost|fall-?off|delay|start-?up|wind-?up|interval|experience|spread|reload|consum|charge time|cast time|time between|recoil|self-slow|penalty|damage taken|required|footstep|obstruction|needed|recharge|recovery time|energize|resurrection|animation|decay', re.I)
UNSURE = re.compile(r'threshold|falloff (?:start|begin|range|distance)|threshold|spread angle|\bat \d+ ?m\b.*fall-?off|fall-?off.*\bat \d+ ?m\b', re.I)
VAL = r'(-?\d+(?:[.,]\d+)*(?: ?(?:%|/s|m/s|ms|m|s|x|frames|HP))?(?: ?\+ ?\d+(?:\.\d+)?%?[^,;.]{0,28}?)?)'
FACT = re.compile(r'(?:^|[,;.]\s+|\band\s+|\bthen\s+)?(Increase|Reduce|Decrease|Adjust|Raise|Lower|Extend|Shorten)\w*\s+(.+?)\s+from\s+(?:a max(?:imum)? falloff of\s+)?' + VAL + r'\s+to\s+' + VAL + r'(?=[\s,;.)]|$)', re.I)
MORE = re.compile(r'^\s*(?:, and|,|and)\s+(?!(?:and\s+)?(?:increase|reduce|decrease|adjust|raise|lower|remove|add))(?:its |his |her |their |the )?([a-zA-Z][\w\' %-]{2,50}?)\s+from\s+' + VAL + r'\s+to\s+' + VAL + r'(?=[\s,;.)]|$)', re.I)


def vnum(v): return [float(x) for x in re.findall(r'\d+(?:\.\d+)?', v.replace(',', ''))][:2] or None   # '55 + 10%' counts both numbers


def fact_text(x, ability=''):
    """A short label for the number that moved: 'cooldown', 'max damage', 'healing'."""
    ns = sorted((a for a in ([ability] if isinstance(ability, str) else ability) if a), key=len, reverse=True)
    if ns:   # the name, or the whole list "A, B and C"
        one = '(?:' + '|'.join(re.escape(_fold(a)).replace("'", "['’]") for a in ns) + r")(?:['’]s?|s\b)?(?: \(Ultimate Ability\))?"
        x = re.sub(one + r'(?:(?:, and|,| and) (?:the )?' + one + ')*', ' ', x, flags=re.I); x = re.sub(r'\s+(?:for|of)\s*, and (?=\w)', ', with ', x)   # a name in the list that we don't know stays readable
    x = re.sub(r'\([^)]*\)|["“”]', ' ', x); x = re.sub(r'^\W*(?:the|its|his|her|their|slightly)\s+|\b(?:the|its|his|her|their|provided|generated|applied|dealt|granted|gained)\b', ' ', x, flags=re.I)
    x = re.sub(r'\b(maximum)\b', 'max', x, flags=re.I); x = re.sub(r'\b(?:Ultimate Ability|energy cost)\b', lambda m: 'energy cost' if 'cost' in m.group(0).lower() else '', x, flags=re.I)
    cut = re.split(r'\b(?:when|while|after|during|upon|whenever|if|on enem|to enem|against|per each|every)\b', re.sub(r'\s+', ' ', x).strip(), flags=re.I)[0].strip() or re.sub(r'\s+', ' ', x).strip()
    cut = re.sub(r'^(?:of|to|for|by|on|from|and|in|with|per)\b\s*|\s*\b(?:of|to|for|by|on|from|and|in|with|per|a|an)$', '', cut, flags=re.I).strip(" ,-:'’"); cut = re.sub(r'^(?:of|to|for)\s+|\s+(?:of|to|for|by|on)$', '', cut)
    return re.sub(r'\b([a-z ]+) by$', r'\1', cut.lower())[:56].strip()


# which ability a line is about. The post's own order decides, never the length of a name or the order of a set (until 2026-12-24 the names changed from build to build)
_fold = lambda s: s.lower().replace('’', "'")
_IF = re.compile(r'(?:after|while|when|whenever|during|upon)\b[^,]*,|using\b.*?(?=\bwill\b)', re.I)   # "After casting X, ...", "Using X will ...": X is when, not what


def name_list(abil, ult, official):
    """A hero's ability names, one spelling each: the hero page's own first, then the ultimate's, then the official sheet's."""
    out = {}
    for n in list(abil) + [ult] + list(official):
        if n: out.setdefault(_fold(n), n)
    return list(out.values())


def ability_finder(names):
    """(who, topic). who(text) = the first ability named in it, with the ones joined to it ("A and B" = both). topic(line, pos) = what a number there is about when its own words name nothing."""
    by = {_fold(n): n for n in names if n}; ns = sorted(by, key=lambda n: (-len(n), n))   # at one place the longest name wins: "The Big Test - Upgraded" is not "The Big Test"
    if not ns: return (lambda s: []), (lambda line, pos=None: [])
    rx = re.compile(r'(?<!\w)(?:' + '|'.join('(%s)' % (re.escape(n[:-1]) + 's?' if n.endswith('s') else re.escape(n) + 's?') for n in ns) + r')(?!\w)')
    join = re.compile(r'(?: \(ultimate ability\))?(, |,? and )(?:the )?$')

    def who(s):
        s = _fold(s); ms = list(rx.finditer(s))
        if not ms: return []
        run, both = [ms[0]], False
        for m in ms[1:]:
            j = join.match(s[run[-1].end():m.start()])
            if not j: break
            run.append(m); both = both or 'and' in j.group(1)
        if not both and not re.match(r', and (?!increase|reduce|decrease|adjust|remove|add|it\b)', s[run[-1].end():]): run = run[:1]   # "After X, Y gains ..." is no list
        return list(dict.fromkeys(by[ns[m.lastindex - 1]] for m in run))

    def topic(line, pos=None):
        top, at = [], 0
        for part in re.split(r'(?<=[.;])(?<!Mr\.)(?<!Mrs\.)(\s+)(?=[A-Z])', line):
            if pos is not None and at > pos: break
            at += len(part); m = _IF.match(part); own = who(part[m.end():] if m else part)
            top = own or top or who(part)
            if pos is None and top: break
        return top or (topic(line) if pos is not None else [])
    return who, topic


def balance_facts(line, abilities):
    """One line of a post as compact facts: {'a': ability, 'w': what, 'f': from, 't': to, 'd': 1 better / -1 worse / 0 unclear}. The sentence itself is never kept."""
    line = re.sub(r'\(Dev Note.*', '', line); tu = re.search(r'^.*?selecting the Team-Up with ([^,]+),\s*', line, re.I); partner = tu.group(1).strip() if tu else ''
    if tu: line = line[tu.end():]
    flat = re.sub(r'\((?!Ultimate)[^)]*\)', '', line); who, topic = ability_finder(abilities)
    out, pos = [], 0

    def add(what, f, t, near, at):
        ns = who(near) or topic(flat, at) or ['']; a0, b0 = vnum(f), vnum(t); w = fact_text(what, ns); less = bool(WORSE.search(what)) and not re.search(r'reduction', what, re.I)
        d = 0 if UNSURE.search(what) or not a0 or not b0 or a0 == b0 or 'base health' in what.lower() and b0[0] < .8 * a0[0] else (1 if (b0 > a0) != less else -1)   # a big cut of base health came with a shield in its place
        cut = lambda v: re.sub(r'^(\d[\d.,]*%? ?\+ ?\d[\d.]*%).*$', r'\1', v.strip())
        for a in ns: out.append(dict({'a': a, 'w': w, 'f': cut(f), 't': cut(t), 'd': d}, **({'u': partner} if partner else {})))
    for m in FACT.finditer(flat):
        if m.start() < pos: continue
        what = m.group(2) if len(who(m.group(2))) > 1 else re.split(r'[.;,] (?:and )?(?=(?:[A-Z][a-z]+|increase|reduce|adjust|decrease) )', m.group(2))[-1]; what = re.sub(r'^.*\b(?:increase|reduce|decrease|adjust)\s+(?=\w)', '', what, flags=re.I)
        add(what, m.group(3), m.group(4), what, m.start(1)); pos = m.end()
        while True:
            n = MORE.match(flat[pos:])
            if not n: break
            add(n.group(1), n.group(2), n.group(3), n.group(1) if who(n.group(1)) else what, m.start(1)); pos += n.end()
    base = lambda a, w, d: dict({'a': a, 'w': w, 'd': d}, **({'u': partner} if partner else {}))
    m = re.search(r"\bremove[sd]? (?:the |all )?([^.;]+?)(?=[.;]|$|,? and (?:reduce|increase|add|adjust|decrease)\b)", flat, re.I)
    if m and not re.search(r'\bfrom \d', m.group(1)):
        what = m.group(1); good = re.search(r'fall-?off|self-|penalt|delay|when not|restriction|cooldown', what, re.I); ns = who(what) or topic(flat, m.start()) or ['']; effs = []
        for p, w in ((r'team-up anchor', 'team-up anchor bonus'), (r'fall-?off', 'damage falloff'), (r'self-slow', 'self-slow'), (r'launch', 'launch'), (r'invisib|stealth', 'invisibility'), (r'invinc|invuln', 'invincibility'), (r'healing reduction', 'healing reduction'), (r'\bslow|speed reduction', 'slow'),
              (r'blind', 'blind'), (r'charm', 'charm'), (r'debuff', 'debuffs'), (r'stun', 'stun'), (r'bonus health', 'bonus health'), (r'movement speed', 'speed boost'), (r'healing', 'healing'), (r'knock', 'knockback'), (r'damage boost', 'damage boost'), (r'cooldown', 'cooldown'), (r'delay', 'delay')):
            if effs == ['team-up anchor bonus']: break
            if re.search(p, what, re.I) and not any(w in e or e in w for e in effs) and len(effs) < 2: effs.append(w)
        for a in ns: out.append(dict(base(a, ' and '.join(effs) or 'an effect', 1 if good else -1 if effs else 0), gone=1, **({'part': 1} if re.search(r'first (?:strike|hit)', what, re.I) else {})))
    if not out:
        m = re.search(r'\b(slightly )?(increase|reduce|extend|shorten|decrease)s?\s+(?:the )?(.+?)(?:\s+by\s+(\d[\d.]*%?s?m?)|\.|$)', flat, re.I)
        if m:
            up = m.group(2).lower() in ('increase', 'extend'); ns = who(m.group(3)) or topic(flat, m.start()) or ['']; w = fact_text(re.split(r' from ', m.group(3))[0], ns)
            if w and len(w) < 45 and not re.search(r'\d', w): out.extend(dict(base(a, w, (1 if up else -1) * (-1 if WORSE.search(m.group(3)) else 1)), up=1 if up else -1, **({'by': m.group(4)} if m.group(4) else {})) for a in ns)
    if re.search(r'\bNew (?:Base |Enhanced )?(?:Effect|Mechanic)\b|\bnow (?:grants|provides|gains)\b', line, re.I) and not any('t' in x for x in out): out.extend(dict(base(a, 'new effect', 0), new=1) for a in topic(flat) or [''])
    if not out: out.extend(base(a, '', 0) for a in topic(flat) or [''])
    return out


def post_lines(t):
    t = t[t.find('artText'):]; t = re.sub(r'(?s)<script.*?</script>', '', t); t = re.sub(r'<h[1-6][^>]*>', '\n@@', t); t = re.sub(r'<(?:br|/?p|/?div|/h\d|/?li|/?tr)\b[^>]*>', '\n', t)
    t = re.sub(r'\n\s*(?:<span[^>]*>\s*)*<strong[^>]*>([^<\n]{2,60})</strong>(?=\s*(?:</span>\s*)*\n)', r'\n@@\1', t)
    return [re.sub(r'\s+', ' ', x).strip() for x in html.unescape(re.sub(r'<[^>]+>', '', t)).split('\n') if x.strip()]


def parse_balance(t, ids, abilities):
    """[(hero id, [facts])] in the post's order. ids = {normalised name: hero id}, abilities = {hero id: names}."""
    out, hid, team, first = [], None, False, True
    for l in post_lines(t):
        if l.startswith('@@'):
            n = l[2:].strip(' :*'); role = re.search(r'\((Vanguard|Duelist|Strategist)\)', n, re.I); hid = ids.get(norm(re.sub(r'\([^)]*\)', '', n)))
            if hid == '1057' and role: hid = {'vanguard': '10571', 'duelist': '10572', 'strategist': '10573'}[role.group(1).lower()]
            if hid and not any(h == hid for h, _ in out): out.append((hid, []))
            continue
        if not hid or not re.match(r'^-|^(?:New|Enhanced|Base) (?:Effect|Mechanic)|^(?:Increase|Reduce|Remove|Decrease|Adjust) ', l): continue
        if l.startswith('Discord') or '©' in l: break
        fs = balance_facts(l.lstrip('- '), abilities.get(hid[:4], [])); cur = next(f for h, f in out if h == hid)
        cur += [f for f in fs if f not in cur]
    return [(h, f) for h, f in out if f]


def _check_balance():
    ab = ['Force Physics', 'Stars Aligned', 'Impact Beam', 'Living Abyss', 'Allied Inspiration', 'Vibranium Energy Saw', "Devil's Throw"]
    f = lambda s: balance_facts(s, ab)
    assert f('Reduce Force Physics push distance from 12m to 10m and damage from 55 to 50.') == [{'a': 'Force Physics', 'w': 'push distance', 'f': '12m', 't': '10m', 'd': -1}, {'a': 'Force Physics', 'w': 'damage', 'f': '55', 't': '50', 'd': -1}], f('Reduce Force Physics push distance from 12m to 10m and damage from 55 to 50.')
    x = f('Reduce Living Abyss startup time from 12 frames to 4 frames. Increase cooldown from 12s to 15s.'); assert [(y['w'], y['d'], y['a']) for y in x] == [('startup time', 1, 'Living Abyss'), ('cooldown', -1, 'Living Abyss')], x
    x = f("Remove the Slow effect on enemies hit by Devil's Throw, and reduce its single-hit damage from 30 to 25."); assert sorted((y['w'], y['d'], y.get('gone', 0)) for y in x) == [('single-hit damage', -1, 0), ('slow', -1, 1)], x
    x = f('Remove Vibranium Energy Saw bounce damage falloff.'); assert x == [{'a': 'Vibranium Energy Saw', 'w': 'damage falloff', 'd': 1, 'gone': 1}], x
    x = f('When selecting the Team-Up with Winter Soldier, slightly increase movement speed after using Stars Aligned.'); assert x == [{'a': 'Stars Aligned', 'w': 'movement speed', 'd': 1, 'up': 1, 'u': 'Winter Soldier'}], x
    # the right name, whatever order the names come in
    sp = ['Mammal Bond', 'Burst Acorn', 'Thornlash Wall', 'Flora Colossus', 'Aquatic Dominion', 'Trident of Neptune', 'The Big Test', 'The Big Test - Upgraded', 'Metal Bulwark', 'Iron Bulwark', "Nature's Favor", 'Natural Anger', 'Mr. & Mrs. X']
    for ab2 in (sp, sp[::-1]):
        g = lambda s: [(y['a'], y['w']) for y in balance_facts(s, ab2)]
        for text, want in (('Mammal Bond New Mechanic: the damage of a single Burst Acorn is lower.', [('Mammal Bond', 'new effect')]),
                           ('When Thornlash Wall triggers the Flora Colossus effect, increase damage dealt from 60 to 65.', [('Thornlash Wall', 'damage')]),
                           ('Increase the Aquatic Dominion cooldown reduction granted when Trident of Neptune hits enemies from 1s to 1.3s.', [('Aquatic Dominion', 'cooldown reduction')]),
                           ('Increase The Big Test healing from 3 to 4. For The Big Test - Upgraded, it is not shared. Increase the ratio from 1 to 1.5.', [('The Big Test', 'healing'), ('The Big Test - Upgraded', 'ratio')]),
                           ('After casting The Big Test, he keeps the buffs. Using Metal Bulwark will remove the buffs.', [('The Big Test', 'an effect')]),
                           ('Reduce The Big Test and The Big Test - Upgraded cooldown from 12s to 10s.', [('The Big Test', 'cooldown'), ('The Big Test - Upgraded', 'cooldown')]),
                           ('Reduce the cooldown of Mr. & Mrs. X from 30s to 15s. Reduce the healing from 15 to 10.', [('Mr. & Mrs. X', 'cooldown'), ('Mr. & Mrs. X', 'healing')]),
                           ('Increase the cost for The Big Test, Metal Bulwark, and Mento-Fish from 200 to 300.', [('The Big Test', 'cost, with mento-fish'), ('Metal Bulwark', 'cost, with mento-fish')]),
                           ('Reduce Metal Bulwark and Iron Bulwark Shield Value from 250 to 200.', [('Metal Bulwark', 'shield value'), ('Iron Bulwark', 'shield value')]),
                           ("The Nature's Favor passive is better. After casting Natural Anger, increase her self-healing from 12.5/s to 17.5/s.", [("Nature's Favor", 'self-healing')])):
            assert g(text) == want, (text, g(text))
    assert name_list(["Clobberin' Time"], 'Clobberin’ Time', {'Clobberin’ Time', 'Yancy Street Charge'}) == ["Clobberin' Time", 'Yancy Street Charge']
    x = f('Increase base health from 700 to 750.'); assert x == [{'a': '', 'w': 'base health', 'f': '700', 't': '750', 'd': 1}], x
    p = parse_balance('<div class="artText"><h3>DUELIST</h3><p><strong>Deadpool (Duelist)</strong></p><p>Too good, we think.</p><p>- Reduce Bunny damage from 5 to 4.</p><h4>Nobody</h4><p>- Reduce Bunny damage from 5 to 3.</p></div>', {'DEADPOOL': '1057'} if norm('Deadpool') == 'DEADPOOL' else {norm('Deadpool'): '1057'}, {'1057': ['Bunny']})
    assert p == [('10572', [{'a': 'Bunny', 'w': 'damage', 'f': '5', 't': '4', 'd': -1}])], p


_check_balance()


def name_caps(w):
    """Hero names keep their capitals in a lower-cased label. 'blade' alone may be a weapon, so only 'to blade' counts."""
    ns = {n: n for h in heroes for n in [h['name']]}; ns.update({'Peni': 'Peni', 'Hood': 'Hood', 'Punisher': 'Punisher'})
    for n in sorted(ns, key=len, reverse=True):
        w = re.sub((r'(?<=\bto )' if n == 'Blade' else '') + r'(?<![\w-])' + re.escape(n.lower()) + r'(?![\w-])', n, w)
    return w


def balance_build():
    """[{'v': patch, 'on': day the post went up, 'u': address, 'h': [[hero, facts], ...]}, ...], newest first."""
    ids = {norm(h['name']): h['id'] for h in heroes}; ab = {}
    for h in heroes: ab[h['id']] = name_list([a['n'] for a in h['abil']], (h.get('ult') or {}).get('n'), [x['n'] for k in ('skills', 'tups') for x in (h['off'] or {}).get(k, [])])
    out = []
    for p in sorted(glob.glob(os.path.join(RAW, 'bp_*.html')), reverse=True):
        t = open(p, encoding='utf-8', errors='replace').read(); m = re.match(r'bp_(\d{4})(\d\d)(\d\d)_(.+)\.html', os.path.basename(p)); hs = parse_balance(t, ids, ab)
        v = re.search(r'Version (\d{8})', t); v = v.group(1) if v else ''
        for _, fs in hs:
            for f in fs: f['w'] = name_caps(f['w'])
        if hs: out.append({'on': '-'.join(m.groups()[:3]), 'v': '%s-%s-%s' % (v[:4], v[4:6], v[6:]) if v else '', 'u': 'https://www.marvelrivals.com/balancepost/%s%s%s/%s.html' % m.groups(), 'h': [[h, f] for h, f in hs]})
    return out


balance = section('balance', balance_build, ok=lambda v: isinstance(v, list) and len(v) > 0 and len(v[0]['h']) >= 3, default=[])


def drop_removed(hero_rows, post):
    """The newest post took an effect off a named ability: its tag goes too, until our kit table is checked again. ['hero: ability: tag', ...]"""
    tag = {'slow': ('slow',), 'self-slow': ('slow',), 'launch': ('launch',), 'invisibility': ('invisible',), 'invincibility': ('invulnerable',), 'healing reduction': ('anti-heal',), 'stun': ('stun',), 'knockback': ('knockback',)}; done = []
    for hid, fs in post.get('h', []):
        h = next((x for x in hero_rows if x['id'] == hid[:4]), None)
        for f in fs if h else []:
            if not f.get('gone') or f.get('u') or f.get('part') or not f['a']: continue
            for g in (y for x in f['w'].split(' and ') for y in tag.get(x, ())):
                hit = [a for a in h['abil'] if norm(a['n']) == norm(f['a']) and g in a['g']]
                for a in hit:
                    a['g'] = [x for x in a['g'] if x != g]; l = [x for x in h['provides'].get(g, []) if x != a['n']]; done.append('%s: %s: %s' % (h['name'], a['n'], g))
                    if l: h['provides'][g] = l
                    else: h['provides'].pop(g, None)
    return done


HIST_STEP = 3   # days per point: one day at Celestial is too few matches for a quiet hero


def hist_points(rows, step=HIST_STEP):
    """[[first day, win, pick, ban, matches], ...]: days joined in threes, each day counting by its matches. Under 100 matches = no win rate."""
    out = []
    rows = [r for r in rows if r and re.match(r'^\d{4}-\d\d-\d\d$', str(r[0])) and (r[1] or 0) > 0]
    if not rows: return out
    day = lambda s: int(time.mktime(time.strptime(s, '%Y-%m-%d')) // 86400); d0 = day(rows[0][0]); by = {}
    for r in rows: by.setdefault((day(r[0]) - d0) // step, []).append(r)
    for k in sorted(by):
        l = by[k]; n = sum(r[1] for r in l); av = lambda i: round(sum((r[i] or 0) * r[1] for r in l) / n, 1)
        out.append([l[0][0], av(2) if n >= 100 else None, av(3), av(4), n])
    return out


assert hist_points([['2026-01-01', 100, 50.0, 2, 1], ['2026-01-02', 300, 54.0, 4, 1], ['2026-01-04', 50, 60.0, 1, 1]]) == [['2026-01-01', 53.0, 3.5, 1.0, 400], ['2026-01-04', None, 1.0, 1.0, 50]]


def hero_hist_build():
    out = {}
    for p in glob.glob(os.path.join(RAW, 'hist', '*.json')):
        l = hist_points(load_json(p, []))
        if len(l) >= 3: out[os.path.basename(p)[:-5]] = l
    return out


hero_hist = section('hero_hist', hero_hist_build, ok=lambda v: isinstance(v, dict) and len(v) >= 10, default={})


def vs_real_build():
    """{hero: {enemy: [win rate, matches]}}: how often a team with this hero beat a team with that one. All ranks, rivalstracker.com."""
    m = re.search(r'(?s)<script[^>]*id="__NUXT_DATA__"[^>]*>(.*?)</script>', open(os.path.join(RAW, 'matchups_rt.html'), encoding='utf-8').read()); d = json.loads(m.group(1))
    at = next(x['$shero-matchups-matrix'] for x in d if isinstance(x, dict) and '$shero-matchups-matrix' in x); out = {}
    for h, i in d[at].items():
        for e, j in d[i].items():
            c = d[j]; n, w = d[c['matches']], d[c['wins']]
            if h != e and isinstance(n, int) and n >= 200 and 0 <= w <= n: out.setdefault(h, {})[e] = [round(100.0 * w / n, 1), n]
    return out


vs_real = section('vs_real', vs_real_build, ok=lambda v: isinstance(v, dict) and len(v) >= 40, default={})


def past_seasons_build():
    """[{'n': 'Season 10', 'h': {hero: [win, pick, ban, games]}}, ...], newest first. Finished seasons, all ranks."""
    out = []
    for p in glob.glob(os.path.join(RAW, 'rs_*.html')):
        r = rate_rows(open(p, encoding='utf-8').read()); n = os.path.basename(p)[3:-5]
        if len(r) >= 10: out.append({'n': 'Season ' + n, 'h': {k: [v['wr'], v['pr'], v['br'], v['g']] for k, v in r.items()}})
    return sorted(out, key=lambda x: -float(x['n'].split()[1]))


past_seasons = section('past_seasons', past_seasons_build, ok=lambda v: isinstance(v, list) and len(v) >= 5, default=[])


_drop = drop_removed(heroes, balance[0]) if balance else []
if _drop: print('  tags the newest balance post took off:', ', '.join(_drop))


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


def season_name():
    """The season the numbers belong to: the one rivalstracker's hero and team-up pages have selected, else season.json's calendar."""
    for f in ('rt_all.html', 'teamups_rt.html'):
        try: m = re.search(r'<option[^>]*selected[^>]*>\s*(Season \d+(?:\.5)?)\s*<', open(os.path.join(RAW, f), encoding='utf-8', errors='replace').read())
        except OSError: continue
        if m: return m.group(1)
    sj = season_file(); now = time.strftime('%Y-%m-%dT%H:%M:%SZ', time.gmtime())
    nx, cu = sj.get('next') or {}, sj.get('current') or {}
    return (nx if nx.get('start') and nx['start'] <= now else cu).get('name') or ''


CUR_SEASON_NAME = section('season_name', season_name, default='')


# ---------- NetEase's own numbers: the Hero Hot List (raw/hotlist.js, see update.py). Shown next to ours, never mixed in: its pick rates add up to
# 100% within each role, rivalstracker's to 600% per team ----------
HOT_RANKS = {'all': 'all', 'Bronze': 'bronze', 'Silver': 'silver', 'Gold': 'gold', 'Platinum': 'platinum', 'Diamond': 'diamond', 'Grandmaster': 'grandmaster', 'Celestial and Above': 'celestial-plus'}
HOT_ROW = re.compile(r'\{heroId:"(\w+)",role:"(\w+)",pickRate:([\d.]+),winRate:([\d.]+)(?:,unavailableReason:\w+)?(?:,banRate:([\d.]+))?')


def day_before(t):
    """The page's own way: a set that ends on 2026-12-25 at 00:00 UTC runs to 2026-12-24."""
    try: return (datetime.datetime.strptime(t[:10], '%Y-%m-%d') - datetime.timedelta(days=1)).strftime('%Y-%m-%d')
    except ValueError: return ''


# a new set takes over the rates and the tier list for 48 hours (user, 2026-12-24); src/Hot303.cs does the switching
HOT_HOURS, HOT_LATE = 48, 5   # a set first seen more than 5 days after its last day (a new install) doesn't take over
def hot_window(js, to):
    """(when the set came out, when the 48 hours end), (0, 0) when that isn't known or it isn't news any more."""
    m = re.search(r'^// released (\d+) ', js, re.M)
    if not m or not to: return 0, 0
    r = int(m.group(1)); last = calendar.timegm(time.strptime(to, '%Y-%m-%d')) + 86400
    return (r, r + HOT_HOURS * 3600) if r < last + HOT_LATE * 86400 else (0, 0)


assert day_before('2026-12-25T00:00:00Z') == '2026-12-24' and day_before('') == ''
assert hot_window('// u\n// released 1798128010 2026-12-11\nx', '2026-12-24') == (1798128010, 1798300810) and hot_window('// u\nx', '2026-12-24') == (0, 0)
assert hot_window('// released 1799000000 2026-12-11\n', '2026-12-24') == (0, 0)


def hot_tiers(tables):
    """The same tier list from NetEase's Celestial and above on PC. It has no game counts, so nothing is pulled to 50% or left out for few games.
    Its pick rate is a share of the role (100%), rivalstracker's a share of the team's six (a role fills about two), so "hardly picked" is half of ours."""
    rows = {k: {'wr': r[0], 'pr': r[1], 'br': r[2], 'g': 10 ** 9} for k, r in (tables.get('pc|competitive|' + TIER_RANK) or {}).items()}
    t = tier_list(rows, _roles, .5)
    return t if sum(len(x['h']) for x in t) >= 40 else []


def parse_hotlist(js, ids):
    """The newest set in the script: every language has its own copy, and they are not all updated on the same day."""
    sets = [parse_hotset(js, ids, m.start()) for m in re.finditer(r'heroStats:\[\{datasetId:', js)]
    return max((s for s in sets if s), key=lambda s: s['from'], default={})


def parse_hotset(js, ids, a):
    """{'from', 'to', 'ver', 'tables': {'pc|competitive|all': {hero id: [win, pick, ban or None]}}} or {} when anything looks off.
    ids = {official page id: hero id}; Deadpool has a row per role."""
    z = js.find('lineupStats:[', a)
    if z < 0: return {}
    out, info = {}, None
    for t in js[a:z].split('datasetId:"')[1:]:
        g = lambda k: (re.search(k + r':"([^"]*)"', t) or [None, ''])[1]
        rank, mode, pf = HOT_RANKS.get(g('rank')), g('mode'), g('platform'); rows, by = {}, {}
        for code, role, pk, wr, br in HOT_ROW.findall(t):
            hid = ids.get(code)
            if hid == '1057': hid = {'vanguard': '10571', 'duelist': '10572', 'strategist': '10573'}.get(role)
            by[role] = by.get(role, 0) + float(pk)
            if hid: rows[hid] = [round(float(wr), 2), round(float(pk), 2), round(float(br), 2) if br else None]
        # the numbers have to mean what we say they mean: whole tables, a pick rate per role, win rates around 50
        if not rank or mode not in ('quick', 'competitive') or pf not in ('pc', 'console') or len(rows) < 40 or len(by) != 3: return {}
        if any(abs(v - 100) > 1 for v in by.values()) or not all(15 < r[0] < 85 for r in rows.values()): return {}
        if mode == 'competitive' and all(r[2] is None for r in rows.values()): return {}
        out['|'.join((pf, mode, rank))] = rows
        info = info or {'from': g('start')[:10], 'to': day_before(g('end')), 'ver': g('gameVersion')}
    if 'pc|competitive|all' not in out or not re.match(r'\d{4}-\d\d-\d\d$', info['from']) or not re.match(r'\d{4}-\d\d-\d\d$', info['to']): return {}
    return dict(info, tables=out)


def _check_hotlist():
    def page(pick, ranks=('all', 'Celestial and Above')):
        t = ''
        for i, rk in enumerate(ranks):
            rows = ','.join('{heroId:"c%d",role:"%s",pickRate:%s,winRate:5%d.25,unavailableReason:null,banRate:.5}' % (n, ('vanguard', 'duelist', 'strategist')[n % 3], pick, n % 9) for n in range(48))
            t += ('' if i == 0 else ',') + '{datasetId:"d%d",source:{capturedAt:"2026-12-08T10:23:30+00:00"},period:{start:"2026-11-13T00:00:00Z",end:"2026-12-07T00:00:00Z"},scope:{gameVersion:"S11-1",platform:"pc",mode:"competitive",rank:"%s"},rows:[%s]}' % (i, rk, rows)
        return 'x={heroStats:[' + t + '],lineupStats:[]}'
    ids = {'c%d' % n: str(1011 + n) for n in range(47)}; ids['c47'] = '1057'
    h = parse_hotlist(page('6.25'), ids)
    assert set(h['tables']) == {'pc|competitive|all', 'pc|competitive|celestial-plus'} and h['tables']['pc|competitive|all']['1011'] == [50.25, 6.25, .5] and '10573' in h['tables']['pc|competitive|all'], h
    assert (h['from'], h['to'], h['ver']) == ('2026-11-13', '2026-12-06', 'S11-1')
    two = page('6.25') + page('6.25').replace('2026-11-13', '2026-12-11').replace('S11-1', 'S11-2') + page('6.25'); assert parse_hotlist(two, ids)['ver'] == 'S11-2'
    assert parse_hotlist(page('9.25'), ids) == {} and parse_hotlist(page('6.25', ('all', 'New rank')), ids) == {} and parse_hotlist('<html>', ids) == {}


_check_hotlist()


def season_days():
    s = season_file(); cu = s.get('current') or {}
    return dict({x.get('name'): str(x.get('start') or '')[:10] for x in s.get('seasons') or [] if x.get('name')}, **({cu['name']: str(cu.get('start') or '')[:10]} if cu.get('name') else {}))


def hot_season(h, now, starts):
    """(season the numbers are from, True when a newer season has started since)."""
    st = starts.get(now) or ''; m = re.match(r'S(\d+)', h.get('ver') or '')
    if st and h['from'] >= st: return now, False
    return ('Season ' + m.group(1) if m else ''), bool(st) and h['to'] < st


assert hot_season({'from': '2026-11-13', 'to': '2026-12-08', 'ver': 'S11-1'}, 'Season 11.5', {'Season 11.5': '2026-12-11'}) == ('Season 11', True)
assert hot_season({'from': '2026-12-11', 'to': '2027-01-02', 'ver': 'S11-2'}, 'Season 11.5', {'Season 11.5': '2026-12-11'}) == ('Season 11.5', False)


def hot_list():
    nick = {}
    for f in glob.glob(os.path.join(RAW, 'o_*.json')):
        o = load_json(f, None)
        if isinstance(o, dict) and o.get('nickname'): nick[os.path.basename(f)[2:-5]] = norm(o['nickname'])
    by = {norm(h['name']): h['id'] for h in heroes}
    js = open(os.path.join(RAW, 'hotlist.js'), encoding='utf-8').read()
    h = parse_hotlist(js, {c: by[n] for c, n in nick.items() if n in by})
    if h: h['release'], h['until'] = hot_window(js[:400], h['to']); h['tiers'] = hot_tiers(h['tables'])
    return h


official = section('hot_list', hot_list, ok=lambda v: isinstance(v, dict) and bool(v.get('tables')), default=None)
if official: official = dict(official, season=hot_season(official, CUR_SEASON_NAME, season_days())[0], old=hot_season(official, CUR_SEASON_NAME, season_days())[1])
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
def own_fin_ratio(entries):
    """Final hits per kill over your own games that have both; None under 3 games."""
    xs = [(e['ln']['fh'], e['k']) for e in (entries or {}).values() if isinstance(e, dict) and isinstance(e.get('ln'), dict) and isinstance(e['ln'].get('fh'), (int, float)) and isinstance(e.get('k'), (int, float)) and e['k'] > 0]
    return sum(a for a, _ in xs) / float(sum(b for _, b in xs)) if len(xs) >= 3 else None


pid = str(CFG.get('player_id') or '')
player = None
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
                      'score': round(v.get('rank_score') or 0), 'peakScore': round(v.get('max_rank_score') or 0), 'level': v.get('level'), 'at': v.get('update_time') or 0, 'diff': v.get('diff_score')}
    except FileNotFoundError:
        pass
    except Exception as e:
        print('rivalstracker seasons skipped:', e)
    return out


# ---------- your own numbers from the collector (3.0.3): state/rank.json (read off your screen after each ranked game) and
# state/baseline.json (your past, imported once). docs/INGEST_CONTRACT.md, last section. rivalstracker is only the fallback: the newest reading wins.
def collector_file(name):
    """The collector's own file, from the same folders the app looks in; {} when there is none."""
    for d in (str(CFG.get('collector_path') or ''), os.path.join(HERE, '..', 'Timestream-Collector'), os.path.join(os.environ.get('LOCALAPPDATA') or '', 'Timestream-Collector')):
        if d and os.path.isabs(d) and os.path.exists(os.path.join(d, 'collector.py')):
            x = load_json(os.path.join(d, 'state', name), {}) if os.path.exists(os.path.join(d, 'state', name)) else {}
            return x if isinstance(x, dict) else {}
    return {}


def baseline_of(b, uid):
    """The import, only when it is about the ID in Settings."""
    import hashlib
    return b if uid and isinstance(b, dict) and b.get('who') == hashlib.sha256(('timestream:' + uid).encode()).hexdigest()[:12] else {}


BASE = baseline_of(collector_file('baseline.json'), pid)
READS = [r for r in collector_file('rank.json').get('readings') or [] if isinstance(r, dict) and r.get('fits') is not False and all(type(r.get(k)) in (int, float) for k in ('t', 'score', 'level', 'delta'))] if pid else []


def own_seasons(rt, base, reads, starts):
    """rivalstracker's seasons, the imported ones where they are missing or newer, and the points your screen showed since."""
    name = lambda n: RT_LEVELS[int(n) - 1] if isinstance(n, (int, float)) and 1 <= n <= len(RT_LEVELS) else None
    out = {n: dict(v) for n, v in rt.items()}
    for n, v in (base or {}).items():
        if not str(n).isdigit() or not isinstance(v, dict): continue
        n = int(n)
        if n in out and (out[n].get('at') or 0) >= (v.get('at') or 0): continue
        out[n] = {'games': v.get('games'), 'wins': v.get('wins') or 0, 'rank': name(v.get('level')), 'peak': name(v.get('peakLevel')) or name(v.get('level')), 'score': round(v.get('score') or 0),
                  'peakScore': round(v.get('peakScore') or 0), 'level': v.get('level'), 'at': v.get('at') or 0, 'diff': None, 'src': 'import'}
    for r in sorted(reads, key=lambda r: r['t']):
        n = max((x for x in starts if x[0] <= r['t']), default=(0, 0))[1]
        if not n or not name(r['level']): continue
        v = out.setdefault(n, {'games': None, 'wins': 0, 'rank': None, 'peak': None, 'score': 0, 'peakScore': 0, 'level': None, 'at': 0, 'diff': None})
        top = max(int(r['level']), RT_LEVELS.index(v['peak']) + 1 if v.get('peak') in RT_LEVELS else 0)
        v.update(peak=name(top), peakScore=max(v.get('peakScore') or 0, round(r['score'])))
        if r['t'] > (v.get('at') or 0) + 60: v.update(rank=name(r['level']), level=int(r['level']), score=round(r['score']), at=int(r['t']), diff=r['delta'], src='collector')
    return out


_o = own_seasons({22: {'at': 500, 'score': 3900, 'rank': 'Platinum III', 'level': 10, 'peak': 'Platinum III', 'peakScore': 3950}}, {'22': {'at': 400, 'score': 1}, '21': {'at': 9, 'level': 7, 'score': 3610.2, 'games': 4, 'wins': 2}},
                 [{'t': 1100, 'score': 4005, 'level': 11, 'delta': 25}, {'t': 520, 'score': 3000, 'level': 1, 'delta': -5}], [(300, 22, 'a'), (1000, 23, 'b')])
assert (_o[22]['score'], _o[21]['rank'], _o[21]['games'], _o[23]['score'], _o[23]['rank'], _o[23]['src']) == (3900, 'Gold III', 4, 4005, 'Platinum II', 'collector'), _o
assert baseline_of({'who': 'x'}, '12345') == {} and baseline_of({}, '') == {}


def rt_name():
    """Your own in-game name, from the title of your own rivalstracker page ("<name> Stats & Match History"): for HOME's welcome and to find your line on a screenshot."""
    try: m = re.search(r'<title>(.{1,60}?)(?: Marvel Rivals)? Stats (?:&amp;|&) Match History', open(os.path.join(RAW, 'rtp_profile.html'), encoding='utf-8').read(400000))
    except (OSError, UnicodeDecodeError): return ''
    return html.unescape(m.group(1)).strip() if m and pid else ''


def keep_point(pts, v):
    """3.0.3: your rank points each time rivalstracker has read them after another ranked game: {t, rs, rd}. Kept in history.json, so
    the rank chart goes on without RivalsVision. A read of the same game, or one with no change in it, adds nothing."""
    t, rs, rd = v.get('at') or 0, v.get('score') or 0, v.get('diff')
    if t > 0 and rs > 0 and isinstance(rd, (int, float)) and rd and not any(abs(p['t'] - t) < 60 for p in pts):
        pts.append({'t': t, 'rs': round(rs, 1), 'rd': round(rd, 1)}); pts.sort(key=lambda p: p['t'])
    return pts


def with_points(graph, pts):
    """The rank chart plus the saved points that are newer than its last game (10 minutes apart = another game)."""
    end = graph[-1]['t'] if graph else 0
    return graph + [{'t': p['t'], 'rs': p['rs'], 'rd': p['rd'], 'win': p['rd'] > 0, 'rn': '', 'src': 'rt'} for p in pts if not graph or p['t'] > end + 600]


_p = keep_point(keep_point(keep_point([], {'at': 100, 'score': 3900, 'diff': 20}), {'at': 110, 'score': 3900, 'diff': 20}), {'at': 5000, 'score': 3880, 'diff': -20.04})
assert _p == [{'t': 100, 'rs': 3900, 'rd': 20}, {'t': 5000, 'rs': 3880, 'rd': -20.0}] and keep_point([], {'at': 5, 'score': 3000, 'diff': 0}) == []
assert [g['t'] for g in with_points([{'t': 100}], _p)] == [100, 5000] and with_points([], _p)[0]['win'] and not with_points([], _p)[1]['win']


def give_points(matches, entries, pts):
    """Block C: the rank points of a ranked game the collector saved. rivalstracker's newest reading carries the time of your last ranked game,
    so a reading within 3 minutes of a game's end is that game's; a number the collector sent (rpd) does it too. A reading that says the opposite of the result is left out."""
    n = 0
    for key, m in matches.items():
        if not isinstance(m, dict) or m.get('src') != 'inbox' or m.get('mode') != 'Competitive' or m.get('rd') is not None: continue
        p = min((p for p in pts.get(m.get('scope')) or [] if abs(p['t'] - (m.get('t') or 0)) <= 180), key=lambda p: abs(p['t'] - m['t']), default=None)
        if p and m.get('out') in ('win', 'loss') and (p['rd'] > 0) == (m['out'] == 'win'): m['rs'], m['rd'], m['rsb'] = p['rs'], p['rd'], round(p['rs'] - p['rd'], 1); n += 1; continue
        e = next((e for k, e in (entries or {}).items() if isinstance(e, dict) and ('inbox:' + str(k) == key or e.get('matchId') and e.get('matchId') == key)), None)
        rd = ((e or {}).get('ln') or {}).get('rpd') if isinstance((e or {}).get('ln'), dict) else None
        if isinstance(rd, (int, float)) and rd and abs(rd) <= 200 and (rd > 0) == (m.get('out') == 'win'): m['rd'] = rd; n += 1
    return n


_gm = lambda t, out, **k: dict({'src': 'inbox', 'mode': 'Competitive', 'scope': 's', 't': t, 'out': out}, **k)
_ms = {'a': _gm(1000, 'win'), 'b': _gm(5000, 'win'), 'c': _gm(9000, 'loss', mode='Quick Play'), 'inbox:d': _gm(20000, 'loss'), 'e': _gm(30000, 'win')}
assert give_points(_ms, {'d': {'ln': {'rpd': -18}}, 'x': {'matchId': 'e', 'ln': {'rpd': -5}}}, {'s': [{'t': 1100, 'rs': 3920, 'rd': 20.0}, {'t': 5000, 'rs': 3900, 'rd': -20.0}, {'t': 9000, 'rs': 3880, 'rd': -20.0}]}) == 2
assert (_ms['a']['rs'], _ms['a']['rsb'], _ms['inbox:d']['rd']) == (3920, 3900.0, -18) and not any('rd' in _ms[k] for k in 'bce')


def newest_rank(comp, at, seasons):
    """3.0.3: your rank and points: rivalstracker's when it has none from RivalsVision or read them later. The best peak of all stays."""
    if not seasons: return comp
    v = seasons[max(seasons)]
    if not v.get('score') or not v.get('rank'): return comp
    if comp and comp.get('score') and (at or 0) >= (v.get('at') or 0): return comp
    return {'name': v['rank'], 'level': v.get('level'), 'score': v['score'], 'peak': max([(comp or {}).get('peak') or 0] + [x.get('peakScore') or 0 for x in seasons.values()]), 'src': v.get('src') or 'rt'}


_r = {3: {'score': 3900, 'rank': 'Platinum II', 'level': 11, 'peakScore': 3950, 'at': 200}, 1: {'score': 1, 'rank': 'x', 'peakScore': 4100, 'at': 1}}
assert newest_rank(None, None, _r) == {'name': 'Platinum II', 'level': 11, 'score': 3900, 'peak': 4100, 'src': 'rt'} and newest_rank({'score': 5}, 300, _r) == {'score': 5} and newest_rank({'score': 5}, 100, _r)['score'] == 3900 and newest_rank({'score': 5}, 1, {}) == {'score': 5}


def saved_rank(comp, matches, scope):
    """3.0.3: no rank reading from anywhere, but your saved ranked games of this season carry points: the newest one is your rank.
    Without this HOME said Unranked and the countdown had no score while RANKED showed the rank from the same games."""
    if (comp or {}).get('score') or (comp or {}).get('name') or not scope: return comp
    g = [m for m in matches.values() if m.get('mode') == 'Competitive' and m.get('scope') == scope and isinstance(m.get('rs'), (int, float)) and m['rs'] >= 3000]
    if not g: return comp
    last = max(g, key=lambda m: m.get('t') or 0)
    return {'name': None, 'level': int((last['rs'] - 3000) // 100) + 1, 'score': last['rs'], 'peak': max([(comp or {}).get('peak') or 0] + [m['rs'] for m in g]), 'src': 'saved'}


_sg = {'a': {'mode': 'Competitive', 'scope': 's2', 't': 1, 'rs': 4300}, 'b': {'mode': 'Competitive', 'scope': 's2', 't': 2, 'rs': 4210.5}, 'c': {'mode': 'Competitive', 'scope': 's1', 't': 3, 'rs': 5000}, 'd': {'mode': 'Quick Play', 'scope': 's2', 't': 4}}
assert saved_rank({'name': None, 'score': None, 'peak': 0}, _sg, 's2') == {'name': None, 'level': 13, 'score': 4210.5, 'peak': 4300, 'src': 'saved'}
assert saved_rank({'score': 3900}, _sg, 's2') == {'score': 3900} and saved_rank(None, _sg, 's3') is None and saved_rank(None, _sg, None) is None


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
# proficiency pace: remember each hero's level; when it goes up, count the games and minutes played on that hero since
# the last reading. Real numbers from this player's own matches, nothing assumed about how many points a level needs.
hist.setdefault('prof', {})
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
# 3.0.3: a game in this list needs nothing from RivalsVision: season, mode, map type and "same game" are worked out here.
# The map numbers in a match ID (third part), checked on 116 past games: a map has one number in Quick Play, another in Competitive.
MAP_IDS = {'Quick Play': {'1286': 'Arakko', '1235': "Birnin T'Challa", '1317': 'Celestial Husk', '1217': 'Central Park', '1439': 'God Quarry',
                           '1101': 'Hall Of Djalia', '2041': 'Heart Of Heaven', '1287': "Hell's Heaven", '1309': 'Krakoa', '1411': 'Lower Manhattan',
                           '1201': 'Midtown', '1413': 'Museum of Contemplation', '1170': 'Royal Palace', '1034': 'Shin-Shibuya', '1148': 'Spider-Islands',
                           '1240': 'Symbiotic Surface', '1420': 'Thebes', '1032': 'Yggdrasill Path'},
           'Competitive': {'1311': 'Arakko', '1272': "Birnin T'Challa", '1292': 'Central Park', '1267': 'Hall Of Djalia', '2042': 'Heart Of Heaven',
                           '1288': "Hell's Heaven", '1230': 'Shin-Shibuya', '1318': 'Celestial Husk', '1434': 'Thebes', '1440': 'God Quarry',
                           '1310': 'Krakoa', '1421': 'Lower Manhattan', '1291': 'Midtown', '1418': 'Museum of Contemplation',
                           '1245': 'Spider-Islands', '1290': 'Symbiotic Surface', '1231': 'Yggdrasill Path'}}   # the same list as the collector's game_names.json
def from_match_id(mid):
    """(map, mode) of a match ID, ('', '') for a number not in the list."""
    p = str(mid or '').split('_')
    if len(p) == 5 and p[3] == '11001' and len(p[2]) == 7:
        for md in ('Quick Play', 'Competitive'):
            if p[2][:4] in (MAP_IDS.get(md) or {}): return MAP_IDS[md][p[2][:4]], md
    return '', ''
def season_starts(sj):
    """[(start in unix seconds, scope number, name)] oldest first, from data/season.json. Season n = number 2n, its second half 2n + 1."""
    import calendar
    rows = [(x.get('name'), x.get('start')) for x in (sj or {}).get('seasons') or []] + [((sj or {}).get(k) or {}).get('name') and (sj[k]['name'], sj[k].get('start')) for k in ('current', 'next')]
    out = {}
    for x in rows:
        m = re.fullmatch(r'Season (\d+)(\.5)?', str(x[0])) if x else None
        if not m or not x[1]: continue
        out[int(m.group(1)) * 2 + (1 if m.group(2) else 0)] = (calendar.timegm(time.strptime(str(x[1])[:10], '%Y-%m-%d')) + (9 * 3600), x[0])
    return sorted((t, n, nm) for n, (t, nm) in out.items())
def scope_at(t, matches, starts):
    """The season a game belongs to: of the saved games in the same season stretch the one that ended last before it, else the calendar.
    A season.json without the half-seasons can't tell 10 from 10.5, so a saved game near it (3 days) wins over the calendar."""
    prev = max((m for m in matches.values() if isinstance(m, dict) and (m.get('t') or 0) <= t and m.get('scope')), key=lambda m: m.get('t') or 0, default=None)
    cal = [x for x in starts if x[0] <= t]
    if not cal: return prev['scope'] if prev else ''
    num = lambda sc: int(re.sub(r'\D', '', str(sc).split('-s')[-1]) or 0)
    if prev and (prev.get('t') or 0) >= cal[-1][0] and num(prev['scope']) >= cal[-1][1]: return prev['scope']
    return '%s-s%d' % (str(prev['scope']).split('-s')[0] if prev else 'game-11001', cal[-1][1])
def same_kda(e, m): return m.get('k') is not None and (e.get('k'), e.get('d'), e.get('a')) == (m.get('k'), m.get('d'), m.get('a'))
def best_first(entries):
    """Two records of one game (the collector's and a screen reading): the better one is the game.
    The scoreboard's "blocked" is the damage you took (3 replay files and 48 rows against RivalsVision, 2026-12-24): one name for it."""
    for e in (entries or {}).values():
        if not isinstance(e, dict): continue
        for x in [e.get('ln')] + (e['lob'] if isinstance(e.get('lob'), list) else []):
            if isinstance(x, dict) and 'blk' in x: v = x.pop('blk'); x.setdefault('tk', v)
    return sorted((entries or {}).items(), key=lambda kv: -((kv[1].get('q') if isinstance(kv[1], dict) else 0) or 0))
def inbox_games(entries, matches, role_of, starts=(), maps=()):
    out = {}
    spell = {re.sub(r'[^a-z0-9]', '', str(x.get('n')).lower()): x for x in maps or [] if isinstance(x, dict)}
    for key, e in best_first(entries):
        if not isinstance(e, dict): continue
        try:
            t = int(e.get('t') or 0); dur = float(e.get('dur'))
            k, d, a = int(e.get('k')), int(e.get('d')), int(e.get('a'))
        except (TypeError, ValueError):
            continue
        h = str(e.get('hero') or '')[:4]
        if t <= 0 or dur <= 0 or len(h) != 4: continue
        mid = str(e.get('matchId') or '')
        # you can't end two games within 120 s, so the hero doesn't have to match (after a swap two sources name different ones).
        # A time you typed yourself is only a guess: there it does.
        if (mid and (mid in matches or mid in out)) or any(abs((m.get('t') or 0) - t) <= 120 and (not e.get('typed') or str(m.get('hero') or '')[:4] == h) for m in list(matches.values()) + list(out.values()) if isinstance(m, dict)):
            continue
        # 2.1: a game you typed a time for, found in the match list since (same hero, K/D/A and length within 36 h): the app joins them at its next start
        if e.get('typed') and any(abs((m.get('t') or 0) - t) <= 36 * 3600 and str(m.get('hero') or '')[:4] == h and (m.get('k'), m.get('d'), m.get('a')) == (k, d, a) and abs((m.get('dur') or 0) - dur) <= 20 for m in matches.values() if isinstance(m, dict)):
            continue
        out_ = e.get('out') if e.get('out') in ('win', 'loss', 'draw') else 'loss'
        # 2.0.2 fix: the full saved-game shape (season scope, segs, hero source), or later steps that read m['scope'] fail.
        # Season = the one of your last saved game that ended before it ('' when it's older than everything saved: All seasons only).
        # 3.0.3: with season.json the calendar says it when no saved game does. A known match ID is the game's own id, so tags, notes and
        # fixes stay with the game whoever lists it.
        imap, imode = from_match_id(mid); mp = e.get('map') or imap; mode = e.get('mode') or 'Other'
        if mode == 'Other' and imode: mode = imode
        known = spell.get(re.sub(r'[^a-z0-9]', '', mp.lower())) or {}
        out[mid if re.fullmatch(r'[0-9_]{8,80}', mid) else 'inbox:' + str(key)] = {
                                    'scope': scope_at(t, matches, starts), 'mode': mode, 'hero': h, 'role': role_of(h) or '', 'win': out_ == 'win', 'out': out_,
                                    'k': k, 'd': d, 'a': a, 't': t, 'map': known.get('n') or mp, 'mm': known.get('mode') or '', 'dur': dur, 'aw': own_award(e), 'ts': team_score(e, known.get('mode'), out_), 'src': 'inbox', 'rp': False,
                                    'segs': [{'id': h, 'w': 1.0}], 'heroSrc': 'listed', 'rvHero': h, 'rvRole': role_of(h) or '',
                                    'srcKind': e.get('kind') or '', 'srcName': e.get('name') or '', **({'durq': 1} if e.get('durq') else {})}
    return out
def import_games(b, matches, role_of, starts, maps):
    """Your imported past games this list doesn't have, in the same shape, with the rank points the import knew. Events (no map, no mode) and games without a hero, length or K/D/A stay out."""
    rows = {str(g['id']): g for g in (b or {}).get('games') or [] if isinstance(g, dict) and g.get('id') and g.get('mode') in ('Quick Play', 'Competitive')}
    ent = {}
    for i, g in rows.items():
        st = re.fullmatch(r'(\d)-(\d)', str(g.get('score_text') or ''))
        ent[i] = {'t': g.get('t'), 'dur': g.get('dur'), 'hero': g.get('hero'), 'k': g.get('k'), 'd': g.get('d'), 'a': g.get('a'), 'map': g.get('map'), 'mode': g['mode'], 'out': g.get('result'), 'matchId': i, 'kind': 'import', 'ts': [int(st.group(1)), int(st.group(2))] if st else None}
    out = inbox_games(ent, matches, role_of, starts, maps)
    for i, m in out.items():
        g = rows.get(i) or {}
        if g.get('award') in ('MVP', 'SVP'): m['aw'] = g['award']
        if g.get('place'): m['pl'] = float(g['place'])
        if m['mode'] == 'Competitive' and g.get('score') and isinstance(g.get('add'), (int, float)):
            m.update(rs=g['score'], rd=g['add'], rsb=round(g['score'] - g['add'], 1))
            if isinstance(g.get('level'), int) and 1 <= g['level'] <= len(RT_LEVELS): m.update(rl=g['level'], rn=RT_LEVELS[g['level'] - 1])
    return out
def own_award(e):
    """MVP / SVP when the mark stood beside your row on the end scoreboard, else ''."""
    return next((r['aw'] for r in e.get('lob') or [] if isinstance(r, dict) and r.get('me') and r.get('aw') in ('MVP', 'SVP')), '')
def team_score(e, map_mode, result):
    """[yours, theirs] rounds won: what the collector sent, or for a Domination game (best of three) from its rounds. None = not known."""
    ts = e.get('ts')
    if isinstance(ts, list) and len(ts) == 2 and all(type(x) is int and 0 <= x <= 9 for x in ts): return ts
    rd = e.get('rounds') or []
    if map_mode != 'Domination' or result not in ('win', 'loss') or len(rd) not in (2, 3) or rd[-1].get('w') != (1 if result == 'win' else 0): return None
    return [2, len(rd) - 2] if result == 'win' else [len(rd) - 2, 2]
assert team_score({'rounds': [{'at': 0}, {'at': 9, 'w': 1}]}, 'Domination', 'win') == [2, 0] and team_score({'rounds': [{'at': 0}, {'at': 5}, {'at': 9, 'w': 0}]}, 'Domination', 'loss') == [1, 2]
assert team_score({'rounds': [{'at': 0}, {'at': 9}]}, 'Convoy', 'win') is None and team_score({'ts': [3, 1]}, 'Convoy', 'win') == [3, 1] and team_score({}, 'Domination', 'win') is None
assert own_award({'lob': [{'me': 0, 'aw': 'MVP'}, {'me': 1, 'aw': 'SVP'}]}) == 'SVP' and own_award({'lob': [{'me': 0, 'aw': 'MVP'}]}) == ''
def inbox_uid(key, e, matches):
    """The saved game an inbox record belongs to: the inbox game itself, the same matchId, or the same hero ending within 120 s. None = none."""
    h = str(e.get('hero') or '')[:4]; t = e.get('t') or 0; mid = str(e.get('matchId') or '')
    return 'inbox:' + str(key) if 'inbox:' + str(key) in matches else mid if mid and mid in matches else next(
        (u for u, m in matches.items() if isinstance(m, dict) and abs((m.get('t') or 0) - t) <= 120 and (str(m.get('hero') or '')[:4] == h or same_kda(e, m))), None)
def inbox_lobbies(entries, matches, have, role_of):
    """The other players of a game the collector or a replay file read, as averages per role and per 10 minutes, the same shape as
    match-stats.json: {match uid: {'lobby': {role: {n, k, d, ...}}}}. Only for this build, never saved; no heroes, no names, no rows.
    Games match-stats.json already has, and 18v18, are skipped. A number nobody read is missing, never 0. A player without a hero, or who changed role in the game, is left out."""
    out = {}
    for key, e in best_first(entries):
        if not isinstance(e, dict) or not isinstance(e.get('lob'), list) or is_grind(e): continue
        dur = e.get('dur'); u = inbox_uid(key, e, matches)
        if not u or u in have or u in out or not isinstance(dur, (int, float)) or dur < 120: continue
        acc = {}
        for x in e['lob']:
            if not isinstance(x, dict) or x.get('me') == 1: continue
            roles = {role_of(str(h)) if str(h)[:4] != '1057' else None for h in x.get('h') or []}   # Deadpool: the version isn't known
            if len(roles) != 1 or None in roles or '' in roles: continue
            L = acc.setdefault(roles.pop(), {'n': 0, 'v': {}}); L['n'] += 1
            for k in IE_STATS:
                if isinstance(x.get(k), (int, float)): L['v'].setdefault(k, []).append(x[k])
        if acc: out[u] = {'lobby': {r: dict({k: round(sum(v) / len(v) / (dur / 600.0), 2) for k, v in L['v'].items()}, n=L['n'], nk={k: len(v) for k, v in L['v'].items()}) for r, L in acc.items()}}
    return out
def inbox_ults(entries):
    """Your own ults in the games where your ult and your kills were read, newest first: [(used, with a kill in the next 8 s)].
    18v18 and healers are left out: a healer's ult saves people, which kills can't show."""
    out = []
    for e in sorted((x for x in (entries or {}).values() if isinstance(x, dict) and not is_grind(x)), key=lambda x: -(x.get('t') or 0)):
        ev = e.get('ev') if isinstance(e.get('ev'), dict) else {}
        used, hit = ev.get('ultU'), ev.get('ultHit')
        if (byid.get(str(e.get('hero') or '')[:4]) or {}).get('role') == 'Strategist': continue
        if isinstance(used, (int, float)) and used > 0 and isinstance(hit, (int, float)): out.append((int(used), min(int(hit), int(used))))
    return out
def first_deaths(e):
    """3.0.3: how often you were your team's first to die in a fight, as a share pulled toward 1 in 6 (what it is for six equal players):
    (yours + 1) / (fights with a death on your side + 6). None without your row, or with under 80 % of the match's kills known."""
    lob, kl, ft, sn = (e.get(x) for x in ('lob', 'kl', 'ft', 'seen'))
    if not (isinstance(lob, list) and isinstance(kl, list) and isinstance(ft, list) and ft): return None
    me = next((i for i, x in enumerate(lob) if isinstance(x, dict) and x.get('me') == 1), None)
    if me is None: return None
    if isinstance(sn, dict) and not (isinstance(sn.get('of'), (int, float)) and sn['of'] > 0 and (sn.get('kills') or 0) >= 0.8 * sn['of']): return None
    n = mine = 0
    for f in ft:
        first = next((x for x in kl if isinstance(x, list) and len(x) >= 4 and x[1] == -1 and f['s'] - 0.05 <= x[0] <= f['e'] + 0.05), None)
        if first: n += 1; mine += first[3] == me
    return round((mine + 1) / (n + 6.0), 3)
def inbox_lines(entries, matches):
    """2.0.2: the collector's own stat line ('ln' in data/inbox-matches.json) for each saved game it belongs to, in ocr_lines' shape:
    {match uid: {'src': 'ocr' | 'stats', 'me': {k, d, a, dmg, heal, tk[, fh]}}}. 'stats' only with final hits (a full line).
    Same game = the inbox game itself ('inbox:' + key), the same matchId, or the same hero ending within 120 s. A K/D/A-only
    record gives no line (it stays a K/D/A score). Read only: history.json is never written."""
    out = {}
    for key, e in best_first(entries):
        if not isinstance(e, dict) or not isinstance(e.get('ln'), dict): continue
        ln = e['ln']
        if not any(isinstance(ln.get(x), (int, float)) for x in ('dmg', 'heal')): continue
        u = inbox_uid(key, e, matches)
        if not u or u in out: continue
        try: me = {'k': float(e['k']), 'd': float(e['d']), 'a': float(e['a'])}
        except (KeyError, TypeError, ValueError): continue
        for a in ('dmg', 'heal', 'tk', 'fh'):
            if isinstance(ln.get(a), (int, float)): me[a] = float(ln[a])
        swapped = len(e.get('hs') or []) > 1 or len((matches.get(u) or {}).get('segs') or []) > 1   # then the scoreboard's accuracy isn't the whole game's
        if isinstance(ln.get('acc'), (int, float)) and 0 < ln['acc'] <= 100 and not swapped: me['acc'] = round(ln['acc'] / 100.0, 3)   # 3.0.3: shares, like the older saved lines
        fd = first_deaths(e)
        if fd is not None: me['fds'] = fd
        out[u] = {'src': 'stats' if 'fh' in me and 'dmg' in me else 'ocr', 'me': me, 'via': 'inbox'}
    return out
def inbox_shares(entries, matches):
    """3.0.2: {match uid: [{'id', 'w'}]} for the games whose heroes the collector timed ('hs'). Same game = the inbox game itself,
    the same matchId, or a game ending within 120 s that has one of these heroes."""
    out = {}
    for key, e in best_first(entries):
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
    g = {'lob': [{'me': 0}, {'me': 1}], 'ft': [{'s': 10, 'e': 30}, {'s': 50, 'e': 60}, {'s': 90, 'e': 99}], 'kl': [[9, -1, 7, 1, '', ''], [12, 1, 0, 7, '', ''], [13, -1, 7, 1, '', ''], [14, -1, 7, 0, '', ''], [55, -1, 7, 0, '', '']]}
    assert first_deaths(g) == round(2 / 8.0, 3) and first_deaths(dict(g, seen={'kills': 7, 'of': 10})) is None and first_deaths(dict(g, seen={'kills': 8, 'of': 10})) == 0.25 and first_deaths({'lob': [{'me': 0}], 'ft': g['ft'], 'kl': g['kl']}) is None
    a = inbox_lines({'a': {'t': 1000, 'hero': '1015', 'k': 4, 'd': 2, 'a': 1, 'ln': {'dmg': 9, 'acc': 35, 'blk': 7}}}, {'x': {'t': 1000, 'hero': '1036', 'k': 4, 'd': 2, 'a': 1}})
    b = inbox_lines({'a': {'t': 1000, 'hero': '1015', 'k': 4, 'd': 2, 'a': 1, 'ln': {'dmg': 9, 'acc': 35}, 'hs': [{'id': '1015', 'w': 0.5}, {'id': '1036', 'w': 0.5}]}}, {'x': {'t': 1000, 'hero': '1036', 'k': 4, 'd': 2, 'a': 1}})
    assert 'acc' not in b['x']['me'], b   # a hero swap
    assert a['x']['me']['acc'] == 0.35 and a['x']['me']['tk'] == 7.0, a   # the same numbers at the same time are the same game, whatever hero each source names
_check_inbox_lines()
def _check_import_games():
    g = {'id': '55_1_1267100_11001_11', 't': 5000, 'dur': 600, 'hero': '1036', 'k': 9, 'd': 2, 'a': 1, 'map': None, 'mode': 'Competitive', 'result': 'win', 'score': 3920.4, 'add': 20.0, 'level': 10, 'award': 'MVP', 'place': 1, 'score_text': '2-1'}
    b = {'games': [g, dict(g, id='55_2_1267100_11001_11', t=9000, dur=None), dict(g, id='55_3_1399100_11001_11', t=12000, mode='Other'), dict(g, id='55_4_1267100_11001_11', t=20000)]}
    got = import_games(b, {'x': {'t': 20050, 'hero': '1036'}}, lambda h: 'Duelist', [(100, 23, 'Season 11.5')], [])
    m = got.get(g['id']) or {}
    assert list(got) == [g['id']] and (m['rs'], m['rd'], m['rsb'], m['rn'], m['aw'], m['ts'], m['win'], m['scope']) == (3920.4, 20.0, 3900.4, 'Platinum III', 'MVP', [2, 1], True, 'game-11001-s23'), got
    assert import_games({}, {}, lambda h: '', [], []) == {}
_check_import_games()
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
    # 3.0.3: nothing saved by anyone else, a known match ID, and a game another source lists under another hero
    st = season_starts({'seasons': [{'name': 'Season 10', 'start': '2026-09-11'}, {'name': 'Season 11', 'start': '2026-11-13'}], 'current': {'name': 'Season 11.5', 'start': '2026-12-11T09:00:00Z'}, 'next': {'name': 'Season 12', 'start': '2027-01-08T09:00:00Z'}})
    assert [x[1:] for x in st] == [(20, 'Season 10'), (22, 'Season 11'), (23, 'Season 11.5'), (24, 'Season 12')], st
    t0 = st[2][0] + 5000; mid = '5517723_1797567105_%s100_11001_11' % '1267'; g = {'t': t0, 'hero': '1036', 'k': 1, 'd': 1, 'a': 1, 'dur': 600, 'mode': 'Other', 'map': 'hall of djalia', 'matchId': mid}
    got = inbox_games({'a': g, 'b': dict(g, matchId=None, t=t0 - 40 * 86400), 'c': dict(g, matchId=None, t=t0 + 9000, dur=0), 'd': dict(g, matchId=None, t=t0 + 9000, durq=1, q=1), 'e': dict(g, matchId=None, t=t0 + 9100, q=12, hero='1015'), 'f': dict(g, matchId=None, t=t0 + 9050, q=2, typed=True)}, {}, lambda h: 'Duelist', st, [{'n': 'Hall Of Djalia', 'mode': 'Convergence'}])
    assert set(got) == {mid, 'inbox:b', 'inbox:e', 'inbox:f'} and got[mid]['scope'] == 'game-11001-s23' and got['inbox:b']['scope'] == 'game-11001-s20', got
    assert got[mid]['map'] == 'Hall Of Djalia' and got[mid]['mm'] == 'Convergence' and got[mid]['mode'] == 'Competitive'
    assert scope_at(t0, {'x': {'t': t0 - 50, 'scope': 'game-7-s23'}}, st) == 'game-7-s23' and scope_at(st[3][0] + 5, {'x': {'t': t0, 'scope': 'game-7-s23'}}, st) == 'game-7-s24'
    assert inbox_games({'a': dict(g, matchId=None, hero='1015')}, {'x': {'t': t0 + 90, 'hero': '1036'}}, lambda h: '') == {} and len(inbox_games({'a': dict(g, matchId=None, hero='1015', typed=True)}, {'x': {'t': t0 + 90, 'hero': '1036'}}, lambda h: '')) == 1
_INBOX_KEYS = []
try: SEASONS = season_starts(season_file())
except Exception as ex: SEASONS = []; print('  season dates skipped:', ex)
try:
    _ig = inbox_games(load_json(os.path.join(HERE, 'data', 'inbox-matches.json'), {}), hist.get('matches') or {},
                      lambda h: next((x.get('role') for x in heroes if x.get('id') == h), ''), SEASONS, (saved_section('sec:maps') or {}).get('v') or [])
    if _ig:
        hist.setdefault('matches', {}).update(_ig); _INBOX_KEYS = list(_ig)
        print('  inbox games added for this build:', len(_ig))
except Exception as ex:
    print('  inbox games skipped:', ex)
try:
    _im = import_games(BASE, hist.get('matches') or {}, lambda h: next((x.get('role') for x in heroes if x.get('id') == h), ''), SEASONS, (saved_section('sec:maps') or {}).get('v') or [])
    if _im:
        hist.setdefault('matches', {}).update(_im); _INBOX_KEYS += list(_im)   # like the inbox games: they stay in the collector's file, not in history.json
        print('  imported past games added for this build:', len(_im))
except Exception as ex:
    print('  imported games skipped:', ex)
SEEN_SEASONS = own_seasons(rt_seasons(), BASE.get('seasons'), READS, SEASONS)
# 3.0.3: no profile from RivalsVision (off, unreachable, or never there): your own games, rivalstracker's rank and the levels saved on this PC
# make one. Without any of those there is none, and the app asks for your UID as before.
def own_prof(levels, reads, tiers):
    """[{'id', 'lv', 't'}] highest first: per hero the highest level saved here. levels = history's 'prof', reads = data/prof-readings.json."""
    lv = {str(h): int(x.get('lv') or 0) for h, x in (levels or {}).items() if isinstance(x, dict)}
    for h, xs in (reads or {}).items():
        for x in xs if isinstance(xs, list) else []:
            if isinstance(x, dict) and isinstance(x.get('lv'), (int, float)): lv[str(h)] = max(lv.get(str(h), 0), int(x['lv']))
    name = lambda n: next((t[0] for t in reversed(tiers) if n >= t[1]), '')
    return sorted(({'id': h, 'lv': n, 't': name(n)} for h, n in lv.items() if n > 0), key=lambda x: (-x['lv'], x['id']))
assert own_prof({'1036': {'lv': 12}, '1059': {'lv': 0}}, {'1036': [{'lv': 11}], '1048': [{'lv': 20}, {'lv': 21}]}, [['Agent', 1, 4], ['Captain', 10, 14], ['Lord', 20, 24]]) == [{'id': '1048', 'lv': 21, 't': 'Lord'}, {'id': '1036', 'lv': 12, 't': 'Captain'}]
OWN_PLAYER = player is None and bool(hist.get('matches') or (pid and SEEN_SEASONS))
if OWN_PLAYER:
    print('  profile from your own games')
    fin_ratio = own_fin_ratio(load_json(os.path.join(HERE, 'data', 'inbox-matches.json'), {}))
    hs = {}
    player = {'heroes': [], 'comp': {'name': None, 'level': None, 'score': None, 'peak': 0},
              'finRatio': round(fin_ratio, 3) if fin_ratio else None, 'heroStats': hs, 'statsScope': '', 'srcAt': {}, 'own': True,
              'prof': own_prof(hist.get('prof'), load_json(os.path.join(HERE, 'data', 'prof-readings.json'), {}),
                               [['Agent', 1], ['Knight', 5], ['Captain', 10], ['Centurion', 15], ['Lord', 20], ['Count', 25], ['Colonel', 30], ['Warrior', 35], ['Elite', 40], ['Guardian', 45], ['Champion', 50]])}
    if CFG.get('player_name') or rt_name(): player['name'] = str(CFG.get('player_name') or rt_name())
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
    # Quick Play per hero this season: RivalsVision only totals ranked by hero, so these come from the
    # quick play matches Timestream has saved (every refresh adds the newest ones)
    # the calendar and your saved games say which season it is
    cur_sc = scope_at(time.time(), hist['matches'], SEASONS) or max((m.get('scope') for m in hist['matches'].values() if m.get('scope')), key=lambda x: int(re.sub(r'\D', '', x.split('-s')[-1]) or 0), default=None)
    live_sc = cur_sc
    _newest = max((m['scope'] for m in hist['matches'].values() if m.get('scope')), key=lambda x: int(re.sub(r'\D', '', x.split('-s')[-1]) or 0), default=None)
    if _newest and live_sc and int(re.sub(r'\D', '', _newest.split('-s')[-1]) or 0) > int(re.sub(r'\D', '', live_sc.split('-s')[-1]) or 0): live_sc = _newest
    for _n in {int(re.sub(r'\D', '', x.split('-s')[-1]) or 0): x for x in {m.get('scope') for m in hist['matches'].values()} | {cur_sc, live_sc} if x}.items():
        hist['names'].setdefault(_n[1], f"Season {_n[0] // 2}" + ('.5' if _n[0] % 2 else ''))
    if OWN_PLAYER:   # totals saved while RivalsVision was there, until your own list has as many games on that hero
        for _h, _e in (hist.get('rich') or {}).get(cur_sc, {}).items():
            if _e.get('g', 0) > sum(1 for m in hist['matches'].values() if m.get('mode') == 'Competitive' and m.get('scope') == cur_sc and str(m.get('hero'))[:4] == _h): hs[_h] = dict(_e)
        player['statsScope'] = hist['names'].get(live_sc, '') if live_sc else ''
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
            if m.get('mode') != 'Competitive' or m.get('scope') != cur_sc:
                continue
            e = extra.setdefault(m['hero'][:4], {'g': 0, 'w': 0, 'l': 0, 'pt': 0, 'k': 0, 'd': 0, 'a': 0, 'top': None, 'src': 'saved'})
            e['g'] += 1; e['w'] += 1 if m.get('win') else 0; e['l'] += 1 if m.get('out') == 'loss' else 0
            e['pt'] += m.get('dur') or 0; e['k'] += m['k']; e['d'] += m['d']; e['a'] += m['a']
        for hid, e in extra.items():
            if e['g'] <= (hs.get(hid) or {}).get('g', 0): continue   # 3.0.3: your own list wins as soon as it has more games on the hero
            mins = e['pt'] / 60
            if mins >= 20:
                e['kos10'], e['ast10'] = round(e['k'] / mins * 10, 2), round(e['a'] / mins * 10, 2)
                if fin_ratio: e['fin10'] = round(e['kos10'] * fin_ratio, 2)
            e['kda'] = round((e['k'] + e['a']) / max(1, e['d']), 2)
            g = max(1, e['g']); e['k'], e['d'], e['a'] = round(e['k'] / g, 1), round(e['d'] / g, 1), round(e['a'] / g, 1)
            hs[hid] = e
    player['rankedCover'] = {'rv': rv_games, 'saved': sum(e['g'] for e in hs.values() if e.get('src')), 'of': 0}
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
    for hid in sorted(set(hs) | set(qs)):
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
    # rivalstracker.com: ranked games, wins, rank and peak for EVERY season since Season 0 (RivalsVision's public page starts at 9.5).
    # PC set only ("1001" + season number, the same number as RivalsVision's scope "-s<n>"; checked: Season 11 = 40 games there, 38 on
    # RivalsVision). Seasons before 5 have wins but no game count. Where rivalstracker has more games than RivalsVision, its numbers win.
    rt_realm = 'game-11001'
    _rts = SEEN_SEASONS   # rivalstracker's, your import and what the collector read off your screen: the newest wins
    player['comp'] = newest_rank(player.get('comp'), (player.get('srcAt') or {}).get('profile'), _rts)   # 3.0.3: rank points from whoever read them last
    player['comp'] = saved_rank(player.get('comp'), hist['matches'], live_sc)
    player['rank'] = (player['comp'] or {}).get('name') or player.get('rank')
    player['rtSeasons'] = len(_rts)   # 0: the Stats page shows how to get them (rivalstracker profile, press Update once)
    for n, v in _rts.items():
        sc = f"{rt_realm}-s{n}"
        keep_point(hist.setdefault('rtPoints', {}).setdefault(sc, []), v)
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
    for r in READS:
        _n = max((x for x in SEASONS if x[0] <= r['t']), default=(0, 0))[1]
        if _n: keep_point(hist.setdefault('rtPoints', {}).setdefault(f"{rt_realm}-s{_n}", []), {'at': int(r['t']), 'score': r['score'], 'diff': r['delta']})
    _gp = give_points(hist.get('matches') or {}, load_json(os.path.join(HERE, 'data', 'inbox-matches.json'), {}), hist.get('rtPoints') or {})
    if _gp: print('  rank points put on collected games:', _gp)
    # 3.0.3: ranked games of your own list that no site has counted yet
    for sc in {m.get('scope') for m in hist['matches'].values() if m.get('scope')}:
        mine_ = [m for m in hist['matches'].values() if m.get('scope') == sc and m.get('mode') == 'Competitive']
        a = hist['acct'].setdefault(sc, {})
        if len(mine_) > (a.get('matches') or 0):
            w_, l_ = sum(1 for m in mine_ if m.get('win')), sum(1 for m in mine_ if m.get('out') == 'loss' or (m.get('out') == '' and not m.get('win')))
            a.update({'matches': len(mine_), 'wins': w_, 'losses': l_, 'src': 'saved'})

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
    # ---- Impact (beta): hist['impact'] holds the per-match numbers saved until 2026-12-23; only the fit below still uses them ----
    hist.setdefault('impact', {})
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
    if own:
        byh = {}
        for u, m in own: byh.setdefault(m['hero'][:4], []).append(est(m))
        player['impact'] = {
            'n': len(own), 'avg': avg([est(m) for _, m in own]),
            'win': avg([est(m) for _, m in own if m.get('win')]), 'loss': avg([est(m) for _, m in own if not m.get('win')]),
            'seq': [round(est(m), 2) for _, m in reversed(own)],  # oldest first
            'heroes': sorted([{'id': h, 'g': len(v), 'v': avg(v)} for h, v in byh.items()], key=lambda e: -e['g']),
            'fit': fit}
    player['recent'] = sorted([{'h': m['hero'][:4], 't': m.get('t') or 0, 'mode': m.get('mode') or '', 'map': m.get('map', ''), 'win': m.get('win'),
                                'out': m.get('out', ''), 'k': m['k'], 'd': m['d'], 'a': m['a'], 'aw': m.get('aw', ''), 'dur': m.get('dur', 0), 'sc': m.get('scope') or '',
                                'pl': m.get('pl'), 'rd': m.get('rd'), 'ts': m.get('ts') if isinstance(m.get('ts'), list) else None, 'id': u, 'rp': m.get('rp'), **({'durq': 1} if m.get('durq') else {})}   # match id + "has a replay" for the LIVE MATCH list (replay codes are fetched by the app)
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
        own_ = [e for e in from_matches(sc, 'ranked') if e]
        more_ = {e['id'][:4] for e in own_ if e['g'] > sum(x['g'] for x in hist['totals'][sc] if x['id'][:4] == e['id'][:4])}   # 3.0.3: played on since those totals were read
        ranked = [entry(x['id'], x['g'], x['w'], x['kda'], 'ranked', x.get('r', '')) for x in hist['totals'][sc] if x['id'][:4] not in more_] + \
            [e for e in own_ if e['id'][:4] not in have or e['id'][:4] in more_]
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

# proficiency tiers and their level ranges
prof_tiers = [['Agent', 1, 4], ['Knight', 5, 9], ['Captain', 10, 14], ['Centurion', 15, 19], ['Lord', 20, 24], ['Count', 25, 29],
              ['Colonel', 30, 34], ['Warrior', 35, 39], ['Elite', 40, 44], ['Guardian', 45, 49], ['Champion', 50, 70]]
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
        usual = {k: round(sum(m[k] for m in same) / len(same), 1) for k in ('k', 'd', 'a')} if len(same) >= 3 else None   # under 3 games isn't a usual
        recap = {k: last.get(k) for k in ('hero', 'mode', 'map', 'mm', 'win', 'out', 'k', 'd', 'a', 'dur', 'aw', 'pl', 'sw', 'ts', 'rs', 'rd', 'rn', 't')}
        recap.update({'role': hrole(last), 'usual': usual, 'usualN': len(same) if usual else 0, 'est': est_of(last), 'src': SRC_M})
        # 2. ranked rank score over time, from the saved rank changes (latest ranked season)
        rsc = [m for m in rk if m.get('rs') is not None]
        _mmr = rank_mmr(rank_run(rk), (player.get('comp') or {}).get('name'))   # 1.6.4: hidden MMR estimate from the ranked games still counting toward your score
        _run_ = rank_run(rk); _mmrNeed = {'w': sum(1 for m in _run_ if m.get('win') and m['rd'] > 0), 'l': sum(1 for m in _run_ if not m.get('win') and m['rd'] < 0), 'min': 3}   # 1.6.5: progress toward the estimate
        cur_rs = rsc[-1].get('scope') if rsc else None
        _pts = hist.get('rtPoints') or {}; _no = lambda sc: int(re.sub(r'\D', '', str(sc).split('-s')[-1]) or 0)   # 3.0.3: a season whose points only rivalstracker has read
        cur_rs = max([x for x in [cur_rs] + [k for k, v in _pts.items() if v] if x], key=_no, default=None)
        graph = [{'t': m.get('t') or 0, 'rs': m['rs'], 'rd': m.get('rd'), 'win': bool(m.get('win')), 'rn': m.get('rn') or ''}
                 for m in rsc if m.get('scope') == cur_rs]
        graph = with_points(graph, _pts.get(cur_rs) or [])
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
        def by_mapmode():
            # 3.0.3: a game saved without its map's mode gets it from the other games on that map, else its record by mode misses it
            of = {m['map']: m['mm'] for m in ms if m.get('map') and m.get('mm')}; blank = [m for m in ms if not m.get('mm') and of.get(m.get('map'))]
            for m in blank: m['mm'] = of[m['map']]
            try: return by('mm')
            finally:
                for m in blank: m['mm'] = ''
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
                'maps': by('map'), 'mapModes': by_mapmode(), 'queues': by('mode'),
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
ACC_PRIOR = {'Duelist': 0.39, 'Vanguard': 0.47, 'Strategist': 0.53}   # 3.0.3: typical accuracy, from 73 saved lobbies: a scoreboard doesn't show the others'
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
        cnt = {k: IE_PRIOR_N for k in IE_STATS}; acc = {k: v * IE_PRIOR_N for k, v in pr.items()}; real = 0
        for u, g in mstats.items():
            L = ((g or {}).get('lobby') or {}).get(role)
            if not L or not L.get('n'): continue
            wt = 1.0 if not mode or (modes or {}).get(u) == mode else 0.5
            real += L['n'] * wt
            for k in IE_STATS:   # a number a game doesn't have (a screen shows no damage taken) is left out, not counted as 0
                if L.get(k) is None: continue
                n_ = (L.get('nk') or {}).get(k, L['n']) * wt; cnt[k] += n_; acc[k] += L[k] * n_
        out[role] = {k: round(acc[k] / cnt[k], 2) for k in IE_STATS}
        ac = [(g['lobby'][role]['acc'], g['lobby'][role]['n']) for g in mstats.values() if (((g or {}).get('lobby') or {}).get(role) or {}).get('acc')]
        out[role]['acc'] = round((ACC_PRIOR[role] * IE_PRIOR_N + sum(a * n for a, n in ac)) / float(IE_PRIOR_N + sum(n for _, n in ac)), 3)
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
    why.append({'stats': 'your full scoreboard line', 'ocr': 'your end-of-match screen (no final hits)'}.get(src, 'kills, deaths, assists only'))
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
    tank = lambda tk: ie_score({'dur': 600}, {'dur': 600, 'src': 'stats', 'me': dict({'k': 20, 'd': 6, 'a': 7, 'fh': 8, 'dmg': 13000, 'heal': 1500}, **({'tk': tk} if tk is not None else {}))}, 'Vanguard', base)['s']
    assert tank(40000) > tank(24000) > tank(8000) and 45 <= tank(24000) <= 60, 'a tank is scored on damage taken'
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
def _check_inbox_lobbies():
    ro = lambda h: {'1036': 'Duelist', '1059': 'Duelist', '1053': 'Vanguard', '1047': 'Strategist', '1057': 'Duelist'}.get(h)
    row = lambda h, **kw: dict({'s': 0, 'me': 0, 'h': h, 'k': 10, 'd': 5, 'a': 2, 'dmg': 6000, 'heal': 0, 'blk': 9000}, **kw)
    g = {'t': 1000, 'hero': '1036', 'dur': 300, 'mode': 'Quick Play', 'lob': [row(['1036'], me=1, s=1, k=99), row(['1059'], fh=4), row(['1036'], k=20), row(['1053']), row([]), row(['1036', '1053']), row(['1057'])]}
    ms = {'a': {'t': 1060, 'hero': '1036'}, 'b': {'t': 9000, 'hero': '1036'}}
    got = inbox_lobbies({'x': g, 'y': dict(g, t=9000), 'z': dict(g, mode='18v18'), 'q': dict(g, t=99999)}, ms, {'b': {}}, ro)
    assert set(got) == {'a'} and set(got['a']['lobby']) == {'Duelist', 'Vanguard'}, got          # b is in match-stats.json already, q fits no saved game
    d = got['a']['lobby']['Duelist']
    assert d['n'] == 2 and d['k'] == 30 and d['dmg'] == 12000 and d['fh'] == 8 and d['nk']['fh'] == 1 and d['tk'] == 18000, d
    pr = IE_PRIOR['Duelist']; b = ie_base(got)['Duelist']
    assert b['tk'] == round((pr['tk'] * IE_PRIOR_N + 36000) / (IE_PRIOR_N + 2), 2) and b['n'] == 2, 'a scoreboard\'s blocked is damage taken: %r' % b
    assert b['fh'] == round((pr['fh'] * IE_PRIOR_N + 8) / (IE_PRIOR_N + 1), 2) and b['k'] == round((pr['k'] * IE_PRIOR_N + 60) / (IE_PRIOR_N + 2), 2), b
    full = {'m': {'lobby': {'Duelist': dict({k: 7.0 for k in IE_STATS}, n=4)}}}
    assert ie_base(full)['Duelist']['tk'] == round((pr['tk'] * IE_PRIOR_N + 28) / (IE_PRIOR_N + 4), 2)      # a full lobby counts as before
_check_inbox_lobbies()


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
            r = low = x.get('heal', 0) / b['heal']
            if r >= 1.3: add(True, 'Big healing', f"{fk(x.get('heal', 0))} healing per 10 min (typical {fk(b['heal'])})", r, 'heal')
            elif r <= 0.7: add(False, 'Low healing', f"{fk(x.get('heal', 0))} healing per 10 min (typical {fk(b['heal'])})", r, 'heal')
            hpd, bhpd = x.get('heal', 0) / max(x['d'], 0.6), b['heal'] / max(b['d'], 0.6)
            r = hpd / bhpd
            if r >= 1.5 and low > 0.7: add(True, 'Healing per life', f"{fk(hpd)} healing per death (typical {fk(bhpd)})", r)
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
# Tier 2 (opt-in): moments. Ones you type on a game (MATCH > LAST GAME > + MOMENT) and death causes on your replay notes, each worth a few points on top of the Tier 1 score, capped. Nothing is read from the game.
IE_CONF = {'stats': 'high', 'ocr': 'medium', 'kda': 'low'}
MOMENT_W = {'pick': 3, 'ult_win': 3, 'fight_win': 2, 'save': 2, 'fight_loss': -1, 'ult_waste': -2, 'first_death': -3, 'note': 0,
            # 1.6.8 Phase 5: your own death causes (tagged on a moment or a timestamped replay note). 'first_death' = picked first.
            'dc_staggered': -2, 'dc_traded': 0, 'dc_ult': -1, 'dc_position': -2, 'dc_caught': -2, 'dc_cooldowns': -1}
DEATH_KINDS = ('first_death', 'dc_staggered', 'dc_traded', 'dc_ult', 'dc_position', 'dc_caught', 'dc_cooldowns')
DEATH_MIN = 3   # tagged games before the top cause gets a tip (same gate as a ledger verdict)
MOMENT_CAP = 12


def own_stats(lines, lobs, matches, have, role_of):
    """3.0.3: your games as match-stats.json keeps them, made from your own lines, for the app's match page (game against usual and lobby):
    {match uid: {'t', 'dur', 'own': 1, 'me': {..., 'hero', 'role'}, 'lobby': {role: per 10 minutes}}}. Games in match-stats.json are left out.
    Only for data.json: nothing is written to match-stats.json."""
    out = {}
    for u, l in (lines or {}).items():
        m = (matches or {}).get(u)
        if u in (have or {}) or not isinstance(m, dict) or not m.get('hero'): continue
        h = str(m['hero'])
        out[u] = {'t': m.get('t') or 0, 'dur': m.get('dur') or 0, 'own': 1, 'me': dict(l['me'], hero=h[:4], role=m.get('role') or role_of(h) or ''), 'lobby': (lobs.get(u) or {}).get('lobby') or {}}
    return out
assert own_stats({'a': {'me': {'k': 1.0}}, 'b': {'me': {'k': 2.0}}, 'c': {'me': {}}}, {'a': {'lobby': {'Duelist': {'n': 2}}}}, {'a': {'t': 5, 'dur': 60, 'hero': '1036', 'role': 'Duelist'}, 'b': {'hero': '1036'}}, {'b': {}}, lambda h: '') == \
    {'a': {'t': 5, 'dur': 60, 'own': 1, 'me': {'k': 1.0, 'hero': '1036', 'role': 'Duelist'}, 'lobby': {'Duelist': {'n': 2}}}}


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
            out[best[1]] = {'src': 'ocr', 'me': {'k': n_('k'), 'd': n_('d'), 'a': n_('a'), 'dmg': n_('damage'), 'heal': n_('healing'), 'tk': n_('blocked')}}
    return out


def own_line(rv, ocr):
    """1.6.8 self-sustaining: your own end-of-match screen is the primary source for your own numbers. With both, RivalsVision's
    match page line is kept for what the screen doesn't show (final hits, accuracy, the lobby, duration) and your screen's
    K/D/A, damage, healing and damage taken replace its numbers. With one, that one; with neither, None."""
    if not rv: return ocr or None
    if not ocr: return rv
    out = dict(rv); me = dict(rv.get('me') or {})
    for k in ('k', 'd', 'a', 'dmg', 'heal', 'tk', 'fds'):
        v = (ocr.get('me') or {}).get(k)
        if isinstance(v, (int, float)) and (k in ('k', 'd', 'a') or v > 0): me[k] = v   # an unread (0) damage cell never wipes a real number
    out['me'] = me; out['own'] = 'screen'
    return out


def _check_own_line():
    rv = {'dur': 600, 'lobby': {'x': 1}, 'me': {'k': 10, 'd': 5, 'a': 3, 'dmg': 9000, 'heal': 0, 'tk': 100, 'fh': 4}}
    oc = {'src': 'ocr', 'me': {'k': 12, 'd': 4, 'a': 3, 'dmg': 0, 'heal': 0, 'tk': 900}}
    o = own_line(rv, oc)
    assert o['me'] == {'k': 12, 'd': 4, 'a': 3, 'dmg': 9000, 'heal': 0, 'tk': 900, 'fh': 4} and o['lobby'] == {'x': 1} and o['own'] == 'screen', o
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


def moment_adjust(mine_, marks=None):
    """Tier 2: mine_ = moments you typed on one game [{at, k, n}],
    marks = your timestamped replay notes [{at, n, dc}] (1.6.8: a note tagged with a death cause counts like a moment).
    Returns {'d': points added (capped), 'n': count, 'list': [{at, k, n, p, src}]} or None when the game has none."""
    lst = []
    for x in mine_ or []:
        k = x.get('k') if x.get('k') in MOMENT_W else 'note'
        lst.append({'at': x.get('at') or '', 'k': k, 'n': (x.get('n') or '')[:200], 'p': MOMENT_W[k], 'src': 'you'})
    for x in marks or []:
        if isinstance(x, dict) and x.get('dc') in DEATH_KINDS:
            lst.append({'at': x.get('at') or '', 'k': x['dc'], 'n': (x.get('n') or '')[:200], 'p': MOMENT_W[x['dc']], 'src': 'note'})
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
    assert list(o) == ['a'] and o['a']['me']['k'] == 10 and o['a']['me']['tk'] == 4000 and o['a']['src'] == 'ocr', o
    assert ocr_lines(sc, ms_, '') == {} and ocr_lines(sc, ms_, 'nobody') == {}
    a = moment_adjust([{'at': '1:10', 'k': 'pick'}, {'at': '3:00', 'k': 'first_death'}, {'k': 'bogus', 'n': 'x'}])
    assert a['d'] == 0 and a['n'] == 3 and a['list'][2]['k'] == 'note', a
    b_ = moment_adjust(None, [{'at': '2:10', 'n': 'x', 'dc': 'dc_staggered'}, {'at': '3:00', 'n': 'plain note'}])
    assert b_['d'] == -2 and b_['n'] == 1 and b_['list'][0]['src'] == 'note', b_
    assert moment_adjust([{'k': 'pick'}] * 9)['d'] == MOMENT_CAP and moment_adjust(None) is None
    # deaths count against you: the same game with more deaths scores lower
    base = {'Duelist': {'k': 15, 'd': 7.5, 'a': 3, 'fh': 7, 'dmg': 11000, 'tk': 7000, 'heal': 50}}
    g1 = ie_score({'dur': 600, 'k': 15, 'd': 3, 'a': 3}, None, 'Duelist', base)['s']
    g2 = ie_score({'dur': 600, 'k': 15, 'd': 12, 'a': 3}, None, 'Duelist', base)['s']
    assert g1 > 50 > g2, (g1, g2)
    oc = ie_score({'dur': 600}, {'src': 'ocr', 'me': {'k': 15, 'd': 7.5, 'a': 3, 'dmg': 11000, 'tk': 7000, 'heal': 50}}, 'Duelist', base)
    assert oc['src'] == 'ocr' and 45 <= oc['s'] <= 55, oc


# ---------- 1.6.5 local 7-area grader + personal ledger ----------
# Seven areas, graded by Timestream from YOUR saved games only: each game's per-10-minute line
# against a blended baseline = 60% the same role in your own lobbies (players at your rank) + 40% your own rolling median on
# that role (last 30 games). Deaths and (except Vanguards) damage taken count against you. The grade is your last 10 games.
GRADE_AREAS = [('aim', 'Aim'), ('target', 'Target priority'), ('fights', 'Fight contribution'), ('ults', 'Ultimates'),
               ('utility', 'Abilities and utility'), ('pos', 'Positioning'), ('surv', 'Survival')]
GRADE_MIN = 5          # games with a full stat line before an area is graded
LEDGER_MIN = 3         # games before a ledger row gets a verdict
LEDGER_MIN_ENEMY = 5   # 3.0.3 (user 2026-12-23): an enemy hero needs more games, 2 of 3 won isn't "strong"
assert LEDGER_MIN == 3, 'the user\'s gate: 3 games for a verdict'   # 1.6.8 Phase 4 keeps the sample gates


def _area_val(area, role, me, mins10):
    """Your value for one area in one game, whether lower is better, and what it was made from. None when the game has no number for it.
    Damage taken is what the scoreboard calls blocked. Without it, how often you were the first to die stands in for positioning."""
    p10 = lambda k: (me.get(k) or 0) / mins10 if k in me else None
    if area == 'aim': return (me.get('acc'), False, 'acc') if isinstance(me.get('acc'), (int, float)) and me.get('acc') > 0 else None
    if area == 'target': return (p10('fh'), False, 'fh') if 'fh' in me else None
    if area == 'fights': return ((me.get('k') or 0) / mins10 + (me.get('a') or 0) / mins10, False, 'ka')
    if area == 'utility':
        k = {'Strategist': 'heal', 'Vanguard': 'tk'}.get(role, 'dmg')
        return (p10(k), False, k) if k in me else None
    if area == 'pos':
        if role == 'Vanguard' and 'tk' in me: return ((me.get('tk') or 0) / max(1.0, me.get('d') or 0), False, 'tk')   # damage soaked per death
        if 'tk' in me: return (p10('tk'), True, 'tk')
        return (me['fds'], True, 'fds') if 'fds' in me else None
    if area == 'surv': return (p10('d'), True, 'd')
    return None


def _peer_val(area, role, L, by=''):
    if by == 'fds': return 1 / 6.0
    if not L: return None
    if area == 'aim': return L.get('acc') or None
    if area == 'target': return L.get('fh') or None
    if area == 'fights': return (L.get('k') or 0) + (L.get('a') or 0) or None
    if area == 'utility': return L.get(by) or None
    if area == 'pos': return (L.get(by) or 0) / max(0.5, L.get('d') or 0) or None if role == 'Vanguard' else L.get(by) or None
    if area == 'surv': return L.get('d') or None
    return None


def local_grades(games, base, own_ults=None):
    """games: newest first, [{'role', 'dur', 'me': {...}, 'lobby': {role: per-10 line}}]. Returns per area
    {'k', 'l', 'score' 0-100 or None, 'grade', 'n', 'src'}.
    own_ults: inbox_ults(...). Ultimates has its own plain rule, because nothing says what other players' ults do: the score is the share of
    your ults that got a kill within 8 s, over your last 10 games with ults read ('u' used, 'hit' with a kill, 'g' games counted)."""
    import math
    def _median(xs):   # no statistics module: the public build ships a trimmed Python
        xs = sorted(xs); n = len(xs)
        return None if n == 0 else xs[n // 2] if n % 2 else (xs[n // 2 - 1] + xs[n // 2]) / 2.0
    out = []
    for key, label in GRADE_AREAS:
        row = {'k': key, 'l': label, 'score': None, 'grade': '', 'n': 0, 'src': 'local'}
        if key == 'ults':   # from the collector and replay files
            if own_ults:
                last = own_ults[:10]; used, hit = sum(x[0] for x in last), sum(x[1] for x in last)
                row.update(n=len(own_ults), g=len(last), u=used, hit=hit)
                if len(own_ults) >= GRADE_MIN:
                    sc = int(round(100.0 * hit / used)); row.update(score=sc, grade='A' if sc >= 75 else 'B' if sc >= 60 else 'C' if sc >= 45 else 'D' if sc >= 30 else 'F')
            out.append(row); continue
        vals = []   # (value, lower_better, role, peer)
        for g in games:
            mins10 = (g.get('dur') or 0) / 600.0
            if mins10 < 0.2: continue
            av = _area_val(key, g['role'], g['me'], mins10)
            if not av or av[0] is None: continue
            peer = _peer_val(key, g['role'], (g.get('lobby') or {}).get(g['role']), av[2]) or _peer_val(key, g['role'], base.get(g['role']), av[2])
            if not peer: continue
            vals.append((av[0], av[1], (g['role'], av[2]), peer))   # your usual only from games measured the same way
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
        out.append(row)
    return out


def enemy_heroes(screen, inbox, name):
    """[(set of enemy hero ids, won)] per game: from your saved end-of-match screens, and the scoreboards the collector and your replay files
    gave ('lob': s 1 = your side). A game that is in both counts once. Draws, 18v18 and players without a hero are left out. Heroes only."""
    import datetime as _dt
    out, own = [], []   # own = the inbox games, to spot a screen of the same game: (end, your heroes, result)
    seen = set()
    for e in (inbox or {}).values():
        if not isinstance(e, dict) or not isinstance(e.get('lob'), list) or is_grind(e) or e.get('out') not in ('win', 'loss'): continue
        mid = str(e.get('matchId') or ''); t = e.get('t') or 0
        if (mid or t) in seen: continue
        seen.add(mid or t)
        rows_ = [x for x in e['lob'] if isinstance(x, dict)]
        foes = {str(h)[:4] for x in rows_ if x.get('s') != 1 for h in (x.get('h') or []) if re.fullmatch(r'\d{4}', str(h)[:4])}
        if not foes: continue
        out.append((foes, e['out'] == 'win'))
        own.append((t, {str(h)[:4] for x in rows_ if x.get('me') == 1 for h in (x.get('h') or [])} | {str(e.get('hero') or '')[:4]}, e['out'] == 'win'))
    nm = (name or '').strip().lower()
    for e in (screen or {}).get('matches') or []:
        ps = e.get('players') or []
        me = next((p for p in ps if nm and (p.get('name') or '').strip().lower() == nm), None)
        res = e.get('result') or ''
        if not me or res not in ('Victory', 'Defeat'): continue
        try: at = _dt.datetime.strptime(e.get('at') or '', '%Y-%m-%d %H:%M').timestamp()
        except Exception: at = None
        same = [g for g in own if at is not None and abs(g[0] - at) <= 20 * 60 and str(me.get('hero') or '')[:4] in g[1] and g[2] == (res == 'Victory')]
        if same: own.remove(min(same, key=lambda g: abs(g[0] - at))); continue
        foes = {str(p['hero'])[:4] for p in ps if p.get('team') != me.get('team') and (p.get('hero') or '')}
        if foes: out.append((foes, res == 'Victory'))
    return out


def ledger(matches, scored, screen=None, name='', inbox=None):
    """Your own results: per hero, per map, hero on map, and per enemy hero faced (enemy_heroes: your saved scoreboards only).
    Rows under LEDGER_MIN games (LEDGER_MIN_ENEMY for enemies) keep their numbers but no verdict."""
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
    faced = enemy_heroes(screen, inbox, name)
    for foes, win in faced:
        for h in sorted(foes): bump(E, h, win, None)   # the enemy hero only: no names kept
    def rows(d, kind):
        out = []
        for k, e in d.items():
            wr = round(100 * e['w'] / e['g']); ie = round(sum(e['ie']) / len(e['ie'])) if e['ie'] else None
            v = '' if e['g'] < (LEDGER_MIN_ENEMY if kind == 'enemy' else LEDGER_MIN) else 'strong' if wr >= 60 or (ie or 0) >= 62 else 'weak' if wr <= 40 or (ie is not None and ie <= 40) else 'even'
            _n = lambda x: int(x) if float(x).is_integer() else round(x, 1)   # 1.6.8: swap shares make part-games
            r = {'g': _n(e['g']), 'w': _n(e['w']), 'wr': wr, 'ie': ie, 'v': v}
            if kind == 'hm': r['h'], r['m'] = k.split('|', 1)
            elif kind == 'map': r['m'] = k
            else: r['h'] = k
            out.append(r)
        return sorted(out, key=lambda r: (-r['g'], r.get('h', ''), r.get('m', '')))
    return {'min': LEDGER_MIN, 'enemyMin': LEDGER_MIN_ENEMY, 'heroes': rows(H, 'hero'), 'maps': rows(M, 'map'), 'heroMaps': rows(HM, 'hm'), 'enemies': rows(E, 'enemy'), 'enemySrc': 'scoreboards', 'enemyGames': len(faced)}


def _check_grades_ledger():
    base = {'Duelist': {'k': 15, 'd': 8, 'a': 3, 'fh': 8, 'dmg': 12000, 'tk': 8000, 'heal': 50, 'acc': 0.3}}
    good = {'role': 'Duelist', 'dur': 600, 'me': {'k': 22, 'd': 4, 'a': 4, 'fh': 12, 'dmg': 16000, 'tk': 6000, 'heal': 0, 'acc': 0.4}, 'lobby': {'Duelist': base['Duelist']}}
    bad = {'role': 'Duelist', 'dur': 600, 'me': {'k': 8, 'd': 14, 'a': 1, 'fh': 4, 'dmg': 7000, 'tk': 12000, 'heal': 0, 'acc': 0.2}, 'lobby': {'Duelist': base['Duelist']}}
    g1 = {r['k']: r for r in local_grades([good] * 6, base)}
    g2 = {r['k']: r for r in local_grades([bad] * 6, base)}
    assert g1['surv']['score'] > 50 > g2['surv']['score'], (g1['surv'], g2['surv'])      # fewer deaths = better (inverted)
    assert g1['pos']['score'] > 50 > g2['pos']['score'] and g1['aim']['grade'] in 'AB' and g2['aim']['grade'] in 'DF'
    assert g1['ults']['score'] is None and g1['ults']['src'] == 'local'
    # 3.0.3: a line without damage taken or lobby accuracy grades every area but Ultimates
    sb = lambda role, **kw: {'role': role, 'dur': 600, 'me': dict({'k': 20, 'd': 5, 'a': 4, 'fh': 9, 'dmg': 13000, 'heal': 0, 'acc': 0.4}, **kw)}
    pb = ie_base({}); g3 = {r['k']: r for r in local_grades([sb('Duelist', fds=0.1)] * 6, pb)}; g4 = {r['k']: r for r in local_grades([sb('Duelist', fds=0.4)] * 6, pb)}
    assert all(g3[k]['score'] is not None for k in g3 if k != 'ults') and g3['pos']['score'] > 50 > g4['pos']['score'], (g3, g4)
    g5 = {r['k']: r for r in local_grades([sb('Vanguard', tk=40000)] * 6, pb)}; g6 = {r['k']: r for r in local_grades([sb('Vanguard', tk=9000)] * 6, pb)}
    assert g5['utility']['score'] > 50 > g6['utility']['score'] and g5['pos']['score'] > g6['pos']['score'], (g5, g6)
    assert local_grades([good] * 4, base)[0]['score'] is None                                # under GRADE_MIN games: no grade
    ms = {'a': {'mode': 'Competitive', 'hero': '1059001', 'map': 'Krakoa', 'win': True}, 'b': {'mode': 'Competitive', 'hero': '1059001', 'map': 'Krakoa', 'win': False},
          'c': {'mode': 'Quick Play', 'hero': '1059001', 'map': 'Midtown', 'win': True}, 'd': {'mode': 'Custom', 'hero': '1011001', 'map': 'X', 'win': True}}
    L = ledger(ms, {'a': {'s': 70}}, {'matches': [{'result': 'Victory', 'players': [{'name': 'Me', 'team': 0, 'hero': '1059'}, {'name': 'X', 'team': 1, 'hero': '1011'}]}]}, 'me')
    assert L['heroes'][0] == {'g': 3, 'w': 2, 'wr': 67, 'ie': 70, 'v': 'strong', 'h': '1059'}, L['heroes']
    assert L['maps'][0]['m'] == 'Krakoa' and L['maps'][0]['v'] == '' and L['enemies'] == [{'g': 1, 'w': 1, 'wr': 100, 'ie': None, 'v': '', 'h': '1011'}]
    # enemy heroes from the collector's scoreboards: your own side never counts, a hero once a game, no draws or 18v18, one game never twice
    import datetime as _dt
    lob = [{'s': 1, 'me': 1, 'h': ['1059']}, {'s': 1, 'h': ['1047']}, {'s': 0, 'h': ['1011', '1036']}, {'s': 0, 'h': ['1011']}, {'s': 0, 'h': []}]
    e_ = lambda t, o, **kw: dict({'t': t, 'hero': '1059', 'out': o, 'mode': 'Other', 'lob': lob}, **kw)
    t0 = 1797000000; scr = lambda t, r: {'at': _dt.datetime.fromtimestamp(t).strftime('%Y-%m-%d %H:%M'), 'result': r, 'players': [{'name': 'Me', 'team': 0, 'hero': '1059'}, {'name': 'X', 'team': 1, 'hero': '1011'}]}
    box = {'a': e_(t0, 'win'), 'b': e_(t0 + 9000, 'loss'), 'c': e_(t0 + 18000, 'loss', matchId='7'), 'c2': e_(t0 + 18060, 'loss', matchId='7'), 'd': e_(t0 + 27000, 'draw'), 'e': e_(t0 + 36000, 'win', mode='18v18'), 'f': {'t': 1, 'out': 'win'}}
    L = ledger(ms, {}, {'matches': [scr(t0 + 120, 'Victory'), scr(t0 + 50000, 'Defeat')]}, 'me', box)
    assert [(r['h'], r['g'], r['w'], r['v']) for r in L['enemies']] == [('1011', 4, 1, ''), ('1036', 3, 1, '')] and L['enemyGames'] == 4, L['enemies']
    box.update({'g': e_(t0 + 60000, 'loss'), 'h': e_(t0 + 70000, 'loss')}); L = ledger(ms, {}, None, 'me', box)
    assert [(r['h'], r['g'], r['w'], r['v']) for r in L['enemies']] == [('1011', 5, 1, 'weak'), ('1036', 5, 1, 'weak')], L['enemies']
    # ultimates: share of your ults with a kill, needs GRADE_MIN games, and only the last 10 count
    u_ = lambda o: next(r for r in local_grades([], base, o) if r['k'] == 'ults')
    a = u_([(2, 1)] * 8); assert (a['src'], a['score'], a['grade'], a['u'], a['hit'], a['n']) == ('local', 50, 'C', 16, 8, 8), a
    a = u_([(2, 1)] * 4); assert a['score'] is None and a['n'] == 4 and a['src'] == 'local', a
    a = u_([(1, 1)] * 10 + [(5, 0)] * 9); assert a['score'] == 100 and a['g'] == 10 and a['n'] == 19, a
    assert inbox_ults({'a': {'t': 1, 'ev': {'ultU': 2, 'ultHit': 1}}, 'b': {'t': 5, 'ev': {'ultU': 3, 'ultHit': 0}}, 'c': {'t': 9, 'mode': '18v18', 'ev': {'ultU': 3, 'ultHit': 3}}, 'd': {'t': 7, 'ev': {'ultU': 1}}}) == [(3, 0), (2, 1)]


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
        a = acc.setdefault(role, {'g': 0, 'sec': 0.0, 'k': 0, 'd': 0, 'a': 0, 's': [], 'win': [], 'loss': []})
        a['g'] += 1; a['sec'] += m['dur']; a['s'].append(sc)
        res = m.get('out') or ('win' if m.get('win') else 'loss')
        if res in ('win', 'loss'): a[res].append(sc)   # a draw is neither
        for k in ('k', 'd', 'a'): a[k] += m.get(k) or 0
    out = []
    for role, a in acc.items():
        if a['g'] < min_games: continue
        t10 = a['sec'] / 600.0
        you = {k: round(a[k] / t10, 1) for k in ('k', 'd', 'a')}
        typ = {k: base[role].get(k) for k in ('k', 'd', 'a')}
        out.append({'r': role, 'g': a['g'], 'min': round(a['sec'] / 60), 'you': you, 'typ': typ,
                    'ratio': {k: round(you[k] / typ[k], 2) if typ[k] else None for k in you}, 'ie': round(sum(a['s']) / len(a['s'])),
                    'w': len(a['win']), 'win': round(sum(a['win']) / len(a['win'])) if a['win'] else None, 'loss': round(sum(a['loss']) / len(a['loss'])) if a['loss'] else None})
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
    f = role_form([({'dur': 600, 'win': True, 'out': 'win'}, 'Duelist', 80), ({'dur': 600, 'win': False}, 'Duelist', 40), ({'dur': 600, 'win': False, 'out': 'draw'}, 'Duelist', 60)], base)[0]
    assert (f['ie'], f['w'], f['win'], f['loss']) == (60, 1, 80, 40), f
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
        # the lobbies of newer games, from the collector's scoreboards (role averages only, for this build only)
        _inbox = load_json(os.path.join(HERE, 'data', 'inbox-matches.json'), {})
        try: _lobs = inbox_lobbies(_inbox, hist['matches'], _ms, lambda h: (byid.get(str(h)[:4]) or {}).get('role'))
        except Exception as ex: print('  collector lobbies skipped:', ex); _lobs = {}
        _all_lob = dict(_lobs, **_ms)
        _base = ie_base(_all_lob)
        _modes = {u: (hist['matches'].get(u) or {}).get('mode') for u in _all_lob}
        _bases = {md: ie_base(_all_lob, md, _modes) for md in STREAK_MODES}   # 1.6.8: ranked vs ranked lobbies, QP vs QP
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
            for _u, _l in inbox_lines(_inbox, hist['matches']).items(): _ocr.setdefault(_u, _l)
        except Exception as ex: print('  inbox lines skipped:', ex)
        player['ownStats'] = own_stats(_ocr, _lobs, hist['matches'], _ms, _role_of)
        # 1.6.5 Tier 2: moments you typed (data/moments.json) 
        _mom = load_json(os.path.join(HERE, 'data', 'moments.json'), {})
        if not isinstance(_mom, dict): _mom = {}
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
                ma_ = moment_adjust(_mom.get(u) if isinstance(_mom.get(u), list) else None,
                                    (_rsaved.get(u) or {}).get('marks') if isinstance(_rsaved.get(u), dict) else None)
                if ma_: sc_['mom'] = ma_; sc_['sm'] = max(0, min(100, sc_['s'] + ma_['d']))
            if sc_: sc_['r'] = role_; sc_['t'] = m.get('t') or 0; sc_['h'] = (m.get('hero') or '')[:4]; sc_['win'] = bool(m.get('win')); sc_['mode'] = m.get('mode'); _scored[u] = sc_
        _last = sorted(_scored.items(), key=lambda kv: -kv[1]['t'])[:30]
        _avg = lambda xs: round(sum(xs) / len(xs)) if xs else None
        if _last:
            _byh = {}
            for u, g in _last:
                for x_ in g.get('segs') or [{'id': g['h'], 'w': 1.0}]: _byh.setdefault(str(x_.get('id'))[:4], []).append((g['s'], float(x_.get('w') or 0)))   # 1.6.8: by share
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
                            'check': {'perfN': len(_pf), 'perfR': _pearson(_pf)},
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
                    if ln_ and ln_.get('me') and g.get('r'): _gg.append({'role': g['r'], 'dur': ln_.get('dur') or hist['matches'][u].get('dur') or 0, 'me': ln_['me'], 'lobby': ln_.get('lobby') or (_lobs.get(u) or {}).get('lobby')})
                player['grades'] = {'areas': local_grades(_gg, _base, inbox_ults(_inbox)), 'games': len(_gg), 'min': GRADE_MIN}
                player['ledger'] = ledger(hist['matches'], _scored, load_json(os.path.join(HERE, 'data', 'screen-matches.json'), {}), player.get('name') or CFG.get('player_name') or '', _inbox)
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
            _ln = (own_line(_ms.get(r_.get('id')), _ocr.get(r_.get('id'))) or {}).get('me') or {}   # damage and healing for the hero page: not read = not there
            if isinstance(_ln.get('dmg'), (int, float)) and _ln['dmg'] > 0:
                r_['dmg'] = _ln['dmg']
                if isinstance(_ln.get('heal'), (int, float)): r_['heal'] = _ln['heal']
                if isinstance(_ln.get('fh'), (int, float)): r_['fh'] = _ln['fh']   # 3.0.3: final hits, same rule
                if isinstance(_ln.get('tk'), (int, float)): r_['tk'] = _ln['tk']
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
                                       'usual': (lambda l: _avg(l) if len(l) >= 3 else None)([x['s'] for u, x in _scored.items() if u != _lu and x['h'] == g['h'] and x['src'] == g['src']])}   # same kind of score only (QC 1.6.0)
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
        return next((n for n in names if x.lower() == n.lower() or x.lower().endswith(' ' + n.lower())), None)   # "Lady Loki" is a look of Loki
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
                elif re.match(r'limited-time return:', title, re.I):   # "Limited-Time Return: Storm - Sacred Skies Bundle"
                    m = re.match(r'[^:]+:\s*(.+?)\s+-\s+(.+)$', title); pm = re.search(r'Availab\w+(?: From)?:\s*(.+)', text)
                    if m and pm: fr, un = span(pm.group(1)); add(m.group(1), m.group(2), 'store', fr, un)
                elif title.lower().startswith('new event') or title.lower() in ('rank rewards', 'twitch drops') or (title.lower().startswith('pop & win') and 'combo' not in title.lower()):
                    tl = title.lower()
                    how = 'event' if tl.startswith('new event') else 'rank reward' if tl == 'rank rewards' else 'Pop & Win' if tl.startswith('pop') else 'Twitch drops'
                    pm = re.search(r'(?:Event|Drops) (?:Period|Duration):\s*(.+)', text); fr, un = span(pm.group(1)) if pm else (post, None)
                    for n in names:
                        if how == 'Pop & Win':   # "Iron Man's New Arctic Armor, Emma Frost's Frostbite Femme, and ...": no word "costume"
                            for m in re.finditer(re.escape(n) + r"'s ([A-Z][\w'’:\-]*(?: [A-Z][\w'’:\-]*)*)(?=[,.]| and )", text): add(n, m.group(1), how, fr, un)
                        for m in re.finditer(re.escape(n) + r"'s ([A-Z][\w'’:\- ]+?) costume", text): add(n, m.group(1), how, fr, un)
                        for m in re.finditer(re.escape(n) + r" - ([A-Z][\w'’:\- ]+?)(?: costume|\.|,| along| with| and| to )", text): add(n, m.group(1), how, fr, un)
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
    try: _skipv = set(json.load(open(os.path.join(HERE, 'skin-videos.json'), encoding='utf-8')).get('_skip') or [])   # not a costume's own video
    except Exception: _skipv = set()
    for v_ in _skipv: allrev.pop(v_, None); hist['reveals'].pop(v_, None)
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


def ranked_maps(own_games=()):
    """The ranked map pool, from our own list (ranked-maps.json; no site says which maps are ranked, so it is kept by hand). A map you
    played ranked in the last 30 days that isn't on the list joins by itself ('seen': 1), with the mode your game had."""
    l = load_json(os.path.join(HERE, 'ranked-maps.json'), {})
    out = [{'id': str(m.get('id') or ''), 'n': m['n'], 'mode': m.get('mode') or ''} for m in (l.get('maps') if isinstance(l, dict) else None) or [] if isinstance(m, dict) and m.get('n')]
    return add_seen_maps(out, own_games, time.time())


def add_seen_maps(maps, own_games, now):
    k = lambda n: re.sub(r'[^a-z0-9]', '', str(n or '').lower()); have = {k(m['n']) for m in maps}; new = {}
    for m in own_games:
        n = m.get('map')
        if m.get('mode') != 'Competitive' or not n or not m.get('mm') or k(n) in have or not 0 <= now - (m.get('t') or 0) < 30 * 86400: continue
        new.setdefault(k(n), {'n': n, 'mode': m['mm'], 'g': 0})['g'] += 1
    return maps + [{'id': '', 'n': x['n'], 'mode': x['mode'], 'seen': 1} for _, x in sorted(new.items()) if x['g'] >= 2]   # twice: one misread name is no map


_g = lambda n, mode='Competitive', t=999: {'map': n, 'mode': mode, 'mm': 'Convoy', 't': t}
assert [m['n'] for m in add_seen_maps([{'n': "Hell's Heaven"}], [_g('Hells Heaven'), _g('Hells Heaven'), _g('New Place'), _g('New Place'), _g('Once'), _g('Quick', 'Quick Play'), _g('Quick', 'Quick Play'), _g('Old', t=-9e6), _g('Old', t=-9e6)], 1000)] == ["Hell's Heaven", 'New Place']


_CW_ROW = re.compile(r'\{"heroId":\d+,"heroRawName":"[^{}]*\}')
def cw_embedded(page):
    """{NAME IN CAPITALS, and NAME (ROLE): {'id', 'pm': picks behind it, 'dmg', 'heal'}} per 10 minutes, from the data the page carries for its
    own table. 'tk' is what the site calls mitigation: damage taken, not blocked (2026-12-24: over 23 heroes it follows the damage taken
    on our own scoreboards, correlation 0.97, 1.06 times as high). {} without such data."""
    out = {}
    for m in _CW_ROW.finditer(page.replace('\\"', '"').replace('\\\\u', '\\u')):
        try: x = json.loads(m.group(0))
        except ValueError: continue
        n = x.get('pickMatches')
        if not isinstance(n, (int, float)) or n <= 0: continue
        row = {'id': str(x['heroId']), 'pm': int(round(n))}
        for k, q in (('dmg', 'damage'), ('heal', 'healing'), ('tk', 'mitigation')):
            if isinstance(x.get(q), (int, float)) and x[q] >= 0: row[k] = int(round(x[q]))
        nm = str(x['heroRawName']).strip().upper(); ro = str(x.get('roleName') or '').upper()
        if ro and nm.endswith(' ' + ro): nm = nm[:-len(ro) - 1]   # Deadpool has a version per role: DEADPOOL DUELIST is Deadpool (Duelist) in the table
        out.setdefault(nm + ' (' + ro + ')', row); out.setdefault(nm, row)
    return out
def _check_cw_embedded():
    r = '{"heroId":%d,"heroRawName":"%s","roleName":"Duelist","winRate":0.5,"pickMatches":%s,"kills":21.7%s}'
    x = '[' + r % (1036, 'SPIDER-MAN', '218.6', ',"damage":7968.4,"healing":4.2,"mitigation":5715') + ',' + r % (1011, 'BRUCE BANNER', '90', '') + ',' + r % (1024, 'HELA', '0', ',"damage":1') + ']'
    x += r % (1025, 'CLOAK \\u0026 DAGGER', '5', ',"healing":9')
    for got in (cw_embedded(x), cw_embedded(x.replace('"', '\\"').replace('\\u', '\\\\u'))):
        assert got['SPIDER-MAN'] == {'id': '1036', 'pm': 219, 'dmg': 7968, 'heal': 4, 'tk': 5715} and got['BRUCE BANNER'] == {'id': '1011', 'pm': 90}, got
        assert got['CLOAK & DAGGER']['heal'] == 9 and got['SPIDER-MAN (DUELIST)']['pm'] == 219 and 'HELA' not in got, got
    assert not set(got['SPIDER-MAN']) & {'n', 'role', 'wr', 'k', 'd', 'a', 'conf'}, 'would overwrite the table row it is added to'
    assert cw_embedded('<html></html>') == {}
_check_cw_embedded()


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
            try: emb = cw_embedded(s)   # damage and healing: a page without them keeps its table
            except Exception: emb = {}
            for h_ in heroes: h_.update(emb.get(h_['n'].upper()) or {})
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


# ---- 3.0.3: role line-ups per rank (rivalstracker.com/team-comps) and hero pairs (counterwatch.gg, best duos) ----
# The page's rank numbers are the game's own and not in order: Celestial came later and got 9 (checked 2026-12-24 against the games per rank on the hero pages).
COMP_RANKS = [('1', 'bronze'), ('2', 'silver'), ('3', 'gold'), ('4', 'platinum'), ('5', 'diamond'), ('6', 'grandmaster'), ('9', 'celestial'), ('7', 'eternity'), ('8', 'one-above-all')]


def parse_comps(page):
    """{rank slug: [['2-2-2', games, wins], ...]} vanguards-duelists-strategists, most played first; 'all' and the 'x-plus' ranks added up here.
    {} when the page's data can't be read, or when it doesn't add up to the page's own table."""
    m = re.search(r'<script[^>]*__NUXT_DATA__[^>]*>(.*?)</script>', page, re.S)
    if not m: return {}
    d = json.loads(m.group(1)); val = lambda i: d[i] if isinstance(i, int) and 0 <= i < len(d) else None
    by = {}
    for x in d:
        if not isinstance(x, dict) or set(x) != {'rank', 'roles'}: continue
        rows = {}
        for i in val(x['roles']) or []:
            r = val(i); role, n, w = (val(r.get(k)) for k in ('role', 'matches', 'wins'))
            ro = str(role or '').split(',')
            if len(ro) != 6 or set(ro) - set('123') or not isinstance(n, int) or not isinstance(w, int) or not 0 <= w <= n: continue
            rows['-'.join(str(ro.count(k)) for k in '123')] = [n, w]
        if rows: by[str(val(x['rank']))] = rows
    if len(by) < 6 or set(by) - {k for k, _ in COMP_RANKS}: return {}
    def add(ks):
        t = {}
        for k in ks:
            for c, (n, w) in by.get(k, {}).items(): a = t.setdefault(c, [0, 0]); a[0] += n; a[1] += w
        return [[c, n, w] for c, (n, w) in sorted(t.items(), key=lambda q: -q[1][0])]
    out = {'all': add(by)}
    shown = [int(x.replace(',', '')) for x in re.findall(r'>\s*(\d{1,3}(?:,\d{3})+)\s*<', page[:m.start()])]   # the table on the page is the check on our reading
    if out['all'][0][1] not in shown: return {}
    for i, (k, s) in enumerate(COMP_RANKS):
        if k in by: out[s] = add([k])
        if s in ('diamond', 'grandmaster', 'celestial', 'eternity'): out[s + '-plus'] = add([q for q, _ in COMP_RANKS[i:]])
    return out


def parse_pairs(page, known):
    """{'l': [[hero, hero, win % together, games], ...]}: the site's own rates, pulled towards 50 where it has few games. A hero with a page per role
    (Deadpool) counts as one. Its "overall" rates per hero aren't kept: they don't fit the pairs (2026-12-24: Ultron 57.6 alone, about 49 with anyone;
    over all its pairs every hero sits at 50)."""
    b = page.replace('\\"', '"'); hid = lambda i: str(i)[:4]; pair = {}
    for m in re.finditer(r'\{"hero_id":\d+,"ally_hero_id":[^{}]*\}', b):
        try: r = json.loads(m.group(0))
        except ValueError: continue
        x, y = sorted((hid(r['hero_id']), hid(r['ally_hero_id']))); n, w = r.get('total_matches'), r.get('shrunk_win_rate')
        if x == y or x not in known or y not in known or not isinstance(n, (int, float)) or not isinstance(w, (int, float)) or not 0 < w < 1 or n <= 0: continue
        a = pair.setdefault((x, y), [0.0, 0.0]); a[0] += n; a[1] += n * w
    return {'l': [[x, y, round(100 * w / n, 2), int(round(n))] for (x, y), (n, w) in sorted(pair.items()) if n >= 1000]}


def _check_lineups():
    # nine ranks: the first two line-ups in each, as the page stores them (numbers are places in one long list)
    d = [0]; rk = []; ref = lambda v: (d.append(v), len(d) - 1)[1]
    for i in range(1, 10): rk.append(ref({'rank': ref(str(i)), 'roles': ref([ref({'role': ref('1,1,2,2,3,3'), 'matches': ref(1000 * i), 'wins': ref(500 * i)}), ref({'role': ref('1,2,2,2,3,3'), 'matches': ref(10), 'wins': ref(4)}), ref({'role': ref('1,2'), 'matches': ref(5), 'wins': ref(1)})])}))
    pg = lambda shown: '<td><span>%s</span></td><script type="application/json" id="__NUXT_DATA__">%s</script>' % (shown, json.dumps(d))
    c = parse_comps(pg('45,000'))
    assert c['all'] == [['2-2-2', 45000, 22500], ['1-3-2', 90, 36]] and c['celestial'][0] == ['2-2-2', 9000, 4500] and c['eternity-plus'][0][1] == 15000 and c['celestial-plus'][0][1] == 24000 and c['diamond-plus'][0][1] == 35000, c
    assert parse_comps(pg('44,999')) == {} and parse_comps('<html></html>') == {}
    p = parse_pairs('[{\\"heroId\\":1036,\\"shrunkWinRate\\":0.48},{\\"hero_id\\":1036,\\"ally_hero_id\\":10571,\\"win_rate\\":0.6,\\"total_matches\\":1000.4,\\"shrunk_win_rate\\":0.52},{\\"hero_id\\":10572,\\"ally_hero_id\\":1036,\\"win_rate\\":0.6,\\"total_matches\\":1000.4,\\"shrunk_win_rate\\":0.5},'
                    '{\\"hero_id\\":0,\\"ally_hero_id\\":1036,\\"total_matches\\":9000,\\"shrunk_win_rate\\":0.5}]', {'1036', '1057'})
    assert p == {'l': [['1036', '1057', 51.0, 2001]]}, p


_check_lineups()


def raw_page(f, fn):
    p = os.path.join(RAW, f)
    if not os.path.exists(p): return None
    v = fn(open(p, encoding='utf-8', errors='replace').read())
    return dict(v, fetched=time.strftime('%Y-%m-%d', time.localtime(os.path.getmtime(p)))) if v else None


comps = section('comps', lambda: raw_page('comps_rt.html', lambda t: (lambda r: {'ranks': r} if r else None)(parse_comps(t))), default=None)
pairs = section('pairs', lambda: raw_page('duos_cw.html', lambda t: parse_pairs(t, {h['id'] for h in heroes})), ok=lambda v: isinstance(v, dict) and len(v['l']) >= 300, default=None)


# the star on a hero's team-ups: the one that wins most this season (at least half its games, 300+ of them)
def star_teamups(hs, rows):
    for h in hs:
        best = None
        for t_ in h['team']:
            t_['rec'] = False; r = rows.get(tu_key(t_['n'])) or {}
            if (r.get('m') or 0) >= 300 and (r.get('wr') or 0) >= 50 and (best is None or r['wr'] > best[0]): best = (r['wr'], t_)
        if best: best[1]['rec'] = True


_st = [{'team': [{'n': 'Good', 'rec': False}, {'n': 'Few', 'rec': True}, {'n': 'Low'}, {'n': 'Gone'}]}]
star_teamups(_st, {tu_key('Good'): {'wr': 52, 'm': 900}, tu_key('Few'): {'wr': 70, 'm': 20}, tu_key('Low'): {'wr': 45, 'm': 900}})
assert [x['rec'] for x in _st[0]['team']] == [True, False, False, False], _st
star_teamups(heroes, (team_ups or {}).get('rows') or {})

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
    for hid in sorted(set(reads) | set(hist.get('prof') or {})):
        ms_ = [m for m in hist['matches'].values() if str(m.get('hero', ''))[:4] == hid[:4]]
        lp = prof_learn(reads.get(hid), (hist.get('prof') or {}).get(hid, {}).get('ups'), ms_, prof_calc['ranks'])
        if lp: learn_p[hid] = lp
    player['profLearn'] = learn_p
    player['heroPace'] = hero_pace(list(hist['matches'].values()), time.time())   # 1.6.2: minutes a day per hero (last 14 days), for the proficiency ETA in days

# never replace good data with an empty build (e.g. the hero pages failed to download)
if len(heroes) < 10 and os.path.exists(OUT):
    raise RuntimeError('only %d heroes built: kept the old data.json' % len(heroes))
_maps = section('maps', lambda: ranked_maps(hist['matches'].values()), ok=lambda v: isinstance(v, list) and len(v) >= 3, default=[])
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


# ---------- 1.6.5 patch / meta diff: what changed since the last good copy of the tier list, hero rates and map pool ----------
def meta_diff(prev, tiers_now, rates_now, maps_now):
    """prev = {section: {'at', 'v'}} (the copies this build replaced). Tier moves, win-rate moves of 1.5 points or more (pick rate 3+),
    maps in and out of the ranked pool. Empty lists when nothing moved or there was no earlier copy."""
    out = {'tiers': [], 'rates': [], 'mapsIn': [], 'mapsOut': [], 'since': ''}
    pt = (prev.get('tiers_v2') or {}).get('v')
    if pt and tiers_now:
        old = {h: t['t'] for t in pt for h in t.get('h') or []}; new = {h: t['t'] for t in tiers_now for h in t.get('h') or []}
        order = [t['t'] for t in tiers_now]
        rank = lambda x: order.index(x) if x in order else 99
        for h, t in new.items():
            if h in old and old[h] != t: out['tiers'].append({'h': h, 'from': old[h], 'to': t, 'up': rank(t) < rank(old[h])})
        out['since'] = prev['tiers_v2'].get('at') or ''
    pr = (prev.get('rt_rates') or {}).get('v')
    if pr and rates_now:
        for h, r in rates_now.items():
            o = pr.get(h)
            if not o or not isinstance(r, dict): continue
            dw = (r.get('wr') or 0) - (o.get('wr') or 0); dp = (r.get('pr') or 0) - (o.get('pr') or 0)
            if abs(dw) >= 1.5 or abs(dp) >= 3: out['rates'].append({'h': h, 'wr0': o.get('wr'), 'wr1': r.get('wr'), 'pr0': o.get('pr'), 'pr1': r.get('pr')})
        out['rates'].sort(key=lambda x: -abs((x['wr1'] or 0) - (x['wr0'] or 0)))
        out['since'] = out['since'] or prev['rt_rates'].get('at') or ''
    pm = (prev.get('maps') or {}).get('v')
    if pm and maps_now:
        a = {m.get('n') for m in pm}; b = {m.get('n') for m in maps_now}
        out['mapsIn'] = sorted(x for x in b - a if x); out['mapsOut'] = sorted(x for x in a - b if x)
    return out


def diff_now(d, tiers_now):
    """The kept change list without tier moves that no longer end where the hero stands today (3.0.3: a new formula moved them all). None = nothing left."""
    if not d: return None
    at = {h: t['t'] for t in tiers_now or [] for h in t.get('h') or []}
    d = dict(d, tiers=[x for x in d.get('tiers') or [] if at.get(x['h']) == x['to']])
    return d if d['tiers'] or d.get('rates') or d.get('mapsIn') or d.get('mapsOut') else None


def _check_meta_diff():
    prev = {'tiers_v2': {'at': 'x', 'v': [{'t': 'S', 'h': ['1']}, {'t': 'A', 'h': ['2']}]}, 'rt_rates': {'at': 'x', 'v': {'1': {'wr': 50, 'pr': 10}, '2': {'wr': 50, 'pr': 10}}},
            'maps': {'at': 'x', 'v': [{'n': 'A'}, {'n': 'B'}]}}
    d = meta_diff(prev, [{'t': 'S', 'h': ['2']}, {'t': 'A', 'h': ['1']}], {'1': {'wr': 52, 'pr': 10}, '2': {'wr': 50.5, 'pr': 11}}, [{'n': 'B'}, {'n': 'C'}])
    assert {x['h']: x['up'] for x in d['tiers']} == {'1': False, '2': True} and [x['h'] for x in d['rates']] == ['1'] and d['mapsIn'] == ['C'] and d['mapsOut'] == ['A'], d
    assert [x['h'] for x in diff_now(d, [{'t': 'S', 'h': ['2']}, {'t': 'B', 'h': ['1']}])['tiers']] == ['2'] and diff_now({'tiers': d['tiers']}, [{'t': 'C', 'h': ['1', '2']}]) is None and len(d['tiers']) == 2 and diff_now(None, []) is None
    assert meta_diff({}, [], {}, []) == {'tiers': [], 'rates': [], 'mapsIn': [], 'mapsOut': [], 'since': ''}


try:
    _check_meta_diff()
    _md_ = meta_diff(_prev_sec, (lastgood.get('sec:tiers_v2') or {}).get('v'), (lastgood.get('sec:rt_rates') or {}).get('v'), _maps)
    if _md_['tiers'] or _md_['rates'] or _md_['mapsIn'] or _md_['mapsOut']:
        _md_['at'] = _NOW; lastgood['diff'] = _md_            # kept until the next change, so the card doesn't vanish on the next build
    _diff = diff_now(lastgood.get('diff'), tiers)
except Exception as ex:
    print('  skipped meta diff:', ex); _diff = None
save_json(LGF, lastgood)


# Ranked > "Ranked heroes": most played first, from your saved ranked games
def ranked_heroes(hs, names):
    rows = [{'id': k, 'n': names[k], 'g': v['g'], 'w': v['w'], 'l': v['l'], 'kda': v.get('kda')} for k, v in hs.items() if v.get('g') and k in names]
    return sorted(rows, key=lambda x: (-x['g'], -x['w'], x['n']))


assert [x['n'] for x in ranked_heroes({'1': {'g': 1, 'w': 1, 'l': 0}, '2': {'g': 3, 'w': 0, 'l': 3}, '3': {'g': 0, 'w': 0, 'l': 0}}, {'1': 'A', '2': 'B', '3': 'C'})] == ['B', 'A']
if player and not player.get('heroes'): player['heroes'] = ranked_heroes(player.get('heroStats') or {}, {h['id']: h['name'] for h in heroes})

data = {'ratesSrc': rates_src, 'teamUps': team_ups, 'comps': comps, 'pairs': pairs, 'official': official, 'sections': sections, 'skins': _skins, 'mine': mine, 'rankMeta': rank_meta, 'profCalc': prof_calc, 'profTiers': prof_tiers, 'pool': pool, 'heroes': heroes, 'tiers': tiers, 'season': CUR_SEASON_NAME,
        'metaMatches': meta_matches, 'tierUpdated': str(((rank_meta.get(TIER_RANK) or {}) if (sections.get('tiers_v2') or {}).get('used') == 'fresh' else sections.get('tiers_v2') or {}).get('at') or '')[:10],
        'player': player, 'built': time.strftime('%Y-%m-%d %H:%M'), 'maps': _maps, 'mapStats': _map_stats, 'diff': _diff, 'heroTextGaps': hero_text_gaps, 'heroTrend': hero_trend, 'heroHist': hero_hist, 'vsReal': vs_real, 'pastSeasons': past_seasons, 'balance': balance, 'mapIds': MAP_IDS}
# ---------- meta-snapshot.v1.json: the public rates this build used, in one fixed format (docs/META_SNAPSHOT.md). Totals per hero only ----------
SNAPF = os.path.join(HERE, 'data', 'meta-snapshot.v1.json')
SNAP_NO = re.compile(r'uid|player|nick|account|key$', re.I)   # a snapshot with a field like this is refused: it never holds anything about a person, or a key


def snapshot(now_utc, ranks, hot, season, sec, starts, roles):
    row = lambda k, w, p, b_, g: {'heroId': k[:4], 'role': roles.get(k) or '', 'winRate': w, 'pickRate': p, 'banRate': b_, 'games': g, 'avgDamage': None, 'avgHealing': None}
    st = lambda n: 'fresh' if (sec.get(n) or {}).get('used') == 'fresh' else 'cached' if (sec.get(n) or {}).get('used') == 'lastgood' else 'failed'
    tabs = [{'source': 'rivalstracker', 'season': season or None, 'gameVersion': None, 'period': {'start': starts.get(season) or None, 'end': str(v.get('at') or '')[:10] or None}, 'platform': 'unknown', 'mode': 'competitive', 'rank': k,
             'pickBasis': 'share-of-team', 'mirrors': 'unknown', 'totalMatches': round(sum(r.get('g') or 0 for r in v['h'].values()) / 12),
             'heroes': [row('10572' if h == '1057' else h, r.get('wr'), r.get('pr'), r.get('br'), r.get('g')) for h, r in v['h'].items()]} for k, v in sorted(ranks.items())]
    for k, v in ((hot or {}).get('tables') or {}).items():
        pf, mode, rank = k.split('|')
        tabs.append({'source': 'netease-hot-list', 'season': hot.get('season') or None, 'gameVersion': hot['ver'] or None, 'period': {'start': hot['from'], 'end': hot['to']}, 'platform': pf, 'mode': mode, 'rank': rank,
                     'pickBasis': 'share-of-role', 'mirrors': 'unknown', 'totalMatches': None, 'heroes': [row(h, r[0], r[1], r[2], None) for h, r in v.items()]})
    src = lambda i, kind, url, n: {'id': i, 'kind': kind, 'url': url, 'needsKey': False, 'fetchedAt': (sec.get(n) or {}).get('at') or None, 'status': st(n)}
    return {'schema': 'meta-snapshot.v1', 'createdAt': now_utc, 'writer': {'name': 'timestream'},
            'sources': [src('rivalstracker', 'public-page', 'https://rivalstracker.com/heroes', 'rank_meta'), src('netease-hot-list', 'official-page', 'https://www.marvelrivals.com/heroes_data/', 'hot_list')],
            'tables': tabs, 'patches': [{'date': d, 'kind': 'season', 'title': n, 'url': None} for n, d in sorted(starts.items(), key=lambda x: x[1]) if d and d <= now_utc[:10]][-4:]}


def snapshot_bad(s):
    """'' when the snapshot follows its own rules, else what is wrong."""
    if not isinstance(s, dict) or s.get('schema') != 'meta-snapshot.v1': return 'not a meta-snapshot.v1'
    todo = [s]
    while todo:
        x = todo.pop()
        if isinstance(x, dict):
            for k, v in x.items():
                if k != 'needsKey' and SNAP_NO.search(k): return 'a field about a person or a key: ' + k
                todo.append(v)
        elif isinstance(x, list): todo.extend(x)
    for t in s.get('tables') or []:
        if t.get('platform') not in ('pc', 'console', 'all', 'unknown') or t.get('mode') not in ('competitive', 'quick') or t.get('pickBasis') not in ('share-of-role', 'share-of-team', 'share-of-matches') or t.get('mirrors') not in ('included', 'excluded', 'unknown'): return 'a value outside the list'
        for h in t.get('heroes') or []:
            if not re.match(r'^\d{4}$', h.get('heroId') or ''): return 'a hero without its number'
            if any(h.get(k) is not None and not 0 <= h[k] <= 100 for k in ('winRate', 'pickRate', 'banRate')): return 'a rate outside 0 to 100'
    return '' if s.get('tables') else 'no tables'


try:
    _sn = snapshot(time.strftime('%Y-%m-%dT%H:%M:%SZ', time.gmtime()), rank_meta, official, CUR_SEASON_NAME, sections, season_days(), _roles)
    assert snapshot_bad({'schema': 'meta-snapshot.v1', 'tables': [{'playerUid': 1}]}) and snapshot_bad({'schema': 'meta-snapshot.v1', 'tables': []}) and snapshot_bad([])
    _why = snapshot_bad(_sn)
    if _why: print('  meta snapshot left as it was:', _why)
    else: save_json(SNAPF, _sn, ensure_ascii=False)
except Exception as ex:
    print('  skipped the meta snapshot:', ex)
_bad = [n for n, v in sections.items() if not v['ok']]
if _bad: print('sections on last good / empty data:', ', '.join(_bad))
hist.setdefault('matches', {}).update(_grind)   # 18v18 games back in, so history keeps them
for _u in _INBOX_KEYS: hist['matches'].pop(_u, None)   # 2.0.2: inbox games stay in data/inbox-matches.json only
save_hist()  # again: season totals added above
def name_case(d):
    """The game writes 'Trident of Neptune' and 'Heart of Heaven'; the pages we read write 'Of' and 'The'. One spelling for every ability, team-up, map and hero name, wherever it is used (keys too)."""
    names = set()
    for h in d.get('heroes') or []:
        names |= {x.get('n') for x in h.get('abil') or []} | {x.get('n') for k in ('skills', 'tups') for x in (h.get('off') or {}).get(k) or []} | {(h.get('ult') or {}).get('n')}
    names |= {m.get('n') for m in d.get('maps') or []} | {x.get('n') for v in (d.get('mapStats') or {}).values() if isinstance(v, dict) for x in v.get('heroes') or []}
    names |= {v.get('n') for v in (((d.get('teamUps') or {}).get('rows')) or {}).values() if isinstance(v, dict)} | {'Hall Of Djalia', 'Heart Of Heaven'}
    fix = lambda n: re.sub(r'(?<=\w )(Of|The|By)(?= \w)', lambda m: m.group(0).lower(), n)
    todo = {n: fix(n) for n in names if isinstance(n, str) and fix(n) != n}
    if not todo: return d
    rx = re.compile('|'.join(re.escape(n) for n in sorted(todo, key=len, reverse=True)))
    s = lambda x: rx.sub(lambda m: todo[m.group(0)], x) if ' Of ' in x or ' The ' in x or ' By ' in x else x
    walk = lambda o: {s(k) if isinstance(k, str) else k: walk(v) for k, v in o.items()} if isinstance(o, dict) else [walk(v) for v in o] if isinstance(o, list) else s(o) if isinstance(o, str) else o
    return walk(d)


assert name_case({'maps': [{'n': 'Hall Of Djalia'}], 'x': {'Hall Of Djalia': 'The Hood at Hall Of Djalia. The end'}})['x'] == {'Hall of Djalia': 'The Hood at Hall of Djalia. The end'}
data = name_case(data)


def short_num(s):
    """'33.40%' -> '33.4%', '78.0' -> '78': no zeros at the end of a decimal. 0.467 s stays: that is the official number."""
    return re.sub(r'(?<![\d.])(\d+)\.(\d*?)0+(?![\d.])', lambda m: m.group(1) + ('.' + m.group(2) if m.group(2) else ''), s) if isinstance(s, str) else s


assert [short_num(x) for x in ('33.40% movement boost', '78.0', '-0.40', '0.467 s', '10 m', '3.0.2', '1.05', '100')] == ['33.4% movement boost', '78', '-0.4', '0.467 s', '10 m', '3.0.2', '1.05', '100']
for _h in data['heroes']:
    for _a in _h['abil']: _a['x'] = [short_num(v) for v in _a.get('x') or []]
    for _s in (_h.get('off') or {}).get('skills') or []: _s['st'] = [[_l, short_num(_v)] for _l, _v in _s['st']]
save_json(OUT, data, ensure_ascii=False)
print('built', len(heroes), 'heroes ->', OUT)
