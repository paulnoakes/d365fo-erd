import type { Catalog, Diagram, FieldMode, HostMessage, Position, ViewerOptions } from './contract';
import { hosted, loadSample, onMessage, send } from './bridge';
import {
  FOOTER_H, HEADER_H, ROW_H, bounds, endMark, isKey, measureBox, relatedFields, round, routeEdge, visibleFields,
  type TableBox
} from './geometry';
import { autoLayout, placeNew } from './layout';
import { el, fit, text } from './svg';
import { toPng, toSvg } from './exporter';

// ---------- state ----------

let diagram: Diagram | null = null;
let catalog: Catalog = { tables: [], models: [] };
let fieldMode: FieldMode = 'keys';
const boxes = new Map<string, TableBox>();           // by table name
const positions = new Map<string, Position>();       // remembered between loads, by table name
const selected = new Set<string>();
const view = { x: 40, y: 40, k: 1 };
let firstLoad = true;

const $ = <T extends HTMLElement>(id: string) => document.getElementById(id) as T;
const svg = $('svg') as unknown as SVGSVGElement;
const viewport = svg.querySelector('#viewport') as SVGGElement;
const edgeLayer = svg.querySelector('#edges') as SVGGElement;
const tableLayer = svg.querySelector('#tables') as SVGGElement;

// ---------- messages from the host ----------

function handle(message: HostMessage): void {
  switch (message.type) {
    case 'load':
      if ($('progress').hidden) setStatus(''); // index progress stays until the host clears it
      void load(message.diagram);
      break;
    case 'catalog':
      catalog = message.catalog;
      fillModels();
      break;
    case 'theme':
      applyTheme(message.dark, message.colors);
      break;
    case 'status':
      setStatus(message.text, message.progress);
      break;
    case 'error':
      toast(message.text, true);
      setStatus('');
      break;
  }
}

async function load(next: Diagram): Promise<void> {
  diagram = next;
  fieldMode = next.options.fieldMode;
  setOptionsUi(next.options);
  document.title = next.name;

  const names = new Set(next.tables.map(t => t.name));
  for (const name of [...positions.keys()]) if (!names.has(name)) positions.delete(name);
  for (const name of [...selected]) if (!names.has(name)) selected.delete(name);
  for (const t of next.tables) {
    if (!positions.has(t.name) && t.position) positions.set(t.name, t.position);
  }

  buildBoxes();
  const missing = next.tables.filter(t => !positions.has(t.name));
  if (missing.length > 0) {
    const list = [...boxes.values()];
    const placed = positions.size === 0 ? await autoLayout(list, next.relations) : await placeNew(list, next.relations, positions);
    for (const [name, p] of placed) positions.set(name, round(p));
    postPositions();
  }

  render();
  if (firstLoad || missing.length === next.tables.length || !allVisible(missing.map(t => t.name))) {
    fitView();
    firstLoad = next.tables.length === 0;
  }
  updateTableList();
}

function buildBoxes(): void {
  boxes.clear();
  if (!diagram) return;
  const related = relatedFields(diagram.relations);
  for (const t of diagram.tables) {
    const fields = visibleFields(t, related, fieldMode);
    const size = measureBox(t, fields);
    const p = positions.get(t.name) ?? { x: 0, y: 0 };
    boxes.set(t.name, { table: t, fields, ...size, x: p.x, y: p.y });
  }
}

// ---------- rendering ----------

function render(): void {
  tableLayer.replaceChildren();
  for (const box of boxes.values()) {
    const p = positions.get(box.table.name);
    if (p) { box.x = p.x; box.y = p.y; }
    drawTable(box);
  }
  drawEdges();
  applyView();
  $('empty').hidden = boxes.size > 0;
}

function drawTable(box: TableBox): SVGGElement {
  const t = box.table;
  // Attached first: text can only be measured (and shortened) once it is in the document.
  const g = el('g', { class: 'table' + (selected.has(t.name) ? ' selected' : ''), transform: `translate(${box.x},${box.y})`, 'data-table': t.name }, tableLayer);
  el('rect', { class: 'table-body', width: box.w, height: box.h, rx: 4 }, g);
  el('path', { class: 'table-header', d: `M0,4 a4,4 0 0 1 4,-4 h${box.w - 8} a4,4 0 0 1 4,4 v${HEADER_H - 4} h${-box.w} z` }, g);
  const title = text(g, 10, HEADER_H / 2 + 1, t.name, 'table-title');
  fit(title, box.w - 20);
  const tip = el('title', {}, g);
  tip.textContent = [t.label && t.label !== t.name ? t.label : '', t.description ?? '', t.model ? `Model: ${t.model}` : '',
    ...Object.entries(t.properties ?? {}).map(([k, v]) => `${k}: ${v}`)].filter(Boolean).join('\n');

  box.fields.forEach((f, i) => {
    const y = HEADER_H + i * ROW_H;
    const row = el('g', { class: 'field' + (f.extension ? ' extension' : '') + (f.mandatory ? ' mandatory' : ''), transform: `translate(0,${y})` }, g);
    if (i % 2 === 1) el('rect', { class: 'field-stripe', x: 1, width: box.w - 2, height: ROW_H }, row);
    const badge = isKey(f) ? 'PK' : f.key === 'foreign' ? 'FK' : '';
    if (badge) text(row, 8, ROW_H / 2 + 1, badge, 'badge ' + (isKey(f) ? 'pk' : 'fk'));
    const name = text(row, 30, ROW_H / 2 + 1, f.name + (f.mandatory ? ' *' : ''), 'field-name');
    const type = text(row, box.w - 8, ROW_H / 2 + 1, f.type ?? '', 'field-type');
    fit(type, Math.max(40, box.w / 2 - 24));
    fit(name, box.w - 30 - 8 - 10 - type.getComputedTextLength());
    const ft = el('title', {}, row);
    ft.textContent = `${f.name}: ${f.type ?? ''}${f.mandatory ? ' (mandatory)' : ''}${f.clustered ? ' (clustered index)' : ''}${f.extension ? ' (extension field)' : ''}`;
  });
  el('rect', { class: 'table-outline', width: box.w, height: box.h, rx: 4 }, g);
  void FOOTER_H;
  return g;
}

function drawEdges(): void {
  edgeLayer.replaceChildren();
  if (!diagram) return;
  const lanes = new Map<string, number>();
  for (const r of diagram.relations) {
    const a = boxes.get(r.from.table) ?? findBox(r.from.table);
    const b = boxes.get(r.to.table) ?? findBox(r.to.table);
    if (!a || !b) continue;
    const pair = [a.table.name, b.table.name].sort().join('|');
    const lane = lanes.get(pair) ?? 0;
    lanes.set(pair, lane + 1);
    const path = routeEdge(a, r.from.field, b, r.to.field, lane);
    const g = el('g', { class: 'edge', 'data-from': a.table.name, 'data-to': b.table.name }, edgeLayer);
    el('path', { class: 'edge-hit', d: path.d }, g);
    el('path', { class: 'edge-line', d: path.d }, g);
    el('path', { class: 'edge-end', d: endMark(path.from, r.many) + ' ' + endMark(path.to, false) }, g);
    const tip = el('title', {}, g);
    tip.textContent = `${r.from.table}.${r.from.field} → ${r.to.table}.${r.to.field}${r.name ? ` (${r.name})` : ''}${r.many ? ', many to one' : ', one to one'}`;
  }
}

function findBox(name: string): TableBox | undefined {
  const lower = name.toLowerCase();
  for (const b of boxes.values()) if (b.table.name.toLowerCase() === lower) return b;
  return undefined;
}

function applyView(): void {
  viewport.setAttribute('transform', `translate(${view.x},${view.y}) scale(${view.k})`);
  $('zoom').textContent = `${Math.round(view.k * 100)}%`;
}

function fitView(): void {
  const b = bounds(boxes.values());
  const rect = svg.getBoundingClientRect();
  if (b.w === 0 || rect.width === 0) { view.x = 40; view.y = 40; view.k = 1; applyView(); return; }
  view.k = Math.max(0.1, Math.min(1.2, Math.min((rect.width - 60) / b.w, (rect.height - 60) / b.h)));
  view.x = (rect.width - b.w * view.k) / 2 - b.x * view.k;
  view.y = (rect.height - b.h * view.k) / 2 - b.y * view.k;
  applyView();
}

/** True when every named table is inside the visible part of the canvas. */
function allVisible(names: string[]): boolean {
  const rect = svg.getBoundingClientRect();
  return names.every(n => {
    const b = boxes.get(n);
    if (!b) return true;
    const x = b.x * view.k + view.x, y = b.y * view.k + view.y;
    return x >= 0 && y >= 0 && x + b.w * view.k <= rect.width && y + b.h * view.k <= rect.height;
  });
}

function centreOn(name: string): void {
  const box = boxes.get(name);
  if (!box) return;
  const rect = svg.getBoundingClientRect();
  view.k = Math.max(view.k, 0.8);
  view.x = rect.width / 2 - (box.x + box.w / 2) * view.k;
  view.y = rect.height / 2 - (box.y + box.h / 2) * view.k;
  applyView();
  const g = tableLayer.querySelector(`[data-table="${CSS.escape(name)}"]`);
  g?.classList.remove('flash');
  void (g as SVGGElement | null)?.getBBox();
  g?.classList.add('flash');
}

// ---------- interaction: pan, zoom, drag, select, hover ----------

let drag: { kind: 'pan' | 'table'; startX: number; startY: number; ox: number; oy: number; tables?: Map<string, Position>; moved: boolean } | null = null;

svg.addEventListener('pointerdown', e => {
  if (e.button !== 0) return;
  hideMenu();
  const g = (e.target as Element).closest('.table') as SVGGElement | null;
  if (g) {
    const name = g.dataset.table!;
    if (e.shiftKey || e.ctrlKey) {
      if (selected.has(name)) selected.delete(name); else selected.add(name);
    } else if (!selected.has(name)) {
      selected.clear();
      selected.add(name);
    }
    markSelection();
    const start = new Map<string, Position>();
    for (const n of selected) start.set(n, { ...(positions.get(n) ?? { x: 0, y: 0 }) });
    drag = { kind: 'table', startX: e.clientX, startY: e.clientY, ox: 0, oy: 0, tables: start, moved: false };
  } else {
    if (!e.shiftKey) { selected.clear(); markSelection(); }
    drag = { kind: 'pan', startX: e.clientX, startY: e.clientY, ox: view.x, oy: view.y, moved: false };
  }
  svg.setPointerCapture(e.pointerId);
});

svg.addEventListener('pointermove', e => {
  if (!drag) return;
  const dx = e.clientX - drag.startX;
  const dy = e.clientY - drag.startY;
  if (Math.abs(dx) + Math.abs(dy) > 2) drag.moved = true;
  if (drag.kind === 'pan') {
    view.x = drag.ox + dx;
    view.y = drag.oy + dy;
    applyView();
    return;
  }
  for (const [name, p] of drag.tables!) {
    const np = { x: p.x + dx / view.k, y: p.y + dy / view.k };
    positions.set(name, np);
    const box = boxes.get(name);
    if (box) { box.x = np.x; box.y = np.y; }
    tableLayer.querySelector(`[data-table="${CSS.escape(name)}"]`)?.setAttribute('transform', `translate(${np.x},${np.y})`);
  }
  drawEdges();
  highlight(hovered);
});

svg.addEventListener('pointerup', e => {
  if (drag?.kind === 'table' && drag.moved) {
    for (const name of drag.tables!.keys()) positions.set(name, round(positions.get(name)!));
    postPositions();
  }
  drag = null;
  svg.releasePointerCapture(e.pointerId);
});

svg.addEventListener('wheel', e => {
  e.preventDefault();
  const rect = svg.getBoundingClientRect();
  const mx = e.clientX - rect.left, my = e.clientY - rect.top;
  const k = Math.max(0.08, Math.min(3, view.k * Math.exp(-e.deltaY * 0.0015)));
  view.x = mx - ((mx - view.x) * k) / view.k;
  view.y = my - ((my - view.y) * k) / view.k;
  view.k = k;
  applyView();
}, { passive: false });

let hovered: string | null = null;
svg.addEventListener('pointerover', e => {
  const g = (e.target as Element).closest('.table') as SVGGElement | null;
  const name = g?.dataset.table ?? null;
  if (name !== hovered) { hovered = name; highlight(name); }
});
svg.addEventListener('pointerleave', () => { hovered = null; highlight(null); });

function highlight(name: string | null): void {
  svg.classList.toggle('focus', name !== null);
  const related = new Set<string>();
  edgeLayer.querySelectorAll<SVGGElement>('.edge').forEach(edge => {
    const on = name !== null && (edge.dataset.from === name || edge.dataset.to === name);
    edge.classList.toggle('lit', on);
    if (on) { related.add(edge.dataset.from!); related.add(edge.dataset.to!); }
  });
  tableLayer.querySelectorAll<SVGGElement>('.table').forEach(t => t.classList.toggle('lit', t.dataset.table === name || related.has(t.dataset.table!)));
}

function markSelection(): void {
  tableLayer.querySelectorAll<SVGGElement>('.table').forEach(t => t.classList.toggle('selected', selected.has(t.dataset.table!)));
  updateTableList();
}

function postPositions(): void {
  const all: Record<string, Position> = {};
  for (const [name, p] of positions) all[name] = round(p);
  send({ type: 'positionsChanged', positions: all });
}

// ---------- context menu ----------

const menu = $('menu');

svg.addEventListener('contextmenu', e => {
  e.preventDefault();
  const g = (e.target as Element).closest('.table') as SVGGElement | null;
  if (!g) { showMenu(e.clientX, e.clientY, [['Re-layout', relayout], ['Fit to window', fitView]]); return; }
  const name = g.dataset.table!;
  if (!selected.has(name)) { selected.clear(); selected.add(name); markSelection(); }
  const many = selected.size > 1;
  showMenu(e.clientX, e.clientY, [
    [`Add tables that point at ${name}`, () => busy({ type: 'addInward', table: name })],
    [`Add tables ${name} points at`, () => busy({ type: 'addOutward', table: name })],
    ['-', () => undefined],
    [many ? `Remove ${selected.size} tables` : `Remove ${name}`, () => removeSelected()],
    ['-', () => undefined],
    [`Open ${name} in the designer`, () => send({ type: 'openInDesigner', table: name })]
  ]);
});

function showMenu(x: number, y: number, items: [string, () => void][]): void {
  menu.replaceChildren();
  for (const [label, run] of items) {
    if (label === '-') { menu.appendChild(document.createElement('hr')); continue; }
    const b = document.createElement('button');
    b.textContent = label;
    b.onclick = () => { hideMenu(); run(); };
    menu.appendChild(b);
  }
  menu.hidden = false;
  const r = menu.getBoundingClientRect();
  menu.style.left = `${Math.min(x, innerWidth - r.width - 4)}px`;
  menu.style.top = `${Math.min(y, innerHeight - r.height - 4)}px`;
}

function hideMenu(): void { menu.hidden = true; }
document.addEventListener('keydown', e => {
  if (e.key === 'Escape') hideMenu();
  const typing = (e.target as Element).closest('input, select, textarea');
  if (!typing && (e.key === 'Delete' || e.key === 'Backspace') && selected.size > 0) removeSelected();
  if (e.ctrlKey && e.key.toLowerCase() === 's') { e.preventDefault(); send({ type: e.shiftKey ? 'saveAs' : 'save' }); }
  if (!typing && e.key.toLowerCase() === 'f' && !e.ctrlKey) fitView();
});
document.addEventListener('pointerdown', e => { if (!menu.contains(e.target as Node)) hideMenu(); });

function removeSelected(): void {
  if (selected.size === 0) return;
  send({ type: 'remove', tables: [...selected] });
}

// ---------- side panel, toolbar ----------

function busy(message: Parameters<typeof send>[0]): void {
  setStatus('Working...');
  send(message);
}

const addInput = $<HTMLInputElement>('add-table');
const suggestions = $('suggestions');
let suggestionIndex = -1;

addInput.addEventListener('input', () => showSuggestions());
addInput.addEventListener('keydown', e => {
  const items = [...suggestions.children] as HTMLElement[];
  if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
    e.preventDefault();
    suggestionIndex = Math.max(0, Math.min(items.length - 1, suggestionIndex + (e.key === 'ArrowDown' ? 1 : -1)));
    items.forEach((it, i) => it.classList.toggle('active', i === suggestionIndex));
  } else if (e.key === 'Enter') {
    if (suggestionIndex >= 0 && items[suggestionIndex]) addInput.value = items[suggestionIndex].textContent ?? '';
    addTable();
  } else if (e.key === 'Escape') {
    suggestions.hidden = true;
  }
});
addInput.addEventListener('blur', () => setTimeout(() => (suggestions.hidden = true), 150));

function showSuggestions(): void {
  const q = addInput.value.trim().toLowerCase();
  suggestionIndex = -1;
  suggestions.replaceChildren();
  if (q.length < 2) { suggestions.hidden = true; return; }
  const starts = catalog.tables.filter(t => t.toLowerCase().startsWith(q));
  const contains = catalog.tables.filter(t => !t.toLowerCase().startsWith(q) && t.toLowerCase().includes(q));
  for (const t of [...starts, ...contains].slice(0, 40)) {
    const d = document.createElement('div');
    d.textContent = t;
    d.onmousedown = ev => { ev.preventDefault(); addInput.value = t; addTable(); };
    suggestions.appendChild(d);
  }
  suggestions.hidden = suggestions.children.length === 0;
}

function addTable(): void {
  const name = addInput.value.trim();
  suggestions.hidden = true;
  if (!name) return;
  const exact = catalog.tables.find(t => t.toLowerCase() === name.toLowerCase());
  busy({ type: 'addTable', table: exact ?? name });
  addInput.value = '';
}

function fillModels(): void {
  const select = $<HTMLSelectElement>('model');
  const labels = catalog.modelLabels ?? {};
  const items = catalog.models
    .map(m => ({ m, label: labels[m] ? `${labels[m]} (${m})` : m }))
    .sort((a, b) => a.label.localeCompare(b.label));
  select.replaceChildren(new Option('Choose a model...', ''), ...items.map(i => new Option(i.label, i.m)));
}

function optionsFromUi(): ViewerOptions {
  return {
    fieldMode,
    ignoreStaging: $<HTMLInputElement>('opt-staging').checked,
    ignoreSelfReferences: $<HTMLInputElement>('opt-self').checked,
    simplifyTypes: $<HTMLInputElement>('opt-simple').checked,
    markMandatory: $<HTMLInputElement>('opt-mandatory').checked
  };
}

function setOptionsUi(o: ViewerOptions): void {
  $<HTMLInputElement>('opt-staging').checked = o.ignoreStaging;
  $<HTMLInputElement>('opt-self').checked = o.ignoreSelfReferences;
  $<HTMLInputElement>('opt-simple').checked = o.simplifyTypes;
  $<HTMLInputElement>('opt-mandatory').checked = o.markMandatory;
  document.querySelectorAll<HTMLButtonElement>('[data-mode]').forEach(b => b.classList.toggle('on', b.dataset.mode === o.fieldMode));
}

function setFieldMode(mode: FieldMode): void {
  if (mode === fieldMode) return;
  fieldMode = mode;
  if (diagram) diagram.options.fieldMode = mode;
  document.querySelectorAll<HTMLButtonElement>('[data-mode]').forEach(b => b.classList.toggle('on', b.dataset.mode === mode));
  buildBoxes();
  render();
  send({ type: 'fieldModeChanged', fieldMode: mode });
}

async function relayout(): Promise<void> {
  if (!diagram) return;
  const placed = await autoLayout([...boxes.values()], diagram.relations);
  for (const [name, p] of placed) positions.set(name, round(p));
  render();
  fitView();
  postPositions();
}

function updateTableList(): void {
  const list = $('table-list');
  list.replaceChildren();
  $('table-count').textContent = String(boxes.size);
  for (const name of [...boxes.keys()].sort((a, b) => a.localeCompare(b))) {
    const row = document.createElement('div');
    row.className = 'list-row' + (selected.has(name) ? ' selected' : '');
    const label = document.createElement('span');
    label.textContent = name;
    label.onclick = () => { selected.clear(); selected.add(name); markSelection(); centreOn(name); };
    const remove = document.createElement('button');
    remove.className = 'icon';
    remove.title = `Remove ${name}`;
    remove.textContent = '×';
    remove.onclick = () => send({ type: 'remove', tables: [name] });
    row.append(label, remove);
    list.appendChild(row);
  }
}

function wire(): void {
  $('btn-add').onclick = addTable;
  $('btn-model').onclick = () => {
    const model = $<HTMLSelectElement>('model').value;
    if (model) busy({ type: 'addModel', model });
  };
  $('btn-related').onclick = () => busy({ type: 'addRelated' });
  $('btn-clear').onclick = () => { if (boxes.size === 0 || confirm('Remove every table from the diagram?')) send({ type: 'clear' }); };
  for (const id of ['opt-staging', 'opt-self', 'opt-simple', 'opt-mandatory']) {
    $(id).addEventListener('change', () => busy({ type: 'setOptions', options: optionsFromUi() }));
  }
  document.querySelectorAll<HTMLButtonElement>('[data-mode]').forEach(b => (b.onclick = () => setFieldMode(b.dataset.mode as FieldMode)));

  $('btn-save').onclick = () => send({ type: 'save' });
  $('btn-layout').onclick = () => void relayout();
  $('btn-fit').onclick = fitView;
  $('btn-refresh').onclick = () => busy({ type: 'refresh' });
  $('btn-svg').onclick = () => send({ type: 'export', format: 'svg', data: toSvg(svg, boxes.values()) });
  $('btn-png').onclick = async () => {
    try {
      send({ type: 'export', format: 'png', data: await toPng(toSvg(svg, boxes.values())) });
    } catch (err) {
      toast(String((err as Error).message ?? err), true);
    }
  };
  $('btn-dbml').onclick = () => send({ type: 'requestExport', format: 'dbml' });
  $('btn-wiki').onclick = () => send({ type: 'requestExport', format: 'wiki' });
  $('btn-panel').onclick = () => document.body.classList.toggle('panel-hidden');

  const search = $<HTMLInputElement>('search');
  search.addEventListener('keydown', e => {
    if (e.key !== 'Enter') return;
    const q = search.value.trim().toLowerCase();
    const hit = [...boxes.keys()].find(n => n.toLowerCase() === q) ?? [...boxes.keys()].find(n => n.toLowerCase().includes(q));
    if (hit) { selected.clear(); selected.add(hit); markSelection(); centreOn(hit); } else toast(`${search.value} is not in this diagram.`);
  });
  addEventListener('resize', () => applyView());
}

// ---------- status, toast, theme ----------

function setStatus(textValue: string, progress?: number): void {
  $('status-text').textContent = textValue;
  const bar = $('progress');
  bar.hidden = progress === undefined || textValue === '';
  ($('progress-fill') as HTMLElement).style.width = `${progress ?? 0}%`;
}

let toastTimer = 0;
function toast(message: string, error = false): void {
  const t = $('toast');
  t.textContent = message;
  t.className = error ? 'error' : '';
  t.hidden = false;
  clearTimeout(toastTimer);
  toastTimer = window.setTimeout(() => (t.hidden = true), error ? 8000 : 4000);
}

function applyTheme(dark: boolean, c: { background: string; foreground: string; accent: string; border: string; panel: string }): void {
  const s = document.documentElement.style;
  document.body.classList.toggle('dark', dark);
  s.setProperty('--bg', c.background);
  s.setProperty('--fg', c.foreground);
  s.setProperty('--accent', c.accent);
  s.setProperty('--border', c.border);
  s.setProperty('--panel', c.panel);
}

// ---------- test automation (used over the DevTools protocol; the host ignores paths outside test mode) ----------

(window as unknown as { erd: unknown }).erd = {
  state: () => ({ tables: [...boxes.keys()], relations: diagram?.relations.length ?? 0, fieldMode, zoom: view.k, selected: [...selected] }),
  exportSvg: (path: string) => send({ type: 'export', format: 'svg', data: toSvg(svg, boxes.values()), path }),
  exportPng: async (path: string) => send({ type: 'export', format: 'png', data: await toPng(toSvg(svg, boxes.values())), path }),
  save: (path: string) => send({ type: 'save', path }),
  send
};

// ---------- start ----------

wire();
onMessage(handle);
if (hosted) {
  send({ type: 'ready' });
} else {
  // Browser only: ?focus=CustTable&zoom=0.6 opens the sample at a table (used for screenshots).
  void loadSample(handle).then(() => {
    const params = new URLSearchParams(location.search);
    const focus = params.get('focus');
    if (!focus) return;
    setTimeout(() => {
      const box = boxes.get(focus);
      if (!box) return;
      const rect = svg.getBoundingClientRect();
      view.k = Number(params.get('zoom') ?? '0.8');
      view.x = rect.width * 0.6 - (box.x + box.w / 2) * view.k;
      view.y = 40 - box.y * view.k;
      applyView();
    }, 300);
  });
}
