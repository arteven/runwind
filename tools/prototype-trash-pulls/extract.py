#!/usr/bin/env python3
"""PROTOTYPE, THROWAWAY: per-key facts (units, hits, deaths, damage done) for trash-Pull rule experiments.
    python3 -I tools/prototype-trash-pulls/extract.py OUT.js LOG1 [LOG2 ...]
"""
import collections, datetime as dt, json, os, statistics, sys

HEALER_SPECS = {65, 105, 256, 257, 264, 270, 1468}
DMG = {b"SPELL_DAMAGE", b"SPELL_PERIODIC_DAMAGE", b"RANGE_DAMAGE", b"SWING_DAMAGE_LANDED",
       b"SPELL_BUILDING_DAMAGE", b"DAMAGE_SPLIT", b"ENVIRONMENTAL_DAMAGE"}
MISS = {b"SPELL_MISSED", b"SWING_MISSED", b"RANGE_MISSED"}
ALWAYS = DMG | MISS | {b"UNIT_DIED", b"UNIT_DESTROYED", b"PARTY_KILL", b"ENCOUNTER_START", b"ENCOUNTER_END", b"COMBATANT_INFO"}
SRCF = {b"SPELL_CAST_START", b"SPELL_CAST_SUCCESS", b"SPELL_AURA_APPLIED", b"SPELL_AURA_REFRESH", b"SPELL_AURA_APPLIED_DOSE"}
PREFIX = {"SPELL": 3, "RANGE": 3, "SWING": 0, "ENVIRONMENTAL": 1, "DAMAGE": 3}
DMG_S = {x.decode() for x in DMG}
MISS_S = {x.decode() for x in MISS}
NILG = ("0000000000000000", "nil", "")


def split_fields(text):
    out, cur, depth, quote = [], [], 0, False
    for ch in text:
        if quote:
            cur.append(ch)
            if ch == '"':
                quote = False
        elif ch == '"':
            quote = True; cur.append(ch)
        elif ch in "[(":
            depth += 1; cur.append(ch)
        elif ch in "])":
            depth -= 1; cur.append(ch)
        elif ch == "," and depth == 0:
            out.append("".join(cur)); cur = []
        else:
            cur.append(ch)
    out.append("".join(cur))
    return out


def fast_split(text):
    if "[" in text or "(" in text:
        return split_fields(text)
    parts = text.split(",")
    if '"' not in text:
        return parts
    out, buf = [], None
    for p in parts:
        odd = p.count('"') % 2 == 1
        if buf is not None:
            buf += "," + p
            if odd:
                out.append(buf); buf = None
        elif odd:
            buf = p
        else:
            out.append(p)
    if buf is not None:
        out.append(buf)
    return out


def unq(s):
    return s[1:-1] if len(s) >= 2 and s[0] == s[-1] == '"' else s


_days = {}


def stamp_t(st):
    """st: bytes like 12/17/2026 22:02:13.8621 (last digit = UTC offset hours)."""
    s = st.decode()
    k = s[:10]
    d = _days.get(k)
    if d is None:
        d = _days[k] = dt.date(int(s[6:10]), int(s[0:2]), int(s[3:5])).toordinal() * 86400
    return d + int(s[11:13]) * 3600 + int(s[14:16]) * 60 + int(s[17:19]) + int(s[20:23]) / 1000 - int(s[23:]) * 3600


def advanced(ev, f):
    kind = ev.split("_")[0]
    base = 8 + PREFIX.get(kind, 3)
    if len(f) < base + 17:
        return None
    a = f[base:base + 19]
    try:
        return {"info": a[0], "hp": int(a[2]), "max": int(a[3]), "end": base + 19}
    except ValueError:
        return None


def dmg_suffix(f, adv):
    i = adv["end"]
    try:
        return int(f[i]), int(f[i + 6]) if f[i + 6] != "nil" else 0
    except (ValueError, IndexError):
        return None


def flg(s):
    try:
        return int(s, 16)
    except ValueError:
        return 0


def parse_line(raw):
    i = raw.find(b"  ")
    t = stamp_t(raw[:i])
    f = fast_split(raw[i + 2:].decode("utf-8", "replace"))
    return t, f[0], f[1:]


# ------------------------------------------------------------------ segmentation

def segment(path):
    cur = None
    last = None
    with open(path, "rb") as fh:
        for raw in fh:
            if not raw.endswith(b"\n"):
                break
            raw = raw.rstrip(b"\r\n")
            i = raw.find(b"  ")
            if i < 0:
                continue
            j = raw.find(b",", i)
            ev = raw[i + 2:j] if j > 0 else raw[i + 2:]
            if ev == b"CHALLENGE_MODE_START":
                t, _, f = parse_line(raw)
                if cur:
                    yield finish(cur, t, "abandoned", None, path)
                cur = {"t0": t, "zone": unq(f[0]), "zid": int(f[1]), "level": int(f[3]), "lines": []}
                last = t
            elif cur is None:
                continue
            elif ev == b"CHALLENGE_MODE_END":
                t, _, f = parse_line(raw)
                if int(f[2]) > 0:
                    yield finish(cur, t, "timed" if f[1] == "1" else "over time", int(f[3]), path)
                else:
                    yield finish(cur, t, "abandoned", None, path)
                cur = None
            elif ev == b"ZONE_CHANGE":
                t, _, f = parse_line(raw)
                if int(f[0]) != cur["zid"]:
                    yield finish(cur, t, "abandoned", None, path)
                    cur = None
            elif ev in ALWAYS or (ev in SRCF and raw[j + 1:j + 9] in (b"Creature", b"Vehicle-")):
                cur["lines"].append(raw)
    if cur:
        t = last
        if cur["lines"]:
            t = parse_line(cur["lines"][-1])[0]
        yield finish(cur, t, "unknown", None, path)


def finish(cur, tend, outcome, endms, path):
    print(f"  analysing {cur['zone']} +{cur['level']} {outcome} ({len(cur['lines'])} lines)", file=sys.stderr)
    return analyse(cur, tend, outcome, endms, os.path.basename(path))


# ------------------------------------------------------------------ analysis

def analyse(cur, tend, outcome, endms, fname):
    t0 = cur["t0"]
    parsed = []
    for raw in cur["lines"]:
        t, ev, f = parse_line(raw)
        parsed.append((round(t - t0, 3), ev, f))
    cur["lines"] = None
    length = round(tend - t0, 3)

    # players
    players, spec_of = [], {}
    for t, ev, f in parsed:
        if ev == "COMBATANT_INFO" and f[0] not in spec_of:
            head = []
            for x in f[1:]:
                if x.startswith("["):
                    break
                head.append(x)
            spec_of[f[0]] = int(head[-1])
            players.append(f[0])
    pidx = {g: i for i, g in enumerate(players)}
    pname = {}
    pmax = collections.defaultdict(list)

    def party_side(g, fl):
        return g in pidx or (bool(fl & 0x3) and not fl & 0x40 and g not in NILG)

    def hostile_unit(g, fl):
        return g.startswith(("Creature-", "Vehicle-")) and bool(fl & 0x40) and bool(fl & 0x800) and not fl & 0x3000

    enc_open, enc_windows, bosses = None, [], []
    units = {}
    died = {}
    hits = []
    dealt_bins = collections.defaultdict(int)

    def unit(g, name, create=True):
        u = units.get(g)
        if u is None and create:
            try:
                npc = int(g.split("-")[5])
            except (IndexError, ValueError):
                npc = 0
            u = units[g] = {"guid": g, "npc": npc, "name": unq(name), "maxHp": 0, "first": None, "last": None,
                            "died": None, "dealt": 0, "boss": False, "_in": False, "_out": False}
        return u

    def touch(u, t):
        if u["first"] is None:
            u["first"] = t
            u["boss"] = enc_open is not None
        u["last"] = t

    for t, ev, f in parsed:
        if ev == "ENCOUNTER_START":
            enc_open = (t, unq(f[1]))
        elif ev == "ENCOUNTER_END":
            if enc_open:
                bosses.append({"name": enc_open[1], "start": enc_open[0], "end": t, "kill": f[4] == "1"})
                enc_open = None
        elif ev in ("UNIT_DIED", "UNIT_DESTROYED", "PARTY_KILL"):
            g = f[4]
            if g.startswith(("Creature-", "Vehicle-")) and (g not in died or t < died[g]):
                died[g] = t
        elif ev in ("SPELL_CAST_START", "SPELL_CAST_SUCCESS", "SPELL_AURA_APPLIED", "SPELL_AURA_REFRESH", "SPELL_AURA_APPLIED_DOSE"):
            sg, sf, dg, df = f[0], flg(f[2]), f[4], flg(f[6])
            if hostile_unit(sg, sf):
                tgt_party = party_side(dg, df)
                if ev.startswith("SPELL_AURA"):
                    if tgt_party:
                        touch(unit(sg, f[1]), t)
                else:
                    u = unit(sg, f[1], create=tgt_party)
                    if u:
                        touch(u, t)
        elif ev in MISS_S:
            sg, sf, dg, df = f[0], flg(f[2]), f[4], flg(f[6])
            for a, af, b, bf, nm in ((sg, sf, dg, df, f[1]), (dg, df, sg, sf, f[5])):
                if hostile_unit(a, af) and party_side(b, bf):
                    touch(unit(a, nm), t)
            # A hit a shield took whole is a MISSED line with ABSORB, not a damage line: it is still damage taken.
            if dg in pidx:
                m = 8 if ev == "SWING_MISSED" else 11
                if len(f) > m + 2 and f[m] == "ABSORB":
                    try:
                        amt = int(f[m + 2])
                    except ValueError:
                        amt = 0
                    if amt > 0:
                        ab = "Melee" if ev == "SWING_MISSED" else unq(f[9])
                        k = "u" if sg in NILG else "e" if sf & 0x40 else "p" if sg in pidx else "f"
                        hits.append([t, pidx[dg], amt, ab, "" if sg in NILG else unq(f[1]), k])
        elif ev in DMG_S:
            sg, sn, sf, dg, dn, df = f[0], f[1], flg(f[2]), f[4], f[5], flg(f[6])
            kind = ev.split("_")[0]
            adv = advanced(ev, f)
            su = dmg_suffix(f, adv) if adv else None
            amount, absorbed = su if su else (None, 0)
            if dg in pidx:
                pname[dg] = unq(dn)
                if adv and adv["info"] == dg:
                    pmax[dg].append(adv["max"])
                if amount is not None:
                    if ev == "ENVIRONMENTAL_DAMAGE":
                        k, ab = "v", unq(f[adv["end"] - 1])  # the type sits right after the advanced block
                    else:
                        ab = "Melee" if kind == "SWING" else unq(f[9])
                        if sg in NILG:
                            k = "u"
                        elif sf & 0x40:
                            k = "e"
                        elif sg in pidx:
                            k = "p"
                        else:
                            k = "f"
                    hits.append([t, pidx[dg], amount + max(absorbed, 0), ab, "" if sg in NILG else unq(sn), k])
            if sg in pidx:
                pname[sg] = unq(sn)
            if ev == "ENVIRONMENTAL_DAMAGE":
                continue
            if hostile_unit(dg, df) and party_side(sg, sf):
                u = unit(dg, dn)
                touch(u, t)
                u["_in"] = True
                if amount is not None:
                    u["dealt"] += amount
                    dealt_bins[int(t)] += amount
                if adv and adv["info"] == dg:
                    u["maxHp"] = max(u["maxHp"], adv["max"])
            if hostile_unit(sg, sf) and party_side(dg, df):
                u = unit(sg, sn)
                touch(u, t)
                u["_out"] = True
    hits.sort(key=lambda h: h[0])

    deaths = []
    for t, ev, f in parsed:
        if ev == "UNIT_DIED" and f[4] in pidx and f[-1].strip() == "0":
            pi = pidx[f[4]]
            ab = ""
            for h in reversed(hits):
                if h[0] > t:
                    continue
                if h[0] < t - 2.0:
                    break
                if h[1] == pi:
                    ab = h[3]
                    break
            deaths.append([t, pi, ab])

    out_units = []
    for g, u in units.items():
        if not (u["_in"] or u["_out"]):
            continue
        u["died"] = died.get(g)
        del u["_in"], u["_out"]
        out_units.append(u)
    out_units.sort(key=lambda u: u["first"])
    n = int(length) + 1
    dealt = [dealt_bins.get(i, 0) for i in range(n)]
    plist = []
    for g in players:
        mh = pmax[g]
        plist.append({"guid": g, "name": pname.get(g, ""), "spec": spec_of[g], "healer": spec_of[g] in HEALER_SPECS,
                      "maxHp": int(statistics.median(mh)) if mh else 0})
    return {"key": {"zone": cur["zone"], "level": cur["level"], "file": fname, "outcome": outcome, "length": length, "endMs": endms},
            "players": plist, "bosses": bosses, "units": out_units, "hits": hits, "dealt": dealt, "deaths": deaths,
            "_t0": t0}


def main():
    out = sys.argv[1]
    runs = []
    for p in sys.argv[2:]:
        print(p, file=sys.stderr)
        runs.extend(segment(p))
    # the same key can sit in two overlapping logs: keep the longer one
    best = {}
    for r in runs:
        k = (round(r["_t0"], 1), r["key"]["zone"], r["key"]["level"])
        if k not in best or r["key"]["length"] > best[k]["key"]["length"]:
            best[k] = r
    runs = sorted(best.values(), key=lambda r: r["_t0"])
    for r in runs:
        del r["_t0"]
    with open(out, "w") as fh:
        fh.write("window.RUNS = " + json.dumps(runs, separators=(",", ":")) + ";")
    print(f"wrote {out}: {os.path.getsize(out)} bytes, {len(runs)} keys")
    for r in runs:
        k = r["key"]
        print(f"\n== {k['zone']} +{k['level']} {k['outcome']} length {k['length']:.1f}s endMs {k['endMs']} file {k['file']}")
        print(f"   players {len(r['players'])}: " + ", ".join(f"{p['name']}({p['spec']}{'H' if p['healer'] else ''},{p['maxHp']})" for p in r["players"]))
        print(f"   units {len(r['units'])} (boss-flag {sum(u['boss'] for u in r['units'])}); bosses {len(r['bosses'])}: "
              + "; ".join(f"{b['name']}{'*' if b['kill'] else ''}" for b in r["bosses"]))
        print(f"   deaths {len(r['deaths'])}")
        by = collections.defaultdict(lambda: [0, 0])
        ab = collections.defaultdict(lambda: collections.defaultdict(lambda: [0, 0]))
        for h in r["hits"]:
            by[h[5]][0] += 1; by[h[5]][1] += h[2]
            ab[h[5]][h[3]][0] += 1; ab[h[5]][h[3]][1] += h[2]
        print("   hits " + len(r["hits"]).__str__() + ": " + ", ".join(f"{kk}={v[0]}/{v[1]}" for kk, v in sorted(by.items())))
        for kk in ("p", "f"):
            if ab[kk]:
                print(f"   kind {kk}: " + "; ".join(f"{a} {v[0]}x{v[1]}" for a, v in sorted(ab[kk].items(), key=lambda x: -x[1][0])))


if __name__ == "__main__":
    main()
