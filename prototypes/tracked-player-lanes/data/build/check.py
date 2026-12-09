"""Load ../run-a.js, assert the SCHEMA.md contract, print a summary."""
import json, os, re, collections
HERE = os.path.dirname(os.path.abspath(__file__))
p = os.path.join(HERE, "..", "run-a.js")
txt = open(p).read()
d = json.loads(txt[txt.index("window.RUN_DATA =") + len("window.RUN_DATA ="):].strip().rstrip(";"))
hdr = json.load(open(os.path.join(HERE, "..", "raw", "api", "header.json")))["data"]["reportData"]["report"]["fights"][0]

isint, isnum = (lambda x: isinstance(x, int) and not isinstance(x, bool)), (lambda x: isinstance(x, (int, float)) and not isinstance(x, bool))
def keys(o, ks, where):
    assert set(ks) <= set(o), (where, set(ks) - set(o))
keys(d, ["run", "pulls", "players", "abilities", "enemyCasts", "lanes", "partyDamagePerSec", "spikeRule", "spikes"], "root")
keys(d["run"], ["title", "region", "date", "reportCode", "fightId", "keyStartLogMs", "durationMs", "timed"], "run")
assert d["run"]["keyStartLogMs"] == hdr["startTime"] + 9000
assert d["run"]["reportCode"] == "CX2H3BzaRfc6gykG" and d["run"]["fightId"] == 6
for x in d["pulls"]:
    keys(x, ["id", "kind", "name", "startMs", "endMs"], "pull"); assert x["kind"] in ("trash", "boss") and x["startMs"] < x["endMs"]
assert [x["role"] for x in d["players"]][:2] == ["tank", "healer"]
for x in d["players"]:
    keys(x, ["id", "name", "class", "spec", "role", "usesMana", "maxHp"], "player"); assert isint(x["maxHp"]) and isinstance(x["usesMana"], bool)
ab = d["abilities"]
refs = set()
def ref(i): assert str(i) in ab, ("missing ability", i); refs.add(i)
for a in ab.values():
    keys(a, ["name", "icon"], "ability")
    assert a.get("category") in (None, "personal", "external", "healing", "raid", "dispel", "interrupt", "offensive", "utility")
    assert a.get("dispelType") in (None, "Magic", "Curse", "Disease", "Poison", "Bleed", "Enrage")
for c in d["enemyCasts"]:
    keys(c, ["t", "abilityId", "sourceName", "pullId", "dur", "interrupted"], "ecast"); assert isint(c["t"]) and isint(c["dur"]); ref(c["abilityId"])
pids = {x["id"] for x in d["players"]}
assert set(d["lanes"]) == {str(i) for i in pids}
for pid, L in d["lanes"].items():
    keys(L, ["deaths", "lowHealth", "damagePerSec", "cooldowns", "buffs", "casts", "debuffs", "mana"], "lane")
    for x in L["deaths"]:
        keys(x, ["t", "abilityId", "sourceName", "hpBeforePct"], "death"); ref(x["abilityId"])
        for h in x["hpBeforePct"]: keys(h, ["t", "abilityId", "amount", "hpPct"], "hit"); ref(h["abilityId"])
    for x in L["lowHealth"]: keys(x, ["t", "minHpPct", "abilityId", "sourceName", "recoveredMs"], "low"); ref(x["abilityId"]); assert 0 <= x["minHpPct"] <= 20
    for x in L["damagePerSec"]: assert len(x) == 2 and isint(x[0]) and x[1] > 0
    for x in L["cooldowns"]: keys(x, ["t", "abilityId", "targetId"], "cd"); ref(x["abilityId"]); assert x["targetId"] is None or x["targetId"] in pids
    for x in L["buffs"]: keys(x, ["t", "dur", "abilityId", "sourceId"], "buff"); ref(x["abilityId"]); assert x["dur"] >= 0
    for x in L["casts"]: keys(x, ["t", "abilityId", "dur", "targetId"], "cast"); ref(x["abilityId"])
    for x in L["debuffs"]: keys(x, ["t", "dur", "abilityId", "sourceName", "stacks", "dispelledBy"], "debuff"); ref(x["abilityId"]); assert x["dur"] >= 0
    assert all(len(x) == 2 for x in L["mana"]) and len({x[0] // 1000 for x in L["mana"]}) == len(L["mana"])
for s in d["spikes"]:
    keys(s, ["startMs", "endMs", "peakPctSum", "topAbilityIds"], "spike"); [ref(i) for i in s["topAbilityIds"]]
assert set(ab) == {str(i) for i in refs}, ("unreferenced abilities", set(ab) - {str(i) for i in refs})

print("title", d["run"]["title"], d["run"]["date"], "duration", round(d["run"]["durationMs"] / 1000), "s", "keystoneTime", hdr["keystoneTime"] if "keystoneTime" in hdr else "?")
pk = collections.Counter(x["kind"] for x in d["pulls"]); print("pulls", dict(pk))
for x in d["players"]:
    L = d["lanes"][str(x["id"])]
    print(f'{x["id"]:>3} {x["name"]:10} {x["class"]}/{x["spec"]} {x["role"]} mana={x["usesMana"]} maxHp={x["maxHp"]} ' + " ".join(f"{k}={len(v)}" for k, v in L.items()))
ec = d["enemyCasts"]
print("enemyCasts", len(ec), "key", sum(ab[str(c["abilityId"])].get("key", False) for c in ec), "interrupted", sum(c["interrupted"] for c in ec))
print("spikes", len(d["spikes"]), d["spikeRule"], "file KB", round(os.path.getsize(p) / 1024))
low = [x for L in d["lanes"].values() for x in L["lowHealth"]]
print("lowHealth <=5/10/20:", sum(x["minHpPct"] <= 5 for x in low), sum(x["minHpPct"] <= 10 for x in low), len(low))
names = {x["id"]: x["name"] for x in d["players"]}
print("lowHealth per player:", {names[int(k)]: [sum(y["minHpPct"] <= t for y in L["lowHealth"]) for t in (5, 10, 20)] for k, L in d["lanes"].items()})
print("deaths per player:", {names[int(k)]: len(L["deaths"]) for k, L in d["lanes"].items()})
print("sample category hits:")
for pid, L in d["lanes"].items():
    for kind in ("cooldowns", "buffs"):
        c = collections.Counter((ab[str(x["abilityId"])]["name"], ab[str(x["abilityId"])]["category"], ab[str(x["abilityId"])]["cooldownMs"]) for x in L[kind])
        if pid == str(next(p["id"] for p in d["players"] if p["role"] == "healer")) or kind == "buffs":
            print(f"  {names[int(pid)]:10} {kind:9}", dict(collections.Counter({k[0] + "/" + k[1]: v for k, v in c.items()}).most_common(12)) if kind == "cooldowns" else
                  dict(collections.Counter({k[0] + "/" + k[1]: v for k, v in c.items() if k[1] in ("external",)})))
assert any(x["name"] == "Pookiexo" and x["spec"] == "Restoration" and x["role"] == "healer" for x in d["players"])
assert ab["1309919"]["name"] == "Frigid Roar" and ab["1309919"]["key"]
# v2 asserts
for k, a in ab.items():
    assert "description" in a and "auraDescription" in a and "castTimeMs" in a and "mdt" in a, k
    for f in ("description", "auraDescription"): assert a[f] is None or "$" not in a[f], (k, a[f])
    assert a["mdt"] is None or set(a["mdt"]) == {"interruptible", "flags", "npcs"}
for c in ec: assert "targetId" not in c or c["targetId"] in pids
for L in d["lanes"].values():
    for c in L["cooldowns"]:
        if "extraAbilityId" in c: assert str(c["extraAbilityId"]) in ab and c["targetName"]
        cat = ab[str(c["abilityId"])]["category"]
        if cat in ("interrupt", "dispel"): pass
ex = [(ab[str(c["abilityId"])]["name"], ab[str(c["extraAbilityId"])]["name"], c["targetName"]) for L in d["lanes"].values() for c in L["cooldowns"] if "extraAbilityId" in c]
en = {c["abilityId"] for c in ec}
print("v2: described", sum(1 for a in ab.values() if a["description"]), "/", len(ab), "aura", sum(1 for a in ab.values() if a["auraDescription"]),
      "| mdt on enemy ids", sum(1 for i in en if ab[str(i)]["mdt"]), "/", len(en), "| interrupt/dispel entries w/ extra", len(ex), ex[:2],
      "| enemyCasts targetId", sum("targetId" in c for c in ec), "| casts targetName", sum("targetName" in c for L in d["lanes"].values() for c in L["casts"]))
print("OK: schema asserts passed; Frigid Roar key sources", ab["1309919"]["keySources"])
