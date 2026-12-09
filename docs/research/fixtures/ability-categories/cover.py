import json, re, sys, glob, collections
src = '/tmp/ac-src'; wcl = '/tmp/wclprobe'
md = json.load(open(f'{wcl}/md.json'))['data']['reportData']['report']['masterData']
names = {a['gameID']: a['name'] for a in md['abilities']}
actors = {a['id']: a for a in md['actors']}
def ids_in(paths, pat=r'(?<![\d.])(\d{5,7})(?![\d.])'):
    s=set()
    for p in paths:
        for line in open(p, encoding='utf-8', errors='replace'):
            s.update(int(x) for x in re.findall(pat, line))
    return s
def mdt(path):
    txt=open(path).read()
    spells={}
    for m in re.finditer(r'\["spells"\] = \{(.*?)\n    \},', txt, re.S):
        for sm in re.finditer(r'\[(\d+)\] = \{(.*?)\}', m.group(1), re.S):
            flags=re.findall(r'\["(\w+)"\] = true', sm.group(2))
            spells[int(sm.group(1))]=flags
    return spells
dungeon = sys.argv[1]  # e.g. DenOfNalorakk
lw = ids_in(glob.glob(f'{src}/LittleWigs/Midnight/{dungeon}/*.lua'))
dbmdir = {'DenOfNalorakk':'DenofNalorakk','TheBlindingVale':'TheBlindingVale'}[dungeon]
dbm = ids_in(glob.glob(f'{src}/DBM-Dungeons/DBM-Party-Midnight/{dbmdir}/*.lua'))
mdts = mdt(f'{src}/MythicDungeonTools/Midnight/{dungeon}.lua')
print('LittleWigs ids', len(lw), 'DBM ids', len(dbm), 'MDT spells', len(mdts), 'MDT flagged', collections.Counter(f for v in mdts.values() for f in v))
if len(sys.argv) > 2:
    casts=[json.loads(l) for l in open(f'{wcl}/fx/full/enemy-casts.ndjson')]
    cast_ids=collections.Counter(e['abilityGameID'] for e in casts if e['type'] in ('cast','begincast') and e['abilityGameID']>1)
    deb=[json.loads(l) for l in open(f'{wcl}/fx/full/party-debuffs.ndjson')]
    deb_ids=collections.Counter(e['abilityGameID'] for e in deb if e['type']=='applydebuff' and actors.get(e.get('sourceID'),{}).get('type')=='NPC')
    for label, ids in (('enemy casts', cast_ids), ('enemy debuffs on party', deb_ids)):
        n=len(ids); inl=sum(1 for i in ids if i in lw); ind=sum(1 for i in ids if i in dbm); inm=sum(1 for i in ids if i in mdts)
        anyc=sum(1 for i in ids if i in lw or i in dbm or i in mdts)
        print(f'{label}: distinct {n}; in LW {inl}; in DBM {ind}; in MDT {inm}; in any {anyc}')
        for i,c in ids.most_common():
            print(f'   {i:>8} {c:>4} {names.get(i,"?")[:30]:30} LW={"y" if i in lw else "-"} DBM={"y" if i in dbm else "-"} MDT={",".join(mdts[i]) if i in mdts else "-" if i not in mdts else ""}{"y" if i in mdts and not mdts[i] else ""}')
