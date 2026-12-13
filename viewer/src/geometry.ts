import type { FieldMode, Position, ViewerField, ViewerRelation, ViewerTable } from './contract';

export const HEADER_H = 30;
export const ROW_H = 20;
export const FOOTER_H = 6;
const PAD_X = 10;
const MIN_W = 170;
const MAX_W = 420;
const ICON_W = 26;

export const FONT = '12px "Segoe UI", system-ui, sans-serif';
export const FONT_BOLD = '600 13px "Segoe UI", system-ui, sans-serif';

export interface TableBox {
  table: ViewerTable;
  fields: ViewerField[];
  w: number;
  h: number;
  x: number;
  y: number;
}

const canvas = document.createElement('canvas');
const ctx = canvas.getContext('2d')!;

export function textWidth(text: string, font = FONT): number {
  ctx.font = font;
  return ctx.measureText(text).width;
}

export function isKey(field: ViewerField): boolean {
  return field.key === 'primary' || field.key === 'surrogate';
}

/** Fields that take part in a relation shown in this diagram, per table (lower case). */
export function relatedFields(relations: ViewerRelation[]): Map<string, Set<string>> {
  const result = new Map<string, Set<string>>();
  const add = (table: string, field: string) => {
    const key = table.toLowerCase();
    if (!result.has(key)) result.set(key, new Set());
    result.get(key)!.add(field.toLowerCase());
  };
  for (const r of relations) {
    add(r.from.table, r.from.field);
    add(r.to.table, r.to.field);
  }
  return result;
}

/** Same rule as the C# FieldSelection: keys and related fields always; standard and extension fields by mode. */
export function visibleFields(table: ViewerTable, related: Map<string, Set<string>>, mode: FieldMode): ViewerField[] {
  const rel = related.get(table.name.toLowerCase());
  const order = { surrogate: 0, primary: 1, foreign: 2, none: 3 } as const;
  return table.fields
    .filter(f =>
      isKey(f) ||
      (rel?.has(f.name.toLowerCase()) ?? false) ||
      (mode === 'all') ||
      (mode === 'standard' && !f.extension))
    .sort((a, b) => order[a.key] - order[b.key] || a.name.localeCompare(b.name));
}

export function measureBox(table: ViewerTable, fields: ViewerField[]): { w: number; h: number } {
  let w = textWidth(table.name, FONT_BOLD) + PAD_X * 2;
  for (const f of fields) {
    w = Math.max(w, ICON_W + textWidth(f.name) + 16 + textWidth(f.type ?? '') + PAD_X * 2);
  }
  return { w: Math.ceil(Math.min(MAX_W, Math.max(MIN_W, w))), h: HEADER_H + fields.length * ROW_H + FOOTER_H };
}

/** Y of a field row's centre; the header when the field is not shown. */
export function fieldY(box: TableBox, field: string): number {
  const i = box.fields.findIndex(f => f.name.toLowerCase() === field.toLowerCase());
  return i < 0 ? box.y + HEADER_H / 2 : box.y + HEADER_H + i * ROW_H + ROW_H / 2;
}

export interface EdgePath {
  d: string;
  /** End points with the direction the line leaves the table (+1 right, -1 left). */
  from: { x: number; y: number; dir: number };
  to: { x: number; y: number; dir: number };
}

/** Orthogonal route between two field rows. `lane` spreads edges that share a corridor. */
export function routeEdge(a: TableBox, af: string, b: TableBox, bf: string, lane: number): EdgePath {
  const ay = fieldY(a, af);
  const by = fieldY(b, bf);
  const spread = ((lane % 7) - 3) * 5;

  if (a === b) {
    const x = a.x + a.w;
    const out = x + 24 + Math.abs(spread);
    return {
      d: `M${x},${ay} H${out} V${by} H${x}`,
      from: { x, y: ay, dir: 1 },
      to: { x, y: by, dir: 1 }
    };
  }

  const aRight = a.x + a.w;
  const bRight = b.x + b.w;
  if (aRight + 30 <= b.x) {
    const mid = (aRight + b.x) / 2 + spread;
    return { d: `M${aRight},${ay} H${mid} V${by} H${b.x}`, from: { x: aRight, y: ay, dir: 1 }, to: { x: b.x, y: by, dir: -1 } };
  }
  if (bRight + 30 <= a.x) {
    const mid = (bRight + a.x) / 2 + spread;
    return { d: `M${a.x},${ay} H${mid} V${by} H${bRight}`, from: { x: a.x, y: ay, dir: -1 }, to: { x: bRight, y: by, dir: 1 } };
  }

  // Overlapping columns: go round the right-hand side.
  const out = Math.max(aRight, bRight) + 28 + Math.abs(spread);
  return { d: `M${aRight},${ay} H${out} V${by} H${bRight}`, from: { x: aRight, y: ay, dir: 1 }, to: { x: bRight, y: by, dir: 1 } };
}

/** Crow's foot (many) or bar (one) at an edge end, as path data. */
export function endMark(end: { x: number; y: number; dir: number }, many: boolean): string {
  const { x, y, dir } = end;
  if (many) {
    const tip = x + dir * 14;
    return `M${tip},${y} L${x},${y - 7} M${tip},${y} L${x},${y} M${tip},${y} L${x},${y + 7} M${tip + dir * 3},${y - 6} V${y + 6}`;
  }
  const bar = x + dir * 9;
  return `M${bar},${y - 6} V${y + 6} M${bar + dir * 4},${y - 6} V${y + 6}`;
}

export function bounds(boxes: Iterable<TableBox>): { x: number; y: number; w: number; h: number } {
  let x0 = Infinity, y0 = Infinity, x1 = -Infinity, y1 = -Infinity;
  for (const b of boxes) {
    x0 = Math.min(x0, b.x); y0 = Math.min(y0, b.y);
    x1 = Math.max(x1, b.x + b.w + 40); y1 = Math.max(y1, b.y + b.h);
  }
  return isFinite(x0) ? { x: x0, y: y0, w: x1 - x0, h: y1 - y0 } : { x: 0, y: 0, w: 0, h: 0 };
}

export function round(p: Position): Position {
  return { x: Math.round(p.x), y: Math.round(p.y) };
}
