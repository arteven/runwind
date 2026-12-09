import csv, json, re, glob, collections, sys
db='/tmp/ac-db2'; wcl='/tmp/wclprobe'; src='/tmp/ac-src'
DT={r['ID']:r['Name_lang'] for r in csv.DictReader(open(f'{db}/SpellDispelType.csv'))}
MECH={r['ID']:r['StateName_lang'] for r in csv.DictReader(open(f'{db}/SpellMechanic.csv'))}
cat={}
for r in csv.DictReader(open(f'{db}/SpellCategories.csv')):
    cat.setdefault(int(r['SpellID']),[]).append((r['DifficultyID'],r['DispelType'],r['Mechanic']))
md=json.load(open(f'{wcl}/md.json'))['data']['reportData']['report']['masterData']
names={a['gameID']:a['name'] for a in md['abilities']}; actors={a['id']:a for a in md['actors']}
# LittleWigs dispel keys
lw={}
for p in glob.glob(f'{src}/LittleWigs/Midnight/DenOfNalorakk/*.lua'):
    for m in re.finditer(r'\{(\d+),[^\n]*?dispel = "(\w+)"', open(p).read()): lw[int(m.group(1))]=m.group(2)
mdt={}
txt=open(f'{src}/MythicDungeonTools/Midnight/DenOfNalorakk.lua').read()
for sm in re.finditer(r'\[(\d+)\] = \{\s*((?:\["\w+"\] = true,\s*)+)\}', txt):
    fl=[f for f in re.findall(r'\["(\w+)"\]', sm.group(2)) if f!='interruptible']
    if fl: mdt[int(sm.group(1))]=','.join(fl)
ev=[json.loads(l) for l in open(sys.argv[1])]
c=collections.Counter(e['abilityGameID'] for e in ev if e['type']=='applydebuff' and actors.get(e.get('sourceID'),{}).get('type')=='NPC')
print(f'{len(c)} distinct enemy debuffs applied to the party')
agree=dis=0
for a,n in c.most_common():
    rows=cat.get(a,[])
    d=', '.join(f"{('d'+r[0]+':') if r[0]!='0' else ''}{DT.get(r[1],r[1]) if r[1]!='0' else '-'}{('/'+MECH.get(r[2],r[2])) if r[2]!='0' else ''}" for r in rows) or 'no row'
    print(f'{a:>8} x{n:<4} {names.get(a,"?")[:24]:24} DB2={d:28} LW={lw.get(a,"-"):7} MDT={mdt.get(a,"-")}')
