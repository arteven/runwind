import csv, collections, json
db='/tmp/ac-db2'
FL=['Tank','Dps','Healer','Heroic','Deadly','Important','Interruptible','Magic','Curse','Poison','Disease','Enrage','Mythic','Bleed']
def flags(v):
    v=int(v); return [FL[i] for i in range(len(FL)) if v>>i & 1]
je={r['ID']:r for r in csv.DictReader(open(f'{db}/JournalEncounter.csv')) if r['JournalInstanceID'] in ('1309','1311')}
secs=[r for r in csv.DictReader(open(f'{db}/JournalEncounterSection.csv')) if r['JournalEncounterID'] in je]
ev=collections.defaultdict(list)
for r in csv.DictReader(open(f'{db}/EncounterEvent.csv')): ev[r['SpellID']].append(r)
denc={r['DungeonEncounterID'] for r in je.values()}
tot=collections.Counter()
for eid,e in je.items():
    ss=[s for s in secs if s['JournalEncounterID']==eid]
    print(f"== {e['Name_lang']} (journal {eid}, encounter {e['DungeonEncounterID']}): {len(ss)} sections, {sum(1 for s in ss if s['SpellID']!='0')} with SpellID")
    for s in sorted(ss,key=lambda s:(s['ParentSectionID'],int(s['OrderIndex']))):
        f=flags(s['IconFlags']); tot.update(f)
        evs=[x['Severity'] for x in ev.get(s['SpellID'],[]) if x['DungeonEncounterID']==e['DungeonEncounterID']] if s['SpellID']!='0' else []
        if s['SpellID']!='0' or f:
            print(f"   sec {s['ID']:>6} type {s['Type']} spell {s['SpellID']:>8} {s['Title_lang'][:28]:28} IconFlags={s['IconFlags']:>5} {','.join(f):35} diffMask={s['DifficultyMask']} EncounterEvent severity={evs}")
print('flag totals', dict(tot))
# EncounterEvent rows for these encounters, and trash rows (DungeonEncounterID 0)?
rows=list(csv.DictReader(open(f'{db}/EncounterEvent.csv')))
print('EncounterEvent rows total',len(rows),'for sample bosses',sum(1 for r in rows if r['DungeonEncounterID'] in denc),'with DungeonEncounterID 0',sum(1 for r in rows if r['DungeonEncounterID']=='0'))
print('severity counts', collections.Counter(r['Severity'] for r in rows))
