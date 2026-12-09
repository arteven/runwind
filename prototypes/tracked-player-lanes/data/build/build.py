"""Build ../run-a.js from cached raw data (../raw). Run wcl.py first to fill the cache. Offline."""
import csv, json, os, re, statistics, collections, datetime, sys

HERE = os.path.dirname(os.path.abspath(__file__))
RAW = os.path.join(HERE, "..", "raw")
OUT = os.path.join(HERE, "..", "run-a.js")
SPIKE_WINDOW_MS, SPIKE_THRESHOLD = 5000, 450
if len(sys.argv) > 1: SPIKE_THRESHOLD = float(sys.argv[1])

J = lambda n: json.load(open(os.path.join(RAW, "api", n + ".json")))
hdr = J("header")["data"]["reportData"]["report"]
fight = hdr["fights"][0]
KEY0 = fight["startTime"] + 9000          # absolute report ms of Key start
T = lambda ts: ts - KEY0
actors = {a["id"]: a for a in hdr["masterData"]["actors"]}
wcl_abil = {a["gameID"]: a for a in hdr["masterData"]["abilities"]}
aname = lambda i: actors.get(i, {}).get("name", f"actor {i}")

# ---------------- players ----------------
pd = hdr["playerDetails"]["data"]["playerDetails"]
roles = {}
players_raw = []
for role_key, role in (("tanks", "tank"), ("healers", "healer"), ("dps", "dps")):
    for p in pd.get(role_key, []):
        players_raw.append((role, p))
order = {"tank": 0, "healer": 1, "dps": 2}
players_raw.sort(key=lambda rp: order[rp[0]])
CLASS_NAMES = {"DemonHunter": "Demon Hunter", "DeathKnight": "Death Knight"}
SPEC_IDS = {"Restoration": 264, "Guardian": 104, "Subtlety": 261, "Arms": 71, "Havoc": 577}
pids = [p["id"] for _, p in players_raw]
assert sorted(pids) == sorted(fight["friendlyPlayers"])

# ---------------- OmniCD ----------------
omni_by_spell, omni_by_buff = collections.defaultdict(list), collections.defaultdict(list)
TYPE_MAP = {"defensive": "personal", "tankDefensive": "personal", "externalDefensive": "external", "heal": "healing",
            "raidDefensive": "raid", "dispel": "dispel", "interrupt": "interrupt", "offensive": "offensive"}
src = open(os.path.join(RAW, "omnicd", "OmniCD", "Modules", "Spells", "Spells_Mainline.lua")).read()
for line in src.splitlines():
    if '["spellID"]=' not in line: continue
    g = lambda k: (re.search(r'\["%s"\]=("[^"]*"|\d+|true|\{[^}]*\})' % k, line) or [None, None])[1]
    rec = {"class": g("class").strip('"'), "type": g("type").strip('"'), "spellID": int(g("spellID")),
           "buff": int(g("buff")) if g("buff") and g("buff").isdigit() else None, "name": (g("name") or "").strip('"')}
    d = g("duration")
    if d is None: rec["dur"] = None
    elif d.isdigit(): rec["dur"] = int(d)
    else: rec["dur"] = {int(k): v for k, v in re.findall(r"\[(\d+)\]=(\d+)", d)} or None
    rec["dur"] = rec["dur"] if not isinstance(rec["dur"], dict) else {k: int(v) for k, v in rec["dur"].items()}
    omni_by_spell[rec["spellID"]].append(rec)
    if rec["buff"]: omni_by_buff[rec["buff"]].append(rec)

def omni_lookup(aid, cls=None, spec=None):
    """-> (category, cooldownMs) or (None, None). spellID match first, then buff id."""
    for table in (omni_by_spell, omni_by_buff):
        recs = table.get(aid)
        if not recs: continue
        rec = next((r for r in recs if cls and r["class"] == cls), recs[0])
        cat = TYPE_MAP.get(rec["type"], "utility")
        d = rec["dur"]
        if isinstance(d, dict): d = d.get(spec) or min(d.values())
        return cat, (d * 1000 if d else None)
    return None, None

# ---------------- DB2 dispel types ----------------
DT = {r["ID"]: r["Name_lang"] for r in csv.DictReader(open(os.path.join(RAW, "db2", "SpellDispelType.csv")))}
KEEP_DT = {"Magic", "Curse", "Disease", "Poison", "Bleed", "Enrage"}
dispel_rows = {}
for r in csv.DictReader(open(os.path.join(RAW, "db2", "SpellCategories.csv"))):
    if r["DispelType"] != "0":
        sid = int(r["SpellID"])
        if sid not in dispel_rows or r["DifficultyID"] == "0": dispel_rows[sid] = DT.get(r["DispelType"])
dispel_type = lambda aid: dispel_rows.get(aid) if dispel_rows.get(aid) in KEEP_DT else None

# ---------------- key enemy abilities ----------------
key_src = collections.defaultdict(set)
for line in open(os.path.join(RAW, "den-run-A-enemy-coverage.txt")):
    m = re.match(r"\s+(\d+)\s+\d+\s+.*?LW=(\S+)\s+DBM=(\S+)\s+MDT=(\S+)", line)
    if not m: continue
    aid = int(m.group(1))
    for name, v in (("LittleWigs", m.group(2)), ("DBM", m.group(3)), ("MDT", m.group(4))):
        if v != "-": key_src[aid].add(name)
# Encounter Journal: Den of Nalorakk bosses (journal encounters 2776-2778); flagged Tank/Healer/Deadly/Important/Interruptible
EJ_MASK = 1 | 4 | 16 | 32 | 64
for r in csv.DictReader(open(os.path.join(RAW, "db2", "JournalEncounterSection-sample-bosses.csv"))):
    if r["JournalEncounterID"] in ("2776", "2777", "2778") and r["SpellID"] != "0" and int(r["IconFlags"]) & EJ_MASK:
        key_src[int(r["SpellID"])].add("EncounterJournal")
SRC_ORDER = ["LittleWigs", "DBM", "EncounterJournal", "MDT"]

# ---------------- pulls ----------------
pulls = []
for p in fight["dungeonPulls"]:
    pulls.append({"id": p["id"], "kind": "boss" if p["encounterID"] else "trash", "name": p["name"],
                  "startMs": T(p["startTime"]), "endMs": T(p["endTime"])})
def pull_of(t):
    for p in pulls:
        if p["startMs"] - 1500 <= t <= p["endMs"] + 1500: return p["id"]
    return None

used_ids = set()
def use(i): used_ids.add(i); return i

# ---------------- enemy casts ----------------
ecasts_raw = sorted(J("enemy-casts"), key=lambda e: e["timestamp"])
interrupts = J("party-interrupts")
enemy_casts = []
pending = {}   # (source,instance,ability) -> begincast ts
for e in ecasts_raw:
    if e["abilityGameID"] == 1: continue
    k = (e["sourceID"], e.get("sourceInstance"), e["abilityGameID"])
    if e["type"] == "begincast":
        if k in pending:  # previous begin never finished
            b = pending.pop(k)
            enemy_casts.append({"ts": b, "e": e, "dur": 0, "int": True, "k": k})
        pending[k] = e["timestamp"]
    elif e["type"] == "cast":
        b = pending.pop(k, None)
        if b is not None and e["timestamp"] - b <= 15000:
            enemy_casts.append({"ts": b, "e": e, "dur": e["timestamp"] - b, "int": False, "k": k})
        else:
            if b is not None: enemy_casts.append({"ts": b, "e": e, "dur": 0, "int": True, "k": k})
            enemy_casts.append({"ts": e["timestamp"], "e": e, "dur": 0, "int": False, "k": k})
for k, b in pending.items():
    enemy_casts.append({"ts": b, "e": {"sourceID": k[0], "abilityGameID": k[2]}, "dur": 0, "int": True, "k": k})
# interrupted: begincast with no cast AND (explicit interrupt event within 15 s, or just unfinished: best effort)
out_ecasts = []
for c in sorted(enemy_casts, key=lambda c: c["ts"]):
    aid = c["k"][2]
    sid, aid_ = c["k"][0], c["k"][2]
    interrupted = c["int"] and any(i.get("extraAbilityGameID") == aid_ and i["targetID"] == sid
                                   and 0 <= i["timestamp"] - c["ts"] <= 15000 for i in interrupts)
    rec = {"t": T(c["ts"]), "abilityId": use(aid), "sourceName": aname(c["k"][0]),
           "pullId": pull_of(T(c["ts"])), "dur": c["dur"], "interrupted": interrupted}
    if c["e"].get("targetID") in pids: rec["targetId"] = c["e"]["targetID"]
    out_ecasts.append(rec)
n_interrupt_events = len(interrupts)

# ---------------- damage taken ----------------
dmg = sorted(J("party-damagetaken"), key=lambda e: e["timestamp"])
maxhp_samples = collections.defaultdict(list)
hp_samples = collections.defaultdict(list)   # pid -> [(t, pct, abilityId, sourceID, from_damage)]
dmg_events = collections.defaultdict(list)   # pid -> [(t, abilityId, sourceID, amount, absorbed, hp, maxhp)]
per_sec = collections.defaultdict(lambda: collections.defaultdict(float))   # pid -> sec -> raw damage
ability_dmg_sec = collections.defaultdict(lambda: collections.defaultdict(float))  # sec -> ability -> dmg
for e in dmg:
    pid = e["targetID"]
    if pid not in pids: continue
    if "maxHitPoints" in e: maxhp_samples[pid].append(e["maxHitPoints"])
for pid in pids:
    pass
for pid, _ in [(p["id"], 0) for _, p in players_raw]:
    pass
cast_streams = {pid: sorted(J(f"casts-{pid}"), key=lambda e: e["timestamp"]) for pid in pids}
for pid in pids:
    for e in cast_streams[pid]:
        if "maxHitPoints" in e: maxhp_samples[pid].append(e["maxHitPoints"])
max_hp = {pid: int(statistics.median(maxhp_samples[pid])) for pid in pids}
for e in dmg:
    pid = e["targetID"]
    if pid not in pids: continue
    t = T(e["timestamp"])
    srcactor = actors.get(e["sourceID"], {})
    amount, absorbed = e.get("amount", 0) or 0, e.get("absorbed", 0) or 0
    if "hitPoints" in e:
        hp_samples[pid].append((t, 100.0 * e["hitPoints"] / e["maxHitPoints"], e["abilityGameID"], e["sourceID"], True))
        dmg_events[pid].append((t, e["abilityGameID"], e["sourceID"], amount, absorbed, 100.0 * e["hitPoints"] / e["maxHitPoints"], e.get("overkill") or 0))
    else:
        dmg_events[pid].append((t, e["abilityGameID"], e["sourceID"], amount, absorbed, None, 0))
    if srcactor.get("type") != "NPC": continue     # skip friendly-sourced (e.g. Spirit Link redistribution)
    tot = amount + absorbed
    if tot > 0:
        sec = t // 1000 * 1000
        per_sec[pid][sec] += tot
        ability_dmg_sec[sec][e["abilityGameID"]] += tot
# extra hp samples from the player's own casts (used for recovery only)
extra_hp = {pid: [(T(e["timestamp"]), 100.0 * e["hitPoints"] / e["maxHitPoints"]) for e in cast_streams[pid] if "hitPoints" in e and e["maxHitPoints"]] for pid in pids}

deaths_raw = J("party-deaths")
death_ts = collections.defaultdict(list)
for e in deaths_raw: death_ts[e["targetID"]].append(T(e["timestamp"]))

def low_health(pid):
    samples = sorted(hp_samples[pid])
    allhp = sorted([(t, p) for t, p, *_ in samples] + extra_hp[pid])
    out, i = [], 0
    n = len(samples)
    while i < n:
        t0, pct, *_ = samples[i]
        if pct > 20: i += 1; continue
        best, j = samples[i], i
        while j < n:
            t, p, *_ = samples[j]
            if p > 50 or t - t0 > 10000: break
            if p < best[1]: best = samples[j]
            j += 1
        i = max(j, i + 1)
        tm, pm, aid, sid, _ = best
        if any(0 <= d - tm <= 5000 for d in death_ts[pid]): continue
        rec = None
        for t, p in allhp:
            if t > tm and p > 50: rec = t - tm; break
        nd = [d for d in death_ts[pid] if d > tm]
        if rec is not None and nd and tm + rec > nd[0]: rec = None
        out.append({"t": tm, "minHpPct": round(pm, 1), "abilityId": use(aid), "sourceName": aname(sid), "recoveredMs": rec})
    return out

def deaths(pid):
    out = []
    for e in deaths_raw:
        if e["targetID"] != pid: continue
        t = T(e["timestamp"])
        hits = [d for d in dmg_events[pid] if d[0] <= t and d[3] + d[4] > 0 and d[5] is not None][-5:]
        out.append({"t": t, "abilityId": use(e.get("killingAbilityGameID", 0)), "sourceName": aname(e.get("killerID")),
                    "hpBeforePct": [{"t": h[0], "abilityId": use(h[1]), "amount": h[3], "hpPct": round(h[5], 1)} for h in hits]})
    return out

# ---------------- dispels ----------------
dispels = [e for e in J("party-dispels") if not e.get("isBuff")]

# ---------------- per-player lanes ----------------
COOLDOWN_CATS = {"personal", "external", "healing", "raid", "dispel", "interrupt"}
BUFF_CATS = {"personal", "external", "healing", "raid"}
dur_end = fight["endTime"]
pinfo = {}
for role, p in players_raw:
    pinfo[p["id"]] = {"cls": p["type"].upper(), "spec": SPEC_IDS.get(p["specs"][0]["spec"]), "role": role, "p": p}
ability_player_meta = {}   # id -> (category, cooldownMs)

def pcat(aid, pid):
    pi = pinfo[pid]
    meta = omni_lookup(aid, pi["cls"], pi["spec"])
    ability_player_meta.setdefault(aid, meta)
    return meta[0]

def pet_owner(sid):
    a = actors.get(sid, {})
    return a.get("petOwner") if a.get("petOwner") in pids else sid

lanes = {}
for role, p in players_raw:
    pid = p["id"]
    cds, casts_out, mana = [], [], []
    pend = {}
    mana_n = cast_n = 0
    for e in cast_streams[pid]:
        if e["sourceID"] != pid: continue
        aid = e["abilityGameID"]
        if aid == 1: continue
        t = T(e["timestamp"])
        cr = e.get("classResources") or []
        m = next((r for r in cr if r["type"] == 0 and r["max"]), None)
        cast_n += 1
        if m:
            mana_n += 1
            sec = t // 1000
            pt = [sec * 1000 if False else t, round(100.0 * m["amount"] / m["max"], 1)]
            if mana and mana[-1][0] // 1000 == sec: mana[-1] = pt
            else: mana.append(pt)
        if e["type"] == "begincast":
            pend[aid] = t; continue
        if e["type"] != "cast": continue
        tgt = e.get("targetID")
        raw_tgt = tgt
        tgt = tgt if (tgt in pids and tgt != pid) else None
        tname = actors[raw_tgt]["name"] if (tgt is None and raw_tgt in actors and actors[raw_tgt]["type"] != "Player") else None
        cat = pcat(aid, pid)
        b = pend.pop(aid, None)
        dur = t - b if (b is not None and t - b <= 15000) else 0
        if cat in COOLDOWN_CATS:
            cd = {"t": t, "abilityId": use(aid), "targetId": tgt}
            if cat in ("interrupt", "dispel"):
                for ev in (interrupts if cat == "interrupt" else dispels):
                    if ev["sourceID"] == pid and ev["abilityGameID"] == aid and abs(T(ev["timestamp"]) - t) <= 500:
                        cd["extraAbilityId"] = use(ev["extraAbilityGameID"]); cd["targetName"] = aname(ev["targetID"]); break
            cds.append(cd)
        else:
            cr_ = {"t": b if dur else t, "abilityId": use(aid), "dur": dur, "targetId": tgt}
            if tname: cr_["targetName"] = tname
            casts_out.append(cr_)
    uses_mana = cast_n > 0 and mana_n / cast_n > 0.5
    # buffs
    buffs, open_b = [], {}
    for e in sorted(J(f"buffs-{pid}"), key=lambda e: e["timestamp"]):
        aid = e["abilityGameID"]
        cat = pcat(aid, pid)
        if cat not in BUFF_CATS: continue
        t = T(e["timestamp"])
        k = (aid, e["sourceID"])
        if e["type"] == "applybuff":
            if k in open_b: pass
            else: open_b[k] = t
        elif e["type"] == "removebuff":
            s = open_b.pop(k, None)
            if s is None: s = open_b.pop((aid, next((kk[1] for kk in open_b if kk[0] == aid), None)), None)
            if s is not None: buffs.append({"t": s, "dur": t - s, "abilityId": use(aid), "sourceId": pet_owner(e["sourceID"])})
    endt = T(dur_end)
    for (aid, sid), s in open_b.items():
        buffs.append({"t": s, "dur": endt - s, "abilityId": use(aid), "sourceId": pet_owner(sid)})
    buffs.sort(key=lambda b: b["t"])
    # damage per sec
    dps = [[s, round(100.0 * v / max_hp[pid], 1)] for s, v in sorted(per_sec[pid].items())]
    lanes[pid] = {"deaths": deaths(pid), "lowHealth": low_health(pid), "damagePerSec": dps, "cooldowns": cds,
                  "buffs": buffs, "casts": casts_out, "debuffs": [], "mana": mana if uses_mana else []}
    pinfo[pid]["usesMana"] = uses_mana

# ---------------- debuffs ----------------
open_d, stacks = {}, {}
debuffs = collections.defaultdict(list)
dd = sorted(J("party-debuffs"), key=lambda e: e["timestamp"])
def finish(k, endts, dispelled_by=None):
    s, st, sname = open_d.pop(k)
    stk = stacks.pop(k, 1)
    pid, aid, sid = k
    debuffs[pid].append({"t": s, "dur": endts - s, "abilityId": use(aid), "sourceName": sname, "stacks": stk, "dispelledBy": dispelled_by})
for e in dd:
    pid = e["targetID"]
    if pid not in pids or actors.get(e["sourceID"], {}).get("type") != "NPC": continue
    aid, sid = e["abilityGameID"], e["sourceID"]
    k = (pid, aid, sid)
    t = T(e["timestamp"])
    if e["type"] == "applydebuff":
        if k in open_d: finish(k, t)
        open_d[k] = (t, 1, aname(sid)); stacks[k] = 1
    elif e["type"] == "applydebuffstack":
        if k not in open_d: open_d[k] = (t, 1, aname(sid))
        stacks[k] = max(stacks.get(k, 1), e["stack"])
    elif e["type"] == "removedebuff":
        if k not in open_d: continue
        by = None
        for d in dispels:
            if d["targetID"] == pid and d["extraAbilityGameID"] == aid and abs(T(d["timestamp"]) - t) <= 1000:
                by = d["sourceID"]; break
        finish(k, t, by)
for k in list(open_d): finish(k, T(dur_end))
for pid in pids: lanes[pid]["debuffs"] = sorted(debuffs[pid], key=lambda d: d["t"])

# ---------------- party damage + spikes ----------------
party = collections.defaultdict(float)
for pid in pids:
    for s, v in per_sec[pid].items(): party[s] += 100.0 * v / max_hp[pid]
party_dps = [[s, round(v, 1)] for s, v in sorted(party.items())]

def find_spikes(window_ms, thr):
    if not party: return []
    secs = sorted(party)
    s0, s1 = secs[0], secs[-1] + window_ms
    spikes, cur = [], None
    for e in range(s0, s1 + 1000, 1000):
        w = sum(party.get(s, 0) for s in range(e - window_ms + 1000, e + 1, 1000))
        if w >= thr:
            if cur is None: cur = {"first": e, "last": e, "peak": w}
            else: cur["last"] = e; cur["peak"] = max(cur["peak"], w)
        elif cur is not None: spikes.append(cur); cur = None
    if cur: spikes.append(cur)
    out = []
    for c in spikes:
        lo, hi = c["first"] - window_ms + 1000, c["last"]
        active = [s for s in secs if lo <= s <= hi]
        start, end = active[0], active[-1] + 1000
        ad = collections.defaultdict(float)
        for s in active:
            for a, v in ability_dmg_sec[s].items(): ad[a] += v
        ranked = [a for a, _ in sorted(ad.items(), key=lambda x: -x[1])]
        top = [a for a in ranked if a != 1][:3] or ranked[:3]
        out.append({"startMs": start, "endMs": end, "peakPctSum": round(c["peak"], 1), "topAbilityIds": [use(a) for a in top]})
    return out
spikes = find_spikes(SPIKE_WINDOW_MS, SPIKE_THRESHOLD)

# ---------------- abilities lookup ----------------
used_ids.discard(0)
enemy_ids = {c["abilityId"] for c in out_ecasts}
debuff_ids = {d["abilityId"] for p in pids for d in lanes[p]["debuffs"]}
for p in pids:
    for k in ("lowHealth",):
        pass
abilities = {}
for aid in sorted(used_ids):
    w = wcl_abil.get(aid, {})
    a = {"name": w.get("name", f"Ability {aid}"), "icon": w.get("icon")}
    if aid in ability_player_meta:
        a["category"], a["cooldownMs"] = ability_player_meta[aid]
    if aid in debuff_ids: a["dispelType"] = dispel_type(aid)
    if aid in enemy_ids or aid in debuff_ids or aid in key_src:
        srcs = [s for s in SRC_ORDER if s in key_src.get(aid, ())]
        a["key"] = bool(srcs); a["keySources"] = srcs
    abilities[str(aid)] = a

# ---------------- v2: descriptions, cast times, MDT ----------------
import glob
def mdt_parse():
    f = glob.glob(os.path.join(RAW, "mdt", "*", "Midnight", "DenOfNalorakk.lua"))[0]
    txt = open(f).read()
    spells = {}
    for m in re.finditer(r'\n  \[(\d+)\] = \{\n    \["name"\] = "([^"]*)".*?\["spells"\] = \{(.*?)\n    \},', txt[txt.index("MDT.dungeonEnemies"):], re.S):
        for sm in re.finditer(r'\[(\d+)\] = \{(.*?)\}', m.group(3), re.S):
            e = spells.setdefault(int(sm.group(1)), {"flags": set(), "npcs": []})
            e["flags"].update(re.findall(r'\["(\w+)"\] = true', sm.group(2)))
            if m.group(2) not in e["npcs"]: e["npcs"].append(m.group(2))
    return spells
mdt_spells = mdt_parse()
need = set(used_ids)
def rd(name): return csv.DictReader(open(os.path.join(RAW, "db2", name + ".csv"), encoding="utf-8"))
spell_txt = {int(r["ID"]): (r["Description_lang"], r["AuraDescription_lang"]) for r in rd("Spell") if int(r["ID"]) in need}
# resolve referenced spells too ($123s1)
ref = set()
for d, a in spell_txt.values():
    for m in re.finditer(r"\$(\d{4,})[a-zA-Z]", (d or "") + (a or "")): ref.add(int(m.group(1)))
eff, misc = {}, {}
for r in rd("SpellEffect"):
    sid = int(r["SpellID"])
    if (sid in need or sid in ref) and r["DifficultyID"] == "0":
        eff[(sid, int(r["EffectIndex"]) + 1)] = r
for r in rd("SpellMisc"):
    sid = int(r["SpellID"])
    if (sid in need or sid in ref) and r["DifficultyID"] == "0": misc[sid] = r
durs = {r["ID"]: int(r["Duration"]) for r in rd("SpellDuration")}
cts = {r["ID"]: int(r["Base"]) for r in rd("SpellCastTimes")}
rads = {r["ID"]: float(r["Radius"]) for r in rd("SpellRadius")}
def fmt_num(x):
    x = abs(x); return str(int(x)) if x == int(x) else f"{x:g}"
def secs(ms):
    v = ms / 1000; return fmt_num(v) + " sec"
def tok(sid, kind, idx):
    e = eff.get((sid, idx or 1))
    try:
        if kind in ("s", "m", "w") and e: return fmt_num(float(e["EffectBasePointsF"]))
        if kind == "t" and e and float(e["EffectAuraPeriod"]): return fmt_num(int(e["EffectAuraPeriod"]) / 1000)
        if kind == "a" and e: return fmt_num(rads[e["EffectRadiusIndex_0"]])
        if kind == "d" and sid in misc: return secs(durs[misc[sid]["DurationIndex"]]).replace(" sec", " sec")
    except (KeyError, ValueError): pass
    return "X"
def clean(txt, sid):
    if not txt: return None
    t = re.sub(r"\|c[0-9A-Fa-f]{8}|\|r", "", txt)
    t = re.sub(r"\|[Hh][^|]*\|h|\|h", "", t)
    t = re.sub(r"\$@spell(desc|aura)\d+", "\u2026", t)
    for _ in range(4):   # ${...} expressions, nested
        t2 = re.sub(r"\$\{[^${}]*\}", "\u2026", t)
        t2 = re.sub(r"\$\{[^{}]*\}", "\u2026", t2)
        if t2 == t: break
        t = t2
    for _ in range(4):   # $?s123[a][b] conditionals: keep the else-branch if non-empty, otherwise drop
        t2 = re.sub(r"\$\?[a-z]?[\d]*(?:\[[^\]]*\])+?\[([^\]]*)\]", lambda m: m.group(1), t)
        t2 = re.sub(r"\$\?[a-z]?\d*\[[^\]]*\]\[([^\]]*)\]", lambda m: m.group(1), t2)
        t2 = re.sub(r"\$\?[^\[]*\[([^\]]*)\]", lambda m: m.group(1), t2)
        if t2 == t: break
        t = t2
    t = re.sub(r"\$(\d{4,})([smtwadSMTWAD])(\d?)", lambda m: tok(int(m.group(1)), m.group(2).lower(), int(m.group(3) or 1)), t)
    t = re.sub(r"\$([smtwadSMTWAD])(\d?)", lambda m: tok(sid, m.group(1).lower(), int(m.group(2) or 1)), t)
    t = re.sub(r"\$[lL]([^:;]*):([^;]*);", lambda m: m.group(2) if True else m.group(1), t)   # plural: use plural form
    t = re.sub(r"\$[a-zA-Z<][^\s.,;:)]*", "X", t)
    t = re.sub(r"[$|]", "", t)
    t = re.sub(r"\s+", " ", t.replace("\r", " ").replace("\n", " ")).strip()
    return t or None
for aid in list(abilities):
    i = int(aid); a = abilities[aid]
    d, au = spell_txt.get(i, (None, None))
    a["description"] = clean(d, i); a["auraDescription"] = clean(au, i)
    ct = None
    if i in misc and misc[i]["CastingTimeIndex"] in cts: ct = cts[misc[i]["CastingTimeIndex"]] or None
    a["castTimeMs"] = ct
    m = mdt_spells.get(i) if i in enemy_ids or i in debuff_ids or i in mdt_spells else None
    a["mdt"] = ({"interruptible": "interruptible" in m["flags"], "flags": sorted(f for f in m["flags"] if f != "interruptible"),
                 "npcs": m["npcs"]} if m else None)

players = []
for role, p in players_raw:
    pid = p["id"]
    players.append({"id": pid, "name": p["name"], "class": CLASS_NAMES.get(p["type"], p["type"]), "spec": p["specs"][0]["spec"],
                    "role": role, "usesMana": pinfo[pid]["usesMana"] or role == "healer", "maxHp": max_hp[pid]})

date = datetime.datetime.fromtimestamp((hdr["startTime"] + fight["startTime"]) / 1000, datetime.timezone.utc).strftime("%Y-%m-%d")
data = {
    "run": {"title": f"{fight['name']} +{fight['keystoneLevel']}", "region": "US", "date": date, "reportCode": hdr["code"],
            "fightId": fight["id"], "keyStartLogMs": KEY0, "durationMs": T(fight["endTime"]), "timed": True},
    "pulls": pulls, "players": players, "abilities": abilities, "enemyCasts": out_ecasts,
    "lanes": {str(pid): lanes[pid] for pid in pids},
    "partyDamagePerSec": party_dps,
    "spikeRule": {"windowMs": SPIKE_WINDOW_MS, "thresholdPctSum": SPIKE_THRESHOLD},
    "spikes": spikes,
}
with open(OUT, "w") as f:
    f.write("// PROTOTYPE data: Sample Run A. Generated by data/build/build.py from Warcraft Logs; do not edit.\nwindow.RUN_DATA = ")
    json.dump(data, f, separators=(",", ":"))
    f.write(";\n")
print("wrote", OUT, os.path.getsize(OUT), "bytes; spikes", len(spikes), "threshold", SPIKE_THRESHOLD)
