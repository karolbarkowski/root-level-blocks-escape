// Writes 120 enclosed layouts with 120 different outlines to layouts-unique/:
//   node make-unique-layouts.mjs [outDir] [--preview file.html] [--list true]
// File names are <floor width>x<floor height>_<shape>_<type count>types.json, as in make-layouts.mjs,
// which also places the gates. Unlike the stock layouts, no two files share a floor outline (turning
// or mirroring one doesn't count as different, and none repeats a stock outline), and walls only
// draw the outline: the floor has no holes, and no wall cell has floor on two opposite sides, so
// there are no pillars and no one-cell wall spurs. Every floor cell also lies in a 2x2 patch of
// floor, so there are no one-cell corridors or alcoves.
import fs from 'node:fs';
import path from 'node:path';
import { build } from './make-layouts.mjs';

const TYPE_COUNTS = [4, 5, 6, 7];
const TARGET = 120;
// Floor bounding boxes, within the stock range of 5x5 to 8x10.
const SIZES = ['5x6', '5x7', '5x8', '6x6', '6x7', '6x8', '6x9', '7x7', '7x8', '7x9', '7x10', '8x8', '8x9', '8x10'];
// Most outlines of one shape; keeps any single shape from dominating the set.
const PER_SHAPE = 5;
// Fixes for layouts that the generator's default options can't fill, found by running it on each
// one: skip the outline ('6x8_snake'), or give it another type count, type rotation or gate count
// ({ '6x8_snake': { types: 5, variant: 2, extraGates: 1 } }). None are needed at the moment.
const SKIP = new Set([]);
const OVERRIDES = {};

const full = (w, h) => Array.from({ length: h }, () => Array(w).fill(true));
// Cuts a cw x ch rectangle out of a corner: 'tl', 'tr', 'bl' or 'br'.
function corner(m, which, cw, ch) {
  const h = m.length, w = m[0].length;
  for (let j = 0; j < ch; j++) for (let i = 0; i < cw; i++)
    m[which[0] === 't' ? j : h - 1 - j][which[1] === 'l' ? i : w - 1 - i] = false;
  return m;
}
// Cuts a stepped triangle with legs of k cells out of a corner.
function tri(m, which, k) {
  const h = m.length, w = m[0].length;
  for (let j = 0; j < k; j++) for (let i = 0; i + j < k; i++)
    m[which[0] === 't' ? j : h - 1 - j][which[1] === 'l' ? i : w - 1 - i] = false;
  return m;
}
// Cuts x0..x1, y0..y1 (inclusive).
function cut(m, x0, y0, x1, y1) {
  for (let y = y0; y <= y1; y++) for (let x = x0; x <= x1; x++) m[y][x] = false;
  return m;
}
// Insets rows y0..y1 by n cells: side 'l', 'r' or 'lr'.
function inset(m, y0, y1, n, side = 'lr') {
  const w = m[0].length;
  for (let y = y0; y <= y1; y++) for (let i = 0; i < n; i++) {
    if (side.includes('l')) m[y][i] = false;
    if (side.includes('r')) m[y][w - 1 - i] = false;
  }
  return m;
}
const third = n => Math.max(2, Math.floor(n / 3));
const wide = w => (w >= 7 ? 2 : 1);

// Each shape returns a floor mask for a w x h bounding box, or null where it doesn't work.
// Masks that break the outline rules above are dropped later, so shapes need not check them.
const SHAPES = {
  rect: (w, h) => full(w, h),
  chip: (w, h) => corner(full(w, h), 'tr', 2, 2),
  slant: (w, h) => corner(corner(full(w, h), 'tl', 2, 2), 'br', 2, 2),
  lshape: (w, h) => corner(full(w, h), 'tr', Math.floor(w / 2), third(h)),
  boot: (w, h) => corner(full(w, h), 'tr', w - 3, h - 3),
  sshape: (w, h) => corner(corner(full(w, h), 'tr', Math.floor(w / 2), third(h)), 'bl', Math.floor(w / 2), third(h)),
  offset: (w, h) => inset(inset(full(w, h), 0, Math.floor(h / 2) - 1, wide(w), 'r'), Math.floor(h / 2), h - 1, wide(w), 'l'),
  tshape: (w, h) => inset(full(w, h), h >= 8 ? 3 : 2, h - 1, wide(w)),
  bottle: (w, h) => inset(full(w, h), 0, third(h) - 1, w === 5 ? 1 : 2),
  shoulders: (w, h) => inset(full(w, h), 0, third(h) - 1, 1),
  dagger: (w, h) => h < 7 ? null : inset(inset(full(w, h), 0, 1, wide(w)), h >= 8 ? 5 : 4, h - 1, wide(w)),
  plus: (w, h) => { const m = full(w, h); for (const c of ['tl', 'tr', 'bl', 'br']) corner(m, c, wide(w), h >= 8 ? 3 : 2); return m; },
  cap: (w, h) => { const m = full(w, h); for (const c of ['tl', 'tr', 'bl', 'br']) corner(m, c, 2, 1); return m; },
  pinwheel: (w, h) => corner(corner(corner(corner(full(w, h), 'tl', 2, 1), 'tr', 1, 2), 'br', 2, 1), 'bl', 1, 2),
  ushape: (w, h) => w < 6 ? null : cut(full(w, h), 2, 0, w - 3, third(h) - 1),
  hshape: (w, h) => {
    if (w < 6 || h < 7) return null;
    const d = h >= 10 ? 3 : 2;
    return cut(cut(full(w, h), 2, 0, w - 3, d - 1), 2, h - d, w - 3, h - 1);
  },
  cshape: (w, h) => cut(full(w, h), w - (w >= 7 ? 3 : 2), 2, w - 1, h - 3),
  bite: (w, h) => h < 7 ? null : cut(full(w, h), w - 2, 2, w - 1, 3),
  snake: (w, h) => h < 8 || w < 6 ? null : cut(cut(full(w, h), 0, 2, wide(w), 3), w - 1 - wide(w), h - 4, w - 1, h - 3),
  wedge: (w, h) => tri(full(w, h), 'tr', Math.floor(w / 2)),
  kite: (w, h) => tri(tri(full(w, h), 'tr', Math.floor(w / 2)), 'bl', Math.floor(w / 2)),
  octagon: (w, h) => { const m = full(w, h); for (const c of ['tl', 'tr', 'bl', 'br']) tri(m, c, 2); return m; },
  diamond: (w, h) => { const m = full(w, h); for (const c of ['tl', 'tr', 'bl', 'br']) tri(m, c, 3); return m; },
  house: (w, h) => tri(tri(full(w, h), 'tl', w >= 8 ? 3 : 2), 'tr', w >= 8 ? 3 : 2),
  hexagon: (w, h) => h < 8 || w < 6 ? null : inset(inset(inset(inset(full(w, h), 0, 1, 2), 2, 3, 1), h - 2, h - 1, 2), h - 4, h - 3, 1),
  shield: (w, h) => h < 7 || w < 6 ? null : inset(inset(full(w, h), h - 2, h - 1, 2), h - 4, h - 3, 1),
  taper: (w, h) => w >= 7 ? inset(inset(full(w, h), 0, 1, 2), 2, 3, 1) : inset(full(w, h), 0, third(h) - 1, 1, 'r'),
  stairs: (w, h) => inset(inset(full(w, h), 0, 1, 2 * wide(w), 'r'), 2, 3, wide(w), 'r'),
  zigzag: (w, h) => h < 8 ? null :
    inset(inset(inset(inset(full(w, h), 0, 1, 2 * wide(w), 'r'), 2, 3, wide(w), 'r'), h - 2, h - 1, 2 * wide(w), 'l'), h - 4, h - 3, wide(w), 'l'),
  hourglass: (w, h) => {
    // A two-cell waist (6 wide) is too tight for the generator's default forced opening.
    if (w < 7 || h < 7) return null;
    const waist = h % 2 ? 3 : 2, top = (h - waist) / 2;
    return inset(inset(inset(full(w, h), top, top + waist - 1, 2), top - 1, top - 1, 1), top + waist, top + waist, 1);
  },
  ibeam: (w, h) => h < 7 ? null : inset(full(w, h), 2, h - 3, w >= 8 ? 2 : 1),
};

const DIRS = [[1, 0], [-1, 0], [0, 1], [0, -1]];
const at = (m, x, y) => y >= 0 && y < m.length && x >= 0 && x < m[0].length && m[y][x];
function valid(m) {
  const h = m.length, w = m[0].length;
  const cells = [];
  for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) if (m[y][x]) cells.push([x, y]);
  // The floor must touch all four sides of its bounding box, or the size in the name would be wrong.
  if (!m[0].some(Boolean) || !m[h - 1].some(Boolean) || !m.some(r => r[0]) || !m.some(r => r[w - 1])) return false;
  for (const [x, y] of cells)
    if (![[0, 0], [-1, 0], [0, -1], [-1, -1]].some(([dx, dy]) =>
      at(m, x + dx, y + dy) && at(m, x + dx + 1, y + dy) && at(m, x + dx, y + dy + 1) && at(m, x + dx + 1, y + dy + 1))) return false;
  for (let y = 0; y < h; y++) for (let x = 0; x < w; x++)
    if (!m[y][x] && ((at(m, x - 1, y) && at(m, x + 1, y)) || (at(m, x, y - 1) && at(m, x, y + 1)))) return false;
  const flood = (start, pass) => {
    const seen = new Set([start.join()]), queue = [start];
    while (queue.length) {
      const [x, y] = queue.pop();
      for (const [dx, dy] of DIRS) {
        const n = [x + dx, y + dy];
        if (!pass(...n) || seen.has(n.join())) continue;
        seen.add(n.join()); queue.push(n);
      }
    }
    return seen.size;
  };
  if (flood(cells[0], (x, y) => at(m, x, y)) !== cells.length) return false;
  // No holes: everything that isn't floor is connected to the space around the bounding box.
  const outside = (x, y) => x >= -1 && y >= -1 && x <= w && y <= h && !at(m, x, y);
  return flood([-1, -1], outside) === (w + 2) * (h + 2) - cells.length;
}
// The same text for an outline however it is turned or mirrored.
function canonical(m) {
  const variants = [];
  let cur = m;
  for (let i = 0; i < 4; i++) {
    variants.push(cur.map(r => r.map(c => (c ? '#' : '.')).join('')).join('/'));
    variants.push(cur.map(r => [...r].reverse().map(c => (c ? '#' : '.')).join('')).join('/'));
    cur = cur[0].map((_, x) => cur.map(r => r[x]).reverse());
  }
  return variants.sort()[0];
}
// Floor mask of a written layout, cropped to its bounding box (for the stock layouts' outlines).
function maskOf(layout) {
  const barrier = new Set(layout.walls.map(c => `${c.x},${c.y}`));
  for (const g of layout.gates) for (let n = g.start; n < g.start + g.length; n++)
    barrier.add(g.side === 'top' || g.side === 'bottom' ? `${n},${g.line}` : `${g.line},${n}`);
  const exterior = new Set(), queue = [];
  const visit = (x, y) => {
    const k = `${x},${y}`;
    if (x < 0 || y < 0 || x >= layout.width || y >= layout.height || barrier.has(k) || exterior.has(k)) return;
    exterior.add(k); queue.push([x, y]);
  };
  for (let x = 0; x < layout.width; x++) { visit(x, 0); visit(x, layout.height - 1); }
  for (let y = 0; y < layout.height; y++) { visit(0, y); visit(layout.width - 1, y); }
  while (queue.length) { const [x, y] = queue.pop(); for (const [dx, dy] of DIRS) visit(x + dx, y + dy); }
  const rows = [];
  for (let y = 0; y < layout.height; y++) {
    const row = [];
    for (let x = 0; x < layout.width; x++) row.push(!barrier.has(`${x},${y}`) && !exterior.has(`${x},${y}`));
    rows.push(row);
  }
  const ys = rows.map((r, y) => (r.some(Boolean) ? y : -1)).filter(y => y >= 0);
  const xs = rows[0].map((_, x) => (rows.some(r => r[x]) ? x : -1)).filter(x => x >= 0);
  return rows.slice(ys[0], ys.at(-1) + 1).map(r => r.slice(xs[0], xs.at(-1) + 1));
}

const here = path.dirname(new URL(import.meta.url).pathname.replace(/^\/(\w:)/, '$1'));
const argv = process.argv.slice(2);
const option = name => (argv.includes(name) ? argv.splice(argv.indexOf(name), 2)[1] : null);
const preview = option('--preview'), list = option('--list');
const outDir = path.resolve(argv[0] ?? path.join(here, 'layouts-unique'));

// Outlines already used by the stock layouts.
const taken = new Set();
const stock = path.join(here, 'layouts');
if (fs.existsSync(stock))
  for (const f of fs.readdirSync(stock).filter(f => f.endsWith('.json')))
    taken.add(canonical(maskOf(JSON.parse(fs.readFileSync(path.join(stock, f), 'utf8')))));

// Every valid, new outline of every shape, smallest first.
const byShape = {};
for (const [shape, make] of Object.entries(SHAPES)) {
  byShape[shape] = [];
  for (const size of SIZES) {
    const [w, h] = size.split('x').map(Number);
    const mask = make(w, h);
    if (!mask || !valid(mask)) continue;
    const key = canonical(mask);
    if (taken.has(key) || SKIP.has(`${size}_${shape}`)) continue;
    taken.add(key);
    byShape[shape].push({ shape, size, w, h, mask, floor: mask.flat().filter(Boolean).length });
  }
}
// Pick one outline at a time: from the size with the fewest picks so far, the shape with the fewest
// picks so far (at most PER_SHAPE). That spreads the set evenly over sizes and over shapes.
const picked = [];
const shapes = Object.keys(byShape);
const count = (key, value) => picked.filter(c => c[key] === value).length;
while (picked.length < TARGET) {
  const open = shapes.filter(s => count('shape', s) < PER_SHAPE)
    .flatMap(s => byShape[s].filter(c => !picked.includes(c)));
  if (!open.length) throw new Error(`Only ${picked.length} outlines; add shapes or sizes.`);
  const size = SIZES.filter(z => open.some(c => c.size === z)).sort((a, b) => count('size', a) - count('size', b))[0];
  picked.push(open.filter(c => c.size === size).sort((a, b) => count('shape', a.shape) - count('shape', b.shape))[0]);
}
// Type counts rotate within a shape and from shape to shape, so each count meets every size.
for (const shape of shapes)
  picked.filter(c => c.shape === shape).forEach((c, k) => { c.types = TYPE_COUNTS[(shapes.indexOf(shape) + k) % TYPE_COUNTS.length]; });
picked.sort((a, b) => a.w - b.w || a.h - b.h || a.shape.localeCompare(b.shape));

fs.mkdirSync(outDir, { recursive: true });
for (const f of fs.readdirSync(outDir).filter(f => /^\d+x\d+_\w+_\dtypes\.json$/.test(f))) fs.rmSync(path.join(outDir, f));
const written = [];
picked.forEach((c, index) => {
  const o = OVERRIDES[`${c.size}_${c.shape}`] ?? {};
  const types = o.types ?? c.types;
  const name = `${c.size}_${c.shape}_${types}types`;
  const layout = build(c.shape, c.w, c.h, types, o.variant ?? index, o.extraGates ?? 0, { mask: c.mask, clearRay: true });
  fs.writeFileSync(path.join(outDir, `${name}.json`), JSON.stringify(layout, null, 2) + '\n');
  written.push({ name, layout, ...c, types });
});
const perType = TYPE_COUNTS.map(t => `${written.filter(l => l.types === t).length} with ${t} types`).join(', ');
console.log(`Wrote ${written.length} layouts to ${outDir}: ${shapes.filter(s => byShape[s].length).length} shapes, ${perType}`);
if (list) for (const l of written) console.log(`${l.name} floor ${l.floor} gates ${l.layout.gates.length}`);

if (preview) {
  const colors = { cow: '#3373E6', pig: '#E86AA6', cat: '#F2A33A', sheep: '#9AA5B1', chicken: '#E8D34A', horse: '#8A5A3C', dog: '#4FB06D' };
  try {
    const shared = JSON.parse(fs.readFileSync(path.join(here, '../Shared/BlockTypes/block-types.json'), 'utf8'));
    for (const t of shared.types) colors[t.id] = t.color;
  } catch { /* fall back to the colours above */ }
  const cell = 14;
  const cards = written.map(({ name, layout }) => {
    const gate = new Map();
    for (const g of layout.gates) for (let n = g.start; n < g.start + g.length; n++)
      gate.set(g.side === 'top' || g.side === 'bottom' ? `${n},${g.line}` : `${g.line},${n}`, g.type);
    const wall = new Set(layout.walls.map(c => `${c.x},${c.y}`));
    const floor = maskOf(layout);
    let rects = '';
    for (let y = 0; y < layout.height; y++) for (let x = 0; x < layout.width; x++) {
      const k = `${x},${y}`;
      const fill = gate.has(k) ? colors[gate.get(k)] : wall.has(k) ? '#5b6472' : floor[y - 1]?.[x - 1] ? '#e9edf2' : null;
      if (fill) rects += `<rect x="${x * cell}" y="${y * cell}" width="${cell - 1}" height="${cell - 1}" rx="2" fill="${fill}"/>`;
    }
    return `<figure><svg width="${layout.width * cell}" height="${layout.height * cell}">${rects}</svg><figcaption>${name}</figcaption></figure>`;
  });
  fs.writeFileSync(path.resolve(preview), `<!doctype html><meta charset="utf-8"><title>Unique layouts</title>
<style>body{font:12px system-ui;background:#1d2129;color:#dfe5ee;display:flex;flex-wrap:wrap;gap:14px;padding:16px;margin:0}
figure{margin:0;display:flex;flex-direction:column;align-items:center;gap:6px;width:160px;height:200px;justify-content:flex-end}</style>
${cards.join('\n')}\n`);
  console.log(`Preview: ${path.resolve(preview)}`);
}
