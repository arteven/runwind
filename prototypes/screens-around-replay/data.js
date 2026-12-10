// PROTOTYPE, throwaway. Shared sample data for the "screens around the Replay" variants.
// All names are pseudonymised or invented. Dungeons beyond Den of Nalorakk are illustrative.
window.RW = {
  colours: {
    ground: '#0f1214', surface: '#14181b', surface2: '#121619', line: '#242b30',
    ink: '#e4e9ec', muted: '#93a0a8',
    accent: '#2dd4bf', onAccent: '#04201c', accentSoft: '#12302b',
    warn: '#f2c25b', warnSoft: '#2b2410',
    death: '#ff4d4d', near: '#ff9f43', boss: '#c77dff',
  },
  classColour: { Shaman: '#0070dd', Warrior: '#c69b6d', Priest: '#ffffff', Mage: '#3fc7eb', Warlock: '#8788ee', Druid: '#ff7c0a', Paladin: '#f48cba', Monk: '#00ff98', Hunter: '#aad372', Rogue: '#fff468', DeathKnight: '#c41e3a', DemonHunter: '#a330c9', Evoker: '#33937f' },

  // The Library: Runs already opened. Most recent first.
  // log: 'ok' | 'missing' | 'mismatch' ; footage: [{pov, platform, status: 'ok'|'gone'|'unchecked', sync: 'estimated'|'synced'|'unlinked'|'none'}]
  runs: [
    { id: '01JEX4Q7', dungeon: 'Den of Nalorakk', level: 24, region: 'US', date: 'Dec 5', opened: 'today', clear: '28:27', timer: '33:00', result: 'Timed', upgrade: 1, deaths: 2,
      roster: [['Vaesarir','Tank','Warrior'],['Pookiexo','Healer','Shaman'],['Charrend','DPS','Rogue'],['Shadarek','DPS','Warlock'],['Cheeklord','DPS','Druid']],
      log: 'ok', footage: [{pov:'Pookiexo', platform:'Twitch', status:'ok', sync:'synced'},{pov:'Charrend', platform:'Twitch', status:'ok', sync:'estimated'},{pov:'Shadarek', platform:'YouTube', status:'ok', sync:'none'}] },
    { id: '01JEX2M1', dungeon: 'Den of Nalorakk', level: 24, region: 'EU', date: 'Dec 4', opened: 'yesterday', clear: '31:52', timer: '33:00', result: 'Timed', upgrade: 1, deaths: 4,
      roster: [['Tank2','Tank','Paladin'],['Healer2','Healer','Priest'],['Dps4','DPS','Mage'],['Dps5','DPS','Hunter'],['Dps6','DPS','DemonHunter']],
      log: 'ok', footage: [{pov:'Healer2', platform:'Twitch', status:'ok', sync:'estimated'}] },
    { id: '01JEW9K3', dungeon: 'Blinding Vale', level: 20, region: 'EU', date: 'Dec 3', opened: 'Dec 8', clear: '29:14', timer: '31:00', result: 'Timed', upgrade: 1, deaths: 1,
      roster: [['Tank3','Tank','DeathKnight'],['Healer3','Healer','Shaman'],['Dps7','DPS','Evoker'],['Dps8','DPS','Rogue'],['Dps9','DPS','Warlock']],
      log: 'missing', footage: [{pov:'Healer3', platform:'Twitch', status:'ok', sync:'estimated'}] },
    { id: '01JEV1A9', dungeon: 'Windrunner Spire', level: 22, region: 'US', date: 'Dec 1', opened: 'Dec 7', clear: '35:40', timer: '34:00', result: 'Depleted', upgrade: 0, deaths: 7,
      roster: [['Tank4','Tank','DemonHunter'],['Healer4','Healer','Druid'],['Dps10','DPS','Mage'],['Dps11','DPS','Hunter'],['Dps12','DPS','Paladin']],
      log: 'ok', footage: [] },
    { id: '01JETZ2B', dungeon: "Magisters' Terrace", level: 23, region: 'US', date: 'Nov 28', opened: 'Dec 6', clear: '26:03', timer: '32:00', result: 'Timed', upgrade: 2, deaths: 0,
      roster: [['Tank5','Tank','Monk'],['Healer5','Healer','Evoker'],['Dps13','DPS','Warrior'],['Dps14','DPS','Priest'],['Dps15','DPS','Shaman']],
      log: 'ok', footage: [{pov:'Healer5', platform:'Twitch', status:'gone', sync:'synced'},{pov:'Dps13', platform:'YouTube', status:'ok', sync:'synced'}] },
    { id: '01JESX7C', dungeon: 'Maisara Caverns', level: 21, region: 'EU', date: 'Nov 26', opened: 'Dec 2', clear: '30:48', timer: '33:00', result: 'Timed', upgrade: 1, deaths: 3,
      roster: [['Tank6','Tank','Druid'],['Healer6','Healer','Paladin'],['Dps16','DPS','DeathKnight'],['Dps17','DPS','Rogue'],['Dps18','DPS','Evoker']],
      log: 'ok', footage: [{pov:'Healer6', platform:'Twitch', status:'ok', sync:'synced'}] },
  ],

  // A Run being opened right now (progressive): Rio done, Log fetching, Footage being checked.
  opening: { rio: 'https://raider.io/mythic-plus-runs/season-mn-1/9876543-21-den-of-nalorakk', dungeon: 'Den of Nalorakk', level: 25, region: 'US', date: 'Dec 9', clear: '30:12', timer: '33:00', result: 'Timed',
    roster: [['Tank7','Tank','Warrior'],['Healer7','Healer','Monk'],['Dps19','DPS','Mage'],['Dps20','DPS','Hunter'],['Dps21','DPS','Warlock']],
    footage: [{pov:'Healer7', platform:'Twitch', status:'checking'},{pov:'Dps19', platform:'YouTube', status:'checking'}],
    logLink: 'https://www.warcraftlogs.com/reports/AbCdEf123456#fight=4', logProgress: 'Downloading events · 3 of 7 requests' },

  // Errors that can show inline in the open box (from issue #8 / #24)
  openErrors: {
    notALink: "That isn't a Raider.IO run link. It should look like raider.io/mythic-plus-runs/…",
    rio404: "Raider.IO doesn't know this run. Check the link.",
    network: "Can't reach Raider.IO. Check your connection and try again.",
  },
  logMismatch: { reason: "This Log doesn't match the Run: key level 23 in the Log, 20 on Raider.IO. Clear time 31:02 vs 29:14.", link: 'https://www.warcraftlogs.com/reports/ZyXwVu987654#fight=2' },

  // Settings content
  settings: {
    wcl: { clientId: '9d1c…e44a', secretSet: true, status: 'Connected · 212 of 250 points left this hour' },
    tools: [
      { name: 'yt-dlp', found: '/usr/bin/yt-dlp', version: '2026.11.30', ok: true },
      { name: 'Deno', found: '~/.local/bin/deno', version: '2.6.1', ok: true, note: 'needed for YouTube' },
      { name: 'libmpv', found: 'libmpv.so.2', version: '0.40.0', ok: true },
    ],
    gameData: [
      { source: 'Game data (DB2 via wago.tools)', version: 'build 11.2.7.64978', checked: '2 days ago', ok: true },
      { source: 'OmniCD', version: 'v2.8.24', checked: '2 days ago', ok: true },
      { source: 'BigWigs + LittleWigs', version: 'v412 / v398', checked: '2 days ago', ok: false, problem: 'New copy failed its check: no SetAuraData records. Using the copy from Nov 30.' },
      { source: 'Mythic Dungeon Tools', version: 'v5.6.2', checked: '2 days ago', ok: true },
    ],
    hiddenSpells: [ ['Mana Potion','player'], ['Auto Attack','enemy'], ['Healing Stream Totem','player'], ['Shoot','enemy'] ],
    paths: { library: '~/.local/share/runwind/runs', settings: '~/.config/runwind', cache: '~/.cache/runwind/gamedata' },
  },
};
