// PROTOTYPE / THROWAWAY. https://github.com/arteven/runwind/issues/25
(function () {
'use strict';
const errBox = document.getElementById('err');
window.addEventListener('error', e => { errBox.style.display = 'block'; errBox.textContent += (e.message || e.error) + '\n'; });

const D = window.RUN_DATA;
const DUR = D.run.durationMs;
const $ = id => document.getElementById(id);
const C = { ground: '#0f1214', surf: '#14181b', line: '#242b30', ink: '#e4e9ec', muted: '#93a0a8', teal: '#2dd4bf',
  death: '#ff4d4d', near: '#ff9f43', boss: '#c77dff', trash: '#ff8a3d', lust: '#ffd24a', cast: '#7f98a6', debuff: '#b94a48',
  cat: { healing: '#6fcf75', personal: '#f2b84b', external: '#4fc3f7', dispel: '#b39ddb', interrupt: '#ef8a5a', raid: '#9ad1ff' } };
const CLASS = { Druid: '#ff7d0a', Shaman: '#0070dd', Rogue: '#fff468', 'Demon Hunter': '#a330c9', Warrior: '#c69b6d' };
const FONT = '11px Inter, system-ui, sans-serif';
const LW = 170, AXIS_H = 26;
const MIN_VS = -0.02 * DUR, MAX_VE = 1.02 * DUR, MAX_SPAN = 1.04 * DUR;
const VARIANTS = { A: 'Page', B: 'Scroll', C: 'Edge scroll', D: 'Stay put' };
const MODES = { merge: 'Merge', bin: 'Bin', thin: 'Thin' };

// ---------- formatting
function fmt(ms, tenths) {
  const neg = ms < 0; ms = Math.abs(ms);
  const ds = Math.floor(ms / 100 + 1e-6), m = Math.floor(ds / 600), sd = ds - m * 600;
  const body = tenths ? String(Math.floor(sd / 10)).padStart(2, '0') + '.' + (sd % 10) : String(Math.floor(sd / 10)).padStart(2, '0');
  return (neg ? '-' : '') + m + ':' + body;
}

// ---------- state
const S = { variant: 'A', mode: 'merge', vs: 570000, span: 180000, t: 602400, playing: false, speed: 1, followOn: false, minWin: 5000, thr: 180000, wheel: 'zoom' };
let SAVED = {}; try { SAVED = JSON.parse(localStorage.getItem('tz-settings')) || {}; } catch (e) {}
if (VARIANTS[SAVED.variant]) S.variant = SAVED.variant;
if (MODES[SAVED.mode]) S.mode = SAVED.mode;
if (SAVED.thr) S.thr = SAVED.thr;
if (SAVED.wheel) S.wheel = SAVED.wheel;
const hp = new URLSearchParams(location.hash.slice(1));
if (hp.get('variant')) S.variant = hp.get('variant')[0].toUpperCase();
if (!VARIANTS[S.variant]) S.variant = 'A';
if (MODES[hp.get('mode')]) S.mode = hp.get('mode');
if (hp.get('min')) S.minWin = +hp.get('min') * 1000;
if (hp.get('thr')) S.thr = +hp.get('thr') * 1000;
if (hp.get('wheel') === 'pan' || hp.get('wheel') === 'zoom') S.wheel = hp.get('wheel');
const MENU_BAR = hp.get('menu') !== 'header'; // decided: the timeline menu sits after − + in the play bar
if (hp.get('t')) S.t = +hp.get('t');
S.followOn = S.variant === 'B';
if (hp.get('view')) { const m = hp.get('view').match(/^(-?\d+)-(-?\d+)$/); if (m) { S.vs = +m[1]; S.span = +m[2] - +m[1]; S.followOn = false; } }
if (hp.get('follow')) S.followOn = hp.get('follow') === '1';

const clamp = (v, a, b) => Math.max(a, Math.min(b, v));
function clampView() {
  S.span = clamp(S.span, S.minWin, MAX_SPAN);
  S.vs = clamp(S.vs, MIN_VS, MAX_VE - S.span);
}
const inView = t => t >= S.vs && t <= S.vs + S.span;

// ---------- data -> rows
const abil = D.abilities;
const nameOf = id => (abil[id] && abil[id].name) || ('#' + id);
const pullById = {}; D.pulls.forEach(p => pullById[p.id] = p);
const players = D.players;

function mkRow(cfg) { return Object.assign({ pts: [], bars: [], maxDur: 0 }, cfg); }
function addPt(row, t, id, c, p, extra) { row.pts.push(Object.assign({ t, id, c, p }, extra)); }
function addBar(row, t, dur, c, a, id, extra) { row.bars.push(Object.assign({ t, dur, c, a, id }, extra)); if (dur > row.maxDur) row.maxDur = dur; }
function sortRow(r) { r.pts.sort((a, b) => a.t - b.t); r.bars.sort((a, b) => a.t - b.t); return r; }

const laneCfg = { style: 'outline', iw: 12, ih: 12, th: 12, cyOff: -3, bar: 'bottom', barH: 3 };
const subCfg = { style: 'fill', iw: 10, ih: 10, th: 10, cyOff: 0, bar: 'bottom', barH: 3 };

const enemyRow = mkRow({ style: 'fill', iw: 12, ih: 12, th: 12, cyOff: -3, bar: 'bottom', barH: 3, name: 'enemy' });
for (const e of D.enemyCasts) {
  const a = abil[e.abilityId] || {}, pu = pullById[e.pullId], boss = pu && pu.kind === 'boss';
  if (!boss && !a.key) continue;
  const c = boss ? C.boss : C.trash;
  addPt(enemyRow, e.t, e.abilityId, c, a.key ? 4 : 2, { dim: e.interrupted, x: e.sourceName + (e.interrupted ? ' · interrupted' : '') });
  if (e.dur > 0) addBar(enemyRow, e.t, e.dur, c, 0.5, e.abilityId, { x: e.sourceName });
}
sortRow(enemyRow);

const LANES = []; // {player, row?, deaths, near, subs?}
for (const p of players) {
  const L = D.lanes[p.id];
  const lane = { player: p, deaths: L.deaths, near: L.lowHealth.filter(x => x.minHpPct <= 10), color: CLASS[p.class] || '#888' };
  if (p.role === 'healer') {
    const rows = { heal: mkRow(subCfg), def: mkRow(subCfg), ext: mkRow(subCfg), disp: mkRow(subCfg),
      debuff: mkRow({ style: 'fill', iw: 0, ih: 0, th: 0, cyOff: 0, bar: 'center', barH: 9 }),
      casts: mkRow({ style: 'tick', iw: 2, ih: 10, th: 10, cyOff: 0, bar: 'bottom', barH: 2 }) };
    for (const c of L.cooldowns) {
      const cat = (abil[c.abilityId] || {}).category, col = C.cat[cat];
      const target = { healing: 'heal', raid: 'heal', personal: 'def', external: 'ext', dispel: 'disp', interrupt: 'disp' }[cat];
      if (!target) continue;
      addPt(rows[target], c.t, c.abilityId, col, 3, { x: c.targetName || '' });
    }
    for (const d of L.debuffs) {
      const a = abil[d.abilityId] || {};
      if (!a.dispelType && !a.key) continue;
      addBar(rows.debuff, d.t, d.dur, C.debuff, 0.9, d.abilityId, { x: (a.dispelType || 'key') + (d.stacks > 1 ? ' ×' + d.stacks : '') });
    }
    for (const c of L.casts) {
      addPt(rows.casts, c.t, c.abilityId, C.cast, 1, { x: c.targetName || '' });
      if (c.dur >= 600) addBar(rows.casts, c.t, c.dur, C.cast, 0.35, c.abilityId, { x: 'cast time' });
    }
    Object.values(rows).forEach(sortRow);
    lane.rows = rows; lane.mana = L.mana;
  } else {
    const row = mkRow(laneCfg);
    const cats = p.role === 'tank' ? ['personal'] : ['personal', 'external'];
    for (const b of L.buffs) {
      const cat = (abil[b.abilityId] || {}).category;
      if (!cats.includes(cat)) continue;
      addPt(row, b.t, b.abilityId, C.cat[cat], 3, { x: 'buff ' + (b.dur / 1000).toFixed(1) + ' s' });
      addBar(row, b.t, b.dur, C.cat[cat], 0.85, b.abilityId, { x: (b.dur / 1000).toFixed(1) + ' s' });
    }
    sortRow(row); lane.row = row;
  }
  LANES.push(lane);
}
const LUSTS = [29566, 702507, 1343122].map(t => ({ t, dur: 40000 }));
const ALL_DEATHS = []; LANES.forEach(l => l.deaths.forEach(d => ALL_DEATHS.push({ d, lane: l })));

// ---------- layout
let entries = [], timelineH = 0;
const SUBS = [['Healing & raid CDs', 'heal'], ['Defensives', 'def'], ['Externals', 'ext'], ['Dispels & interrupts', 'disp'], ['Debuffs', 'debuff'], ['Casts', 'casts'], ['Mana', 'mana']];
function layout(H) {
  const defs = [{ type: 'pulls', h: 24 }, { type: 'enemy', h: 36, row: enemyRow }];
  for (const l of LANES) {
    if (l.rows) {
      defs.push({ type: 'head', h: 28, lane: l });
      SUBS.forEach(([label, key]) => defs.push({ type: 'sub', h: 17, lane: l, label, key, row: l.rows[key] }));
    } else defs.push({ type: 'lane', h: 28, lane: l, row: l.row });
  }
  const base = defs.reduce((s, d) => s + d.h, 0), avail = H - AXIS_H;
  const k = clamp(avail / base, 1, 1.5);
  let y = AXIS_H; entries = [];
  for (const d of defs) { d.y = y; d.h = Math.round(d.h * k); y += d.h; entries.push(d); }
  timelineH = y;
}

// ---------- canvases
const cv = $('cv'), ctx = cv.getContext('2d'), ov = $('ov'), octx = ov.getContext('2d');
let cw = 0, ch = 0, ow = 0, oh = 0, dpr = 1, dirty = true;
function resize() {
  dpr = window.devicePixelRatio || 1;
  const r = cv.getBoundingClientRect(); cw = Math.round(r.width); ch = Math.round(r.height);
  cv.width = cw * dpr; cv.height = ch * dpr;
  const o = ov.getBoundingClientRect(); ow = Math.round(o.width); oh = Math.round(o.height);
  ov.width = ow * dpr; ov.height = oh * dpr;
  layout(ch); dirty = true;
}
new ResizeObserver(resize).observe($('tl')); new ResizeObserver(resize).observe(ov);

// ---------- helpers for drawing
function lb(arr, t) { let lo = 0, hi = arr.length; while (lo < hi) { const m = (lo + hi) >> 1; if (arr[m].t < t) lo = m + 1; else hi = m; } return lo; }
let hits = [], marks = 0, plotL = LW, plotW = 0, ppm = 0;
const X = t => plotL + (t - S.vs) * ppm;
function hit(x0, x1, y0, y1, o) { o.x0 = x0; o.x1 = x1; o.y0 = y0; o.y1 = y1; hits.push(o); }

function drawIcon(x, cy, row, it, iconMode) {
  const a = it.dim ? 0.4 : 1;
  ctx.globalAlpha = a;
  if (!iconMode || row.style === 'tick') { ctx.fillStyle = it.c; ctx.fillRect(Math.round(x) - 1, Math.round(cy - row.th / 2), 2, row.th); }
  else {
    const s = row.iw, x0 = Math.round(x - s / 2), y0 = Math.round(cy - s / 2);
    if (row.style === 'fill') { ctx.fillStyle = it.c; ctx.beginPath(); ctx.roundRect(x0, y0, s, s, 2); ctx.fill(); }
    else { ctx.fillStyle = C.ground; ctx.strokeStyle = it.c; ctx.lineWidth = 1.5; ctx.beginPath(); ctx.roundRect(x0 + .75, y0 + .75, s - 1.5, s - 1.5, 2); ctx.fill(); ctx.stroke(); }
    if (it.dim) { ctx.strokeStyle = C.ground; ctx.lineWidth = 1; ctx.beginPath(); ctx.moveTo(x0, y0 + s); ctx.lineTo(x0 + s, y0); ctx.stroke(); }
  }
  ctx.globalAlpha = 1; marks++;
}
function dominant(pts, i, j) {
  let best = null, bc = 0; const cnt = {};
  for (let k = i; k < j; k++) { const c = pts[k].c; cnt[c] = (cnt[c] || 0) + 1; if (cnt[c] > bc) { bc = cnt[c]; best = c; } }
  return best;
}

function drawBars(row, y, h) {
  const bars = row.bars, tmax = S.vs + S.span;
  let cur = null;
  const flush = () => {
    if (!cur) return;
    const by = row.bar === 'center' ? y + h / 2 - row.barH / 2 : y + h - row.barH - 2;
    ctx.globalAlpha = cur.a; ctx.fillStyle = cur.c; ctx.fillRect(cur.x0, by, Math.max(1, cur.x1 - cur.x0), row.barH);
    ctx.globalAlpha = 1; marks++; cur = null;
  };
  for (let i = lb(bars, S.vs - row.maxDur - 2 / ppm); i < bars.length && bars[i].t <= tmax; i++) {
    const b = bars[i], x0 = X(b.t), x1 = X(b.t + b.dur);
    if (x1 < plotL) continue;
    const w = Math.max(1, x1 - x0);
    hit(x0, x0 + Math.max(w, 3), y, y + h, { k: 'bar', b });
    if (cur && cur.c === b.c && cur.a === b.a && x0 <= cur.x1 + 0.5) cur.x1 = Math.max(cur.x1, x0 + w);
    else { flush(); cur = { x0, x1: x0 + w, c: b.c, a: b.a }; }
  }
  flush();
}

let binCnt = new Uint16Array(4096), binP = new Uint8Array(4096), binI = new Int32Array(4096), binJ = new Int32Array(4096), binC = new Array(4096);
function drawPoints(row, y, h) {
  const pts = row.pts; if (!pts.length || !row.iw) return;
  const iconMode = S.span <= S.thr;
  const w = iconMode ? row.iw : 2, mw = iconMode ? row.iw : 3, th = iconMode ? row.ih : row.th;
  const pad = 20 / ppm, i0 = lb(pts, S.vs - pad), i1 = lb(pts, S.vs + S.span + pad);
  const cy = y + h / 2 + row.cyOff;
  const thinBarH = row.style === 'tick' ? th : 6;
  const barRect = (x0, x1, c, a, rad, hh) => {
    ctx.globalAlpha = a; ctx.fillStyle = c; ctx.beginPath(); ctx.roundRect(Math.round(x0), Math.round(cy - hh / 2), Math.max(2, Math.round(x1 - x0)), hh, rad); ctx.fill(); ctx.globalAlpha = 1; marks++;
  };
  if (S.mode === 'merge') {
    let i = i0;
    while (i < i1) {
      let j = i, xl = X(pts[i].t); const xf = xl;
      while (j + 1 < i1) { const xn = X(pts[j + 1].t); if (xn - xl < mw) { xl = xn; j++; } else break; }
      if (j === i) { drawIcon(xf, cy, row, pts[i], iconMode); hit(xf - w / 2 - 1, xf + w / 2 + 1, cy - th / 2, cy + th / 2, { k: 'pts', row, i, j: i + 1 }); }
      else {
        const c = dominant(pts, i, j + 1), n = j - i + 1, x0 = xf - w / 2, x1 = xl + w / 2;
        if (iconMode) {
          barRect(x0, x1, c, 0.92, Math.min(5, row.ih / 2), row.ih);
          if (x1 - x0 >= 14 + 6 * String(n).length && row.ih >= 10) { ctx.fillStyle = '#0f1214'; ctx.font = '600 10px Inter, system-ui, sans-serif'; ctx.textAlign = 'center'; ctx.textBaseline = 'middle'; ctx.fillText(n, (x0 + x1) / 2, cy + .5); }
        } else barRect(x0, x1, c, 0.9, 1.5, thinBarH);
        hit(x0 - 1, x1 + 1, cy - th / 2, cy + th / 2, { k: 'pts', row, i, j: j + 1 });
      }
      i = j + 1;
    }
  } else if (S.mode === 'bin') {
    const base = Math.floor(S.vs * ppm / 4), nb = Math.ceil(plotW / 4) + 12;
    if (binCnt.length < nb) { binCnt = new Uint16Array(nb); binP = new Uint8Array(nb); binI = new Int32Array(nb); binJ = new Int32Array(nb); binC = new Array(nb); }
    binCnt.fill(0, 0, nb);
    for (let i = i0; i < i1; i++) {
      const b = Math.floor(pts[i].t * ppm / 4) - base + 3; if (b < 0 || b >= nb) continue;
      if (!binCnt[b]) { binI[b] = i; binP[b] = 0; }
      binCnt[b]++; binJ[b] = i + 1;
      if (pts[i].p > binP[b] || !binP[b]) { binP[b] = pts[i].p; binC[b] = pts[i].c; }
    }
    const bx0 = plotL + (base - 3) * 4 - S.vs * ppm;
    const maxH = Math.max(row.ih || 10, 10);
    for (let b = 0; b < nb; b++) {
      const n = binCnt[b]; if (!n) continue;
      const x = bx0 + b * 4;
      if (n === 1 && iconMode) { drawIcon(x + 2, cy, row, pts[binI[b]], true); hit(x - 4, x + 8, cy - th / 2, cy + th / 2, { k: 'pts', row, i: binI[b], j: binJ[b] }); continue; }
      const f = Math.min(1, Math.log2(1 + n) / Math.log2(1 + 12));
      const bh = Math.max(3, Math.round(maxH * (0.25 + 0.75 * f)));
      ctx.globalAlpha = 0.45 + 0.55 * f; ctx.fillStyle = binC[b]; ctx.fillRect(x, Math.round(cy - bh / 2), 3, bh); ctx.globalAlpha = 1; marks++;
      hit(x, x + 4, cy - maxH / 2, cy + maxH / 2, { k: 'pts', row, i: binI[b], j: binJ[b] });
    }
  } else { // thin
    const occ = thinOcc(Math.ceil(plotW) + 80), off = 40 - 0; occ.fill(0);
    const half = Math.ceil(mw / 2);
    let hidden = 0;
    for (let lvl = 4; lvl >= 1; lvl--) {
      for (let i = i0; i < i1; i++) {
        const it = pts[i]; if (it.p !== lvl) continue;
        const x = X(it.t), xi = Math.round(x - plotL) + off;
        if (xi < 0 || xi >= occ.length) continue;
        let free = true;
        for (let k = Math.max(0, xi - half); k <= Math.min(occ.length - 1, xi + half - 1); k++) if (occ[k]) { free = false; break; }
        if (!free) { if (x >= plotL && x <= plotL + plotW) hidden++; continue; }
        for (let k = Math.max(0, xi - half); k <= Math.min(occ.length - 1, xi + half - 1); k++) occ[k] = 1;
        drawIcon(x, cy, row, it, iconMode);
        hit(x - w / 2 - 1, x + w / 2 + 1, cy - th / 2, cy + th / 2, { k: 'pts', row, i, j: i + 1 });
      }
    }
    if (hidden) {
      const txt = '+' + hidden + ' hidden';
      ctx.font = '10px Inter, system-ui, sans-serif'; ctx.textAlign = 'right'; ctx.textBaseline = 'middle';
      const tw = ctx.measureText(txt).width;
      ctx.fillStyle = 'rgba(15,18,20,.85)'; ctx.fillRect(plotL + plotW - tw - 8, y + 1, tw + 8, h - 2);
      ctx.fillStyle = C.muted; ctx.fillText(txt, plotL + plotW - 4, y + h / 2);
    }
  }
}
let occBuf = new Uint8Array(2048);
function thinOcc(n) { if (occBuf.length < n) occBuf = new Uint8Array(n); return occBuf.subarray(0, n); }

function drawDeath(x, cy) {
  ctx.fillStyle = C.death; ctx.beginPath(); ctx.arc(x, cy, 9, 0, 7); ctx.fill();
  ctx.strokeStyle = '#fff'; ctx.lineWidth = 1; ctx.globalAlpha = .9; ctx.beginPath(); ctx.arc(x, cy, 9, 0, 7); ctx.stroke(); ctx.globalAlpha = 1;
  ctx.fillStyle = '#fff'; ctx.beginPath(); ctx.arc(x, cy - 1.5, 4.3, 0, 7); ctx.fill(); ctx.fillRect(x - 2.4, cy + 1.5, 4.8, 3.4);
  ctx.fillStyle = C.death; ctx.beginPath(); ctx.arc(x - 1.8, cy - 1.2, 1.2, 0, 7); ctx.arc(x + 1.8, cy - 1.2, 1.2, 0, 7); ctx.fill();
  marks++;
}
function drawNear(x, cy) {
  ctx.fillStyle = C.near; ctx.beginPath(); ctx.moveTo(x, cy - 7); ctx.lineTo(x + 7, cy + 5.5); ctx.lineTo(x - 7, cy + 5.5); ctx.closePath(); ctx.fill();
  ctx.fillStyle = '#2b1500'; ctx.fillRect(x - .7, cy - 2.5, 1.4, 4.5); ctx.fillRect(x - .7, cy + 3, 1.4, 1.4);
  marks++;
}

let hatch = null;
function makeHatch() {
  const c = document.createElement('canvas'); c.width = c.height = 8;
  const g = c.getContext('2d'); g.fillStyle = 'rgba(255,210,74,.06)'; g.fillRect(0, 0, 8, 8);
  g.strokeStyle = 'rgba(255,210,74,.28)'; g.lineWidth = 1.5; g.beginPath(); g.moveTo(-2, 10); g.lineTo(10, -2); g.moveTo(-2, 2); g.lineTo(2, -2); g.moveTo(6, 10); g.lineTo(10, 6); g.stroke();
  return ctx.createPattern(c, 'repeat');
}

function niceStep() {
  for (const s of [500, 1000, 2000, 5000, 10000, 15000, 30000, 60000, 120000, 300000]) if (s * ppm >= 90) return s;
  return 300000;
}

// ---------- main draw
function draw() {
  const T0 = performance.now(); marks = 0; hits = [];
  plotW = cw - LW; ppm = plotW / S.span;
  if (S.variant === 'B' && S.followOn) pin();
  ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
  ctx.fillStyle = C.ground; ctx.fillRect(0, 0, cw, ch);
  ctx.font = FONT; ctx.textBaseline = 'middle';
  const tmax = S.vs + S.span;
  // lane separators
  ctx.strokeStyle = C.line; ctx.lineWidth = 1;
  for (const e of entries) {
    const sep = e.type === 'pulls' || e.type === 'enemy' || e.type === 'lane' || (e.type === 'sub' && e.key === 'mana');
    ctx.strokeStyle = sep ? C.line : '#191f23';
    if (e.type === 'head') continue;
    ctx.beginPath(); ctx.moveTo(0, Math.round(e.y + e.h) - .5); ctx.lineTo(cw, Math.round(e.y + e.h) - .5); ctx.stroke();
  }
  ctx.fillStyle = C.surf; ctx.fillRect(0, 0, cw, AXIS_H); ctx.fillStyle = C.line; ctx.fillRect(0, AXIS_H - 1, cw, 1);

  // plot clip
  ctx.save(); ctx.beginPath(); ctx.rect(plotL, 0, plotW, ch); ctx.clip();
  // spikes
  for (const sp of D.spikes) {
    if (sp.endMs < S.vs || sp.startMs > tmax) continue;
    const x0 = X(sp.startMs), x1 = X(sp.endMs);
    ctx.fillStyle = 'rgba(255,77,77,.075)'; ctx.fillRect(x0, AXIS_H, Math.max(1, x1 - x0), timelineH - AXIS_H);
    hit(x0, Math.max(x1, x0 + 2), AXIS_H, timelineH, { k: 'spike', sp });
  }
  // lust
  if (!hatch) hatch = makeHatch();
  for (const l of LUSTS) {
    if (l.t + l.dur < S.vs || l.t > tmax) continue;
    const x0 = X(l.t), x1 = X(l.t + l.dur);
    hatch.setTransform(new DOMMatrix().translate(x0 % 8, 0));
    ctx.fillStyle = hatch; ctx.fillRect(x0, AXIS_H, x1 - x0, timelineH - AXIS_H);
    ctx.strokeStyle = 'rgba(255,210,74,.7)'; ctx.setLineDash([3, 3]);
    ctx.beginPath(); ctx.moveTo(Math.round(x0) + .5, AXIS_H); ctx.lineTo(Math.round(x0) + .5, timelineH); ctx.moveTo(Math.round(x1) + .5, AXIS_H); ctx.lineTo(Math.round(x1) + .5, timelineH); ctx.stroke(); ctx.setLineDash([]);
    hit(x0, x1, AXIS_H, timelineH, { k: 'lust', l });
    marks++;
  }
  // rows
  for (const e of entries) {
    if (e.type === 'pulls') drawPulls(e);
    else if (e.type === 'enemy') { drawBarsAndPoints(e.row, e.y, e.h); }
    else if (e.type === 'lane') { drawBarsAndPoints(e.row, e.y, e.h); }
    else if (e.type === 'sub') {
      if (e.key === 'mana') drawMana(e); else drawBarsAndPoints(e.row, e.y, e.h);
    }
  }
  // lust tags (over rows)
  for (const l of LUSTS) {
    const x0 = X(l.t), x1 = X(l.t + l.dur); if (x1 < plotL || x0 > cw || x1 - x0 < 46) continue;
    const txt = 'Lust ' + fmt(l.t), tx = Math.max(x0, plotL) + 4;
    ctx.font = '600 10px Inter, system-ui, sans-serif'; ctx.textAlign = 'left';
    const tw = ctx.measureText(txt).width;
    ctx.fillStyle = '#2b2410'; ctx.fillRect(tx - 2, AXIS_H + 3, tw + 6, 14);
    ctx.fillStyle = C.lust; ctx.fillText(txt, tx + 1, AXIS_H + 10.5);
  }
  // death lines
  ctx.strokeStyle = 'rgba(255,77,77,.65)'; ctx.setLineDash([3, 3]); ctx.lineWidth = 1;
  for (const { d } of ALL_DEATHS) { if (d.t < S.vs || d.t > tmax) continue; const x = Math.round(X(d.t)) + .5; ctx.beginPath(); ctx.moveTo(x, AXIS_H); ctx.lineTo(x, timelineH); ctx.stroke(); }
  ctx.setLineDash([]);
  // deaths + near-deaths per lane
  for (const e of entries) {
    if (e.type !== 'head' && e.type !== 'lane') continue;
    const cy = e.y + e.h / 2;
    for (const n of e.lane.near) { if (n.t < S.vs - 1e4 / ppm || n.t > tmax) continue; const x = X(n.t); drawNear(x, cy); hit(x - 8, x + 8, cy - 8, cy + 8, { k: 'near', n, lane: e.lane }); }
    for (const d of e.lane.deaths) { if (d.t < S.vs || d.t > tmax) continue; const x = X(d.t); drawDeath(x, cy); hit(x - 10, x + 10, cy - 10, cy + 10, { k: 'death', d, lane: e.lane }); }
  }
  drawAxis();
  // playhead
  if (inView(S.t)) {
    const x = Math.round(X(S.t)) + .5;
    ctx.strokeStyle = C.teal; ctx.lineWidth = 1.5; ctx.beginPath(); ctx.moveTo(x, AXIS_H - 2); ctx.lineTo(x, timelineH + 1000); ctx.stroke();
    const txt = fmt(S.t, true); ctx.font = '600 11px Inter, system-ui, sans-serif'; ctx.textAlign = 'center';
    const tw = ctx.measureText(txt).width + 12, tx = clamp(x - tw / 2, plotL + 1, cw - tw - 1);
    ctx.fillStyle = C.teal; ctx.beginPath(); ctx.roundRect(tx, 5, tw, 16, 3); ctx.fill();
    ctx.fillStyle = '#04201c'; ctx.fillText(txt, tx + tw / 2, 13.5);
  }
  ctx.restore();
  drawLabels();
  drawOverview();
  S.renderMs = S.renderMs ? S.renderMs * .9 + (performance.now() - T0) * .1 : performance.now() - T0;
  S.marks = marks;
}
function drawBarsAndPoints(row, y, h) {
  if (!row) return;
  if (row.bars.length) drawBars(row, y, h);
  drawPoints(row, y, h);
}

function drawPulls(e) {
  ctx.font = FONT; ctx.textAlign = 'left';
  const y = e.y + 3, h = e.h - 6;
  for (const p of D.pulls) {
    if (p.endMs < S.vs || p.startMs > S.vs + S.span) continue;
    const x0 = X(p.startMs), x1 = X(p.endMs), w = x1 - x0, boss = p.kind === 'boss';
    ctx.fillStyle = boss ? 'rgba(199,125,255,.30)' : '#28333b'; ctx.fillRect(x0, y, Math.max(1, w), h);
    ctx.fillStyle = boss ? C.boss : '#5a6b76'; ctx.fillRect(x0, y, Math.min(2, w), h);
    hit(x0, Math.max(x1, x0 + 2), y, y + h, { k: 'pull', p }); marks++;
    let avail = Math.min(x1, cw) - Math.max(x0, plotL) - 10;
    if (avail < 36) continue;
    let txt = p.name; if (ctx.measureText(txt).width > avail) { while (txt.length > 1 && ctx.measureText(txt + '…').width > avail) txt = txt.slice(0, -1); txt += '…'; }
    ctx.fillStyle = C.ink; ctx.fillText(txt, Math.max(x0, plotL) + 6, y + h / 2 + .5);
  }
}

function drawMana(e) {
  const m = e.lane.mana; if (!m || !m.length) return;
  const pad = 5000; let lo = 0, hi = m.length; while (lo < hi) { const k = (lo + hi) >> 1; if (m[k][0] < S.vs - pad) lo = k + 1; else hi = k; }
  ctx.strokeStyle = '#4f8fd0'; ctx.lineWidth = 1.2; ctx.beginPath();
  let first = true, n = 0;
  for (let i = Math.max(0, lo - 1); i < m.length && m[i][0] <= S.vs + S.span + pad; i++) {
    const x = X(m[i][0]), yy = e.y + e.h - 2 - (m[i][1] / 100) * (e.h - 4);
    if (first) { ctx.moveTo(x, yy); first = false; } else ctx.lineTo(x, yy); n++;
  }
  ctx.stroke(); marks += n;
  hit(plotL, plotL + plotW, e.y, e.y + e.h, { k: 'mana', m });
}

function drawAxis() {
  const step = niceStep(), tenths = step < 1000 || S.span < 10000;
  ctx.font = FONT; ctx.textAlign = 'left'; ctx.textBaseline = 'middle';
  ctx.strokeStyle = '#3a454c'; ctx.lineWidth = 1;
  // frame ticks
  const frame = 1000 / 60;
  if (frame * ppm >= 3) {
    ctx.strokeStyle = 'rgba(147,160,168,.35)'; ctx.beginPath();
    for (let f = Math.ceil(S.vs / frame); f * frame <= S.vs + S.span; f++) { const x = Math.round(X(f * frame)) + .5; ctx.moveTo(x, AXIS_H - 5); ctx.lineTo(x, AXIS_H - 1); }
    ctx.stroke();
  }
  ctx.strokeStyle = '#3a454c'; ctx.beginPath();
  for (let t = Math.ceil(S.vs / step) * step; t <= S.vs + S.span; t += step) {
    const x = Math.round(X(t)) + .5; ctx.moveTo(x, AXIS_H - 9); ctx.lineTo(x, AXIS_H - 1);
  }
  ctx.stroke(); ctx.fillStyle = C.muted;
  for (let t = Math.ceil(S.vs / step) * step; t <= S.vs + S.span; t += step) ctx.fillText(fmt(t, tenths), X(t) + 4, 13);
}

function drawLabels() {
  ctx.fillStyle = C.ground; ctx.fillRect(0, AXIS_H, LW, ch - AXIS_H);
  ctx.fillStyle = C.surf; ctx.fillRect(0, 0, LW, AXIS_H);
  ctx.strokeStyle = C.line; ctx.lineWidth = 1;
  ctx.beginPath(); ctx.moveTo(LW - .5, 0); ctx.lineTo(LW - .5, ch); ctx.moveTo(0, AXIS_H - .5); ctx.lineTo(LW, AXIS_H - .5); ctx.stroke();
  ctx.font = FONT; ctx.textBaseline = 'middle'; ctx.textAlign = 'left';
  const tenth = S.span < 10000;
  ctx.fillStyle = C.muted; ctx.fillText(fmt(Math.max(0, S.vs), tenth) + '–' + fmt(Math.min(DUR, S.vs + S.span), tenth), 10, 13);
  ctx.fillStyle = C.teal; ctx.font = '600 11px Inter, system-ui, sans-serif'; ctx.textAlign = 'right';
  ctx.fillText(S.span < 10000 ? (S.span / 1000).toFixed(1) + 's' : fmt(S.span), LW - 10, 13);
  ctx.textAlign = 'left';
  for (const e of entries) {
    const cy = e.y + e.h / 2;
    if (e.type === 'pulls') { ctx.font = '12px Inter, system-ui, sans-serif'; ctx.fillStyle = C.muted; ctx.fillText('Pulls', 10, cy); }
    else if (e.type === 'enemy') {
      ctx.font = '600 12px Inter, system-ui, sans-serif'; ctx.fillStyle = C.ink; ctx.fillText('Enemy abilities', 10, cy - 7);
      ctx.font = '10.5px Inter, system-ui, sans-serif'; ctx.fillStyle = C.muted; ctx.fillText('Key · boss all', 10, cy + 7);
    } else if (e.type === 'lane' || e.type === 'head') {
      const p = e.lane.player;
      ctx.fillStyle = e.lane.color; ctx.fillRect(10, cy - 7, 3, 14);
      ctx.font = '600 12px Inter, system-ui, sans-serif'; ctx.fillStyle = C.ink; ctx.fillText(p.name, 20, cy);
      const nw = ctx.measureText(p.name).width;
      ctx.font = '11.5px Inter, system-ui, sans-serif'; ctx.fillStyle = C.muted; ctx.fillText(p.role === 'dps' ? 'DPS' : p.role === 'tank' ? 'Tank' : 'Healer', 20 + nw + 6, cy);
    } else if (e.type === 'sub') {
      ctx.font = '11px Inter, system-ui, sans-serif'; ctx.fillStyle = C.muted; ctx.fillText(e.label, 20, cy);
    }
  }
  ctx.font = FONT;
}

// ---------- overview
function drawOverview() {
  octx.setTransform(dpr, 0, 0, dpr, 0, 0);
  octx.clearRect(0, 0, ow, oh);
  const sx = ow / DUR, by = 5, bh = oh - 10;
  for (const p of D.pulls) { octx.fillStyle = p.kind === 'boss' ? C.boss : '#3a4a54'; octx.fillRect(p.startMs * sx, by, Math.max(1, (p.endMs - p.startMs) * sx), bh); }
  octx.fillStyle = C.death;
  for (const { d } of ALL_DEATHS) octx.fillRect(Math.round(d.t * sx) - 1, 1, 2, oh - 2);
  const x0 = clamp(S.vs, 0, DUR) * sx, x1 = clamp(S.vs + S.span, 0, DUR) * sx;
  octx.fillStyle = 'rgba(45,212,191,.10)'; octx.fillRect(x0, 1, Math.max(3, x1 - x0), oh - 2);
  octx.strokeStyle = C.teal; octx.lineWidth = 1.5; octx.strokeRect(x0 + .5, 1.5, Math.max(3, x1 - x0) - 1, oh - 3);
  const px = Math.round(S.t * sx) + .5;
  octx.strokeStyle = C.ink; octx.lineWidth = 1.5; octx.beginPath(); octx.moveTo(px, 0); octx.lineTo(px, oh); octx.stroke();
}

// ---------- actions
function pin() { S.vs = S.t - 0.3 * S.span; clampView(); }
function recentre() {
  const f = { A: .1, B: .3, C: .5, D: .1 }[S.variant];
  S.vs = S.t - f * S.span; if (S.variant === 'B') S.followOn = true; clampView(); dirty = true;
}
function followStep(wasIn, prevT) {
  const v = S.variant;
  if (v === 'A' && wasIn && (S.t - S.vs) / S.span >= 0.95) S.vs = S.t - 0.05 * S.span;
  else if (v === 'C' && wasIn && (S.t - S.vs) / S.span > 0.8) S.vs = S.t - 0.8 * S.span;
  else if (v === 'B' && !S.followOn && wasIn) {
    const f0 = (prevT - S.vs) / S.span, f1 = (S.t - S.vs) / S.span;
    if (f0 < 0.3 && f1 >= 0.3) S.followOn = true;
  }
  clampView(); dirty = true;
}
function seek(t, key) {
  const prev = S.t, wasIn = inView(prev);
  S.t = clamp(t, 0, DUR);
  if (S.variant === 'B') S.followOn = true;
  if (!inView(S.t)) recentre();
  else if (key) followStep(wasIn, prev);
  dirty = true;
}
function zoomAt(factor, anchorT, frac) {
  const ns = clamp(S.span / factor, S.minWin, MAX_SPAN);
  S.vs = anchorT - frac * ns; S.span = ns; clampView(); dirty = true;
}
function zoomKey(factor) {
  if (inView(S.t)) zoomAt(factor, S.t, (S.t - S.vs) / S.span); else zoomAt(factor, S.vs + S.span / 2, .5);
}
function panBy(ms) { S.vs += ms; if (S.variant === 'B') S.followOn = false; clampView(); dirty = true; }
function showAll() { S.vs = MIN_VS; S.span = MAX_SPAN; clampView(); dirty = true; }
function setPlaying(p) { if (p && S.t >= DUR) S.t = 0; S.playing = p; renderPlayIcon(); }
function renderPlayIcon() {
  $('play').innerHTML = S.playing
    ? '<svg width="14" height="14" viewBox="0 0 14 14" fill="currentColor"><rect x="2.5" y="2" width="3" height="10"/><rect x="8.5" y="2" width="3" height="10"/></svg>'
    : '<svg width="14" height="14" viewBox="0 0 14 14" fill="currentColor"><path d="M3.5 1.8v10.4L12 7z"/></svg>';
}

// ---------- loop
let last = performance.now();
function frame(now) {
  const dt = Math.min(0.1, (now - last) / 1000); last = now;
  if (S.playing) {
    const prev = S.t, wasIn = inView(prev);
    S.t += dt * 1000 * S.speed;
    if (S.t >= DUR) { S.t = DUR; S.playing = false; renderPlayIcon(); }
    followStep(wasIn, prev); dirty = true;
  }
  if (dirty) { dirty = false; draw(); updateDom(); }
  requestAnimationFrame(frame);
}
let lastClock = '', jumpShown = false;
function updateDom() {
  const c = fmt(S.t, true); if (c !== lastClock) { lastClock = c; $('clock').textContent = c; $('vclock').textContent = c; }
  const show = !inView(S.t) || (S.variant === 'B' && !S.followOn);
  if (show !== jumpShown) { jumpShown = show; $('jump').style.display = show ? 'flex' : 'none'; }
  const ppsec = ppm * 1000;
  const follow = S.variant === 'B' ? 'follow ' + (S.followOn ? 'on' : 'off') : 'follow n/a';
  $('readout').textContent =
    'view  ' + fmt(S.vs, true) + '–' + fmt(S.vs + S.span, true) + '\n' +
    'span  ' + (S.span / 1000).toFixed(1) + ' s · ' + ppsec.toFixed(2) + ' px/s\n' +
    S.variant + ' (' + VARIANTS[S.variant] + ') · ' + follow + '\n' +
    'playhead in view: ' + (inView(S.t) ? 'yes' : 'no') + '\n' +
    'icons: ' + (S.span <= S.thr ? 'yes' : 'ticks') + ' · marks ' + S.marks + '\n' +
    'render ' + (S.renderMs || 0).toFixed(1) + ' ms';
  $('proto-label').textContent = S.variant + ' (' + VARIANTS[S.variant] + ') · ' + MODES[S.mode];
}

// ---------- input: timeline
let drag = null;
const mx = e => e.clientX - cv.getBoundingClientRect().left;
const tAt = x => S.vs + (x - plotL) / ppm;
cv.addEventListener('mousedown', e => {
  const x = mx(e); if (x < plotL) return;
  drag = { x0: e.clientX, vs0: S.vs, moved: false, x };
});
window.addEventListener('mousemove', e => {
  if (drag) {
    const dx = e.clientX - drag.x0;
    if (!drag.moved && Math.abs(dx) >= 4) { drag.moved = true; cv.classList.add('drag'); if (S.variant === 'B') S.followOn = false; hideTip(); }
    if (drag.moved) { S.vs = drag.vs0 - dx / ppm; clampView(); dirty = true; }
  }
  if (ovDrag) ovMove(e);
});
window.addEventListener('mouseup', e => {
  if (drag) { if (!drag.moved) seek(tAt(drag.x), false); drag = null; cv.classList.remove('drag'); }
  ovDrag = null;
});
cv.addEventListener('wheel', e => {
  e.preventDefault();
  const k = e.deltaMode === 1 ? 16 : 1;
  const dx = e.deltaX * k, dy = e.deltaY * k;
  const wantPan = S.wheel === 'pan' ? !e.ctrlKey : (e.shiftKey || Math.abs(dx) > Math.abs(dy));
  if (wantPan) panBy((dx || dy) / ppm);
  else {
    const f = Math.exp(-dy * (e.ctrlKey ? 0.01 : 0.0015));
    if (S.variant === 'B' && S.followOn) zoomAt(f, S.t, (S.t - S.vs) / S.span);
    else { const x = mx(e); zoomAt(f, tAt(x), (x - plotL) / plotW); }
  }
}, { passive: false });

// ---------- input: overview
let ovDrag = null;
const ovT = e => clamp((e.clientX - ov.getBoundingClientRect().left) / ow * DUR, 0, DUR);
ov.addEventListener('mousemove', e => {
  if (ovDrag) return;
  const x = e.clientX - ov.getBoundingClientRect().left, m = ovZone(x);
  ov.style.cursor = m === 'L' || m === 'R' ? 'ew-resize' : m === 'pan' ? 'grab' : 'pointer';
});
function ovZone(x) {
  const l = S.vs / DUR * ow, r = (S.vs + S.span) / DUR * ow, tol = Math.min(6, Math.max(1, (r - l) / 3));
  if (Math.abs(x - l) <= tol) return 'L';
  if (Math.abs(x - r) <= tol) return 'R';
  if (x > l && x < r) return 'pan';
  return 'seek';
}
ov.addEventListener('mousedown', e => {
  const t = ovT(e), z = ovZone(e.clientX - ov.getBoundingClientRect().left);
  ovDrag = { z, off: t - S.vs, end: S.vs + S.span };
  if (z === 'seek') seek(t, false);
});
function ovMove(e) {
  const t = ovT(e), z = ovDrag.z;
  if (z === 'seek') seek(t, false);
  else {
    if (S.variant === 'B') S.followOn = false;
    if (z === 'pan') S.vs = t - ovDrag.off;
    else if (z === 'L') { S.span = clamp(ovDrag.end - t, S.minWin, MAX_SPAN); S.vs = ovDrag.end - S.span; }
    else { S.span = clamp(t - S.vs, S.minWin, MAX_SPAN); }
    clampView(); dirty = true;
  }
}

// ---------- buttons and keys
$('play').onclick = () => setPlaying(!S.playing);
$('fb').onclick = () => seek(S.t - 1000 / 60, true);
$('ff').onclick = () => seek(S.t + 1000 / 60, true);
const SPEEDS = [.5, 1, 2, 4];
// brief muted note next to the View settings icon when a key changes something the screen doesn't otherwise show
let osdT = 0; function osd(txt) { const el = $('osd'); el.textContent = txt; el.style.opacity = 1; clearTimeout(osdT); osdT = setTimeout(() => el.style.opacity = 0, 1500); }
function setSpeed(v) { S.speed = v; $('spdx').textContent = v === 1 ? '' : v + '×'; syncUI(); }
$('jump').onclick = recentre;

function setVariant(v) { S.variant = v; if (v === 'B') S.followOn = true; save(); }
function setMode(m) { S.mode = m; save(); }
function setThr(v) { S.thr = v; save(); }
function setWheel(v) { S.wheel = v; save(); }
function save() {
  try { localStorage.setItem('tz-settings', JSON.stringify({ variant: S.variant, mode: S.mode, thr: S.thr, wheel: S.wheel })); } catch (e) {}
  syncUI(); dirty = true;
}
function syncUI() {
  $('selMode').value = S.mode; $('selThr').value = S.thr / 1000; $('sFollow').value = S.variant; $('sMode').value = S.mode;
  $('sWheel').value = S.wheel; $('sThr').value = S.thr / 1000;
  document.querySelectorAll('#menu .seg b[data-s]').forEach(el => el.classList.toggle('on', +el.dataset.s === S.speed));
  document.querySelectorAll('#menu .it[data-k]').forEach(el => el.classList.toggle('on', (el.dataset.k === 'v' ? S.variant : S.mode) === el.dataset.v));
}
function cycleVariant(d) { const k = Object.keys(VARIANTS); setVariant(k[(k.indexOf(S.variant) + d + k.length) % k.length]); }
$('proto-prev').onclick = () => cycleVariant(-1);
$('proto-next').onclick = () => cycleVariant(1);
window.addEventListener('hashchange', () => {
  const p = new URLSearchParams(location.hash.slice(1));
  if (p.get('variant') && VARIANTS[p.get('variant')[0].toUpperCase()] && p.get('variant')[0].toUpperCase() !== S.variant) setVariant(p.get('variant')[0].toUpperCase());
  if (MODES[p.get('mode')] && p.get('mode') !== S.mode) setMode(p.get('mode'));
});
window.addEventListener('keydown', e => {
  const k = e.key;
  if (k === 'Escape') { if (menuOpen) closeMenu(); else if (document.body.classList.contains('set')) closeSettings(); return; }
  if (document.body.classList.contains('set') || e.target.tagName === 'SELECT') return;
  if (e.ctrlKey || e.metaKey) return;
  if (e.altKey && (k === 'ArrowLeft' || k === 'ArrowRight')) { e.preventDefault(); cycleVariant(k === 'ArrowLeft' ? -1 : 1); return; }
  if (e.altKey) return;
  if (k === ' ') { e.preventDefault(); setPlaying(!S.playing); }
  else if (k === ',') seek(S.t - 1000 / 60, true);
  else if (k === '.') seek(S.t + 1000 / 60, true);
  else if (k === 'ArrowLeft') { e.preventDefault(); seek(S.t - 5000, true); }
  else if (k === 'ArrowRight') { e.preventDefault(); seek(S.t + 5000, true); }
  else if (k === '+' || k === '=') zoomKey(1.5);
  else if (k === '-' || k === '_') zoomKey(1 / 1.5);
  else if (k === '0') showAll();
  else if ((k === 'f' || k === 'F') && e.shiftKey) { cycleVariant(1); osd('Follow: ' + VARIANTS[S.variant]); }
  else if (k === 'f' || k === 'F') recentre();
  else if (k === 'm' || k === 'M') { const m = Object.keys(MODES); setMode(m[(m.indexOf(S.mode) + 1) % 3]); osd('Zoomed out: ' + MODES[S.mode]); }
  else if (k === '[' || k === ']') { const a = SPEEDS, i = a.indexOf(S.speed); setSpeed(a[Math.max(0, Math.min(a.length - 1, i + (k === ']' ? 1 : -1)))]); }
  else if (k === 'Backspace') setSpeed(1);
});

// dev panel
$('selMode').value = S.mode; $('selMin').value = S.minWin / 1000; $('selThr').value = S.thr / 1000;
$('selMode').onchange = e => { setMode(e.target.value); e.target.blur(); };
$('sFollow').onchange = e => setVariant(e.target.value);
$('sMode').onchange = e => setMode(e.target.value);
$('sWheel').onchange = e => setWheel(e.target.value);
$('sThr').onchange = e => setThr(+e.target.value * 1000);
$('selMin').onchange = e => { S.minWin = +e.target.value * 1000; clampView(); dirty = true; e.target.blur(); };
$('selThr').onchange = e => { setThr(+e.target.value * 1000); e.target.blur(); };
$('selThr').insertAdjacentHTML('beforeend', '<option value="300">300 s</option>');
$('selThr').value = S.thr / 1000;
$('devhd').onclick = () => { const d = $('dev'); d.classList.toggle('c'); $('devx').textContent = d.classList.contains('c') ? '+' : '–'; };

// ---------- tooltips
const tip = $('tip');
function hideTip() { tip.style.display = 'none'; }
function showTip(x, y, title, lines, leftOf) {
  tip.innerHTML = '';
  const b = document.createElement('b'); b.textContent = title; tip.appendChild(b);
  for (const l of lines) { const s = document.createElement('span'); s.textContent = l; tip.appendChild(s); }
  tip.style.display = 'block';
  const r = tip.getBoundingClientRect();
  tip.style.left = (leftOf != null ? leftOf - r.width - 8 : Math.min(x + 14, window.innerWidth - r.width - 8)) + 'px';
  tip.style.top = (y + 18 + r.height > window.innerHeight ? y - r.height - 10 : y + 18) + 'px';
}
function describe(h, x) {
  switch (h.k) {
    case 'pts': {
      const pts = h.row.pts;
      if (h.j - h.i === 1) { const it = pts[h.i]; return [nameOf(it.id), [fmt(it.t, true), it.x].filter(Boolean).join(' · ')]; }
      const cnt = {}; for (let i = h.i; i < h.j; i++) { const n = nameOf(pts[i].id); cnt[n] = (cnt[n] || 0) + 1; }
      const top = Object.entries(cnt).sort((a, b) => b[1] - a[1]);
      return [(h.j - h.i) + ' casts · ' + fmt(pts[h.i].t) + '–' + fmt(pts[h.j - 1].t),
        ...top.slice(0, 5).map(([n, c]) => n + ' ×' + c), ...(top.length > 5 ? ['+' + (top.length - 5) + ' more'] : [])];
    }
    case 'bar': return [nameOf(h.b.id), [fmt(h.b.t, true), (h.b.dur / 1000).toFixed(1) + ' s', h.b.x].filter(Boolean).join(' · ')];
    case 'pull': return [h.p.name, fmt(h.p.startMs) + '–' + fmt(h.p.endMs) + ' · ' + fmt(h.p.endMs - h.p.startMs) + (h.p.kind === 'boss' ? ' · boss' : '')];
    case 'death': return [h.lane.player.name + ' died', fmt(h.d.t, true) + ' · ' + nameOf(h.d.abilityId) + (h.d.sourceName ? ' (' + h.d.sourceName + ')' : '')];
    case 'near': return [h.lane.player.name + ' near-death', fmt(h.n.t, true) + ' · ' + h.n.minHpPct.toFixed(1) + '% HP'];
    case 'spike': return ['Spike', fmt(h.sp.startMs) + '–' + fmt(h.sp.endMs) + ' · peak ' + Math.round(h.sp.peakPctSum) + '%', (h.sp.topAbilityIds || []).slice(0, 3).map(nameOf).join(', ')].filter(Boolean);
    case 'lust': return ['Bloodlust', fmt(h.l.t) + '–' + fmt(h.l.t + h.l.dur) + ' · 40 s'];
    case 'mana': { const t = tAt(x); let lo = 0, hi = h.m.length - 1; while (lo < hi) { const k = (lo + hi) >> 1; if (h.m[k][0] < t) lo = k + 1; else hi = k; } return ['Mana ' + Math.round(h.m[lo][1]) + '%', fmt(h.m[lo][0], true)]; }
  }
}
cv.addEventListener('mousemove', e => {
  if (drag && drag.moved) return;
  const r = cv.getBoundingClientRect(), x = e.clientX - r.left, y = e.clientY - r.top;
  if (x < plotL || y < AXIS_H) { hideTip(); return; }
  for (let i = hits.length - 1; i >= 0; i--) {
    const h = hits[i];
    if (x >= h.x0 && x <= h.x1 && y >= h.y0 && y <= h.y1) { const d = describe(h, x); showTip(e.clientX, e.clientY, d[0], d.slice(1).filter(Boolean)); return; }
  }
  hideTip();
});
cv.addEventListener('mouseleave', hideTip);
document.addEventListener('mouseover', e => {
  const el = e.target.closest && e.target.closest('[data-tip]');
  if (el && el.closest('#menu')) { const r = el.getBoundingClientRect(), m = $('menu').getBoundingClientRect(); showTip(m.left, r.top - 14, el.dataset.tip, [], m.left); }
  else if (el) { const r = el.getBoundingClientRect(); showTip(r.left, r.top - 14, el.dataset.tip, []); }
  else if (e.target !== cv) hideTip();
});

// ---------- quick menu
const menu = $('menu'); let menuOpen = false;
const TIPS = { v: { A: 'The view jumps a window when the playhead reaches the edge', B: 'The playhead stays put and the timeline scrolls under it', C: 'The view scrolls once the playhead passes the right edge', D: 'The view never moves on its own' },
  m: { merge: 'Marks that overlap fuse into one bar with a count', bin: 'Marks are counted into thin columns', thin: 'The most important marks stay, the rest are hidden' } };
(function buildMenu() {
  let h = '<div class="row"><span class="lb">Speed <kbd>[ ]</kbd></span><span class="seg">' + [.5, 1, 2, 4].map(v => `<b data-s="${v}">${v}×</b>`).join('') + '</span></div>'
    + '<div class="row"><span class="lb">Zoom <kbd>− +</kbd></span><span class="seg"><b data-z="out" data-tip="Zoom out (−)">−</b><b class="val" id="mspan" data-tip="Window shown"></b><b data-z="in" data-tip="Zoom in (+)">+</b></span></div>'
    + '<div class="it q" id="mall" data-tip="Show the whole Run (0)">Whole Run<kbd class="r">0</kbd></div><hr>';
  h += '<div class="hd">Follow<kbd class="r">⇧F</kbd></div>';
  for (const k in VARIANTS) h += `<div class="it" data-k="v" data-v="${k}" data-tip="${TIPS.v[k]}">${VARIANTS[k]}</div>`;
  h += '<hr><div class="hd">Zoomed out<kbd class="r">M</kbd></div>';
  for (const k in MODES) h += `<div class="it" data-k="m" data-v="${k}" data-tip="${TIPS.m[k]}">${MODES[k]}</div>`;
  h += '<hr><div class="it q" id="mset">Timeline settings…</div>';
  menu.innerHTML = h;
  menu.addEventListener('click', e => {
    const sb = e.target.closest('.seg b');
    if (sb) { if (sb.dataset.s) setSpeed(+sb.dataset.s); else if (sb.dataset.z) zoomKey(sb.dataset.z === 'in' ? 1.5 : 1 / 1.5); return; }
    const el = e.target.closest('.it'); if (!el) return;
    if (el.id === 'mall') { showAll(); return; }
    if (el.id === 'mset') { closeMenu(); openSettings(); return; }
    if (el.dataset.k === 'v') setVariant(el.dataset.v); else setMode(el.dataset.v);
  });
})();
function openMenu() {
  const b = MENU_BAR ? $('mbar') : $('mhead'), r = b.getBoundingClientRect();
  menu.style.display = 'block'; menuOpen = true; hideTip();
  menu.style.left = Math.max(8, r.right - 220) + 'px';
  if (MENU_BAR) { // above the button if it fits, else below it, over the timeline
    menu.style.bottom = ''; const h = menu.offsetHeight;
    menu.style.top = (r.top - h - 6 >= 4 ? r.top - h - 6 : r.bottom + 6) + 'px'; }
  else { menu.style.bottom = ''; menu.style.top = (r.bottom + 4) + 'px'; }
}
window.addEventListener('resize', () => { if (menuOpen) openMenu(); });
function closeMenu() { menu.style.display = 'none'; menuOpen = false; hideTip(); }
for (const id of ['mhead', 'mbar']) $(id).addEventListener('click', e => { e.stopPropagation(); menuOpen ? closeMenu() : openMenu(); });
document.addEventListener('mousedown', e => { if (menuOpen && !menu.contains(e.target) && !e.target.closest('#mhead,#mbar')) closeMenu(); });
$('mhead').style.display = MENU_BAR ? 'none' : 'flex';
$('mbar').style.display = MENU_BAR ? 'flex' : 'none';

// ---------- settings page
const CATS = [['Warcraft Logs', 'sec-wcl'], ['Tools', 'sec-tools'], ['Game data', 'sec-game'], ['Timeline', 'sec-timeline'], ['Hidden spells', 'sec-hidden'], ['Storage', 'sec-storage']];
CATS.forEach(([n, id]) => { const d = document.createElement('div'); d.textContent = n; d.dataset.id = id; d.onclick = () => goSec(id); $('snav').appendChild(d); });
function goSec(id) {
  document.querySelectorAll('#snav div').forEach(d => d.classList.toggle('on', d.dataset.id === id));
  const m = $('smain'); m.scrollTop = $(id).offsetTop - 12;
}
function openSettings() { document.body.classList.add('set'); goSec('sec-timeline'); }
function closeSettings() { document.body.classList.remove('set'); dirty = true; }
$('sback').onclick = closeSettings;

// ---------- init
$('title').textContent = D.run.title;
const nd = LANES.reduce((s, l) => s + l.deaths.length, 0);
$('meta').textContent = D.run.region + ' · Dec 5 · Clear ' + fmt(DUR) + ' incl. ' + nd + ' deaths';
$('dur').textContent = '/ ' + fmt(DUR);
setSpeed(S.speed);
if (hp.get('play')) S.playing = true;
renderPlayIcon(); clampView(); resize();
if (hp.get('screen') === 'settings') openSettings();
if (hp.get('menuOpen')) setTimeout(openMenu, 1200);
syncUI();
window.__tz = { S, draw, seek };
requestAnimationFrame(frame);
// keep the menu's window readout live while it is open
setInterval(() => { if (menuOpen) $('mspan').textContent = S.span >= 60000 ? fmt(S.span) : (S.span / 1000).toFixed(S.span < 10000 ? 1 : 0) + ' s'; }, 100);

})();
