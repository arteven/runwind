import json,collections
d="/tmp/spike-runa/raw/"
fight=json.load(open(d+"fight.json"))["data"]["reportData"]["report"]["fights"][0]
md=json.load(open(d+"abilities.json"))["data"]["reportData"]["report"]["masterData"]
ev=json.load(open(d+"events.json"))
S=fight["startTime"]
act={a["id"]:a for a in md["actors"]}
ab={a["gameID"]:a["name"] for a in md["abilities"]}
print(collections.Counter(a["type"] for a in md["actors"]))
players=[a for a in md["actors"] if a["type"]=="Player"]
# only players that appear as target
pid={p["id"]:i for i,p in enumerate(players)}
samples=collections.defaultdict(list)
def kind(sid):
    if sid is None or sid==-1: return "u"
    a=act.get(sid)
    if a is None: return "u"
    t=a["type"]
    if t=="NPC": return "e"
    if t=="Player": return "p"
    if t=="Environment": return "v"
    if t=="Pet":
        o=a.get("petOwner"); return "f"
    return "f"
hits=[];kc=collections.Counter();ap=[]
for x in ev:
    if x.get("type")!="damage" or x.get("targetID") not in pid: continue
    ti=pid[x["targetID"]]
    if x.get("resourceActor")!=1 and x.get("maxHitPoints",0)>0: samples[ti].append(x["maxHitPoints"])
    amt=(x.get("amount") or 0)+(x.get("absorbed") or 0)
    if amt<=0: continue
    k=kind(x.get("sourceID"))
    hits.append([(x["timestamp"]-S)/1000,ti,amt,ab.get(x.get("abilityGameID"),""),k]);kc[k]+=1
def mid(l):
    l=sorted(l);m=len(l)//2
    return l[m] if len(l)%2 else (l[m-1]+l[m])//2
maxhp=[mid(samples[i]) if samples[i] else 0 for i in range(len(players))]
pulls=[[ (p["startTime"]-S)/1000,(p["endTime"]-S)/1000,p["name"]] for p in fight.get("dungeonPulls",[]) if p.get("encounterID")]
dur=(fight["endTime"]-S)/1000
out={"name":"Den of Nalorakk +24 (Run A, Warcraft Logs)","level":24,"durationS":dur,
 "players":[{"name":p["name"],"spec":p.get("subType",""),"maxHp":maxhp[i]} for i,p in enumerate(players)],
 "hits":hits,"bossPulls":pulls}
json.dump(out,open("/tmp/spike-runa/runa.json","w"))
print(dur,dict(kc),[(p["name"],p["subType"],maxhp[i]) for i,p in enumerate(players)],pulls)
# spike rule on e hits
ps=collections.defaultdict(float)
for t,i,a,n,k in hits:
    if k=="e" and t>=0 and maxhp[i]>0: ps[int(t)]+=100*a/maxhp[i]
spans=[];first=None;last=0
ks=sorted(ps);W=5
def span(f,t):
    act_=[s for s in ks if f<=s<=t];return (act_[0],act_[-1]+1)
for end in range(ks[0],ks[-1]+W+1):
    s=sum(ps.get(x,0) for x in range(end-W+1,end+1))
    if s>=450:
        if first is None:first=end
        last=end
    elif first is not None:
        spans.append(span(first-W+1,last));first=None
if first is not None: spans.append(span(first-W+1,last))
m=[]
for a,b in sorted(spans):
    if m and a-m[-1][1]<=3: m[-1]=(m[-1][0],max(m[-1][1],b))
    else: m.append((a,b))
print(len(spans),len(m))
