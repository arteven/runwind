// PROTOTYPE variant A: "By player: swimlanes". Throwaway (ticket arteven/runwind#10).
// Grouping argument: one lane per party member. Every member gets a compact lane, and tracking a
// player expands that lane in place into role-specific sub-rows (healer / tank / dps templates).
(function () {
  const P = 'vA';
  const ICON_BASE = 'https://assets.rpglogs.com/img/warcraft/abilities/';
  const LABEL_W = 178;
  const CLASS_COLORS = { 'Druid': '#FF7C0A', 'Shaman': '#0070DD', 'Rogue': '#FFF468', 'Demon Hunter': '#A330C9',
    'Warrior': '#C69B6D', 'Priest': '#FFFFFF', 'Paladin': '#F48CBA', 'Monk': '#00FF98', 'Evoker': '#33937F',
    'Mage': '#3FC7EB', 'Warlock': '#8788EE', 'Hunter': '#AAD372', 'Death Knight': '#C41E3A' };
  const CAT = { personal: '#f2b84b', external: '#4fc3f7', healing: '#6fcf75', raid: '#2bb3a3',
    dispel: '#b39ddb', interrupt: '#ef8a5a', offensive: '#9aa3ad', utility: '#9aa3ad' };
  const DISPEL = { Magic: '#3d8bfd', Curse: '#a855f7', Disease: '#b08850', Poison: '#43a047', Bleed: '#d84343', Enrage: '#ff7043' };
  const DANGER_DEBUFF = '#7d838d';
  const DEATH = '#ff4d4d', NEAR = '#ff9f43', BOSS = '#c77dff', TRASH = '#ff8a3d', MANA = '#5b9cf0', PLAYHEAD = '#ffffff';
  // Tank active mitigation that the Log has only as casts (no buff uptime): duration per cast, stacking.
  const DERIVED_MITIGATION = { 'Ironfur': 7000 };
  const TANK_MITIGATION = ['Ironfur', 'Frenzied Regeneration', 'Barkskin', 'Survival Instincts'];

  let cleanup = null;
  const imgCache = new Map();
  let redrawHook = () => {};

  // ---------- helpers ----------
  const fmt = (ms) => { const neg = ms < 0; let s = Math.round(Math.abs(ms) / 1000);
    return (neg ? '-' : '') + Math.floor(s / 60) + ':' + String(s % 60).padStart(2, '0'); };
  const fmtDur = (ms) => ms == null ? '' : ms < 10000 ? (ms / 1000).toFixed(1) + ' s' : ms < 60000 ? Math.round(ms / 1000) + ' s' : fmt(ms);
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
  function overlapMs(t, end, v0, v1) { return Math.max(0, Math.min(end, v1) - Math.max(t, v0)); }
  function unionUptime(intervals, v0, v1) {
    const segs = intervals.map(i => [Math.max(i.t, v0), Math.min(i.t + i.dur, v1)]).filter(s => s[1] > s[0]).sort((a, b) => a[0] - b[0]);
    let tot = 0, cs = null, ce = null;
    for (const [s, e] of segs) { if (cs == null || s > ce) { if (cs != null) tot += ce - cs; cs = s; ce = e; } else ce = Math.max(ce, e); }
    if (cs != null) tot += ce - cs;
    return tot / Math.max(1, v1 - v0);
  }

  const CSS = `
  .${P}{position:absolute;inset:0;display:flex;flex-direction:column;background:#121418;color:#d8dce3;font:12px/1.3 system-ui,-apple-system,"Segoe UI",Ubuntu,sans-serif;user-select:none}
  .${P} .${P}-bar{display:flex;align-items:center;gap:10px;padding:6px 10px;background:#1a1d23;border-bottom:1px solid #2a2f38;flex-wrap:nowrap;white-space:nowrap;min-height:30px}
  .${P} .${P}-title{font-weight:600;color:#fff}
  .${P} .${P}-sub{color:#8d95a1}
  .${P} .${P}-grp{display:flex;align-items:center;gap:4px}
  .${P} .${P}-grp>span.${P}-k{color:#8d95a1;margin-right:2px}
  .${P} button{all:unset;cursor:pointer;padding:3px 8px;border-radius:4px;background:#262b33;color:#d8dce3;font-size:12px;line-height:16px}
  .${P} button:hover{background:#323844}
  .${P} button.${P}-on{background:#ff9f43;color:#111;font-weight:600}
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
  .${P} .${P}-lab.${P}-row{color:#8d95a1;font-size:11px;padding-left:26px}
  .${P} .${P}-lab.${P}-hdr{color:#6b7380;font-size:10px;letter-spacing:.06em;text-transform:uppercase;padding-left:26px}
  .${P} .${P}-lab .${P}-t{overflow:hidden;text-overflow:ellipsis;min-width:0}
  .${P} .${P}-lab .${P}-v{margin-left:auto;padding-left:4px;flex:none;color:#d8dce3;font-variant-numeric:tabular-nums}
  .${P} .${P}-lab.${P}-pl{cursor:pointer;gap:6px;background:#1c2028;border-top:1px solid #2a2f38}
  .${P} .${P}-lab.${P}-pl:hover{background:#242a34}
  .${P} .${P}-lab.${P}-pl .${P}-chev{width:10px;color:#8d95a1}
  .${P} .${P}-lab.${P}-pl .${P}-nm{font-weight:600}
  .${P} .${P}-lab.${P}-pl .${P}-role{font-size:10px;padding:0 4px;border-radius:3px;background:#2b3140;color:#aab2bf}
  .${P} .${P}-lab.${P}-pl.${P}-tr .${P}-role{background:#ffffff1a;color:#fff}
  .${P} .${P}-lab.${P}-pl .${P}-cnt{margin-left:auto;font-size:11px;font-variant-numeric:tabular-nums}
  .${P} .${P}-lab.${P}-top{color:#aab2bf;font-size:11px}
  .${P} .${P}-lab.${P}-top small{color:#6b7380;margin-left:4px}
  .${P} .${P}-legend{display:flex;flex-wrap:wrap;gap:4px 12px;padding:5px 10px;background:#1a1d23;border-top:1px solid #2a2f38;font-size:11px;color:#aab2bf;flex:none}
  .${P} .${P}-legend i{display:inline-block;width:12px;height:8px;border-radius:2px;margin-right:4px;vertical-align:middle}
  .${P} .${P}-legend b{color:#d8dce3;font-weight:600;margin-right:2px}
  .${P} .${P}-tip{position:absolute;z-index:50;pointer-events:none;background:#0b0c0f;border:1px solid #3a414d;border-radius:6px;padding:7px 9px;max-width:340px;box-shadow:0 6px 20px #000a;font-size:12px;display:none}
  .${P} .${P}-tip .${P}-th{display:flex;align-items:center;gap:7px;font-weight:600;color:#fff;margin-bottom:3px}
  .${P} .${P}-tip .${P}-tl{color:#aab2bf}
  .${P} .${P}-tip .${P}-tl b{color:#e6e9ee;font-weight:500}
  .${P} .${P}-ic{position:relative;display:inline-flex;align-items:center;justify-content:center;width:20px;height:20px;border-radius:3px;font-size:9px;font-weight:700;color:#111;flex:none;overflow:hidden}
  .${P} .${P}-ic img{position:absolute;inset:0;width:100%;height:100%}
  .${P} .${P}-tip table{border-collapse:collapse;margin-top:4px;font-size:11px}
  .${P} .${P}-tip td{padding:1px 6px 1px 0;color:#aab2bf}
  `;

  function render(root, data) {
    if (cleanup) { cleanup(); cleanup = null; }
    const A = (id) => data.abilities[id] || { name: '#' + id };
    const isDangerous = (a) => (a.keySources || []).some(s => s !== 'MDT');
    const players = data.players.slice().sort((a, b) => ({ healer: 0, tank: 1, dps: 2 }[a.role] - { healer: 0, tank: 1, dps: 2 }[b.role]));
    const pById = Object.fromEntries(data.players.map(p => [p.id, p]));
    const pName = (id) => id == null ? null : (pById[id] ? pById[id].name : 'enemy');
    const pullById = Object.fromEntries(data.pulls.map(p => [p.id, p]));
    const dur = data.run.durationMs;
    const byT = (a, b) => a.t - b.t;

    // ---------- derived data ----------
    const enemyShown = data.enemyCasts.filter(e => {
      const pl = pullById[e.pullId];
      return (pl && pl.kind === 'boss') || isDangerous(A(e.abilityId));
    }).sort(byT);

    const D = {};
    for (const p of data.players) {
      const L = data.lanes[p.id];
      const cat = (id) => A(id).category;
      const d = {
        deaths: L.deaths.slice().sort(byT),
        low: L.lowHealth.slice().sort(byT),
        personalBuffs: L.buffs.filter(b => cat(b.abilityId) === 'personal' && b.sourceId === p.id),
        received: L.buffs.filter(b => b.sourceId !== p.id && ['external', 'raid'].includes(cat(b.abilityId))),
        ownBuffs: L.buffs.filter(b => b.sourceId === p.id),
        extGiven: L.cooldowns.filter(c => cat(c.abilityId) === 'external' && c.targetId != null && c.targetId !== p.id),
        cds: L.cooldowns.slice().sort(byT),
        casts: L.casts.slice().sort(byT),
        mana: L.mana || [],
        dmg: L.damagePerSec || [],
      };
      // debuffs: dispellable or from a dangerous Enemy ability; packed into up to 3 tracks
      const deb = L.debuffs.filter(b => { const a = A(b.abilityId); return a.dispelType || isDangerous(a); }).sort(byT);
      const ends = [];
      for (const b of deb) {
        let k = ends.findIndex(e => e <= b.t);
        if (k < 0) k = ends.length < 3 ? ends.length : ends.indexOf(Math.min(...ends));
        ends[k] = b.t + b.dur; b._track = k;
      }
      d.debuffs = deb; d.debuffTracks = Math.max(1, ends.length);
      // tank mitigation tracks
      if (p.role === 'tank') {
        d.mitig = [];
        for (const name of TANK_MITIGATION) {
          const buffs = L.buffs.filter(b => A(b.abilityId).name === name && b.sourceId === p.id);
          if (buffs.length) { d.mitig.push({ name, abilityId: buffs[0].abilityId, intervals: buffs.map(b => ({ t: b.t, dur: b.dur, abilityId: b.abilityId })), derived: false }); continue; }
          const per = DERIVED_MITIGATION[name];
          const casts = d.casts.filter(c => A(c.abilityId).name === name);
          if (per && casts.length) {
            const ev = [];
            casts.forEach(c => { ev.push([c.t, 1]); ev.push([c.t + per, -1]); });
            ev.sort((a, b) => a[0] - b[0] || a[1] - b[1]);
            const segs = []; let st = 0, last = null;
            for (const [t, dlt] of ev) {
              if (last != null && st > 0 && t > last) {
                const prev = segs[segs.length - 1];
                if (prev && prev.stacks === st && prev.t + prev.dur === last) prev.dur += t - last;
                else segs.push({ t: last, dur: t - last, stacks: st, abilityId: casts[0].abilityId });
              }
              st += dlt; last = t;
            }
            d.mitig.push({ name, abilityId: casts[0].abilityId, intervals: segs, derived: true, per, castCount: casts.length });
          }
        }
        d.mitigIds = new Set(d.mitig.map(m => m.abilityId));
        d.mitigNames = new Set(d.mitig.map(m => m.name));
      }
      D[p.id] = d;
    }

    // ---------- state ----------
    const hashParams = Object.fromEntries((location.hash.replace(/^#/, '').split('&')).map(s => s.split('=')));
    const S = {
      v0: -15000, v1: dur + 15000,
      play: 0,
      thr: [5, 10, 20].includes(+hashParams.thr) ? +hashParams.thr : 5,
      tracked: new Set(players.filter(p => p.role === 'healer').map(p => p.id)),
      spikeIdx: -1,
    };
    if (hashParams.track) hashParams.track.split(',').forEach(id => S.tracked.add(+id));
    const FULL = [-15000, dur + 15000];

    // ---------- DOM ----------
    const style = document.createElement('style'); style.textContent = CSS; root.appendChild(style);
    const wrap = document.createElement('div'); wrap.className = P; root.appendChild(wrap);
    const run = data.run;
    wrap.innerHTML = `
      <div class="${P}-bar">
        <span class="${P}-title">${esc(run.title)}</span><span class="${P}-sub">${fmt(dur)} · ${run.timed ? 'timed' : 'depleted'}</span>
        <span class="${P}-grp"><span class="${P}-k">Near-death ≤</span><button data-thr="5">5%</button><button data-thr="10">10%</button><button data-thr="20">20%</button></span>
        <span class="${P}-grp"><span class="${P}-k">Zoom</span><button data-z="out" title="Zoom out (-)">−</button><button data-z="in" title="Zoom in (+)">+</button><button data-z="fit" title="Whole Run (0)">Whole Run</button></span>
        <span class="${P}-grp"><button data-sp="-1" title="Previous Spike ([)">◀ Spike</button><span class="${P}-sp"></span><button data-sp="1" title="Next Spike (])">Spike ▶</button></span>
        <span class="${P}-flex"></span>
        <span class="${P}-ph" title="Click anywhere on the timeline to move the playhead">▶ Footage at <b>0:00</b></span>
      </div>
      <div class="${P}-top"><div class="${P}-labels"></div><div class="${P}-cw"><canvas></canvas></div></div>
      <div class="${P}-lanes"><div class="${P}-labels"></div><div class="${P}-cw"><canvas></canvas></div></div>
      <div class="${P}-legend"></div>
      <div class="${P}-tip"></div>`;
    const $ = (s) => wrap.querySelector(s);
    const topLabels = $(`.${P}-top .${P}-labels`), topCw = $(`.${P}-top .${P}-cw`), topCanvas = $(`.${P}-top canvas`);
    const lanesEl = $(`.${P}-lanes`), laneLabels = $(`.${P}-lanes .${P}-labels`), laneCw = $(`.${P}-lanes .${P}-cw`), laneCanvas = $(`.${P}-lanes canvas`);
    const tip = $(`.${P}-tip`), phEl = $(`.${P}-ph b`), spEl = $(`.${P}-sp`);

    // legend
    const sw = (c, label, extra = '') => `<span><i style="background:${c};${extra}"></i>${label}</span>`;
    $(`.${P}-legend`).innerHTML = [
      `<span><b style="color:${DEATH}">✕</b>Death</span>`,
      `<span><b style="color:${NEAR}">▼</b>Near-death (≤ threshold)</span>`,
      sw(CAT.personal, 'Personal defensive'),
      sw(CAT.external, 'External: bar = received, ↗ = given <span style="color:#6b7380">(none cast in this Run)</span>'),
      sw(CAT.healing, 'Healing CD'), sw(CAT.raid, 'Raid CD'), sw(CAT.dispel, 'Dispel'), sw(CAT.interrupt, 'Interrupt'),
      `<span>Debuffs: ${Object.entries(DISPEL).slice(0, 5).map(([k, c]) => `<i style="background:${c}"></i>${k}`).join(' ')} <i style="background:${DANGER_DEBUFF}"></i>Dangerous</span>`,
      sw('rgba(255,70,70,.35)', 'Spike'),
      `<span><i style="background:${BOSS}"></i>Boss Enemy ability (all) <i style="background:${TRASH}"></i>Trash (dangerous only)</span>`,
      `<span style="color:#6b7380">wheel: zoom · drag: pan · click: playhead · click a Pull: zoom to it · click a name: track · [ ]: Spikes</span>`,
    ].join('');

    // ---------- layout ----------
    const TOP_ROWS = [
      { type: 'axis', h: 20, label: 'Time from Key start' },
      { type: 'pulls', h: 22, label: 'Pulls' },
      { type: 'enemy', h: 38, label: 'Enemy abilities', small: 'boss: all · trash: dangerous' },
    ];
    let y = 0; for (const r of TOP_ROWS) { r.y = y; y += r.h; }
    const TOP_H = y;

    let rows = [], blocks = {};
    function rowTemplate(p) {
      const d = D[p.id];
      const R = [];
      const hr = (label, h = 18) => R.push({ type: 'hdr', label, h });
      if (p.role === 'tank') {
        hr('Mitigation · % of view', 14);
        for (const m of d.mitig) R.push({ type: 'mitig', m, label: m.name.replace('Frenzied Regeneration', 'Frenzied Regen.') + (m.derived ? ' *' : ''), h: 15 });
        R.push({ type: 'dmg', label: 'Damage taken', h: 30, value: '%HP/s' });
        R.push({ type: 'external', label: 'Externals ↙ in / ↗ out', h: 18 });
        R.push({ type: 'cds', label: 'Kicks · dispels · other', h: 18, filter: c => !d.mitigIds.has(c.abilityId) && A(c.abilityId).category !== 'personal' });
        R.push({ type: 'debuffs', label: 'Debuffs', h: 8 + 8 * d.debuffTracks });
        return R;
      }
      const healRaid = { type: 'cds', label: 'Healing & raid CDs', h: 20, cats: ['healing', 'raid'] };
      const personal = { type: 'cds', label: 'Personal defensives', h: 20, cats: ['personal'] };
      const ext = { type: 'external', label: 'Externals ↙ in / ↗ out', h: 18 };
      const disp = { type: 'cds', label: 'Dispels & interrupts', h: 20, cats: ['dispel', 'interrupt'] };
      const deb = { type: 'debuffs', label: 'Debuffs', h: 8 + 8 * d.debuffTracks };
      const casts = { type: 'casts', label: 'Casts', h: 20 };
      const mana = { type: 'mana', label: 'Mana', h: 28 };
      if (p.role === 'healer') R.push(healRaid, personal, ext, disp, deb, casts);
      else R.push(personal, ext, healRaid, disp, deb, casts);
      if (p.usesMana) R.push(mana);
      return R;
    }
    function buildLayout() {
      rows = []; blocks = {}; let y = 0;
      for (const p of players) {
        const y0 = y;
        rows.push({ type: 'compact', p, y, h: 30 }); y += 30;
        if (S.tracked.has(p.id)) for (const r of rowTemplate(p)) { r.p = p; r.y = y; rows.push(r); y += r.h; }
        blocks[p.id] = { y0, y1: y };
        y += 6;
      }
      return y;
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
        } else if (r.type === 'hdr') {
          el.className = `${P}-lab ${P}-hdr`; el.textContent = r.label;
        } else {
          el.className = `${P}-lab ${P}-row`;
          el.innerHTML = `<span class="${P}-t">${esc(r.label)}</span><span class="${P}-v">${esc(r.value || '')}</span>`;
          if (r.type === 'mitig' && r.m.derived) el.title = `${r.m.name}: no buff uptime in the Log, so estimated from ${r.m.castCount} casts at ${r.m.per / 1000} s each, stacking`;
          r.valEl = el.querySelector(`.${P}-v`);
        }
        laneLabels.appendChild(el);
      }
      updateCounts();
    }
    function updateCounts() {
      for (const r of rows) if (r.type === 'compact') {
        const d = D[r.p.id];
        const nd = d.low.filter(l => l.minHpPct <= S.thr).length;
        r.cntEl.innerHTML = `<span style="color:${d.deaths.length ? DEATH : '#4b525d'}">✕${d.deaths.length}</span> <span style="color:${nd ? NEAR : '#4b525d'}">▼${nd}</span>`;
      }
      wrap.querySelectorAll('[data-thr]').forEach(b => b.classList.toggle(`${P}-on`, +b.dataset.thr === S.thr));
    }
    topLabels.style.height = TOP_H + 'px';
    for (const r of TOP_ROWS) {
      const el = document.createElement('div'); el.className = `${P}-lab ${P}-top`;
      el.style.top = r.y + 'px'; el.style.height = r.h + 'px';
      el.innerHTML = esc(r.label) + (r.small ? `<small>${esc(r.small)}</small>` : '');
      if (r.small) { el.style.flexDirection = 'column'; el.style.alignItems = 'flex-start'; el.style.justifyContent = 'center'; el.querySelector('small').style.marginLeft = '0'; }
      topLabels.appendChild(el);
    }

    // ---------- canvas ----------
    const dpr = window.devicePixelRatio || 1;
    let W = 0;
    function sizeCanvas(cv, w, h) {
      cv.width = Math.max(1, Math.round(w * dpr)); cv.height = Math.max(1, Math.round(h * dpr));
      cv.style.width = w + 'px'; cv.style.height = h + 'px';
      const ctx = cv.getContext('2d'); ctx.setTransform(dpr, 0, 0, dpr, 0, 0); return ctx;
    }
    const X = (t) => (t - S.v0) / (S.v1 - S.v0) * W;
    const T = (x) => S.v0 + x / W * (S.v1 - S.v0);
    let topMarks = [], laneMarks = [];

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
          marks.push({ x0: x - s / 2, x1: x + s / 2, y0: iy, y1: iy + s, tip: () => tipOf(it, a) });
        } else {
          ctx.fillStyle = c; ctx.globalAlpha = 0.8; ctx.fillRect(Math.round(x), y + 3, 1, h - 6); ctx.globalAlpha = 1;
          marks.push({ x0: x - 2, x1: x + 2, y0: y, y1: y + h, tip: () => tipOf(it, a), weak: true });
        }
      }
    }
    function drawBars(ctx, marks, items, y, h, colorOf, tipOf, opts = {}) {
      for (const it of items) {
        const end = it.t + it.dur; if (end < S.v0 || it.t > S.v1) continue;
        const x = X(it.t), x2 = X(end), w = Math.max(2, x2 - x), c = colorOf(it);
        ctx.globalAlpha = opts.alpha != null ? (typeof opts.alpha === 'function' ? opts.alpha(it) : opts.alpha) : 0.85;
        ctx.fillStyle = c; ctx.fillRect(x, y, w, h); ctx.globalAlpha = 1;
        if (opts.outline) { ctx.strokeStyle = c; ctx.lineWidth = 1; ctx.strokeRect(x + 0.5, y + 0.5, w - 1, h - 1); }
        if (opts.labelOf && w > 50 && h >= 7) {
          ctx.save(); ctx.beginPath(); ctx.rect(Math.max(x, 0), y, w, h); ctx.clip();
          ctx.fillStyle = '#0d0f12'; ctx.font = `600 ${Math.min(10, h - 1)}px system-ui,sans-serif`; ctx.textBaseline = 'middle';
          ctx.fillText(opts.labelOf(it), Math.max(x, 0) + 3, y + h / 2 + 0.5); ctx.restore();
        }
        marks.push({ x0: x, x1: x + w, y0: y, y1: y + h, tip: () => tipOf(it), bar: true });
      }
    }

    // ---------- tooltips ----------
    function tipBox(a, color, lines) {
      return `<div class="${P}-th">${iconHtml(a, color)}<span>${esc(a.name)}</span></div>` +
        lines.filter(Boolean).map(l => `<div class="${P}-tl">${l}</div>`).join('');
    }
    const when = (t, d) => `<b>${fmt(t)}</b>${d ? ` – ${fmt(t + d)} · <b>${fmtDur(d)}</b>` : ''} <span style="color:#6b7380">from Key start</span>`;
    const st = (s, t) => `${esc(s || '—')} → ${esc(t || '—')}`;
    const catTxt = (a) => a.category ? `<span style="color:${CAT[a.category] || '#aaa'}">${a.category}</span>` : '';

    // ---------- draw ----------
    let raf = 0;
    function requestDraw() { if (!raf) raf = requestAnimationFrame(() => { raf = 0; draw(); }); }
    redrawHook = requestDraw;

    function spikeBands(ctx, h) {
      for (const sp of data.spikes) {
        if (sp.endMs < S.v0 || sp.startMs > S.v1) continue;
        const x = X(sp.startMs), w = Math.max(2, X(sp.endMs) - x);
        ctx.fillStyle = `rgba(255,70,70,${Math.min(0.22, 0.06 + (sp.peakPctSum - 400) / 2500)})`;
        ctx.fillRect(x, 0, w, h);
      }
    }
    function playhead(ctx, h) {
      const x = Math.round(X(S.play)) + 0.5; if (x < 0 || x > W) return;
      ctx.strokeStyle = PLAYHEAD; ctx.lineWidth = 1.5; ctx.beginPath(); ctx.moveTo(x, 0); ctx.lineTo(x, h); ctx.stroke();
    }

    function drawTop() {
      const ctx = sizeCanvas(topCanvas, W, TOP_H); topMarks = [];
      ctx.fillStyle = '#121418'; ctx.fillRect(0, 0, W, TOP_H);
      const [ax, pl, en] = TOP_ROWS;
      // pull strip
      for (const p of data.pulls) {
        if (p.endMs < S.v0 || p.startMs > S.v1) continue;
        const x = X(p.startMs), w = Math.max(2, X(p.endMs) - x), boss = p.kind === 'boss';
        ctx.fillStyle = boss ? '#4a2c5c' : '#2a3442'; ctx.fillRect(x, pl.y + 2, w, pl.h - 4);
        ctx.fillStyle = boss ? BOSS : '#5c6b80'; ctx.fillRect(x, pl.y + 2, 2, pl.h - 4);
        ctx.save(); ctx.beginPath(); ctx.rect(Math.max(0, x) + 3, pl.y, Math.min(w, W) - 4, pl.h); ctx.clip();
        ctx.fillStyle = boss ? '#f0d8ff' : '#c4ccd8'; ctx.font = `${boss ? 700 : 500} 11px system-ui,sans-serif`; ctx.textBaseline = 'middle';
        const lbl = (boss ? '☠ ' : '') + p.name;
        ctx.fillText(lbl, Math.max(x + 5, 4), pl.y + pl.h / 2 + 0.5); ctx.restore();
        topMarks.push({ x0: x, x1: x + w, y0: pl.y, y1: pl.y + pl.h, pull: p, tip: () => `<div class="${P}-th">${boss ? '☠ Boss' : 'Trash'} Pull · ${esc(p.name)}</div><div class="${P}-tl">${when(p.startMs, p.endMs - p.startMs)}</div><div class="${P}-tl" style="color:#6b7380">click to zoom to this Pull</div>` });
      }
      spikeBands(ctx, TOP_H);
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
      data.spikes.forEach((sp, i) => {
        if (sp.endMs < S.v0 || sp.startMs > S.v1) return;
        const x = X(sp.startMs), w = Math.max(3, X(sp.endMs) - x);
        ctx.fillStyle = i === S.spikeIdx ? '#ff6b6b' : 'rgba(255,90,90,.75)'; ctx.fillRect(x, 1, w, 5);
        topMarks.push({ x0: x - 1, x1: x + w + 1, y0: 0, y1: 8, tip: () => `<div class="${P}-th" style="color:#ff8a8a">Spike ${i + 1} of ${data.spikes.length}</div><div class="${P}-tl">${when(sp.startMs, sp.endMs - sp.startMs)}</div><div class="${P}-tl">peak <b>${Math.round(sp.peakPctSum)}%</b> party max HP within ${data.spikeRule.windowMs / 1000} s</div><div class="${P}-tl">top: ${sp.topAbilityIds.map(id => esc(A(id).name)).join(', ')}</div>` });
      });
      // enemy abilities
      ctx.fillStyle = '#16191f'; ctx.fillRect(0, en.y, W, en.h);
      ctx.fillStyle = '#2a2f38'; ctx.fillRect(0, en.y, W, 1);
      drawPoints(ctx, topMarks, enemyShown, en.y + 1, en.h - 1, 16,
        (e) => (pullById[e.pullId] && pullById[e.pullId].kind === 'boss') ? BOSS : TRASH,
        (e, a) => tipBox(a, (pullById[e.pullId] || {}).kind === 'boss' ? BOSS : TRASH, [
          when(e.t, e.dur), st(e.sourceName, null) + (e.dur ? ` · cast ${fmtDur(e.dur)}` : ''),
          e.interrupted ? '<span style="color:#ef8a5a">interrupted</span>' : '',
          `${(pullById[e.pullId] || {}).kind === 'boss' ? 'Boss' : 'Trash'} · ${esc((pullById[e.pullId] || {}).name || 'no Pull')}`,
          isDangerous(a) ? `dangerous per ${esc((a.keySources || []).filter(s => s !== 'MDT').join(', '))}` : '<span style="color:#6b7380">listed by MDT only</span>']),
        { tracks: 2, cross: e => e.interrupted });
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
      // row backgrounds
      for (const r of rows) {
        ctx.fillStyle = r.type === 'compact' ? '#1a1e25' : r.type === 'hdr' ? '#141720' : '#15181e';
        ctx.fillRect(0, r.y, W, r.h);
        ctx.fillStyle = r.type === 'compact' ? '#2a2f38' : '#1d2129'; ctx.fillRect(0, r.y, W, 1);
      }
      // pull boundaries, faint
      ctx.fillStyle = 'rgba(255,255,255,0.035)';
      for (const p of data.pulls) { if (p.kind !== 'boss') continue; const x = X(p.startMs); ctx.fillRect(x, 0, X(p.endMs) - x, laneH); }
      spikeBands(ctx, laneH);
      // near-death + death verticals across each player block
      for (const p of players) {
        const d = D[p.id], b = blocks[p.id];
        for (const l of d.low) if (l.minHpPct <= S.thr) { const x = Math.round(X(l.t)) + 0.5; ctx.strokeStyle = NEAR; ctx.globalAlpha = 0.45; ctx.setLineDash([3, 3]); ctx.beginPath(); ctx.moveTo(x, b.y0); ctx.lineTo(x, b.y1); ctx.stroke(); ctx.setLineDash([]); ctx.globalAlpha = 1; }
        for (const dd of d.deaths) { const x = Math.round(X(dd.t)) + 0.5; ctx.strokeStyle = DEATH; ctx.globalAlpha = 0.7; ctx.lineWidth = 1.5; ctx.beginPath(); ctx.moveTo(x, b.y0); ctx.lineTo(x, b.y1); ctx.stroke(); ctx.globalAlpha = 1; ctx.lineWidth = 1; }
      }
      for (const r of rows) drawRow(ctx, r);
      playhead(ctx, laneH);
    }

    function drawRow(ctx, r) {
      const p = r.p, d = D[p.id], M = laneMarks, y = r.y, h = r.h;
      const buffTip = (b) => { const a = A(b.abilityId); return tipBox(a, CAT[a.category] || '#999', [when(b.t, b.dur), st(pName(b.sourceId), p.name), catTxt(a) + (b.sourceId !== p.id ? ' · received' : '')]); };
      const cdTip = (c, a) => tipBox(a, CAT[a.category] || '#999', [when(c.t, null), st(p.name, c.targetId != null ? pName(c.targetId) : (a.category === 'personal' ? p.name : null)), catTxt(a) + (a.cooldownMs ? ` · cooldown ${fmtDur(a.cooldownMs)}` : '')]);
      if (r.type === 'compact') {
        drawBars(ctx, M, d.personalBuffs, y + 9, 12, b => CAT[A(b.abilityId).category] || CAT.personal, buffTip);
        drawBars(ctx, M, d.received, y + 23, 5, () => CAT.external, buffTip, { alpha: 0.9 });
        // externals given
        for (const c of d.extGiven) { if (c.t < S.v0 || c.t > S.v1) continue; const x = X(c.t); ctx.fillStyle = CAT.external; ctx.font = '700 11px system-ui'; ctx.fillText('↗', x - 4, y + 8);
          M.push({ x0: x - 5, x1: x + 5, y0: y, y1: y + 10, tip: () => cdTip(c, A(c.abilityId)) }); }
        // near-deaths
        for (const l of d.low) {
          if (l.minHpPct > S.thr || l.t < S.v0 || l.t > S.v1) continue;
          const x = X(l.t);
          ctx.fillStyle = NEAR; ctx.beginPath(); ctx.moveTo(x - 6, y + 4); ctx.lineTo(x + 6, y + 4); ctx.lineTo(x, y + 14); ctx.closePath(); ctx.fill();
          ctx.fillStyle = '#ffd2a6'; ctx.font = '600 10px system-ui'; ctx.textBaseline = 'middle'; ctx.fillText(l.minHpPct.toFixed(0) + '%', x + 7, y + 8);
          const a = A(l.abilityId);
          M.push({ x0: x - 7, x1: x + 7, y0: y + 2, y1: y + 16, tip: () => tipBox(a, NEAR, [`<span style="color:${NEAR}">Near-death</span> · <b>${l.minHpPct.toFixed(1)}%</b> health`, when(l.t, null), st(l.sourceName, p.name),
            l.recoveredMs != null ? `back above 50% after <b>${fmtDur(l.recoveredMs)}</b>` : 'did not recover above 50%']) });
        }
        // deaths
        for (const dd of d.deaths) {
          if (dd.t < S.v0 || dd.t > S.v1) continue;
          const x = X(dd.t), cy = y + 15;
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
        const list = d.cds.filter(c => (r.cats ? r.cats.includes(A(c.abilityId).category) : true) && (!r.filter || r.filter(c)));
        // own buffs of the same categories as faint uptime bars behind the cast icons
        const bars = d.ownBuffs.filter(b => (r.cats ? r.cats.includes(A(b.abilityId).category) : !d.mitigIds || !d.mitigIds.has(b.abilityId)) && (!r.filter || r.filter(b)));
        drawBars(ctx, M, bars, y + 3, h - 6, b => CAT[A(b.abilityId).category] || '#999', buffTip, { alpha: 0.28 });
        drawPoints(ctx, M, list, y, h, 14, (c, a) => CAT[a.category] || '#999', cdTip);
        return;
      }
      if (r.type === 'external') {
        drawBars(ctx, M, d.received, y + 4, h - 8, () => CAT.external, buffTip, { alpha: 0.75, labelOf: b => '↙ ' + A(b.abilityId).name + ' · ' + pName(b.sourceId) });
        const given = d.cds.filter(c => A(c.abilityId).category === 'external');
        drawPoints(ctx, M, given, y, h, 14, () => CAT.external, cdTip);
        const anyExt = data.players.some(pp => D[pp.id].cds.some(c => A(c.abilityId).category === 'external'));
        const tx = Math.max(8, X(0) + 4); // empty-state note, hidden where a received bar sits under it
        const blocked = d.received.some(b => X(b.t) < tx + 470 && X(b.t + b.dur) > tx);
        if (!anyExt && !given.length && !blocked && tx < W) { ctx.fillStyle = '#5a626e'; ctx.font = 'italic 10px system-ui'; ctx.textBaseline = 'middle'; ctx.fillText('No externals cast in this Run · bars ↙ = received (incl. raid CDs from others), icons ↗ = given', tx, y + h / 2); }
        return;
      }
      if (r.type === 'debuffs') {
        const th = 8;
        drawBars(ctx, M, d.debuffs.filter(b => b._track === 0), y + 4, th - 1, colDeb, debTip, { labelOf: b => A(b.abilityId).name });
        for (let k = 1; k < d.debuffTracks; k++) drawBars(ctx, M, d.debuffs.filter(b => b._track === k), y + 4 + k * th, th - 1, colDeb, debTip, { labelOf: b => A(b.abilityId).name });
        // dispel ticks
        for (const b of d.debuffs) if (b.dispelledBy != null) { const x = X(b.t + b.dur); if (x < 0 || x > W) continue; ctx.fillStyle = '#fff'; ctx.fillRect(x - 1, y + 4 + b._track * th - 1, 2, th + 1); }
        return;
        function colDeb(b) { const a = A(b.abilityId); return a.dispelType ? (DISPEL[a.dispelType] || '#999') : DANGER_DEBUFF; }
        function debTip(b) { const a = A(b.abilityId); return tipBox(a, colDeb(b), [when(b.t, b.dur), st(b.sourceName, p.name),
          (a.dispelType ? `<span style="color:${DISPEL[a.dispelType]}">${a.dispelType}</span> (dispellable)` : 'not dispellable') + (isDangerous(a) ? ` · dangerous per ${esc(a.keySources.filter(s => s !== 'MDT').join(', '))}` : ''),
          b.stacks > 1 ? `${b.stacks} stacks` : '', b.dispelledBy != null ? `dispelled by <b>${esc(pName(b.dispelledBy))}</b>` : '']); }
      }
      if (r.type === 'casts') {
        drawPoints(ctx, M, d.casts, y, h, 14, (c, a) => a.category ? (CAT[a.category] || '#7c8592') : '#7c8592',
          (c, a) => tipBox(a, '#7c8592', [when(c.t, c.dur || null), st(p.name, c.targetId != null ? pName(c.targetId) : null) + (c.dur ? ` · cast ${fmtDur(c.dur)}` : '')]));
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
      if (r.type === 'mitig') {
        const m = r.m, a = A(m.abilityId), c = m.name === 'Frenzied Regeneration' ? CAT.healing : CAT.personal;
        drawBars(ctx, M, m.intervals, y + 2, h - 4, () => c, (b) => tipBox(a, c, [when(b.t, b.dur), st(p.name, p.name),
          m.derived ? `${b.stacks} stack${b.stacks > 1 ? 's' : ''} · estimated from casts (${m.per / 1000} s each); the Log has no ${esc(m.name)} buff` : catTxt(a)]),
          { alpha: m.derived ? (b) => Math.min(1, 0.35 + 0.22 * b.stacks) : 0.85 });
        if (r.valEl) { const u = unionUptime(m.intervals, Math.max(S.v0, 0), Math.min(S.v1, dur)); r.valEl.textContent = Math.round(u * 100) + '%'; r.valEl.style.color = u > 0.6 ? '#9be7a3' : u > 0.3 ? '#e6d38a' : '#ff9a9a'; }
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
      spEl.textContent = S.spikeIdx >= 0 ? `Spike ${S.spikeIdx + 1}/${data.spikes.length} · ${Math.round(data.spikes[S.spikeIdx].peakPctSum)}%` : `${data.spikes.length} Spikes`;
    }
    function relayout() { buildLabels(); updateCounts(); requestDraw(); }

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
      const sp = data.spikes; if (!sp.length) return;
      let i;
      if (S.spikeIdx >= 0 && sp[S.spikeIdx].startMs === S.play) i = S.spikeIdx + dir;
      else if (dir > 0) i = sp.findIndex(s => s.startMs > S.play);
      else { i = -1; sp.forEach((s, k) => { if (s.startMs < S.play) i = k; }); }
      if (i < 0 || i >= sp.length) return;
      showSpike(i);
    }
    function showSpike(i) {
      const s = data.spikes[i]; S.spikeIdx = i; S.play = s.startMs;
      setView(s.startMs - 20000, s.endMs + 20000);
    }

    function hitTest(marks, x, y) {
      let weak = null, bar = null;
      for (let i = marks.length - 1; i >= 0; i--) {
        const m = marks[i]; if (x < m.x0 || x > m.x1 || y < m.y0 || y > m.y1) continue;
        if (m.bar) { if (!bar) bar = m; continue; }
        if (m.weak) { if (!weak) weak = m; continue; }
        return m;
      }
      return weak || bar;
    }
    function showTip(m, clientX, clientY, mx) {
      const html = m ? (m.tipAt ? m.tipAt(mx) : m.tip()) : null;
      if (!html) { tip.style.display = 'none'; return; }
      tip.innerHTML = html; tip.style.display = 'block';
      const rr = wrap.getBoundingClientRect();
      let left = clientX - rr.left + 14, top = clientY - rr.top + 14;
      const tw = tip.offsetWidth, th = tip.offsetHeight;
      if (left + tw > rr.width - 4) left = clientX - rr.left - tw - 14;
      if (top + th > rr.height - 4) top = clientY - rr.top - th - 10;
      tip.style.left = Math.max(4, left) + 'px'; tip.style.top = Math.max(4, top) + 'px';
    }

    let drag = null;
    function attachCanvas(cv, getMarks, isTop) {
      cv.addEventListener('mousedown', (e) => { if (e.button !== 0) return; drag = { cv, x: e.clientX, v0: S.v0, v1: S.v1, moved: false, isTop, getMarks }; e.preventDefault(); });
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
      if (dg.isTop) { const pr = TOP_ROWS[1]; if (my >= pr.y && my < pr.y + pr.h) { const m = topMarks.find(m => m.pull && mx >= m.x0 && mx <= m.x1); if (m) { const p = m.pull, pad = (p.endMs - p.startMs) * 0.04; setView(p.startMs - pad, p.endMs + pad); return; } } }
      S.play = Math.round(T(mx)); S.spikeIdx = data.spikes.findIndex(s => S.play >= s.startMs && S.play <= s.endMs); requestDraw();
    };
    const onKey = (e) => {
      const tg = e.target; if (tg && (tg.tagName === 'INPUT' || tg.tagName === 'TEXTAREA')) return;
      if (e.key === '[') gotoSpike(-1); else if (e.key === ']') gotoSpike(1);
      else if (e.key === '+' || e.key === '=') zoomAt(0.6, S.play >= S.v0 && S.play <= S.v1 ? S.play : (S.v0 + S.v1) / 2);
      else if (e.key === '-') zoomAt(1 / 0.6, (S.v0 + S.v1) / 2);
      else if (e.key === '0') setView(FULL[0], FULL[1]);
    };
    window.addEventListener('mousemove', onMove);
    window.addEventListener('mouseup', onUp);
    window.addEventListener('keydown', onKey);
    const ro = new ResizeObserver(() => requestDraw()); ro.observe(laneCw);
    cleanup = () => { window.removeEventListener('mousemove', onMove); window.removeEventListener('mouseup', onUp); window.removeEventListener('keydown', onKey); ro.disconnect(); if (raf) cancelAnimationFrame(raf); raf = 0; redrawHook = () => {}; };

    wrap.querySelectorAll('[data-thr]').forEach(b => b.onclick = () => { S.thr = +b.dataset.thr; updateCounts(); requestDraw(); });
    wrap.querySelectorAll('[data-z]').forEach(b => b.onclick = () => {
      const z = b.dataset.z, c = S.play >= S.v0 && S.play <= S.v1 ? S.play : (S.v0 + S.v1) / 2;
      if (z === 'in') zoomAt(0.5, c); else if (z === 'out') zoomAt(2, c); else setView(FULL[0], FULL[1]);
    });
    wrap.querySelectorAll('[data-sp]').forEach(b => b.onclick = () => gotoSpike(+b.dataset.sp));

    // ---------- debug hash params (prototype only): zoom=spikeN|pullN, track=ids, thr=, play=sec, mx/my (tooltip probe, px in root) ----------
    buildLabels();
    if (hashParams.play) S.play = +hashParams.play * 1000;
    const zm = (hashParams.zoom || '').match(/^(spike|pull)(\d+)$/);
    if (zm && zm[1] === 'spike' && data.spikes[+zm[2] - 1]) showSpike(+zm[2] - 1);
    if (zm && zm[1] === 'pull') { const p = data.pulls.find(pp => pp.id === +zm[2]); if (p) setView(p.startMs - 5000, p.endMs + 5000); }
    draw();
    if (hashParams.mx) setTimeout(() => {
      draw();
      const rr = wrap.getBoundingClientRect(), cx = rr.left + +hashParams.mx, cy = rr.top + +hashParams.my;
      const el = document.elementFromPoint(cx, cy);
      if (el && el.tagName === 'CANVAS') el.dispatchEvent(new MouseEvent('mousemove', { clientX: cx, clientY: cy, bubbles: true }));
    }, 300);
  }

  window.VARIANTS.A = { name: 'By player: swimlanes', render };
})();
