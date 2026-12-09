"""Fetch Sample Run A from Warcraft Logs into ../raw/api (cached; re-runnable offline).
Usage: python3 wcl.py   (skips anything already cached)"""
import json, os, sys, time, urllib.request, urllib.error

CODE, FIGHT = "CX2H3BzaRfc6gykG", 6
RAW = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "raw", "api")
URL = "https://www.warcraftlogs.com/api/v2/client"
points = 0.0

HEADER = """query($code:String!,$fight:Int!){ reportData { report(code:$code) {
  code title startTime endTime zone{id name}
  fights(fightIDs:[$fight]) { id name encounterID kill startTime endTime keystoneLevel keystoneTime keystoneAffixes friendlyPlayers
    dungeonPulls { id name startTime endTime encounterID kill } }
  masterData { actors { id gameID name type subType petOwner }
               abilities { gameID name icon type } }
  playerDetails(fightIDs:[$fight])
} } rateLimitData { currentRequest } }"""

EVENTS = """query($code:String!,$fids:[Int],$st:Float,$et:Float,$dt:EventDataType,$ht:HostilityType,$src:Int,$res:Boolean){
  reportData { report(code:$code) {
    events(fightIDs:$fids,startTime:$st,endTime:$et,dataType:$dt,hostilityType:$ht,sourceID:$src,includeResources:$res,limit:10000) { data nextPageTimestamp }
  } } rateLimitData { currentRequest } }"""

def post(query, variables):
    global points
    body = json.dumps({"query": query, "variables": variables}).encode()
    for i in range(1, 8):
        req = urllib.request.Request(URL, body, {"Authorization": os.environ["WCL_TOKEN"], "Content-Type": "application/json"})
        try:
            with urllib.request.urlopen(req, timeout=120) as r:
                d = json.load(r)
            if "errors" in d: raise SystemExit("GraphQL errors: " + json.dumps(d["errors"])[:500])
            points += d["data"]["rateLimitData"]["currentRequest"]["total"]
            return d
        except urllib.error.HTTPError as e:
            msg = e.read()[:400]
            print(f"HTTP {e.code} try {i}: {msg}", file=sys.stderr)
            if e.code not in (502, 503, 504, 429): raise SystemExit(f"fatal HTTP {e.code}: {msg!r}")
            time.sleep(i * 2)
    raise SystemExit("gave up")

def cached(name, fn):
    os.makedirs(RAW, exist_ok=True)
    p = os.path.join(RAW, name + ".json")
    if os.path.exists(p): return json.load(open(p))
    d = fn(); json.dump(d, open(p, "w")); return d

def header():
    return cached("header", lambda: post(HEADER, {"code": CODE, "fight": FIGHT}))

def stream(name, st, et, dt, ht="Friendlies", src=None, res=False):
    def go():
        out, cur = [], st
        while cur is not None:
            v = {"code": CODE, "fids": [FIGHT], "st": cur, "et": et, "dt": dt, "ht": ht, "src": src, "res": res}
            ev = post(EVENTS, v)["data"]["reportData"]["report"]["events"]
            out += ev["data"]; cur = ev["nextPageTimestamp"]
            print(f"  {name}: +{len(ev['data'])} next={cur}", file=sys.stderr)
        return out
    return cached(name, go)

def fetch_all():
    h = header()["data"]["reportData"]["report"]
    f = h["fights"][0]; st, et = f["startTime"], f["endTime"]
    ids = f["friendlyPlayers"]
    stream("enemy-casts", st, et, "Casts", "Enemies")
    stream("party-damagetaken", st, et, "DamageTaken", "Friendlies", res=True)
    stream("party-debuffs", st, et, "Debuffs", "Friendlies")
    stream("party-deaths", st, et, "Deaths", "Friendlies")
    stream("party-dispels", st, et, "Dispels", "Friendlies")
    stream("party-interrupts", st, et, "Interrupts", "Friendlies")
    for pid in ids:
        stream(f"casts-{pid}", st, et, "Casts", "Friendlies", src=pid, res=True)
        stream(f"buffs-{pid}", st, et, "Buffs", "Friendlies", src=pid)

if __name__ == "__main__":
    fetch_all()
    print(f"points spent this run: {points}", file=sys.stderr)
