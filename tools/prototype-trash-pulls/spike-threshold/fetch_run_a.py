import json,os,urllib.request
T=os.environ["WCL_TOKEN"];C="CX2H3BzaRfc6gykG";F=6
B="rateLimitData { pointsSpentThisHour limitPerHour pointsResetIn }"
def q(query,variables):
    r=urllib.request.Request("https://www.warcraftlogs.com/api/v2/client",json.dumps({"query":query,"variables":variables}).encode(),{"Authorization":T,"Content-Type":"application/json"})
    return json.load(urllib.request.urlopen(r))
d="/tmp/spike-runa/raw/"
fight=q("query($code: String!, $fight: Int!) { reportData { report(code: $code) { fights(fightIDs: [$fight]) { id name keystoneLevel keystoneTime startTime endTime dungeonPulls { id name encounterID startTime endTime } } } } }",{"code":C,"fight":F})
json.dump(fight,open(d+"fight.json","w"))
ab=q("query($code: String!) { reportData { report(code: $code) { masterData { abilities { gameID name } actors { id name type subType petOwner } } } } }",{"code":C})
json.dump(ab,open(d+"abilities.json","w"))
f=fight["data"]["reportData"]["report"]["fights"][0]
s,e=f["startTime"],f["endTime"];ev=[]
while s is not None:
    r=q("query($code: String!, $fight: Int!, $from: Float!, $to: Float!) { reportData { report(code: $code) { events(fightIDs: [$fight], startTime: $from, endTime: $to, limit: 10000, dataType: DamageTaken, hostilityType: Friendlies, includeResources: true) { data nextPageTimestamp } } } }",{"code":C,"fight":F,"from":s,"to":e})
    x=r["data"]["reportData"]["report"]["events"];ev+=x["data"];s=x["nextPageTimestamp"]
json.dump(ev,open(d+"events.json","w"))
print(len(ev))
