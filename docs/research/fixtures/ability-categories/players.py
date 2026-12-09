import json, re, collections
src='/tmp/ac-src'; wcl='/tmp/wclprobe'
md=json.load(open(f'{wcl}/md.json'))['data']['reportData']['report']
names={a['gameID']:a['name'] for a in md['masterData']['abilities']}
party={3:'Shaman-Resto',27:'Druid-Guardian',8:'Rogue-Sub',9:'Warrior-Arms',1:'DH-Havoc'}
# OmniCD
omni={}
for m in re.finditer(r'\{ \["class"\]="(\w+)",\["type"\]="(\w+)",\["buff"\]=(\d+),(.*?)\["spellID"\]=(\d+)', open(f'{src}/omnicd-rel/OmniCD/Modules/Spells/Spells_Mainline.lua').read()):
    dur=re.search(r'\["duration"\]=(\d+|\{[^}]*\})', m.group(4))
    omni[int(m.group(5))]=(m.group(2), dur.group(1) if dur else '?')
# LibOpenRaid
lor={}
for m in re.finditer(r'\[(\d+)\] = \{cooldown = (\d+),.*?type = (\d+)(?:, cdtype = "(\w+)")?\}', open(f'{src}/Open-Raid-Library/ThingsToMantain_Midnight.lua').read()):
    lor[int(m.group(1))]=(int(m.group(3)), int(m.group(2)), m.group(4))
LT={1:'attack',2:'personal',3:'external',4:'raid',5:'utility',6:'interrupt',7:'dispel',8:'cc',9:'racial',10:'itemheal',11:'itempower',12:'itemutil'}
ev=[json.loads(l) for l in open(f'{wcl}/fx/full/party-casts.ndjson')]
c=collections.Counter((e['sourceID'],e['abilityGameID']) for e in ev if e['type']=='cast' and e['sourceID'] in party)
print('omni entries',len(omni),'lor entries',len(lor))
for pid,spec in party.items():
    rows=[(a,n) for (s,a),n in c.items() if s==pid and (a in omni or a in lor)]
    print(f'== {spec}: distinct cast ids {sum(1 for (s,a) in c if s==pid)}, categorised by OmniCD {sum(1 for (s,a) in c if s==pid and a in omni)}, by LibOpenRaid {sum(1 for (s,a) in c if s==pid and a in lor)}')
    for a,n in sorted(rows,key=lambda x:-x[1]):
        o=omni.get(a); l=lor.get(a)
        print(f'   {a:>8} x{n:<3} {names.get(a,"?")[:26]:26} OmniCD={o[0]+"/"+o[1] if o else "-":28} LOR={LT[l[0]]+"/"+str(l[1])+("/"+l[2] if l[2] else "") if l else "-"}')
