#!/usr/bin/env python3
"""PROTOTYPE (#142), THROWAWAY: can Runwind's own parser turn the game's combat log into what a Replay needs?

Reads a WoWCombatLog-*.txt (complete lines only), cuts it into keys, and builds, for each key, the same
facts Runwind's CombatEvents holds (players, Pulls, hits with health left, deaths, damage, casts, interrupts,
dispels, buffs, debuffs, mana). Prints what it found and what it could not. No tests, no polish.

    python3 -I tools/prototype-combatlog/parse.py artifacts/combatlog/WoWCombatLog-121726_220213.txt [--json out.json]
"""
import collections
import datetime as dt
import json
import re
import statistics
import sys

# ---------------------------------------------------------------- reading

STAMP = re.compile(rb"^(\d+)/(\d+)/(\d+) (\d+):(\d+):(\d+)\.(\d{3})([+-]?\d+)  ")


def read_complete_lines(path):
    """Complete lines only: a file being written can end in a half line, which is left for next time."""
    data = open(path, "rb").read()
    end = data.rfind(b"\n") + 1
    for raw in data[:end].split(b"\n")[:-1] if end else []:
        yield raw.rstrip(b"\r")   # the game writes CRLF
    return


def split_fields(text):
    """Split on commas outside quotes, [] and ()."""
    out, cur, depth, quote = [], [], 0, False
    for ch in text:
        if quote:
            cur.append(ch)
            if ch == '"':
                quote = False
        elif ch == '"':
            quote = True
            cur.append(ch)
        elif ch in "[(":
            depth += 1
            cur.append(ch)
        elif ch in "])":
            depth -= 1
            cur.append(ch)
        elif ch == "," and depth == 0:
            out.append("".join(cur))
            cur = []
        else:
            cur.append(ch)
    out.append("".join(cur))
    return out


def unq(s):
    return s[1:-1] if len(s) >= 2 and s[0] == s[-1] == '"' else s


class Line:
    __slots__ = ("t", "ev", "f", "raw")


def parse(raw, stats):
    m = STAMP.match(raw)
    if not m:
        stats["unparsed"] += 1
        return None
    mo, d, y, h, mi, s, ms, off = m.groups()
    local = dt.datetime(int(y), int(mo), int(d), int(h), int(mi), int(s), int(ms) * 1000)
    # The stamp is the computer's clock; the number after the milliseconds is its UTC offset in hours.
    offset = int(off)
    stats["offsets"][offset] += 1
    utc = local - dt.timedelta(hours=offset)
    text = raw[m.end():].decode("utf-8", "replace")
    parts = split_fields(text)
    ln = Line()
    ln.t = (utc - EPOCH).total_seconds()
    ln.ev = parts[0]
    ln.f = parts[1:]
    ln.raw = None
    return ln


EPOCH = dt.datetime(1970, 1, 1)

# ---------------------------------------------------------------- helpers

PLAYER = "Player-"
DAMAGE_EVENTS = {"SPELL_DAMAGE", "SPELL_PERIODIC_DAMAGE", "RANGE_DAMAGE", "SWING_DAMAGE_LANDED", "SPELL_BUILDING_DAMAGE",
                 "SPELL_DAMAGE_SUPPORT", "SPELL_PERIODIC_DAMAGE_SUPPORT", "ENVIRONMENTAL_DAMAGE", "DAMAGE_SPLIT"}
PREFIX = {"SPELL": 3, "RANGE": 3, "SWING": 0, "ENVIRONMENTAL": 1, "DAMAGE": 3}

LUST = {2825: "Bloodlust", 32182: "Heroism", 80353: "Time Warp", 390386: "Fury of the Aspects", 264667: "Primal Rage"}
SATED = {57724, 57723, 80354, 264689, 390435}

# Specs by id that heal (the spec is the last number before the first '[' in COMBATANT_INFO).
HEALER_SPECS = {65: "Holy Paladin", 105: "Restoration Druid", 256: "Discipline", 257: "Holy Priest",
                264: "Restoration Shaman", 270: "Mistweaver", 1468: "Preservation Evoker"}


def is_player(g):
    return g.startswith(PLAYER)


def flags(s):
    return int(s, 16)


def advanced(ev, f):
    """The advanced-params block (starts at the infoGUID) for events that carry it, as a dict."""
    kind = ev.split("_")[0]
    if ev.startswith("SWING") or kind in ("SPELL", "RANGE", "ENVIRONMENTAL", "DAMAGE"):
        pass
    base = 8 + PREFIX.get(kind, 3)
    if len(f) < base + 17:
        return None
    a = f[base:base + 19]
    try:
        return {"info": a[0], "owner": a[1], "hp": int(a[2]), "max": int(a[3]), "absorb": int(a[7]),
                "ptype": int(a[10]), "cur": int(a[11]), "pmax": int(a[12]), "x": float(a[14]), "y": float(a[15]),
                "end": base + 19}
    except ValueError:
        return None


def damage_suffix(ev, f, adv):
    """amount, overkill, absorbed (the event's own) once the advanced block is past."""
    i = adv["end"]
    try:
        return int(f[i]), int(f[i + 2]), int(f[i + 6]) if f[i + 6] != "nil" else 0
    except (ValueError, IndexError):
        return None


def mmss(sec):
    return f"{int(sec // 60)}:{sec % 60:04.1f}"


# ---------------------------------------------------------------- the run

def main():
    path = sys.argv[1]
    jsonout = sys.argv[sys.argv.index("--json") + 1] if "--json" in sys.argv else None
    stats = {"unparsed": 0, "offsets": collections.Counter()}
    lines = []
    n = 0
    for raw in read_complete_lines(path):
        n += 1
        ln = parse(raw, stats)
        if ln:
            lines.append(ln)
    print(f"{path}: {n} complete lines, {len(lines)} parsed, {stats['unparsed']} unparsed; UTC offsets seen: {dict(stats['offsets'])}")

    # keys: START .. END(success flag) or, when no END, the next time the log leaves the instance / starts anything
    keys = []
    cur = None
    for i, ln in enumerate(lines):
        if ln.ev == "CHALLENGE_MODE_START":
            if cur:
                cur["end_i"] = i
                cur["ended"] = "next key start / log header"
                keys.append(cur)
            cur = {"start_i": i, "zone": unq(ln.f[0]), "zone_id": int(ln.f[1]), "level": int(ln.f[3]), "end_i": None, "ended": None}
        elif ln.ev == "COMBAT_LOG_VERSION" and cur and i > cur["start_i"]:
            # a new logging session. Not the end of the key by itself (the log can be toggled), note it.
            cur.setdefault("headers", []).append(i)
        elif ln.ev == "CHALLENGE_MODE_END" and cur and int(ln.f[2]) > 0:
            cur["end_i"] = i
            cur["ended"] = "CHALLENGE_MODE_END"
            cur["success"] = ln.f[1] == "1"
            cur["total_ms"] = int(ln.f[3])
            keys.append(cur)
            cur = None
        elif ln.ev == "ZONE_CHANGE" and cur and int(ln.f[0]) != cur["zone_id"] and cur["end_i"] is None:
            cur["end_i"] = i
            cur["ended"] = f"ZONE_CHANGE to {unq(ln.f[1])}"
            cur["success"] = None
            keys.append(cur)
            cur = None
    if cur:
        cur["end_i"] = len(lines) - 1
        cur["ended"] = "end of file (key still running or log cut)"
        keys.append(cur)

    report = []
    for k in keys:
        report.append(analyse(lines, k))
    if jsonout:
        json.dump(report, open(jsonout, "w"), indent=1, default=str)


def analyse(lines, k):
    seg = lines[k["start_i"]:k["end_i"] + 1]
    t0 = seg[0].t
    zero = t0 + 9.0   # Key start = the countdown reaching zero, measured earlier at 9.0 s after the start line
    print()
    print("=" * 100)
    print(f"KEY {k['zone']} +{k['level']}  ended: {k['ended']}  success={k.get('success')}  "
          f"line-span {mmss(seg[-1].t - t0)}  logging-header-lines-inside={len(k.get('headers', []))}")
    if k.get("total_ms"):
        print(f"  CHALLENGE_MODE_END total {k['total_ms']/1000:.1f}s")

    # --- roster: friendly Player GUIDs seen as a *target* of damage/heals with party/raid affiliation
    roster_names = {}
    spec_of = {}
    maxhp_samples = collections.defaultdict(list)
    ci_count = 0
    for ln in seg:
        if ln.ev == "COMBATANT_INFO":
            ci_count += 1
            g = ln.f[0]
            # spec = the last bare number before the first '[' (no fixed argument position)
            head = []
            for x in ln.f[1:]:
                if x.startswith("["):
                    break
                head.append(x)
            spec_of[g] = int(head[-1])
            spec_pos = len(head)  # for reporting where it sat
        else:
            for gi, ni, fi in ((0, 1, 2), (4, 5, 6)):
                if len(ln.f) > fi and ln.f[gi].startswith(PLAYER):
                    fl = flags(ln.f[fi]) if ln.f[fi].startswith("0x") else 0
                    if fl & 0x7:   # mine / party / raid, not outsider (0x8)
                        roster_names[ln.f[gi]] = unq(ln.f[ni])
    party = list(roster_names)
    print(f"  roster by affiliation flags: {len(party)} players; COMBATANT_INFO lines: {ci_count}; "
          f"specs known for {len([g for g in party if g in spec_of])}")
    print("  (order of COMBATANT_INFO inside key: first at +%s)" %
          (mmss(next((ln.t for ln in seg if ln.ev == 'COMBATANT_INFO'), t0) - t0)))
    healers = [g for g in party if spec_of.get(g) in HEALER_SPECS]
    print(f"  healers by spec: {[(roster_names[g].split('-')[0][:3] + '…', HEALER_SPECS[spec_of[g]]) for g in healers]}")

    # --- Pulls: bosses from ENCOUNTER_*, trash by clustering combat activity against hostile creatures
    bosses = []
    open_enc = None
    for ln in seg:
        if ln.ev == "ENCOUNTER_START":
            open_enc = (ln.t, int(ln.f[0]), unq(ln.f[1]))
        elif ln.ev == "ENCOUNTER_END" and open_enc:
            bosses.append((open_enc[0], ln.t, open_enc[1], open_enc[2], ln.f[4] == "1", int(ln.f[5]) / 1000))
            open_enc = None
    print(f"  boss attempts: {len(bosses)}")
    for b in bosses:
        print(f"    {b[3]:<22} enc {b[2]}  {mmss(b[0]-zero) if b[0]>=zero else '-'+mmss(zero-b[0])} .. {mmss(b[1]-zero)}  "
              f"{'KILL' if b[4] else 'WIPE'}  fight {b[5]:.1f}s (END line says; stamps say {b[1]-b[0]:.1f}s)")

    # Pulls by enemy engagement. A unit is engaged at its first damage dealt to / taken from the party side.
    # (Reaction 0x40 hostile NPC; party side = player-controlled 0x100 friendly 0x10 with affiliation mine/party/raid.)
    def hostile(g, fl):
        return g.startswith(("Creature-", "Vehicle-")) and bool(fl & 0x40) and not fl & 0x100

    def friendly(g, fl):
        return g.startswith((PLAYER, "Pet-")) and bool(fl & 0x10) and bool(fl & 0x7)

    engaged = {}     # unit guid -> [first, last]
    killed = {}
    names_of = {}
    for ln in seg:
        e = ln.ev
        if e in ("SPELL_DAMAGE", "SWING_DAMAGE", "SPELL_PERIODIC_DAMAGE", "RANGE_DAMAGE", "SPELL_MISSED", "SWING_MISSED", "SPELL_INTERRUPT"):
            if len(ln.f) < 8 or not (ln.f[2].startswith("0x") and ln.f[6].startswith("0x")):
                continue
            sg, dg, sf, df = ln.f[0], ln.f[4], flags(ln.f[2]), flags(ln.f[6])
            for g, fl, other, ofl, nm in ((sg, sf, dg, df, ln.f[1]), (dg, df, sg, sf, ln.f[5])):
                if hostile(g, fl) and friendly(other, ofl):
                    r = engaged.setdefault(g, [ln.t, ln.t])
                    r[1] = ln.t
                    names_of[g] = unq(nm)
        elif e == "UNIT_DIED" and len(ln.f) >= 5 and ln.f[4].startswith(("Creature-", "Vehicle-")):
            killed[ln.f[4]] = ln.t
    # Pulls: units whose engagement starts within GAP of the previous unit's engagement start share a pull.
    order = sorted(engaged.items(), key=lambda kv: kv[1][0])
    results = {}
    for GAP in (3.0, 5.0, 8.0, 12.0, 20.0):
        ps = []
        for g, (a_, b_) in order:
            if ps and a_ - ps[-1]["last_engage"] <= GAP:
                ps[-1]["units"].append(g)
                ps[-1]["last_engage"] = a_
                ps[-1]["end"] = max(ps[-1]["end"], killed.get(g, b_))
            else:
                ps.append({"start": a_, "last_engage": a_, "end": killed.get(g, b_), "units": [g]})
        results[GAP] = ps
    print(f"  hostile units engaged: {len(engaged)}; seen dying (UNIT_DIED): {sum(1 for g in engaged if g in killed)}; "
          f"never seen dying (evaded/reset or out-of-log): {sum(1 for g in engaged if g not in killed)}")
    for GAP, ps in results.items():
        sizes = [len(p["units"]) for p in ps]
        print(f"    engage-gap {GAP:>4.0f}s -> {len(ps):>3} Pulls (units per pull: median {statistics.median(sizes):.0f}, max {max(sizes)}); "
              f"pull lengths median {statistics.median(p['end']-p['start'] for p in ps):.0f}s")
    pulls_kept = results[8.0]
    for p in pulls_kept:
        p["boss"] = next((b for b in bosses if b[0] - 5 <= p["start"] <= b[1] + 3), None)
    trash = [p for p in pulls_kept if not p["boss"]]
    print(f"  at 8s: {len(trash)} trash, {len(pulls_kept)-len(trash)} touching a boss attempt; first engagement at "
          f"{'-' if pulls_kept[0]['start'] < zero else '+'}{mmss(abs(pulls_kept[0]['start']-zero))} from Key start")
    # does an engaged unit exist before Key start (mobs hit during the countdown, ie. the line's own clock vs Key start)?
    pre = [g for g, (a_, _) in engaged.items() if a_ < zero]
    print(f"  units engaged before Key start (zero = start line + 9.0s): {len(pre)}")

    # --- players' hits with health after, deaths, damage
    hits, dmg, deaths = [], [], []
    amt_hp_check = []
    friendly_src = []
    for ln in seg:
        e = ln.ev
        if e in DAMAGE_EVENTS and len(ln.f) >= 9:
            dg = ln.f[4]
            if dg not in roster_names and not (is_player(dg)):
                continue
            if not is_player(dg):
                continue
            adv = advanced(e, ln.f)
            if not adv:
                continue
            if adv["info"] != dg:
                continue  # advanced params belong to the source for this event, not the target
            su = damage_suffix(e, ln.f, adv)
            sg = ln.f[0]
            by_enemy = not sg.startswith((PLAYER, "Pet-"))
            maxhp_samples[dg].append(adv["max"])
            if su:
                amount, overkill, absorbed = su
                if not by_enemy and e != "ENVIRONMENTAL_DAMAGE":
                    friendly_src.append((ln.t, sg, ln.f[1], dg, amount))
                if by_enemy or e == "ENVIRONMENTAL_DAMAGE":
                    hits.append((ln.t, dg, sg, adv["hp"], adv["max"], amount, overkill))
                    dmg.append((ln.t, dg, amount + max(absorbed, 0), e))
                if overkill >= 0:
                    amt_hp_check.append((adv["hp"], amount, overkill))
        elif e == "UNIT_DIED" and len(ln.f) >= 9 and is_player(ln.f[4]):
            deaths.append((ln.t, ln.f[4], ln.f[-1].strip()))
    print(f"  hits on players with health after (enemy/environment source): {len(hits)}; damage events: {len(dmg)}")
    if amt_hp_check:
        print("  is hp in a lethal damage line before or after the hit? (hp, amount, overkill) samples:", amt_hp_check[:5])
    unconscious = collections.Counter(d[2] for d in deaths)
    print(f"  UNIT_DIED on players: {len(deaths)}; last field values: {dict(unconscious)}  "
          f"(0 = real death, non-zero = unconscious/feign)")
    real = [d for d in deaths if d[2] == "0"]
    # killer of each real death: the last damaging line within 2s whose overkill >= 0
    killers = []
    for d in real:
        cand = [h for h in hits if h[1] == d[1] and d[0] - 2.0 <= h[0] <= d[0] + 0.5 and h[6] >= 0]
        killers.append((d[0], cand[-1][2] if cand else None))
    swing_pairs = sum(1 for ln in seg if ln.ev == "SWING_DAMAGE")
    swing_landed = sum(1 for ln in seg if ln.ev == "SWING_DAMAGE_LANDED")
    print(f"  swings: SWING_DAMAGE {swing_pairs} + SWING_DAMAGE_LANDED {swing_landed} (two lines per swing; only LANDED carries the target's health)")
    print(f"  damage to players whose source is a party member/pet (mechanics that name a player as source): {len(friendly_src)} lines, "
          f"{len(set(x[2] for x in friendly_src))} distinct spell... (not counted as enemy damage)")
    print(f"  real deaths: {len(real)}  killer found for {sum(1 for x in killers if x[1])}")
    for d, kk in zip(real, killers):
        print(f"    {roster_names.get(d[1], d[1]).split('-')[0][:3]}… at {mmss(d[0]-zero) if d[0]>=zero else mmss(d[0]-zero)}  killed by "
              f"{kk[1].split('-')[0] if kk[1] and not kk[1].startswith(('Creature','Vehicle')) else (kk[1] or '?')[:20]}")
    # also feign death check: lines about Feign Death (5384) aura on players
    feign = sum(1 for ln in seg if ln.ev == "SPELL_AURA_APPLIED" and ln.f[8] == "5384")
    print(f"  Feign Death auras applied: {feign}")

    # --- near-deaths (≤10% after a hit, no death within 5s)
    maxhp = {g: statistics.median(v) for g, v in maxhp_samples.items()}
    low = [h for h in hits if h[4] > 0 and h[3] / h[4] <= 0.10 and h[3] > 0]
    nd = []
    for h in low:
        died = any(d[1] == h[1] and 0 <= d[0] - h[0] <= 5.0 for d in real)
        if not died:
            if nd and nd[-1][1] == h[1] and h[0] - nd[-1][2] < 5.0:
                nd[-1] = (nd[-1][0], h[1], h[0], min(nd[-1][3], h[3] / h[4]))
            else:
                nd.append((h[0], h[1], h[0], h[3] / h[4]))
    print(f"  Near-death low stretches (≤10% hp, not followed by death): {len(nd)}")

    # --- spikes via the same simple rule the Replay uses is gameData-dependent: just show party damage per 2s window top
    win = collections.defaultdict(int)
    for t, dg, a, e in dmg:
        win[int((t - t0) // 2)] += a
    top = sorted(win.items(), key=lambda kv: -kv[1])[:3]
    print(f"  damage events carry amount+absorbed for Spikes; busiest 2s windows: {[(mmss(w*2+2), f'{v/1e6:.1f}M') for w, v in top]}")

    # --- casts, interrupts, dispels, buffs, debuffs, mana
    starts = {}
    enemy_casts, player_casts, interrupts, dispels = [], [], [], []
    open_starts = {}
    resource = 0
    for ln in seg:
        e = ln.ev
        if e == "SPELL_CAST_START":
            open_starts[(ln.f[0], ln.f[8])] = ln.t
        elif e == "SPELL_CAST_SUCCESS":
            sg = ln.f[0]
            st = open_starts.pop((sg, ln.f[8]), None)
            rec = (ln.t, sg, int(ln.f[8]), unq(ln.f[9]), (ln.t - st) if st else 0.0)
            if is_player(sg):
                player_casts.append(rec)
                adv = advanced(e, ln.f)
                if adv and adv["info"] == sg and adv["ptype"] == 0 and adv["pmax"]:
                    resource += 1
            elif sg.startswith(("Creature-", "Vehicle-")):
                enemy_casts.append(rec)
        elif e == "SPELL_INTERRUPT":
            interrupts.append((ln.t, ln.f[0], ln.f[4], int(ln.f[8]), int(ln.f[11]), unq(ln.f[12])))
        elif e == "SPELL_DISPEL":
            dispels.append((ln.t, ln.f[0], ln.f[4], int(ln.f[8]), int(ln.f[11])))
    # enemy begincasts that never finished
    unfinished = len(open_starts)
    ec_start = sum(1 for ln in seg if ln.ev == "SPELL_CAST_START" and ln.f[0].startswith(("Creature-", "Vehicle-")))
    print(f"  casts: player {len(player_casts)} (with a cast bar: {sum(1 for c in player_casts if c[4] > 0)}), enemy {len(enemy_casts)} "
          f"(enemy cast starts {ec_start}); begun-never-finished (cut short): {unfinished}; mana readings on player casts: {resource}")
    print(f"  interrupts {len(interrupts)} (each names the interrupted spell id: {sum(1 for i in interrupts if i[4])}), dispels {len(dispels)}")

    # buffs/debuffs on party players
    open_aura = {}
    buffs = debuffs = 0
    unmatched = 0
    for ln in seg:
        e = ln.ev
        if e in ("SPELL_AURA_APPLIED", "SPELL_AURA_REMOVED") and len(ln.f) >= 11 and is_player(ln.f[4]):
            key = (ln.f[0], ln.f[4], ln.f[8])
            if e == "SPELL_AURA_APPLIED":
                open_aura[key] = ln.t
            else:
                if open_aura.pop(key, None) is None:
                    unmatched += 1
                elif ln.f[11] == "BUFF":
                    buffs += 1
                else:
                    debuffs += 1
    print(f"  aura intervals on players: buffs {buffs}, debuffs {debuffs}; removed with no apply in key (applied before the key): {unmatched}; "
          f"still open at key end: {len(open_aura)}")
    lust = [(ln.t, int(ln.f[8])) for ln in seg if ln.ev == "SPELL_AURA_APPLIED" and is_player(ln.f[4]) and ln.f[8].isdigit() and int(ln.f[8]) in LUST]
    sat = [(ln.t, int(ln.f[8])) for ln in seg if ln.ev == "SPELL_AURA_APPLIED" and is_player(ln.f[4]) and ln.f[8].isdigit() and int(ln.f[8]) in SATED]
    print(f"  Lust auras on players: {len(lust)} (first at {mmss(lust[0][0]-zero) if lust else '-'}); Sated debuffs: {len(sat)}")

    # --- icons, names, pull names, ids
    print("  not in the log: spell icons, pull names, dungeon timer start, enemy 'boss' flag (by encounter only)")
    return {"zone": k["zone"], "level": k["level"], "pulls": len(pulls_kept), "bosses": len(bosses), "hits": len(hits), "deaths": len(real)}


if __name__ == "__main__":
    main()
