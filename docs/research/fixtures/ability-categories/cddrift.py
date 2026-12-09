import csv, re, collections
db='/tmp/ac-db2'; src='/tmp/ac-src'
cd={}
for r in csv.DictReader(open(f'{db}/SpellCooldowns.csv')):
    if r['DifficultyID']=='0': cd[int(r['SpellID'])]=max(int(r['RecoveryTime']),int(r['CategoryRecoveryTime']))
sc={r['ID']:r for r in csv.DictReader(open(f'{db}/SpellCategory.csv'))}
ch={}
for r in csv.DictReader(open(f'{db}/SpellCategories.csv')):
    if r['DifficultyID']=='0' and r['ChargeCategory']!='0' and r['ChargeCategory'] in sc: ch[int(r['SpellID'])]=int(sc[r['ChargeCategory']]['ChargeRecoveryTime'])
names=set(int(r['ID']) for r in csv.DictReader(open(f'{db}/SpellName.csv')))
def db2cd(s):
    v=ch.get(s) or cd.get(s)
    return None if v is None else v/1000
def compare(label, items):
    st=collections.Counter(); bad=[]
    for s,n,d in items:
        if s not in names: st['spell id not in game']+=1; continue
        v=db2cd(s)
        if v is None: st['no DB2 cooldown']+=1
        elif abs(v-d)<0.01: st['match']+=1
        else: st['differs']+=1; bad.append((n,s,d,v))
    print(label, dict(st)); [print('   ',b) for b in bad[:12]]
omni=[]
for m in re.finditer(r'\["type"\]="(\w+)".*?\["name"\]="([^"]+)".*?\["spellID"\]=(\d+)', open(f'{src}/omnicd-rel/OmniCD/Modules/Spells/Spells_Mainline.lua').read()):
    line=m.group(0); d=re.search(r'\["duration"\]=(\d+)[,}]', line)
    if d and m.group(1) in ('defensive','tankDefensive','externalDefensive','raidDefensive','heal'): omni.append((int(m.group(3)),m.group(2),int(d.group(1))))
compare('OmniCD defensive/external/heal/raid', omni)
lor=[]
for m in re.finditer(r'\[(\d+)\] = \{cooldown = (\d+),.*?type = ([234])\b.*?--(.*)', open(f'{src}/Open-Raid-Library/ThingsToMantain_Midnight.lua').read()):
    lor.append((int(m.group(1)),m.group(4).strip(),int(m.group(2))))
compare('LibOpenRaid personal/external/raid', lor)
