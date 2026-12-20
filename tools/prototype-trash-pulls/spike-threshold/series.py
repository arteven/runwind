import json,sys,statistics as st
def load_local(path):
    s=open(path).read(); i=s.index('=')
    return json.loads(s[i+1:].strip().rstrip(';'))
def windows(hits, players, kinds=('e','u','v')):
    mx=[p['maxHp'] for p in players]
    ps={}
    for h in hits:
        t,pi,amt=h[0],h[1],h[2]; k=h[-1]
        if k in kinds and t>=0 and mx[pi]>0:
            ps[int(t)]=ps.get(int(t),0)+100*amt/mx[pi]
    if not ps: return [],{}
    lo,hi=min(ps),max(ps)
    w=[]
    for end in range(lo,hi+5):
        w.append((end,sum(ps.get(s,0) for s in range(end-4,end+1))))
    return w,ps
def spikes(w,ps,thr):
    spans=[];first=None;last=0
    for end,v in w:
        if v>=thr:
            if first is None: first=end
            last=end
        elif first is not None:
            spans.append((first-4,last+1)); first=None
    if first is not None: spans.append((first-4,last+1))
    m=[]
    for a,b in spans:
        if m and a-m[-1][1]<=3: m[-1]=(m[-1][0],max(m[-1][1],b))
        else: m.append((a,b))
    return m
def stats(name,hits,players,dur):
    w,ps=windows(hits,players)
    vals=sorted(v for _,v in w if v>0)
    q=lambda p: vals[min(len(vals)-1,int(p*len(vals)))] if vals else 0
    counts={t:len(spikes(w,ps,t)) for t in (200,250,300,350,400,450)}
    tot=sum(ps.values())
    print(f"{name:40s} dur {dur/60:5.1f}m  party%/min {tot/(dur/60):6.0f}  p50 {q(.5):4.0f} p90 {q(.9):4.0f} p99 {q(.99):4.0f} max {vals[-1] if vals else 0:5.0f}  spikes {counts}  hp {[round(p['maxHp']/1e3) for p in players]}")
    return w,ps
if __name__=='__main__':
    for r in load_local(sys.argv[1]):
        k=r['key']; dur=max(h[0] for h in r['hits'])
        stats(f"{k.get('dungeon',k)} +{k.get('level')} {k.get('outcome')}",r['hits'],r['players'],dur)
