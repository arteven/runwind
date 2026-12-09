// PROTOTYPE variant A: "By player: swimlanes". Throwaway (ticket arteven/runwind#10).
// Grouping argument: one lane per party member. Every member gets a compact lane, and tracking a
// player expands that lane in place into role-specific sub-rows (healer / tank / dps templates).
// Revision 2 (user feedback): party-wide Lust band instead of a Bloodlust cast, casts-row category
// filters, hideable rows per lane, per-spell hide list, tank lane leads with defensive cooldowns,
// and "defensive cooldown" means cooldownMs >= a threshold (default 30 s).
(function () {
  const P = 'vA';
  const ICON_BASE = 'https://assets.rpglogs.com/img/warcraft/abilities/';
  const LABEL_W = 196;
  const CLASS_COLORS = { 'Druid': '#FF7C0A', 'Shaman': '#0070DD', 'Rogue': '#FFF468', 'Demon Hunter': '#A330C9',
    'Warrior': '#C69B6D', 'Priest': '#FFFFFF', 'Paladin': '#F48CBA', 'Monk': '#00FF98', 'Evoker': '#33937F',
    'Mage': '#3FC7EB', 'Warlock': '#8788EE', 'Hunter': '#AAD372', 'Death Knight': '#C41E3A' };
  const CAT = { personal: '#f2b84b', external: '#4fc3f7', healing: '#6fcf75', raid: '#2bb3a3',
    dispel: '#b39ddb', interrupt: '#ef8a5a', offensive: '#c9828f', utility: '#9aa3ad', helpful: '#8fb8a0', other: '#6f7782' };
  const DISPEL = { Magic: '#3d8bfd', Curse: '#a855f7', Disease: '#b08850', Poison: '#43a047', Bleed: '#d84343', Enrage: '#ff7043' };
  const DANGER_DEBUFF = '#7d838d';
  const DEATH = '#ff4d4d', NEAR = '#ff9f43', BOSS = '#c77dff', TRASH = '#ff8a3d', MANA = '#5b9cf0', PLAYHEAD = '#ffffff', LUST = '#ffd24a';

  // PROTOTYPE STAND-IN: lust is recognised from a hand list of cast ids (Bloodlust 2825, Heroism 32182,
  // Time Warp 80353, Primal Rage 264667, Fury of the Aspects 390386; no drums occur in Run A's data).
  // Production should detect lust from the Sated/Exhaustion debuffs (57723, 57724, 80354, 264689, 390435)
  // in game data instead, which also catches drums and covers whoever cast it.
  const LUST_IDS = new Set([2825, 32182, 80353, 264667, 390386]);
  const LUST_MS = 40000;

  // Casts-row category chips. Uncategorised casts are split per spell: "helpful" if any cast of that spell
  // in the Run targeted a party member (Riptide, Chain Heal...), otherwise "other" (Chain Lightning, Flame Shock...).
  const CAST_CATS = [['healing', 'Heal'], ['raid', 'Raid'], ['personal', 'Personal'], ['external', 'External'],
    ['dispel', 'Dispel'], ['interrupt', 'Kick'], ['utility', 'Utility'], ['offensive', 'Offensive'],
    ['helpful', 'Uncat: party'], ['other', 'Uncat: other']];
  const CAST_DEFAULT_OFF = ['offensive', 'other'];
  const MIN_CD_OPTIONS = [0, 30, 40, 60];
  const SPIKE_MERGE_GAP_MS = 3000;   // Spikes that overlap or sit within 3 s of each other become one
  const MAX_ROW_SCALE = 3.0;         // rows grow with spare height, up to this factor
  // Throwaway persistence key for the prototype's view settings.
  const STORE_KEY = 'runwind-PROTOTYPE-lanes-settings';
  const loadStore = () => { try { return JSON.parse(localStorage.getItem(STORE_KEY) || 'null') || {}; } catch (e) { return memStore || {}; } };
  let memStore = null;
  const saveStore = (obj) => { memStore = obj; try { localStorage.setItem(STORE_KEY, JSON.stringify(obj)); } catch (e) { /* file:// storage may be blocked: keep in memory */ } };
  const clearStore = () => { memStore = null; try { localStorage.removeItem(STORE_KEY); } catch (e) { /* ignore */ } };

  let cleanup = null;
  const imgCache = new Map();
  let redrawHook = () => {};

  // ---------- helpers ----------
  const fmt = (ms) => { const neg = ms < 0; let s = Math.round(Math.abs(ms) / 1000);
    return (neg ? '-' : '') + Math.floor(s / 60) + ':' + String(s % 60).padStart(2, '0'); };
  const fmtDur = (ms) => ms == null ? '' : ms < 10000 ? (ms / 1000).toFixed(1) + ' s' : ms < 60000 ? Math.round(ms / 1000) + ' s' : fmt(ms);
  const fmtCd = (ms) => ms == null ? '? CD' : ms < 60000 ? Math.round(ms / 1000) + ' s' : (ms / 60000) % 1 === 0 ? (ms / 60000) + ' min' : fmt(ms);
  const esc = (s) => String(s == null ? '' : s).replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]));
  const initials = (name) => (name || '?').split(/[\s\-']+/).filter(Boolean).slice(0, 2).map(w => w[0].toUpperCase()).join('');
  const lowerBound = (arr, t, key) => { let lo = 0, hi = arr.length; while (lo < hi) { const m = (lo + hi) >> 1; if (key(arr[m]) < t) lo = m + 1; else hi = m; } return lo; };
  function getIcon(icon) {
    if (!icon) return null;
    let e = imgCache.get(icon);
    if (!e) {
      const img = new Image(); e = { img, ok: null };
      img.onload = () => { e.ok = true; redrawHook(); };
      img.onerror = () => { e.ok = false; };
      img.src = ICON_BASE + icon; imgCache.set(icon, e);
    }
    return e.ok ? e.img : null;
  }
  function iconHtml(a, color) {
    const ini = esc(initials(a.name));
    const img = a.icon ? `<img src="${ICON_BASE + esc(a.icon)}" onerror="this.remove()">` : '';
    return `<span class="${P}-ic" style="background:${color}">${ini}${img}</span>`;
  }
  function unionUptime(intervals, v0, v1) {
    const segs = intervals.map(i => [Math.max(i.t, v0), Math.min(i.t + i.dur, v1)]).filter(s => s[1] > s[0]).sort((a, b) => a[0] - b[0]);
    let tot = 0, cs = null, ce = null;
    for (const [s, e] of segs) { if (cs == null || s > ce) { if (cs != null) tot += ce - cs; cs = s; ce = e; } else ce = Math.max(ce, e); }
    if (cs != null) tot += ce - cs;
    return tot / Math.max(1, v1 - v0);
  }

  const CSS = `
  .${P}{position:absolute;inset:0;display:flex;flex-direction:column;background:#121418;color:#d8dce3;font:12px/1.3 system-ui,-apple-system,"Segoe UI",Ubuntu,sans-serif;user-select:none}
  .${P} .${P}-bar{display:flex;align-items:center;gap:10px;padding:5px 10px;background:#1a1d23;border-bottom:1px solid #2a2f38;flex-wrap:nowrap;white-space:nowrap;min-height:28px;flex:none}
  .${P} .${P}-bar2{background:#171a20;gap:8px;padding:4px 10px;min-height:24px}
  .${P} .${P}-title{font-weight:600;color:#fff}
  .${P} .${P}-sub{color:#8d95a1}
  .${P} .${P}-grp{display:flex;align-items:center;gap:4px}
  .${P} .${P}-k{color:#8d95a1;margin-right:2px}
  .${P} .${P}-sep{width:1px;height:16px;background:#2f3540}
  .${P} button{all:unset;cursor:pointer;padding:3px 8px;border-radius:4px;background:#262b33;color:#d8dce3;font-size:12px;line-height:16px}
  .${P} button:hover{background:#323844}
  .${P} button.${P}-on{background:#ff9f43;color:#111;font-weight:600}
  .${P} .${P}-bar2 button{padding:2px 6px;font-size:11px;line-height:14px}
  .${P} button.${P}-chip{background:#20242b;color:#6b7380;box-shadow:inset 0 0 0 1px #2f3540}
  .${P} button.${P}-chip i{display:inline-block;width:8px;height:8px;border-radius:2px;margin-right:4px;opacity:.35}
  .${P} button.${P}-chip.${P}-on{background:#2b313b;color:#e6e9ee;font-weight:500;box-shadow:inset 0 0 0 1px #4a5260}
  .${P} button.${P}-chip.${P}-on i{opacity:1}
  .${P} .${P}-ph{font-variant-numeric:tabular-nums;color:#fff;background:#2b3140;padding:3px 8px;border-radius:4px}
  .${P} .${P}-sp{font-variant-numeric:tabular-nums;color:#ffb3b3;min-width:118px;text-align:center}
  .${P} .${P}-flex{flex:1}
  .${P} .${P}-top,.${P} .${P}-lanes{display:flex;scrollbar-gutter:stable;overflow-y:hidden}
  .${P} .${P}-top{border-bottom:1px solid #2a2f38;flex:none}
  .${P} .${P}-lanes{flex:1;overflow-y:auto;min-height:0}
  .${P} .${P}-labels{width:${LABEL_W}px;flex:none;position:relative;background:#16191e;border-right:1px solid #2a2f38}
  .${P} .${P}-cw{flex:1;position:relative;min-width:0}
  .${P} canvas{display:block;cursor:crosshair}
  .${P} canvas.${P}-drag{cursor:grabbing}
  .${P} .${P}-lab{position:absolute;left:0;right:0;display:flex;align-items:center;padding:0 8px 0 10px;box-sizing:border-box;overflow:hidden;white-space:nowrap}
  .${P} .${P}-lab.${P}-row{color:#8d95a1;font-size:11px;padding-left:12px}
  .${P} .${P}-lab.${P}-hdr{color:#6b7380;font-size:10px;letter-spacing:.06em;text-transform:uppercase;padding-left:26px}
  .${P} .${P}-lab .${P}-t{overflow:hidden;text-overflow:ellipsis;min-width:0}
  .${P} .${P}-lab .${P}-v{margin-left:auto;padding-left:4px;flex:none;color:#d8dce3;font-variant-numeric:tabular-nums}
  .${P} .${P}-lab .${P}-eye{width:14px;flex:none;color:#4b525d;cursor:pointer;font-size:11px;text-align:center;margin-right:0}
  .${P} .${P}-lab .${P}-eye:hover{color:#ff9f43}
  .${P} .${P}-lab.${P}-row:hover{background:#1b1f26}
  .${P} .${P}-lab.${P}-row:hover .${P}-eye{color:#aab2bf}
  .${P} .${P}-lab.${P}-pl{cursor:pointer;gap:6px;background:#1c2028;border-top:1px solid #2a2f38}
  .${P} .${P}-lab.${P}-pl:hover{background:#242a34}
  .${P} .${P}-lab.${P}-pl .${P}-chev{width:10px;color:#8d95a1}
  .${P} .${P}-lab.${P}-pl .${P}-nm{font-weight:600}
  .${P} .${P}-lab.${P}-pl .${P}-role{font-size:10px;padding:0 4px;border-radius:3px;background:#2b3140;color:#aab2bf}
  .${P} .${P}-lab.${P}-pl.${P}-tr .${P}-role{background:#ffffff1a;color:#fff}
  .${P} .${P}-lab.${P}-pl .${P}-cnt{margin-left:auto;font-size:11px;font-variant-numeric:tabular-nums}
  .${P} .${P}-pill2{font-size:10px;padding:0 6px;border-radius:8px;background:#3a3020;color:#ffcf8a;cursor:pointer}
  .${P} .${P}-pill2:hover{background:#ff9f43;color:#111}
  .${P} .${P}-lab.${P}-top{color:#aab2bf;font-size:11px}
  .${P} .${P}-lab.${P}-top small{color:#6b7380;margin-left:4px}
  .${P} .${P}-legend{display:flex;flex-wrap:wrap;gap:3px 12px;padding:4px 10px;background:#1a1d23;border-top:1px solid #2a2f38;font-size:11px;color:#aab2bf;flex:none}
  .${P} .${P}-legend i{display:inline-block;width:12px;height:8px;border-radius:2px;margin-right:4px;vertical-align:middle}
  .${P} .${P}-legend b{color:#d8dce3;font-weight:600;margin-right:2px}
  .${P} .${P}-legend .${P}-note{color:#c9ab6a}
  .${P} .${P}-tip{position:absolute;z-index:50;pointer-events:none;background:#0b0c0f;border:1px solid #3a414d;border-radius:6px;padding:7px 9px;max-width:320px;box-shadow:0 6px 20px #000a;font-size:12px;display:none;white-space:normal}
  .${P} .${P}-desc{color:#c9ced6;margin-top:4px;font-size:11.5px;line-height:1.35}
  .${P} .${P}-meta{color:#8d95a1;margin-top:2px;font-size:11px}
  .${P} .${P}-q{display:inline-flex;align-items:center;justify-content:center;width:12px;height:12px;border-radius:50%;box-shadow:inset 0 0 0 1px #4b525d;font-size:9px;color:#8d95a1;margin-left:4px;cursor:help;flex:none}
  .${P} .${P}-q:hover{color:#111;background:#aab2bf}
  .${P} .${P}-th{display:flex;align-items:center;gap:7px;font-weight:600;color:#fff;margin-bottom:3px}
  .${P} .${P}-tl{color:#aab2bf}
  .${P} .${P}-tl b{color:#e6e9ee;font-weight:500}
  .${P} .${P}-ic{position:relative;display:inline-flex;align-items:center;justify-content:center;width:20px;height:20px;border-radius:3px;font-size:9px;font-weight:700;color:#111;flex:none;overflow:hidden}
  .${P} .${P}-ic img{position:absolute;inset:0;width:100%;height:100%}
  .${P} .${P}-tip table{border-collapse:collapse;margin-top:4px;font-size:11px}
  .${P} .${P}-tip td{padding:1px 6px 1px 0;color:#aab2bf}
  .${P} .${P}-menu{position:absolute;z-index:60;background:#0b0c0f;border:1px solid #3a414d;border-radius:6px;padding:4px;box-shadow:0 6px 20px #000c;min-width:220px;display:none}
  .${P} .${P}-menu .${P}-mi{display:flex;align-items:center;gap:8px;padding:5px 8px;border-radius:4px;cursor:pointer;color:#e6e9ee}
  .${P} .${P}-menu .${P}-mi:hover{background:#262b33}
  .${P} .${P}-menu .${P}-mh{padding:4px 8px 6px;color:#8d95a1;font-size:11px;border-bottom:1px solid #2a2f38;margin-bottom:3px}
  .${P} .${P}-menu .${P}-mi .${P}-un{margin-left:auto;font-size:11px;color:#ff9f43}
  .${P} .${P}-menu .${P}-empty{padding:6px 8px;color:#6b7380;font-size:11px;white-space:normal;max-width:240px}
  `;

  function render(root, data) {
    if (cleanup) { cleanup(); cleanup = null; }
    const A = (id) => data.abilities[id] || { name: '#' + id };
    const isDangerous = (a) => (a.keySources || []).some(s => s !== 'MDT');
    const ROLE_ORDER = { healer: 0, tank: 1, dps: 2 };
    const players = data.players.slice().sort((a, b) => ROLE_ORDER[a.role] - ROLE_ORDER[b.role]);
    const pById = Object.fromEntries(data.players.map(p => [p.id, p]));
    const pName = (id) => id == null ? null : (pById[id] ? pById[id].name : 'enemy');
    const pullById = Object.fromEntries(data.pulls.map(p => [p.id, p]));
    const dur = data.run.durationMs;
    const byT = (a, b) => a.t - b.t;
    const notLust = (e) => !LUST_IDS.has(e.abilityId);

    // ---------- derived data ----------
    const enemyShown = data.enemyCasts.filter(e => {
      const pl = pullById[e.pullId];
      return (pl && pl.kind === 'boss') || isDangerous(A(e.abilityId));
    }).sort(byT);

    // Lust windows: party-wide, cast time + 40 s, merged; never on a player's lane.
    const lustCasts = [];
    for (const p of data.players) { const L = data.lanes[p.id];
      for (const e of [...L.cooldowns, ...L.casts]) if (LUST_IDS.has(e.abilityId)) lustCasts.push({ t: e.t, abilityId: e.abilityId, by: p.id }); }
    lustCasts.sort(byT);
    const lusts = [];
    for (const c of lustCasts) { const last = lusts[lusts.length - 1];
      if (last && c.t < last.t + LUST_MS) continue;
      lusts.push({ t: c.t, dur: LUST_MS, abilityId: c.abilityId, by: c.by }); }

    // Spikes: merge overlapping ones and those within SPIKE_MERGE_GAP_MS into one
    const spikes = [];
    for (const sp of data.spikes.slice().sort((a, b) => a.startMs - b.startMs)) {
      const last = spikes[spikes.length - 1];
      if (last && sp.startMs <= last.endMs + SPIKE_MERGE_GAP_MS) {
        last.endMs = Math.max(last.endMs, sp.endMs); last.peakPctSum = Math.max(last.peakPctSum, sp.peakPctSum);
        last.topAbilityIds = [...new Set([...last.topAbilityIds, ...sp.topAbilityIds])].slice(0, 4); last.merged++;
      } else spikes.push({ ...sp, topAbilityIds: [...sp.topAbilityIds], merged: 1 });
    }

    const pidSet = new Set(data.players.map(p => p.id));
    const helpfulIds = new Set();
    for (const p of data.players) for (const c of data.lanes[p.id].casts) if (c.targetId != null && pidSet.has(c.targetId)) helpfulIds.add(c.abilityId);
    const enemyIds = new Set(data.enemyCasts.map(e => e.abilityId));
    for (const p of data.players) for (const b of data.lanes[p.id].debuffs) enemyIds.add(b.abilityId);
    const castCat = (id) => A(id).category || (helpfulIds.has(id) ? 'helpful' : 'other');

    const D = {};
    for (const p of data.players) {
      const L = data.lanes[p.id];
      const d = {
        deaths: L.deaths.slice().sort(byT),
        low: L.lowHealth.slice().sort(byT),
        buffs: L.buffs.filter(notLust).sort(byT),
        cds: L.cooldowns.filter(notLust).sort(byT),
        casts: L.casts.filter(notLust).sort(byT),
        mana: L.mana || [],
        dmg: L.damagePerSec || [],
      };
      // "everything pressed": categorised cooldowns + all other casts, for the Casts row
      d.pressed = [...d.cds, ...d.casts].sort(byT);
      // debuffs: dispellable or from a dangerous Enemy ability; packed into up to 3 tracks
      const deb = L.debuffs.filter(b => { const a = A(b.abilityId); return a.dispelType || isDangerous(a); }).sort(byT);
      const ends = [];
      for (const b of deb) {
        let k = ends.findIndex(e => e <= b.t);
        if (k < 0) k = ends.length < 3 ? ends.length : ends.indexOf(Math.min(...ends));
        ends[k] = b.t + b.dur; b._track = k;
      }
      d.debuffs = deb; d.debuffTracks = Math.max(1, ends.length);
      D[p.id] = d;
    }

    // ---------- state ----------
    const hashParams = Object.fromEntries((location.hash.replace(/^#/, '').split('&')).map(s => s.split('=')));
    const DEFAULTS = () => ({
      thr: 10, minCd: 30,
      castCats: new Set(CAST_CATS.map(c => c[0]).filter(k => !CAST_DEFAULT_OFF.includes(k))),
      hiddenSpells: new Set(),
      hiddenRows: {},                 // role -> Set(row key): hiding a row hides it on every lane of that role
      trackedRoles: new Set(['healer']),
    });
    const S = Object.assign({ v0: -15000, v1: dur + 15000, play: 0, spikeIdx: -1, scale: 1 }, DEFAULTS());
    function applyStored(st) {
      if ([5, 10, 20].includes(st.thr)) S.thr = st.thr;
      if (MIN_CD_OPTIONS.includes(st.minCd)) S.minCd = st.minCd;
      if (Array.isArray(st.castCats)) S.castCats = new Set(st.castCats);
      if (Array.isArray(st.hiddenSpells)) S.hiddenSpells = new Set(st.hiddenSpells);
      if (st.hiddenRows) for (const [role, keys] of Object.entries(st.hiddenRows)) S.hiddenRows[role] = new Set(keys);
      if (Array.isArray(st.trackedRoles)) S.trackedRoles = new Set(st.trackedRoles);
    }
    if (hashParams.reset) clearStore();
    applyStored(loadStore());
    S.tracked = new Set(players.filter(p => S.trackedRoles.has(p.role)).map(p => p.id));
    // debug hash params override stored settings
    if ([5, 10, 20].includes(+hashParams.thr)) S.thr = +hashParams.thr;
    if (MIN_CD_OPTIONS.includes(+hashParams.cd)) S.minCd = +hashParams.cd;
    if (hashParams.track) hashParams.track.split(',').forEach(id => S.tracked.add(+id));
    if (hashParams.hide) hashParams.hide.split(',').forEach(id => S.hiddenSpells.add(+id));
    if (hashParams.hiderow) hashParams.hiderow.split(',').forEach(s => { const [role, key] = s.split(':'); (S.hiddenRows[role] = S.hiddenRows[role] || new Set()).add(decodeURIComponent(key)); });
    function persist() {
      S.trackedRoles = new Set(players.filter(p => S.tracked.has(p.id)).map(p => p.role));
      saveStore({ thr: S.thr, minCd: S.minCd, castCats: [...S.castCats], hiddenSpells: [...S.hiddenSpells],
        hiddenRows: Object.fromEntries(Object.entries(S.hiddenRows).map(([k, v]) => [k, [...v]])), trackedRoles: [...S.trackedRoles] });
    }
    const FULL = [-15000, dur + 15000];

    // ---------- filters (applied at draw time; change → relayout) ----------
    const spellOK = (id) => !S.hiddenSpells.has(id);
    // a "defensive cooldown" is a real cooldown, not rotational: personal/healing below minCd are dropped
    const realCd = (id) => { const a = A(id); if (a.category !== 'personal' && a.category !== 'healing') return true; return a.cooldownMs == null || a.cooldownMs >= S.minCd * 1000; };
    const okCd = (e) => spellOK(e.abilityId) && realCd(e.abilityId);
    const catOf = (id) => A(id).category;
    const F = {
      personalBuffs: (p) => D[p.id].buffs.filter(b => b.sourceId === p.id && catOf(b.abilityId) === 'personal' && okCd(b)),
      received: (p) => D[p.id].buffs.filter(b => b.sourceId !== p.id && ['external', 'raid'].includes(catOf(b.abilityId)) && spellOK(b.abilityId)),
      ownBuffs: (p, cats) => D[p.id].buffs.filter(b => b.sourceId === p.id && cats.includes(catOf(b.abilityId)) && okCd(b)),
      cds: (p, cats) => D[p.id].cds.filter(c => cats.includes(catOf(c.abilityId)) && okCd(c)),
      extGiven: (p) => D[p.id].cds.filter(c => catOf(c.abilityId) === 'external' && spellOK(c.abilityId)),
      pressed: (p) => D[p.id].pressed.filter(c => S.castCats.has(castCat(c.abilityId)) && spellOK(c.abilityId)),
    };
    // tank defensive cooldowns: own personal/healing self-buffs (uptime) with cooldownMs >= threshold, one row each
    function tankDefensives(p) {
      const byId = new Map();
      for (const b of F.ownBuffs(p, ['personal', 'healing'])) { if (!byId.has(b.abilityId)) byId.set(b.abilityId, []); byId.get(b.abilityId).push(b); }
      for (const c of F.cds(p, ['personal', 'healing'])) if (!byId.has(c.abilityId)) byId.set(c.abilityId, null); // cast but no buff in the Log
      const rank = (id) => (catOf(id) === 'personal' ? 0 : 1);
      return [...byId.entries()].sort((a, b) => rank(a[0]) - rank(b[0]) || (A(b[0]).cooldownMs || 0) - (A(a[0]).cooldownMs || 0))
        .map(([id, buffs]) => ({ abilityId: id, buffs, casts: D[p.id].cds.filter(c => c.abilityId === id) }));
    }

    // ---------- DOM ----------
    const style = document.createElement('style'); style.textContent = CSS; root.appendChild(style);
    const wrap = document.createElement('div'); wrap.className = P; root.appendChild(wrap);
    const run = data.run;
    wrap.innerHTML = `
      <div class="${P}-bar">
        <span class="${P}-title">${esc(run.title)}</span><span class="${P}-sub">${fmt(dur)}</span>
        <span class="${P}-grp"><span class="${P}-k">Near-death ≤</span><button data-thr="5">5%</button><button data-thr="10">10%</button><button data-thr="20">20%</button></span>
        <span class="${P}-grp"><span class="${P}-k">Zoom</span><button data-z="out" title="Zoom out (-)">−</button><button data-z="in" title="Zoom in (+)">+</button><button data-z="fit" title="Whole Run (0)">Whole Run</button></span>
        <span class="${P}-grp"><button data-sp="-1" title="Previous Spike ([)">◀ Spike</button><span class="${P}-sp"></span><button data-sp="1" title="Next Spike (])">Spike ▶</button></span>
        <span class="${P}-flex"></span>
        <span class="${P}-ph" title="Click anywhere on the timeline to move the playhead">▶ Footage at <b>0:00</b></span>
      </div>
      <div class="${P}-bar ${P}-bar2">
        <span class="${P}-grp"><span class="${P}-k">Casts row</span>${CAST_CATS.map(([k, l]) => `<button class="${P}-chip" data-cc="${k}" title="${k === 'helpful' ? 'Uncategorised spells that targeted a party member at least once in this Run' : k === 'other' ? 'Uncategorised spells never cast on a party member (damage filler, forms, consumables)' : 'Category: ' + k}"><i style="background:${CAT[k]}"></i>${l}</button>`).join('')}</span>
        <span class="${P}-sep"></span>
        <span class="${P}-grp" title="Personal and healing abilities with a shorter cooldown are treated as rotational and dropped from cooldown rows"><span class="${P}-k">Def. CD ≥</span>${MIN_CD_OPTIONS.map(v => `<button data-cd="${v}">${v} s</button>`).join('')}</span>
        <span class="${P}-flex"></span>
        <button class="${P}-hsbtn" title="Spells (player or Enemy) you hid with right-click">Hidden spells (0) ▾</button>
        <button class="${P}-reset" title="Forget saved view settings (hidden rows and spells, filters, thresholds, tracked roles)">Reset view settings</button>
      </div>
      <div class="${P}-top"><div class="${P}-labels"></div><div class="${P}-cw"><canvas></canvas></div></div>
      <div class="${P}-lanes"><div class="${P}-labels"></div><div class="${P}-cw"><canvas></canvas></div></div>
      <div class="${P}-legend"></div>
      <div class="${P}-tip"></div>
      <div class="${P}-menu ${P}-ctx"></div>
      <div class="${P}-menu ${P}-hs"></div>`;
    const $ = (s) => wrap.querySelector(s);
    const topLabels = $(`.${P}-top .${P}-labels`), topCanvas = $(`.${P}-top canvas`);
    const lanesEl = $(`.${P}-lanes`), laneLabels = $(`.${P}-lanes .${P}-labels`), laneCw = $(`.${P}-lanes .${P}-cw`), laneCanvas = $(`.${P}-lanes canvas`);
    const tip = $(`.${P}-tip`), phEl = $(`.${P}-ph b`), spEl = $(`.${P}-sp`);
    const ctxMenu = $(`.${P}-ctx`), hsMenu = $(`.${P}-hs`), hsBtn = $(`.${P}-hsbtn`);

    // legend
    const sw = (c, label, extra = '') => `<span><i style="background:${c};${extra}"></i>${label}</span>`;
    const offNames = CAST_CATS.filter(c => CAST_DEFAULT_OFF.includes(c[0])).map(c => c[1]).join(' + ');
    $(`.${P}-legend`).innerHTML = [
      `<span><b style="color:${DEATH}">✕</b>Death</span>`,
      `<span><b style="color:${NEAR}">▼</b>Near-death</span>`,
      sw(CAT.personal, 'Personal defensive'),
      sw(CAT.external, 'External: bar ↙ received, icon ↗ given <span style="color:#6b7380">(none cast in this Run)</span>'),
      sw(CAT.healing, 'Healing CD'), sw(CAT.raid, 'Raid CD'), sw(CAT.dispel, 'Dispel'), sw(CAT.interrupt, 'Interrupt'),
      `<span>Debuffs: ${Object.entries(DISPEL).slice(0, 5).map(([k, c]) => `<i style="background:${c}"></i>${k}`).join(' ')} <i style="background:${DANGER_DEBUFF}"></i>Dangerous</span>`,
      sw('rgba(255,70,70,.35)', 'Spike'),
      sw(LUST, 'Lust (party-wide, cast + 40 s)', 'background:repeating-linear-gradient(135deg,#ffd24a 0 2px,transparent 2px 4px)'),
      `<span><i style="background:${BOSS}"></i>Boss Enemy ability (all) <i style="background:${TRASH}"></i>Trash (dangerous only)</span>`,
      `<span class="${P}-note">Casts row shows only what no other row of the lane already shows (a ⊘-hidden row's casts fall back to it if their chip is on). Defaults: Casts row hides ${offNames}; cooldown rows drop personal/healing abilities with CD under 30 s (e.g. Feint 15 s, Impending Victory 25 s)</span>`,
      `<span style="color:#6b7380">wheel: zoom · drag: pan · click: playhead · click a Pull: zoom · click a name: track · ⊘ on a row: hide it · right-click a spell: hide it · [ ]: Spikes</span>`,
    ].join('');

    // ---------- layout ----------
    const TOP_ROWS = [
      { type: 'axis', h: 20, label: 'Time from Key start' },
      { type: 'lust', h: 14, label: 'Lust', small: '' },
      { type: 'pulls', h: 22, label: 'Pulls' },
      { type: 'enemy', h: 38, label: 'Enemy abilities', small: 'boss: all · trash: dangerous' },
    ];
    let y = 0; for (const r of TOP_ROWS) { r.y = y; y += r.h; }
    const TOP_H = y;

    let rows = [], blocks = {};
    function rowTemplate(p) {
      const d = D[p.id];
      const R = [];
      const debRow = { key: 'debuffs', type: 'debuffs', label: 'Debuffs', h: 8 + 8 * d.debuffTracks };
      const ext = { key: 'ext', type: 'external', label: 'Externals ↙ in / ↗ out', h: 18 };
      if (p.role === 'tank') {
        R.push({ type: 'hdr', label: 'Defensives · uptime in view', h: 14 });
        const defs = tankDefensives(p);
        for (const df of defs) R.push({ key: 'def:' + df.abilityId, type: 'def', df, label: `${A(df.abilityId).name} · ${fmtCd(A(df.abilityId).cooldownMs)}`, h: 16 });
        if (!defs.length) R.push({ type: 'hdr', label: 'none at this CD threshold', h: 14 });
        R.push({ key: 'dmg', type: 'dmg', label: 'Damage taken', h: 30, value: '%HP/s' });
        R.push(ext);
        R.push({ key: 'kicks', type: 'cds', label: 'Interrupts & dispels', h: 18, cats: ['dispel', 'interrupt'] });
        R.push(debRow);
        return R;
      }
      const healRaid = { key: 'healraid', type: 'cds', label: 'Healing & raid CDs', h: 20, cats: ['healing', 'raid'] };
      const personal = { key: 'personal', type: 'cds', label: 'Personal defensives', h: 20, cats: ['personal'] };
      const disp = { key: 'disp', type: 'cds', label: 'Dispels & interrupts', h: 20, cats: ['dispel', 'interrupt'] };
      const casts = { key: 'casts', type: 'casts', label: 'Casts (filtered)', h: 20 };
      const mana = { key: 'mana', type: 'mana', label: 'Mana', h: 28 };
      if (p.role === 'healer') R.push(healRaid, personal, ext, disp, debRow, casts);
      else R.push(personal, ext, healRaid, disp, debRow, casts);
      if (p.usesMana) R.push(mana);
      return R;
    }
    const hiddenRowsOf = (role) => S.hiddenRows[role] || new Set();
    // Layout at a given scale: sub-row and compact heights grow with spare vertical space (MAX_ROW_SCALE cap).
    function layoutAt(scale) {
      const out = [], blk = {}; let y = 0;
      for (const p of players) {
        const y0 = y;
        const ch = Math.floor(30 * Math.min(scale, 1.8));
        const comp = { type: 'compact', p, y, h: ch, hiddenCount: 0 }; out.push(comp); y += ch;
        if (S.tracked.has(p.id)) {
          const hid = hiddenRowsOf(p.role);
          for (const r of rowTemplate(p)) {
            if (r.key && hid.has(r.key)) { comp.hiddenCount++; continue; }
            r.p = p; r.y = y; r.h = r.type === 'hdr' ? r.h : Math.floor(r.h * scale); out.push(r); y += r.h;
          }
          if (comp.hiddenCount) { const pr = { type: 'hiddenpill', p, y, h: 16, n: comp.hiddenCount }; out.push(pr); y += 16; }
        }
        blk[p.id] = { y0, y1: y };
        y += 6;
      }
      return { rows: out, blocks: blk, h: y };
    }
    function buildLayout() {
      const avail = lanesEl.clientHeight;
      let L = layoutAt(1), scale = 1;
      if (avail > L.h + 4) {
        // binary search for the largest scale that still fits without a vertical scrollbar
        let lo = 1, hi = MAX_ROW_SCALE;
        for (let i = 0; i < 12; i++) { const mid = (lo + hi) / 2; if (layoutAt(mid).h <= avail - 2) lo = mid; else hi = mid; }
        scale = lo; L = layoutAt(scale);
      }
      S.scale = scale; rows = L.rows; blocks = L.blocks;
      return L.h;
    }
    let laneH = 0;
    function buildLabels() {
      laneH = buildLayout();
      laneLabels.style.height = laneH + 'px';
      laneLabels.innerHTML = '';
      for (const r of rows) {
        const el = document.createElement('div');
        el.style.top = r.y + 'px'; el.style.height = r.h + 'px';
        if (r.type === 'compact') {
          const p = r.p, tr = S.tracked.has(p.id);
          el.className = `${P}-lab ${P}-pl` + (tr ? ` ${P}-tr` : '');
          el.style.boxShadow = `inset 3px 0 0 ${CLASS_COLORS[p.class] || '#888'}`;
          el.title = (tr ? 'Untrack ' : 'Track ') + p.name;
          el.innerHTML = `<span class="${P}-chev">${tr ? '▾' : '▸'}</span><span class="${P}-nm" style="color:${CLASS_COLORS[p.class] || '#ddd'}">${esc(p.name)}</span><span class="${P}-role">${p.role}</span><span class="${P}-cnt"></span>`;
          el.onclick = () => { if (S.tracked.has(p.id)) S.tracked.delete(p.id); else S.tracked.add(p.id); relayout(); };
          r.cntEl = el.querySelector(`.${P}-cnt`);
        } else if (r.type === 'hiddenpill') {
          el.className = `${P}-lab ${P}-hdr`; el.style.textTransform = 'none'; el.style.letterSpacing = '0';
          el.innerHTML = `<span class="${P}-pill2" title="Hidden on every ${r.p.role} lane. Click to show them again.">${r.p.role} rows: ${r.n} hidden · show</span>`;
          el.querySelector(`.${P}-pill2`).onclick = () => { delete S.hiddenRows[r.p.role]; relayout(); };
        } else if (r.type === 'hdr') {
          el.className = `${P}-lab ${P}-hdr`; el.textContent = r.label;
        } else {
          el.className = `${P}-lab ${P}-row`;
          el.innerHTML = `<span class="${P}-eye" title="Hide this row on every ${r.p.role} lane">⊘</span><span class="${P}-t">${esc(r.label)}</span><span class="${P}-q">?</span><span class="${P}-v">${esc(r.value || '')}</span>`;
          el.querySelector(`.${P}-q`)._help = () => rowHelp(r);
          el.querySelector(`.${P}-eye`).onclick = () => { (S.hiddenRows[r.p.role] = S.hiddenRows[r.p.role] || new Set()).add(r.key); relayout(); };
          if (r.type === 'def') el.title = `${A(r.df.abilityId).name}: ${A(r.df.abilityId).category}, cooldown ${fmtCd(A(r.df.abilityId).cooldownMs)}`;
          r.valEl = el.querySelector(`.${P}-v`);
        }
        laneLabels.appendChild(el);
      }
      updateControls();
    }
    function updateControls() {
      for (const r of rows) if (r.type === 'compact') {
        const d = D[r.p.id];
        const nd = d.low.filter(l => l.minHpPct <= S.thr).length;
        r.cntEl.innerHTML = `<span style="color:${d.deaths.length ? DEATH : '#4b525d'}">✕${d.deaths.length}</span> <span style="color:${nd ? NEAR : '#4b525d'}">▼${nd}</span>`;
      }
      wrap.querySelectorAll('[data-thr]').forEach(b => b.classList.toggle(`${P}-on`, +b.dataset.thr === S.thr));
      wrap.querySelectorAll('[data-cd]').forEach(b => b.classList.toggle(`${P}-on`, +b.dataset.cd === S.minCd));
      wrap.querySelectorAll('[data-cc]').forEach(b => b.classList.toggle(`${P}-on`, S.castCats.has(b.dataset.cc)));
      persist();
      hsBtn.textContent = `Hidden spells (${S.hiddenSpells.size}) ▾`;
      hsBtn.classList.toggle(`${P}-on`, S.hiddenSpells.size > 0);
      if (hsMenu.style.display === 'block') fillHiddenMenu();
    }
    topLabels.style.height = TOP_H + 'px';
    for (const r of TOP_ROWS) {
      const el = document.createElement('div'); el.className = `${P}-lab ${P}-top`;
      el.style.top = r.y + 'px'; el.style.height = r.h + 'px';
      el.innerHTML = esc(r.label) + (r.small ? `<small>${esc(r.small)}</small>` : '');
      if (r.type === 'lust') el.innerHTML = `<span style="color:${LUST}">Lust</span><small>party-wide</small>`;
      { const q = document.createElement('span'); q.className = `${P}-q`; q.textContent = '?'; q._help = () => rowHelp(r);
        if (r.small) { const line = document.createElement('span'); line.style.display = 'flex'; line.style.alignItems = 'center'; line.append(...[...el.childNodes].filter(n => n.nodeName !== 'SMALL'), q); el.prepend(line); }
        else el.appendChild(q); }
      if (r.small) { el.style.flexDirection = 'column'; el.style.alignItems = 'flex-start'; el.style.justifyContent = 'center'; el.querySelector('small').style.marginLeft = '0'; }
      topLabels.appendChild(el);
    }

    // ---------- row help ----------
    function rowHelp(r) {
      const cdRule = S.minCd ? `personal/healing abilities with a cooldown under ${S.minCd} s are dropped as rotational` : 'no cooldown-length filter (Def. CD ≥ 0 s)';
      const tail = 'Lust excluded (party-wide band); spells hidden with right-click excluded.';
      const chipsOn = CAST_CATS.filter(c => S.castCats.has(c[0])).map(c => c[1]).join(', ') || 'none';
      const H = {
        axis: 'Minutes from Key start. Red chips are Spikes (merged when they overlap or sit within 3 s). Click anywhere to move the playhead.',
        lust: 'Lust windows for the whole party: cast time + 40 s. Who cast it is in the tooltip only.',
        pulls: 'Boss and trash Pulls. Click a Pull to zoom to it.',
        enemy: 'Enemy abilities: every cast on boss Pulls; on trash only dangerous ones (a key source other than MDT: LittleWigs, DBM, Encounter Journal). Dimmed with a slash = interrupted. Right-click to hide one everywhere.',
        healraid: `Healing & raid CDs: casts in the healing/raid categories (icons) with their buff uptime behind; ${cdRule}. ${tail}`,
        personal: `Personal defensives: casts in the personal category with their uptime; ${cdRule}. ${tail}`,
        ext: `Externals: ↙ bars = external or raid cooldowns received from someone else (e.g. Rallying Cry); ↗ icons = externals this player gave. ${tail}`,
        disp: `Dispels & interrupts: every dispel/interrupt cast. The tooltip names what was removed or interrupted. ${tail}`,
        kicks: `Interrupts & dispels: every dispel/interrupt cast. The tooltip names what was removed or interrupted. ${tail}`,
        debuffs: 'Debuffs: only dispellable ones (colour = dispel type) and those from dangerous Enemy abilities (grey). White tick = dispelled.',
        casts: `Casts (filtered): everything pressed that is not already drawn in another row of this lane. Chips on: ${chipsOn}. A row hidden with ⊘ lets its casts fall back here if their chip is on. ${tail}`,
        mana: 'Mana %, sampled once a second (mana users only). The value is mana at the playhead.',
        dmg: 'Damage taken per second as % of max HP. Scale 0–60 %/s; faint line at 30 %/s.',
      };
      if (r.type === 'def') { const a = A(r.df.abilityId); return `<div class="${P}-th">${esc(a.name)}</div><div class="${P}-tl">Tank defensive (${esc(a.category)}, cooldown ${fmtCd(a.cooldownMs)}). Bar = buff uptime, white tick = cast; the value is uptime in the current view. Defensives shown: ${cdRule}.</div>`; }
      const txt = H[r.key] || H[r.type] || r.label;
      return `<div class="${P}-th">${esc(r.label)}</div><div class="${P}-tl">${txt}</div>`;
    }
    const onHelpOver = (e) => {
      const q = e.target.closest && e.target.closest(`.${P}-q`); if (!q || !q._help) return;
      e.stopPropagation(); showTipHtml(q._help(), e.clientX, e.clientY);
    };
    const onHelpOut = (e) => { if (e.target.closest && e.target.closest(`.${P}-q`)) tip.style.display = 'none'; };
    [topLabels, laneLabels].forEach(el => { el.addEventListener('mouseover', onHelpOver); el.addEventListener('mouseout', onHelpOut); el.addEventListener('click', (e) => { if (e.target.closest && e.target.closest(`.${P}-q`)) e.stopPropagation(); }, true); });

    // ---------- canvas ----------
    const dpr = window.devicePixelRatio || 1;
    let W = 0;
    function sizeCanvas(cv, w, h) {
      cv.width = Math.max(1, Math.round(w * dpr)); cv.height = Math.max(1, Math.round(h * dpr));
      cv.style.width = w + 'px'; cv.style.height = h + 'px';
      const ctx = cv.getContext('2d'); ctx.setTransform(dpr, 0, 0, dpr, 0, 0); return ctx;
    }
    const iconSize = (h) => Math.max(12, Math.min(24, Math.round(h * 0.7)));
    const X = (t) => (t - S.v0) / (S.v1 - S.v0) * W;
    const T = (x) => S.v0 + x / W * (S.v1 - S.v0);
    let topMarks = [], laneMarks = [];
    // diagonal-stripe pattern for Lust bands
    const patCv = document.createElement('canvas'); patCv.width = patCv.height = 8;
    { const pc = patCv.getContext('2d'); pc.strokeStyle = 'rgba(255,210,74,0.16)'; pc.lineWidth = 2;
      pc.beginPath(); pc.moveTo(-2, 10); pc.lineTo(10, -2); pc.moveTo(-2, 2); pc.lineTo(2, -2); pc.moveTo(6, 10); pc.lineTo(10, 6); pc.stroke(); }

    function drawIcon(ctx, a, x, y, s, color) {
      const img = getIcon(a.icon);
      if (img) { ctx.drawImage(img, x, y, s, s); }
      else {
        ctx.fillStyle = color; ctx.fillRect(x, y, s, s);
        if (s >= 12) { ctx.fillStyle = '#111'; ctx.font = `700 ${Math.round(s * 0.5)}px system-ui,sans-serif`; ctx.textAlign = 'center'; ctx.textBaseline = 'middle';
          ctx.fillText(initials(a.name), x + s / 2, y + s / 2 + 0.5); ctx.textAlign = 'left'; }
      }
      ctx.strokeStyle = color; ctx.lineWidth = 1; ctx.strokeRect(x + 0.5, y + 0.5, s - 1, s - 1);
    }
    // icons with collision avoidance: an icon where there's room, otherwise a tick
    function drawPoints(ctx, marks, items, y, h, s, colorOf, tipOf, opts = {}) {
      const tracks = opts.tracks || 1;
      const lastR = new Array(tracks).fill(-1e9);
      const th = (h - 2) / tracks;
      const i0 = lowerBound(items, S.v0 - 60000, it => it.t);
      for (let i = i0; i < items.length; i++) {
        const it = items[i]; if (it.t > S.v1 + 1000) break;
        const x = X(it.t); if (x < -s) continue;
        const a = A(it.abilityId), c = colorOf(it, a);
        const spell = opts.spell ? it.abilityId : null;
        if (it.dur > 0) { const x2 = X(it.t + it.dur); ctx.fillStyle = c; ctx.globalAlpha = 0.35; ctx.fillRect(x, y + h - 4, Math.max(1, x2 - x), 3); ctx.globalAlpha = 1; }
        let k = -1; for (let j = 0; j < tracks; j++) if (x - s / 2 >= lastR[j] + 1) { k = j; break; }
        if (k >= 0) {
          const iy = y + 1 + k * th + (th - s) / 2;
          const dim = opts.cross && opts.cross(it);
          if (dim) ctx.globalAlpha = 0.4;
          drawIcon(ctx, a, x - s / 2, iy, s, c);
          ctx.globalAlpha = 1;
          if (dim) { ctx.strokeStyle = '#e8e8e8'; ctx.lineWidth = 1.5; ctx.beginPath(); ctx.moveTo(x - s / 2 + 2, iy + s - 2); ctx.lineTo(x + s / 2 - 2, iy + 2); ctx.stroke(); ctx.lineWidth = 1; }
          lastR[k] = x + s / 2;
          marks.push({ x0: x - s / 2, x1: x + s / 2, y0: iy, y1: iy + s, spell, tip: () => tipOf(it, a) });
        } else {
          ctx.fillStyle = c; ctx.globalAlpha = 0.8; ctx.fillRect(Math.round(x), y + 3, 1, h - 6); ctx.globalAlpha = 1;
          marks.push({ x0: x - 2, x1: x + 2, y0: y, y1: y + h, spell, tip: () => tipOf(it, a), weak: true });
        }
      }
    }
    function drawBars(ctx, marks, items, y, h, colorOf, tipOf, opts = {}) {
      for (const it of items) {
        const end = it.t + it.dur; if (end < S.v0 || it.t > S.v1) continue;
        const x = X(it.t), x2 = X(end), w = Math.max(2, x2 - x), c = colorOf(it);
        ctx.globalAlpha = opts.alpha != null ? opts.alpha : 0.85;
        ctx.fillStyle = c; ctx.fillRect(x, y, w, h); ctx.globalAlpha = 1;
        if (opts.labelOf && w > 50 && h >= 7) {
          ctx.save(); ctx.beginPath(); ctx.rect(Math.max(x, 0), y, w, h); ctx.clip();
          ctx.fillStyle = '#0d0f12'; ctx.font = `600 ${Math.min(10, h - 1)}px system-ui,sans-serif`; ctx.textBaseline = 'middle';
          ctx.fillText(opts.labelOf(it), Math.max(x, 0) + 3, y + h / 2 + 0.5); ctx.restore();
        }
        marks.push({ x0: x, x1: x + w, y0: y, y1: y + h, spell: opts.spell ? it.abilityId : null, tip: () => tipOf(it), bar: true });
      }
    }

    // ---------- tooltips ----------
    // v2 data fields (description, auraDescription, castTimeMs, mdt, extraAbilityId, targetName) are optional:
    // tooltips render without them and fill in once data/run-a.js carries them.
    const clip = (t, n) => t && t.length > n ? t.slice(0, n - 1).trimEnd() + '…' : t;
    function whatItDoes(a, aura) {
      const out = [];
      if (a.description) out.push(`<div class="${P}-desc">${esc(clip(a.description, 260))}</div>`);
      if (aura && a.auraDescription && a.auraDescription !== a.description) out.push(`<div class="${P}-desc"><span style="color:#8d95a1">Aura:</span> ${esc(clip(a.auraDescription, 200))}</div>`);
      const meta = [];
      if (a.cooldownMs) meta.push('cooldown ' + fmtCd(a.cooldownMs));
      if (a.castTimeMs != null) meta.push(a.castTimeMs ? 'cast time ' + fmtDur(a.castTimeMs) : 'instant');
      if (meta.length) out.push(`<div class="${P}-meta">${meta.join(' · ')}</div>`);
      return out.join('');
    }
    function tipBox(a, color, lines, opts = {}) {
      const hint = lines.includes(hideHint);
      return `<div class="${P}-th">${iconHtml(a, color)}<span>${esc(a.name)}</span></div>` +
        lines.filter(l => l && l !== hideHint).map(l => `<div class="${P}-tl">${l}</div>`).join('') +
        (opts.noDesc ? '' : whatItDoes(a, opts.aura)) + (hint ? `<div class="${P}-tl" style="margin-top:3px">${hideHint}</div>` : '');
    }
    const partyOr = (id, fallback) => id != null && pById[id] ? pById[id].name : fallback;
    const castTarget = (c, p, a) => c.targetId != null ? partyOr(c.targetId, c.targetName || 'enemy') : (c.targetName || (a.category === 'personal' ? p.name : null));
    function effectLine(c, a) {
      if (c.extraAbilityId == null) return '';
      const x = A(c.extraAbilityId);
      if (a.category === 'interrupt') return `<span style="color:${CAT.interrupt}">→ interrupted</span> <b>${esc(x.name)}</b>${c.targetName ? ` (${esc(c.targetName)})` : ''}`;
      if (a.category === 'dispel') return `<span style="color:${CAT.dispel}">→ removed</span> <b>${esc(x.name)}</b> from ${esc(partyOr(c.targetId, c.targetName || '—'))}`;
      return '';
    }
    function mdtLine(a) {
      const m = a.mdt; if (!m) return '';
      const bits = [];
      if (m.interruptible != null) bits.push(m.interruptible ? '<span style="color:#9be7a3">interruptible</span>' : 'not interruptible');
      if (m.flags && m.flags.length) bits.push(m.flags.map(esc).join(', '));
      let out = bits.length ? 'MDT: ' + bits.join(' · ') : '';
      if (m.npcs && m.npcs.length) out += `${out ? '<br>' : ''}<span style="color:#8d95a1">cast by ${esc(clip(m.npcs.join(', '), 140))}</span>`;
      return out;
    }
    const when = (t, d) => `<b>${fmt(t)}</b>${d ? ` – ${fmt(t + d)} · <b>${fmtDur(d)}</b>` : ''} <span style="color:#6b7380">from Key start</span>`;
    const st = (s, t) => `${esc(s || '—')} → ${esc(t || '—')}`;
    const catTxt = (a) => a.category ? `<span style="color:${CAT[a.category] || '#aaa'}">${a.category}</span>` : `<span style="color:#6b7380">uncategorised</span>`;
    const hideHint = `<span style="color:#6b7380">right-click: hide this spell</span>`;

    // ---------- draw ----------
    let raf = 0;
    function requestDraw() { if (!raf) raf = requestAnimationFrame(() => { raf = 0; draw(); }); }
    redrawHook = requestDraw;

    function spikeBands(ctx, h) {
      for (const sp of spikes) {
        if (sp.endMs < S.v0 || sp.startMs > S.v1) continue;
        const x = X(sp.startMs), w = Math.max(2, X(sp.endMs) - x);
        ctx.fillStyle = `rgba(255,70,70,${Math.min(0.22, 0.06 + (sp.peakPctSum - 400) / 2500)})`;
        ctx.fillRect(x, 0, w, h);
      }
    }
    function lustBands(ctx, y0, h) {
      const pat = ctx.createPattern(patCv, 'repeat');
      for (const l of lusts) {
        if (l.t + l.dur < S.v0 || l.t > S.v1) continue;
        const x = X(l.t), x2 = X(l.t + l.dur);
        ctx.fillStyle = pat; ctx.fillRect(x, y0, x2 - x, h);
        ctx.strokeStyle = 'rgba(255,210,74,0.45)'; ctx.setLineDash([4, 3]);
        ctx.beginPath(); ctx.moveTo(Math.round(x) + 0.5, y0); ctx.lineTo(Math.round(x) + 0.5, y0 + h); ctx.moveTo(Math.round(x2) + 0.5, y0); ctx.lineTo(Math.round(x2) + 0.5, y0 + h); ctx.stroke(); ctx.setLineDash([]);
      }
    }
    function playhead(ctx, h) {
      const x = Math.round(X(S.play)) + 0.5; if (x < 0 || x > W) return;
      ctx.strokeStyle = PLAYHEAD; ctx.lineWidth = 1.5; ctx.beginPath(); ctx.moveTo(x, 0); ctx.lineTo(x, h); ctx.stroke(); ctx.lineWidth = 1;
    }

    function drawTop() {
      const ctx = sizeCanvas(topCanvas, W, TOP_H); topMarks = [];
      ctx.fillStyle = '#121418'; ctx.fillRect(0, 0, W, TOP_H);
      const [ax, lu, pl, en] = TOP_ROWS;
      // pull strip
      for (const p of data.pulls) {
        if (p.endMs < S.v0 || p.startMs > S.v1) continue;
        const x = X(p.startMs), w = Math.max(2, X(p.endMs) - x), boss = p.kind === 'boss';
        ctx.fillStyle = boss ? '#4a2c5c' : '#2a3442'; ctx.fillRect(x, pl.y + 2, w, pl.h - 4);
        ctx.fillStyle = boss ? BOSS : '#5c6b80'; ctx.fillRect(x, pl.y + 2, 2, pl.h - 4);
        ctx.save(); ctx.beginPath(); ctx.rect(Math.max(0, x) + 3, pl.y, Math.min(w, W) - 4, pl.h); ctx.clip();
        ctx.fillStyle = boss ? '#f0d8ff' : '#c4ccd8'; ctx.font = `${boss ? 700 : 500} 11px system-ui,sans-serif`; ctx.textBaseline = 'middle';
        ctx.fillText((boss ? '☠ ' : '') + p.name, Math.max(x + 5, 4), pl.y + pl.h / 2 + 0.5); ctx.restore();
        topMarks.push({ x0: x, x1: x + w, y0: pl.y, y1: pl.y + pl.h, pull: p, tip: () => `<div class="${P}-th">${boss ? '☠ Boss' : 'Trash'} Pull · ${esc(p.name)}</div><div class="${P}-tl">${when(p.startMs, p.endMs - p.startMs)}</div><div class="${P}-tl" style="color:#6b7380">click to zoom to this Pull</div>` });
      }
      spikeBands(ctx, TOP_H);
      lustBands(ctx, 0, TOP_H);
      // lust labels
      for (const l of lusts) {
        if (l.t + l.dur < S.v0 || l.t > S.v1) continue;
        const x = X(l.t), w = X(l.t + l.dur) - x;
        ctx.fillStyle = 'rgba(255,210,74,0.85)'; ctx.fillRect(x, lu.y + 2, w, lu.h - 4);
        ctx.save(); ctx.beginPath(); ctx.rect(x, lu.y, w, lu.h); ctx.clip();
        ctx.fillStyle = '#1a1405'; ctx.font = '700 10px system-ui,sans-serif'; ctx.textBaseline = 'middle';
        ctx.fillText(w > 90 ? `Lust ${fmt(l.t)}–${fmt(l.t + l.dur)}` : 'Lust', Math.max(x, 0) + 3, lu.y + lu.h / 2 + 0.5); ctx.restore();
        topMarks.push({ x0: x, x1: x + Math.max(w, 4), y0: lu.y, y1: lu.y + lu.h, tip: () => tipBox(A(l.abilityId), LUST, [`<span style="color:${LUST}">Lust window</span> (party-wide)`, when(l.t, l.dur),
          `${esc(A(l.abilityId).name)} cast by ${esc(pName(l.by))}`, '<span style="color:#6b7380">window = cast + 40 s (prototype; production: from Sated/Exhaustion)</span>']) });
      }
      // axis
      const span = S.v1 - S.v0;
      const steps = [1, 2, 5, 10, 15, 30, 60, 120, 300, 600].map(s => s * 1000);
      const step = steps.find(s => s / span * W >= 70) || 600000;
      ctx.font = '10px system-ui,sans-serif'; ctx.textBaseline = 'middle';
      for (let t = Math.ceil(S.v0 / step) * step; t <= S.v1; t += step) {
        const x = Math.round(X(t)) + 0.5;
        ctx.strokeStyle = '#3a414d'; ctx.beginPath(); ctx.moveTo(x, ax.h - 5); ctx.lineTo(x, ax.h); ctx.stroke();
        ctx.fillStyle = '#8d95a1'; ctx.fillText(fmt(t), x + 3, ax.h / 2);
      }
      // spike chips on axis
      spikes.forEach((sp, i) => {
        if (sp.endMs < S.v0 || sp.startMs > S.v1) return;
        const x = X(sp.startMs), w = Math.max(3, X(sp.endMs) - x);
        ctx.fillStyle = i === S.spikeIdx ? '#ff6b6b' : 'rgba(255,90,90,.75)'; ctx.fillRect(x, 1, w, 5);
        topMarks.push({ x0: x - 1, x1: x + w + 1, y0: 0, y1: 8, tip: () => `<div class="${P}-th" style="color:#ff8a8a">Spike ${i + 1} of ${spikes.length}</div><div class="${P}-tl">${when(sp.startMs, sp.endMs - sp.startMs)}</div><div class="${P}-tl">peak <b>${Math.round(sp.peakPctSum)}%</b> party max HP within ${data.spikeRule.windowMs / 1000} s${sp.merged > 1 ? ` · merged from ${sp.merged} detected Spikes` : ''}</div><div class="${P}-tl">top: ${sp.topAbilityIds.map(id => esc(A(id).name)).join(', ')}</div>` });
      });
      // enemy abilities
      ctx.fillStyle = 'rgba(22,25,31,0.9)'; ctx.fillRect(0, en.y, W, en.h);
      ctx.fillStyle = '#2a2f38'; ctx.fillRect(0, en.y, W, 1);
      drawPoints(ctx, topMarks, enemyShown.filter(e => spellOK(e.abilityId)), en.y + 1, en.h - 1, 16,
        (e) => (pullById[e.pullId] && pullById[e.pullId].kind === 'boss') ? BOSS : TRASH,
        (e, a) => tipBox(a, (pullById[e.pullId] || {}).kind === 'boss' ? BOSS : TRASH, [
          when(e.t, e.dur), st(e.sourceName, partyOr(e.targetId, null)) + (e.dur ? ` · cast ${fmtDur(e.dur)}` : ''),
          e.interrupted ? '<span style="color:#ef8a5a">interrupted</span>' : '',
          `${(pullById[e.pullId] || {}).kind === 'boss' ? 'Boss' : 'Trash'} · ${esc((pullById[e.pullId] || {}).name || 'no Pull')}`,
          isDangerous(a) ? `dangerous per ${esc((a.keySources || []).filter(s => s !== 'MDT').join(', '))}` : '<span style="color:#6b7380">listed by MDT only</span>', mdtLine(a), hideHint]),
        { tracks: 2, cross: e => e.interrupted, spell: true });
      // playhead with time label
      playhead(ctx, TOP_H);
      const px = X(S.play);
      if (px >= 0 && px <= W) {
        const lbl = fmt(S.play); ctx.font = '700 10px system-ui,sans-serif'; const tw = ctx.measureText(lbl).width + 8;
        const bx = Math.min(W - tw, Math.max(0, px - tw / 2));
        ctx.fillStyle = PLAYHEAD; ctx.fillRect(bx, 4, tw, 13); ctx.fillStyle = '#111'; ctx.fillText(lbl, bx + 4, 11);
      }
    }

    function drawLanes() {
      const ctx = sizeCanvas(laneCanvas, W, laneH); laneMarks = [];
      ctx.fillStyle = '#121418'; ctx.fillRect(0, 0, W, laneH);
      for (const r of rows) {
        ctx.fillStyle = r.type === 'compact' ? '#1a1e25' : r.type === 'hdr' ? '#141720' : '#15181e';
        ctx.fillRect(0, r.y, W, r.h);
        ctx.fillStyle = r.type === 'compact' ? '#2a2f38' : '#1d2129'; ctx.fillRect(0, r.y, W, 1);
      }
      ctx.fillStyle = 'rgba(255,255,255,0.035)';
      for (const p of data.pulls) { if (p.kind !== 'boss') continue; const x = X(p.startMs); ctx.fillRect(x, 0, X(p.endMs) - x, laneH); }
      spikeBands(ctx, laneH);
      lustBands(ctx, 0, laneH);
      for (const p of players) {
        const d = D[p.id], b = blocks[p.id];
        for (const l of d.low) if (l.minHpPct <= S.thr) { const x = Math.round(X(l.t)) + 0.5; ctx.strokeStyle = NEAR; ctx.globalAlpha = 0.45; ctx.setLineDash([3, 3]); ctx.beginPath(); ctx.moveTo(x, b.y0); ctx.lineTo(x, b.y1); ctx.stroke(); ctx.setLineDash([]); ctx.globalAlpha = 1; }
        for (const dd of d.deaths) { const x = Math.round(X(dd.t)) + 0.5; ctx.strokeStyle = DEATH; ctx.globalAlpha = 0.7; ctx.lineWidth = 1.5; ctx.beginPath(); ctx.moveTo(x, b.y0); ctx.lineTo(x, b.y1); ctx.stroke(); ctx.globalAlpha = 1; ctx.lineWidth = 1; }
      }
      for (const r of rows) drawRow(ctx, r);
      playhead(ctx, laneH);
    }

    // Events of this lane already drawn in a row other than Casts (cooldown rows, Personal, Externals given,
    // Dispels & interrupts, tank defensives). Matched by event identity, and by same spell name within 1.5 s
    // because the Log lists some presses twice under two ids (e.g. Skull Bash, Lunar Beam).
    // Rows hidden with ⊘ are not in the layout, so their events fall back to Casts if their chip is on.
    function shownElsewhere(p) {
      const set = new Set(), byName = new Map();
      const add = (e) => { set.add(e); const n = A(e.abilityId).name; if (!byName.has(n)) byName.set(n, []); byName.get(n).push(e.t); };
      for (const r of rows) {
        if (r.p !== p) continue;
        if (r.type === 'cds') F.cds(p, r.cats).forEach(add);
        else if (r.type === 'external') F.extGiven(p).forEach(add);
        else if (r.type === 'def') r.df.casts.filter(c => spellOK(c.abilityId)).forEach(add);
      }
      return { has: (e) => set.has(e) || (byName.get(A(e.abilityId).name) || []).some(t => Math.abs(t - e.t) <= 1500) };
    }
    function drawRow(ctx, r) {
      const p = r.p, d = D[p.id], M = laneMarks, y = r.y, h = r.h;
      const buffTip = (b) => { const a = A(b.abilityId); return tipBox(a, CAT[a.category] || '#999', [when(b.t, b.dur), st(pName(b.sourceId), p.name), catTxt(a) + (b.sourceId !== p.id ? ' · received' : ''), hideHint], { aura: true }); };
      const cdTip = (c, a) => tipBox(a, CAT[a.category] || CAT[castCat(c.abilityId)] || '#999', [when(c.t, c.dur || null), st(p.name, castTarget(c, p, a)) + (c.dur ? ` · cast ${fmtDur(c.dur)}` : ''),
        effectLine(c, a),
        (a.category ? catTxt(a) : `<span style="color:#6b7380">uncategorised · ${castCat(c.abilityId) === 'helpful' ? 'cast on party' : 'other'}</span>`), hideHint]);
      if (r.type === 'compact') {
        drawBars(ctx, M, F.personalBuffs(p), y + Math.round(h * 0.3), Math.round(h * 0.4), () => CAT.personal, buffTip, { spell: true });
        drawBars(ctx, M, F.received(p), y + Math.round(h * 0.76), Math.max(4, Math.round(h * 0.17)), () => CAT.external, buffTip, { alpha: 0.9, spell: true });
        for (const c of F.extGiven(p)) { if (c.t < S.v0 || c.t > S.v1) continue; const x = X(c.t); ctx.fillStyle = CAT.external; ctx.font = '700 11px system-ui'; ctx.fillText('↗', x - 4, y + 8);
          M.push({ x0: x - 5, x1: x + 5, y0: y, y1: y + 10, spell: c.abilityId, tip: () => cdTip(c, A(c.abilityId)) }); }
        let lblR = -1e9;
        for (const l of d.low) {
          if (l.minHpPct > S.thr || l.t < S.v0 || l.t > S.v1) continue;
          const x = X(l.t);
          const showLbl = x - 6 > lblR;
          ctx.fillStyle = NEAR; ctx.beginPath(); ctx.moveTo(x - 6, y + 4); ctx.lineTo(x + 6, y + 4); ctx.lineTo(x, y + 14); ctx.closePath(); ctx.fill();
          ctx.fillStyle = '#ffd2a6'; ctx.font = '600 10px system-ui'; ctx.textBaseline = 'middle'; if (showLbl) { ctx.fillText(l.minHpPct.toFixed(0) + '%', x + 7, y + 8); lblR = x + 30; }
          const a = A(l.abilityId);
          M.push({ x0: x - 7, x1: x + 7, y0: y + 2, y1: y + 16, tip: () => tipBox(a, NEAR, [`<span style="color:${NEAR}">Near-death</span> · <b>${l.minHpPct.toFixed(1)}%</b> health`, when(l.t, null), st(l.sourceName, p.name),
            l.recoveredMs != null ? `back above 50% after <b>${fmtDur(l.recoveredMs)}</b>` : 'did not recover above 50%']) });
        }
        for (const dd of d.deaths) {
          if (dd.t < S.v0 || dd.t > S.v1) continue;
          const x = X(dd.t), cy = y + h / 2;
          ctx.fillStyle = DEATH; ctx.beginPath(); ctx.arc(x, cy, 8, 0, Math.PI * 2); ctx.fill();
          ctx.strokeStyle = '#fff'; ctx.lineWidth = 2; ctx.beginPath(); ctx.moveTo(x - 3.5, cy - 3.5); ctx.lineTo(x + 3.5, cy + 3.5); ctx.moveTo(x + 3.5, cy - 3.5); ctx.lineTo(x - 3.5, cy + 3.5); ctx.stroke(); ctx.lineWidth = 1;
          const a = A(dd.abilityId);
          M.push({ x0: x - 9, x1: x + 9, y0: cy - 9, y1: cy + 9, tip: () => tipBox(a, DEATH, [`<span style="color:${DEATH}">Death</span> · killing blow`, when(dd.t, null), st(dd.sourceName, p.name),
            `<table>${dd.hpBeforePct.map(hh => `<tr><td>${fmt(hh.t)}</td><td>${esc(A(hh.abilityId).name)}</td><td>${(hh.amount / 1000).toFixed(0)}k</td><td>→ ${hh.hpPct.toFixed(0)}%</td></tr>`).join('')}</table>`]) });
        }
        return;
      }
      if (r.type === 'hdr') return;
      if (r.type === 'cds') {
        drawBars(ctx, M, F.ownBuffs(p, r.cats), y + 3, h - 6, b => CAT[catOf(b.abilityId)] || '#999', buffTip, { alpha: 0.28, spell: true });
        drawPoints(ctx, M, F.cds(p, r.cats), y, h, iconSize(h), (c, a) => CAT[a.category] || '#999', cdTip, { spell: true });
        return;
      }
      if (r.type === 'def') {
        const a = A(r.df.abilityId), c = CAT[a.category] || CAT.personal;
        if (r.df.buffs) drawBars(ctx, M, r.df.buffs, y + 2, h - 4, () => c, buffTip, { spell: true });
        else drawPoints(ctx, M, r.df.casts.filter(cc => spellOK(cc.abilityId)), y, h, iconSize(h), () => c, cdTip, { spell: true });
        // cast ticks (so a cast whose buff is short or missing is still visible)
        ctx.fillStyle = '#fff'; ctx.globalAlpha = 0.55;
        for (const cc of r.df.casts) { if (cc.t < S.v0 || cc.t > S.v1) continue; ctx.fillRect(Math.round(X(cc.t)), y + 2, 1, h - 4); }
        ctx.globalAlpha = 1;
        if (r.valEl) {
          if (r.df.buffs) { const u = unionUptime(r.df.buffs, Math.max(S.v0, 0), Math.min(S.v1, dur)); r.valEl.textContent = Math.round(u * 100) + '%'; r.valEl.style.color = u > 0.4 ? '#9be7a3' : u > 0.1 ? '#e6d38a' : '#aab2bf'; }
          else r.valEl.textContent = r.df.casts.filter(cc => cc.t >= S.v0 && cc.t <= S.v1).length + '×';
        }
        return;
      }
      if (r.type === 'external') {
        const rec = F.received(p);
        drawBars(ctx, M, rec, y + 4, h - 8, () => CAT.external, buffTip, { alpha: 0.75, spell: true, labelOf: b => '↙ ' + A(b.abilityId).name + ' · ' + pName(b.sourceId) });
        const given = F.extGiven(p);
        drawPoints(ctx, M, given, y, h, iconSize(h), () => CAT.external, cdTip, { spell: true });
        const anyExt = data.players.some(pp => D[pp.id].cds.some(c => catOf(c.abilityId) === 'external'));
        const tx = Math.max(8, X(0) + 4);
        const blocked = rec.some(b => X(b.t) < tx + 470 && X(b.t + b.dur) > tx);
        if (!anyExt && !given.length && !blocked && tx < W) { ctx.fillStyle = '#5a626e'; ctx.font = 'italic 10px system-ui'; ctx.textBaseline = 'middle'; ctx.fillText('No externals cast in this Run · bars ↙ = received (incl. raid CDs from others), icons ↗ = given', tx, y + h / 2); }
        return;
      }
      if (r.type === 'debuffs') {
        const th = Math.max(7, Math.floor((h - 8) / d.debuffTracks));
        const colDeb = (b) => { const a = A(b.abilityId); return a.dispelType ? (DISPEL[a.dispelType] || '#999') : DANGER_DEBUFF; };
        const debTip = (b) => { const a = A(b.abilityId); return tipBox(a, colDeb(b), [when(b.t, b.dur), st(b.sourceName, p.name),
          (a.dispelType ? `<span style="color:${DISPEL[a.dispelType]}">${a.dispelType}</span> (dispellable)` : 'not dispellable') + (isDangerous(a) ? ` · dangerous per ${esc(a.keySources.filter(s => s !== 'MDT').join(', '))}` : ''),
          b.stacks > 1 ? `${b.stacks} stacks` : '', b.dispelledBy != null ? `dispelled by <b>${esc(pName(b.dispelledBy))}</b>` : '', mdtLine(a), hideHint], { aura: true }); };
        const vis = d.debuffs.filter(b => spellOK(b.abilityId));
        for (let k = 0; k < d.debuffTracks; k++) drawBars(ctx, M, vis.filter(b => b._track === k), y + 4 + k * th, th - 1, colDeb, debTip, { labelOf: b => A(b.abilityId).name, spell: true });
        for (const b of vis) if (b.dispelledBy != null) { const x = X(b.t + b.dur); if (x < 0 || x > W) continue; ctx.fillStyle = '#fff'; ctx.fillRect(x - 1, y + 4 + b._track * th - 1, 2, th + 1); }
        return;
      }
      if (r.type === 'casts') {
        const se = shownElsewhere(p);
        drawPoints(ctx, M, F.pressed(p).filter(e => !se.has(e)), y, h, iconSize(h), (c, a) => CAT[castCat(c.abilityId)] || '#7c8592', cdTip, { spell: true });
        return;
      }
      if (r.type === 'mana') {
        const pts = d.mana; if (!pts.length) return;
        const i0 = Math.max(0, lowerBound(pts, S.v0, q => q[0]) - 1);
        const yy = (pct) => y + h - 3 - pct / 100 * (h - 6);
        ctx.strokeStyle = '#ffffff10'; ctx.beginPath(); ctx.moveTo(0, yy(50) + 0.5); ctx.lineTo(W, yy(50) + 0.5); ctx.stroke();
        ctx.beginPath(); let first = true, lastX = -1e9, lx = 0;
        for (let i = i0; i < pts.length; i++) { const [t, pct] = pts[i]; const x = X(t); if (x - lastX < 0.5 && i < pts.length - 1 && t < S.v1) continue; lastX = x;
          if (first) { ctx.moveTo(x, yy(pct)); first = false; } else ctx.lineTo(x, yy(pct)); lx = x; if (t > S.v1) break; }
        ctx.strokeStyle = MANA; ctx.lineWidth = 1.5; ctx.stroke(); ctx.lineWidth = 1;
        ctx.lineTo(lx, y + h - 3); ctx.lineTo(X(pts[i0][0]), y + h - 3); ctx.closePath(); ctx.fillStyle = 'rgba(91,156,240,.15)'; ctx.fill();
        M.push({ x0: 0, x1: W, y0: y, y1: y + h, bar: true, tipAt: (mx) => { const t = T(mx); const j = Math.min(pts.length - 1, lowerBound(pts, t, q => q[0])); const q = pts[j];
          return `<div class="${P}-th" style="color:${MANA}">Mana · ${esc(p.name)}</div><div class="${P}-tl"><b>${Math.round(q[1])}%</b> at ${when(q[0], null)}</div>`; } });
        const cur = pts[Math.min(pts.length - 1, lowerBound(pts, S.play, q => q[0]))];
        if (r.valEl) r.valEl.textContent = cur ? '▶ ' + Math.round(cur[1]) + '%' : '';
        return;
      }
      if (r.type === 'dmg') {
        const pts = d.dmg, cap = 60, col = new Map();
        const i0 = lowerBound(pts, S.v0 - 1000, q => q[0]);
        for (let i = i0; i < pts.length; i++) { const [t, v] = pts[i]; if (t > S.v1) break; const x = Math.floor(X(t)); col.set(x, Math.max(col.get(x) || 0, v)); }
        const bw = Math.max(1, X(1000) - X(0) - (X(1000) - X(0) > 3 ? 1 : 0));
        ctx.strokeStyle = '#ffffff10'; ctx.beginPath(); ctx.moveTo(0, y + h - 2 - (30 / cap) * (h - 4) + 0.5); ctx.lineTo(W, y + h - 2 - (30 / cap) * (h - 4) + 0.5); ctx.stroke();
        for (const [x, v] of col) { const bh = Math.min(1, v / cap) * (h - 4); ctx.fillStyle = v >= 40 ? '#ff5c5c' : v >= 20 ? '#d0605a' : '#7a4444'; ctx.fillRect(x, y + h - 2 - bh, bw, bh); }
        M.push({ x0: 0, x1: W, y0: y, y1: y + h, bar: true, tipAt: (mx) => { const t = T(mx); let best = null;
          for (let i = lowerBound(pts, t - 2000, q => q[0]); i < pts.length && pts[i][0] <= t + 2000; i++) if (!best || pts[i][1] > best[1]) best = pts[i];
          return best ? `<div class="${P}-th" style="color:#ff8a8a">Damage taken · ${esc(p.name)}</div><div class="${P}-tl"><b>${best[1].toFixed(0)}%</b> of max HP in 1 s at ${when(best[0], null)}</div><div class="${P}-tl" style="color:#6b7380">scale 0–${cap}%/s, line at 30%</div>` : null; } });
        return;
      }
    }

    function draw() {
      if (!wrap.isConnected) { if (cleanup) { cleanup(); cleanup = null; } return; }
      W = Math.max(50, laneCw.clientWidth);
      drawTop(); drawLanes();
      phEl.textContent = fmt(S.play);
      spEl.textContent = S.spikeIdx >= 0 ? `Spike ${S.spikeIdx + 1}/${spikes.length} · ${Math.round(spikes[S.spikeIdx].peakPctSum)}%` : `${spikes.length} Spikes`;
    }
    function relayout() { buildLabels(); requestDraw(); }

    // ---------- hidden spells ----------
    function hideSpell(id) { S.hiddenSpells.add(id); closeMenus(); relayout(); }
    function fillHiddenMenu() {
      const ids = [...S.hiddenSpells];
      hsMenu.innerHTML = `<div class="${P}-mh">Hidden spells: gone from every lane</div>` + (ids.length
        ? ids.map(id => { const a = A(id); const en = enemyIds.has(id); return `<div class="${P}-mi" data-un="${id}">${iconHtml(a, en ? TRASH : CAT[castCat(id)] || '#999')}<span>${esc(a.name)}${en ? ' <small style="color:#ff8a3d">Enemy</small>' : ''}</span><span class="${P}-un">Unhide</span></div>`; }).join('') +
          `<div class="${P}-mi" data-un="all" style="color:#ff9f43;justify-content:center">Unhide all</div>`
        : `<div class="${P}-empty">None yet. Right-click (or Alt-click) any spell, a player's or an Enemy ability, to hide it everywhere.</div>`);
      hsMenu.querySelectorAll('[data-un]').forEach(el => el.onclick = (e) => { e.stopPropagation();
        if (el.dataset.un === 'all') S.hiddenSpells.clear(); else S.hiddenSpells.delete(+el.dataset.un); relayout(); });
    }
    function openHiddenMenu() {
      fillHiddenMenu(); hsMenu.style.display = 'block';
      const rr = wrap.getBoundingClientRect(), br = hsBtn.getBoundingClientRect();
      hsMenu.style.top = (br.bottom - rr.top + 4) + 'px';
      hsMenu.style.left = Math.max(4, br.right - rr.left - hsMenu.offsetWidth) + 'px';
    }
    function openCtxMenu(m, clientX, clientY) {
      const a = A(m.spell);
      ctxMenu.innerHTML = `<div class="${P}-mi" data-act="hide">${iconHtml(a, enemyIds.has(m.spell) ? TRASH : CAT[castCat(m.spell)] || '#999')}<span>Hide <b>${esc(a.name)}</b> everywhere${enemyIds.has(m.spell) ? ' <small style="color:#ff8a3d">Enemy</small>' : ''}</span></div><div class="${P}-mi" data-act="cancel" style="color:#8d95a1">Cancel</div>`;
      ctxMenu.querySelector('[data-act=hide]').onclick = () => hideSpell(m.spell);
      ctxMenu.querySelector('[data-act=cancel]').onclick = () => closeMenus();
      ctxMenu.style.display = 'block'; tip.style.display = 'none';
      const rr = wrap.getBoundingClientRect();
      let left = clientX - rr.left + 2, top = clientY - rr.top + 2;
      if (left + ctxMenu.offsetWidth > rr.width - 4) left = rr.width - ctxMenu.offsetWidth - 4;
      if (top + ctxMenu.offsetHeight > rr.height - 4) top = rr.height - ctxMenu.offsetHeight - 4;
      ctxMenu.style.left = left + 'px'; ctxMenu.style.top = top + 'px';
    }
    function closeMenus() { ctxMenu.style.display = 'none'; hsMenu.style.display = 'none'; }
    $(`.${P}-reset`).onclick = () => { clearStore(); Object.assign(S, DEFAULTS()); S.tracked = new Set(players.filter(p => S.trackedRoles.has(p.role)).map(p => p.id)); closeMenus(); relayout(); };
    hsBtn.onclick = (e) => { e.stopPropagation(); if (hsMenu.style.display === 'block') closeMenus(); else { closeMenus(); openHiddenMenu(); } };

    // ---------- interaction ----------
    function setView(v0, v1) {
      const span = Math.min(FULL[1] - FULL[0], Math.max(5000, v1 - v0));
      let a = v0, b = v0 + span;
      if (v1 - v0 !== span) { const c = (v0 + v1) / 2; a = c - span / 2; b = c + span / 2; }
      if (a < FULL[0]) { b += FULL[0] - a; a = FULL[0]; }
      if (b > FULL[1]) { a -= b - FULL[1]; b = FULL[1]; }
      S.v0 = a; S.v1 = b; requestDraw();
    }
    function zoomAt(factor, t) { setView(t - (t - S.v0) * factor, t + (S.v1 - t) * factor); }
    function gotoSpike(dir) {
      const sp = spikes; if (!sp.length) return;
      let i;
      if (S.spikeIdx >= 0 && sp[S.spikeIdx].startMs === S.play) i = S.spikeIdx + dir;
      else if (dir > 0) i = sp.findIndex(s => s.startMs > S.play);
      else { i = -1; sp.forEach((s, k) => { if (s.startMs < S.play) i = k; }); }
      if (i < 0 || i >= sp.length) return;
      showSpike(i);
    }
    function showSpike(i) { const s = spikes[i]; S.spikeIdx = i; S.play = s.startMs; setView(s.startMs - 20000, s.endMs + 20000); }

    function hitTest(marks, x, y, needSpell) {
      let weak = null, bar = null;
      for (let i = marks.length - 1; i >= 0; i--) {
        const m = marks[i]; if (x < m.x0 || x > m.x1 || y < m.y0 || y > m.y1) continue;
        if (needSpell && !m.spell) continue;
        if (m.bar) { if (!bar) bar = m; continue; }
        if (m.weak) { if (!weak) weak = m; continue; }
        return m;
      }
      return weak || bar;
    }
    function showTip(m, clientX, clientY, mx) {
      const html = m ? (m.tipAt ? m.tipAt(mx) : m.tip()) : null;
      showTipHtml(html, clientX, clientY);
    }
    function showTipHtml(html, clientX, clientY) {
      if (!html || ctxMenu.style.display === 'block') { tip.style.display = 'none'; return; }
      tip.innerHTML = html; tip.style.display = 'block';
      const rr = wrap.getBoundingClientRect();
      let left = clientX - rr.left + 14, top = clientY - rr.top + 14;
      const tw = tip.offsetWidth, th = tip.offsetHeight;
      if (left + tw > rr.width - 4) left = clientX - rr.left - tw - 14;
      if (top + th > rr.height - 4) top = clientY - rr.top - th - 10;
      tip.style.left = Math.max(4, left) + 'px'; tip.style.top = Math.max(4, top) + 'px';
    }
    function spellMenuAt(cv, getMarks, clientX, clientY) {
      const r = cv.getBoundingClientRect();
      const m = hitTest(getMarks(), clientX - r.left, clientY - r.top, true);
      if (m) { openCtxMenu(m, clientX, clientY); return true; }
      return false;
    }

    let drag = null;
    function attachCanvas(cv, getMarks, isTop) {
      cv.addEventListener('mousedown', (e) => {
        if (e.button !== 0) return;
        if (ctxMenu.style.display === 'block' || hsMenu.style.display === 'block') closeMenus();
        if (e.altKey) { e.preventDefault(); spellMenuAt(cv, getMarks, e.clientX, e.clientY); return; }
        drag = { cv, x: e.clientX, v0: S.v0, v1: S.v1, moved: false, isTop }; e.preventDefault();
      });
      cv.addEventListener('contextmenu', (e) => { e.preventDefault(); closeMenus(); spellMenuAt(cv, getMarks, e.clientX, e.clientY); });
      cv.addEventListener('mousemove', (e) => { if (drag) return; const r = cv.getBoundingClientRect(); const mx = e.clientX - r.left, my = e.clientY - r.top; showTip(hitTest(getMarks(), mx, my), e.clientX, e.clientY, mx); });
      cv.addEventListener('mouseleave', () => { tip.style.display = 'none'; });
      cv.addEventListener('wheel', (e) => {
        e.preventDefault(); tip.style.display = 'none';
        const r = cv.getBoundingClientRect(); const t = T(e.clientX - r.left);
        if (e.shiftKey || Math.abs(e.deltaX) > Math.abs(e.deltaY)) { const dx = e.shiftKey ? e.deltaY : e.deltaX; const dt = dx / W * (S.v1 - S.v0); setView(S.v0 + dt, S.v1 + dt); }
        else zoomAt(Math.pow(1.0018, e.deltaY), t);
      }, { passive: false });
    }
    attachCanvas(topCanvas, () => topMarks, true);
    attachCanvas(laneCanvas, () => laneMarks, false);
    const onMove = (e) => {
      if (!drag) return;
      const dx = e.clientX - drag.x; if (Math.abs(dx) > 3) drag.moved = true;
      if (drag.moved) { drag.cv.classList.add(`${P}-drag`); const dt = -dx / W * (drag.v1 - drag.v0); setView(drag.v0 + dt, drag.v1 + dt); }
    };
    const onUp = (e) => {
      if (!drag) return; const dg = drag; drag = null; dg.cv.classList.remove(`${P}-drag`);
      if (dg.moved) return;
      const r = dg.cv.getBoundingClientRect(); const mx = e.clientX - r.left, my = e.clientY - r.top;
      if (dg.isTop) { const pr = TOP_ROWS[2]; if (my >= pr.y && my < pr.y + pr.h) { const m = topMarks.find(m => m.pull && mx >= m.x0 && mx <= m.x1); if (m) { const p = m.pull, pad = (p.endMs - p.startMs) * 0.04; setView(p.startMs - pad, p.endMs + pad); return; } } }
      S.play = Math.round(T(mx)); S.spikeIdx = spikes.findIndex(s => S.play >= s.startMs && S.play <= s.endMs); requestDraw();
    };
    const onKey = (e) => {
      const tg = e.target; if (tg && (tg.tagName === 'INPUT' || tg.tagName === 'TEXTAREA')) return;
      if (e.key === 'Escape') closeMenus();
      else if (e.key === '[') gotoSpike(-1); else if (e.key === ']') gotoSpike(1);
      else if (e.key === '+' || e.key === '=') zoomAt(0.6, S.play >= S.v0 && S.play <= S.v1 ? S.play : (S.v0 + S.v1) / 2);
      else if (e.key === '-') zoomAt(1 / 0.6, (S.v0 + S.v1) / 2);
      else if (e.key === '0') setView(FULL[0], FULL[1]);
    };
    const onDocDown = (e) => { if (!ctxMenu.contains(e.target) && !hsMenu.contains(e.target) && e.target !== hsBtn && !(e.target.tagName === 'CANVAS' && wrap.contains(e.target))) closeMenus(); };
    window.addEventListener('mousemove', onMove);
    window.addEventListener('mouseup', onUp);
    window.addEventListener('keydown', onKey);
    window.addEventListener('mousedown', onDocDown);
    let lastAvail = -1;
    const ro = new ResizeObserver(() => { const a = lanesEl.clientHeight; if (a !== lastAvail) { lastAvail = a; requestAnimationFrame(() => { if (wrap.isConnected) relayout(); }); } else requestDraw(); });
    ro.observe(laneCw); ro.observe(lanesEl);
    cleanup = () => { window.removeEventListener('mousemove', onMove); window.removeEventListener('mouseup', onUp); window.removeEventListener('keydown', onKey); window.removeEventListener('mousedown', onDocDown); ro.disconnect(); if (raf) cancelAnimationFrame(raf); raf = 0; redrawHook = () => {}; };

    wrap.querySelectorAll('[data-thr]').forEach(b => b.onclick = () => { S.thr = +b.dataset.thr; updateControls(); requestDraw(); });
    wrap.querySelectorAll('[data-cd]').forEach(b => b.onclick = () => { S.minCd = +b.dataset.cd; relayout(); });
    wrap.querySelectorAll('[data-cc]').forEach(b => b.onclick = () => { const k = b.dataset.cc; if (S.castCats.has(k)) S.castCats.delete(k); else S.castCats.add(k); updateControls(); requestDraw(); });
    wrap.querySelectorAll('[data-z]').forEach(b => b.onclick = () => {
      const z = b.dataset.z, c = S.play >= S.v0 && S.play <= S.v1 ? S.play : (S.v0 + S.v1) / 2;
      if (z === 'in') zoomAt(0.5, c); else if (z === 'out') zoomAt(2, c); else setView(FULL[0], FULL[1]);
    });
    wrap.querySelectorAll('[data-sp]').forEach(b => b.onclick = () => gotoSpike(+b.dataset.sp));

    // ---------- debug hash params (prototype only) ----------
    // zoom=spikeN|pullN|lustN, track=ids, thr=, cd=, hide=spellIds, hiderow=pid:key, play=sec,
    // menu=hidden (open Hidden spells), mx/my (px in root: tooltip probe; with ctx=1 opens the right-click menu)
    buildLabels();
    if (hashParams.play) S.play = +hashParams.play * 1000;
    const zm = (hashParams.zoom || '').match(/^(spike|pull|lust)(\d+)$/);
    if (zm && zm[1] === 'spike' && spikes[+zm[2] - 1]) showSpike(+zm[2] - 1);
    if (zm && zm[1] === 'pull') { const p = data.pulls.find(pp => pp.id === +zm[2]); if (p) setView(p.startMs - 5000, p.endMs + 5000); }
    if (zm && zm[1] === 'lust' && lusts[+zm[2] - 1]) { const l = lusts[+zm[2] - 1]; S.play = l.t; setView(l.t - 25000, l.t + l.dur + 25000); }
    draw();
    if (hashParams.menu === 'hidden') setTimeout(openHiddenMenu, 100);
    if (hashParams.probe) setTimeout(() => {
      draw();
      const id = +hashParams.probe;
      for (const [cv, marks] of [[laneCanvas, laneMarks], [topCanvas, topMarks]]) {
        const m = marks.find(mm => mm.spell === id && !mm.weak && !mm.bar) || marks.find(mm => mm.spell === id);
        if (!m) continue;
        const r = cv.getBoundingClientRect();
        cv.dispatchEvent(new MouseEvent('mousemove', { clientX: r.left + (m.x0 + m.x1) / 2, clientY: r.top + (m.y0 + m.y1) / 2, bubbles: true }));
        break;
      }
    }, 300);
    if (hashParams.mx) setTimeout(() => {
      draw();
      const rr = wrap.getBoundingClientRect(), cx = rr.left + +hashParams.mx, cy = rr.top + +hashParams.my;
      const el = document.elementFromPoint(cx, cy);
      if (el && el.tagName === 'CANVAS') el.dispatchEvent(new MouseEvent(hashParams.ctx ? 'contextmenu' : 'mousemove', { clientX: cx, clientY: cy, bubbles: true, cancelable: true }));
    }, 300);
  }

  window.VARIANTS.A = { name: 'By player: swimlanes', render };
})();
