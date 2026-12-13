import ELK from 'elkjs/lib/elk.bundled.js';
import type { ElkNode } from 'elkjs/lib/elk.bundled.js';
import type { Position, ViewerRelation } from './contract';
import type { TableBox } from './geometry';

const elk = new ELK();

/**
 * Places tables with ELK's layered algorithm. Referenced tables (the "one" side) go left of the tables
 * that point at them. Edges are not taken from ELK: the renderer routes them between field rows.
 */
export async function autoLayout(boxes: TableBox[], relations: ViewerRelation[]): Promise<Map<string, Position>> {
  const ids = new Map(boxes.map(b => [b.table.name.toLowerCase(), b.table.name]));
  const seen = new Set<string>();
  const edges: { id: string; sources: string[]; targets: string[] }[] = [];
  for (const r of relations) {
    const from = ids.get(r.from.table.toLowerCase());
    const to = ids.get(r.to.table.toLowerCase());
    if (!from || !to || from === to) continue;
    const key = `${to}>${from}`;
    if (seen.has(key)) continue;
    seen.add(key);
    edges.push({ id: `e${edges.length}`, sources: [to], targets: [from] });
  }

  const graph: ElkNode = {
    id: 'root',
    layoutOptions: {
      'elk.algorithm': 'layered',
      'elk.direction': 'RIGHT',
      'elk.layered.spacing.nodeNodeBetweenLayers': '90',
      'elk.spacing.nodeNode': '36',
      'elk.layered.nodePlacement.strategy': 'BRANDES_KOEPF',
      'elk.layered.crossingMinimization.strategy': 'LAYER_SWEEP',
      'elk.layered.considerModelOrder.strategy': 'NODES_AND_EDGES',
      'elk.separateConnectedComponents': 'true',
      'elk.spacing.componentComponent': '70'
    },
    children: boxes.map(b => ({ id: b.table.name, width: b.w, height: b.h })),
    edges
  };

  const result = await elk.layout(graph);
  const positions = new Map<string, Position>();
  for (const child of result.children ?? []) {
    positions.set(child.id, { x: child.x ?? 0, y: child.y ?? 0 });
  }
  return packTallLayers(boxes, positions);
}

const COLUMN_GAP = 50;
const ROW_GAP = 30;

/**
 * A table with many relations (a hub such as CustTable) gives ELK one very tall layer. Split each layer
 * that is much taller than the diagram is wide into side-by-side columns, and move later layers right.
 */
function packTallLayers(boxes: TableBox[], positions: Map<string, Position>): Map<string, Position> {
  const size = new Map(boxes.map(b => [b.table.name, b]));
  const area = boxes.reduce((sum, b) => sum + (b.w + COLUMN_GAP) * (b.h + ROW_GAP), 0);
  const tallest = Math.max(...boxes.map(b => b.h));
  const target = Math.max(tallest, Math.sqrt(area / 1.6));

  const result = new Map<string, Position>();
  const columns: string[][] = [];
  let shift = 0;
  for (const layer of layersOf(positions, size)) {
    const names = layer.names.sort((a, b) => positions.get(a)!.y - positions.get(b)!.y);
    const height = names.reduce((sum, n) => sum + size.get(n)!.h + ROW_GAP, 0);
    if (height <= target * 1.3) {
      // Keep ELK's order and gaps; left-align the layer.
      for (const n of names) result.set(n, { x: layer.left + shift, y: positions.get(n)!.y });
      columns.push(names);
      continue;
    }
    // Fill columns top to bottom, then start the next column.
    let colX = layer.left + shift, y = 0, colW = 0;
    let column: string[] = [];
    for (const n of names) {
      const b = size.get(n)!;
      if (y > 0 && y + b.h > target) {
        columns.push(column);
        column = [];
        colX += colW + COLUMN_GAP;
        y = 0;
        colW = 0;
      }
      result.set(n, { x: colX, y });
      column.push(n);
      y += b.h + ROW_GAP;
      colW = Math.max(colW, b.w);
    }
    columns.push(column);
    shift += colX + colW - (layer.left + shift) - layer.width;
  }
  return centreColumns(columns, result, size);
}

/** ELK aligns tables of different widths inside a layer, so a layer is a run of overlapping x ranges. */
function layersOf(positions: Map<string, Position>, size: Map<string, TableBox>): { left: number; width: number; names: string[] }[] {
  const sorted = [...positions.keys()].sort((a, b) => positions.get(a)!.x - positions.get(b)!.x);
  const layers: { left: number; width: number; names: string[] }[] = [];
  let right = -Infinity;
  for (const n of sorted) {
    const x = positions.get(n)!.x;
    const w = size.get(n)!.w;
    const last = layers[layers.length - 1];
    if (last && x < right - 1) {
      last.names.push(n);
      right = Math.max(right, x + w);
      last.width = right - last.left;
    } else {
      layers.push({ left: x, width: w, names: [n] });
      right = x + w;
    }
  }
  return layers;
}

/** Centres each column of tables on the height of the tallest column. */
function centreColumns(columns: string[][], positions: Map<string, Position>, size: Map<string, TableBox>): Map<string, Position> {
  const extent = (names: string[]) => {
    const top = Math.min(...names.map(n => positions.get(n)!.y));
    const bottom = Math.max(...names.map(n => positions.get(n)!.y + size.get(n)!.h));
    return { top, h: bottom - top };
  };
  const maxH = Math.max(...columns.map(c => extent(c).h));
  for (const names of columns) {
    const e = extent(names);
    const dy = (maxH - e.h) / 2 - e.top;
    for (const n of names) positions.get(n)!.y += dy;
  }
  return positions;
}

/**
 * Places only the new tables, next to a related table that is already placed, so adding tables
 * does not move what the user arranged. Uses the offsets of a full ELK layout as a guide.
 */
export async function placeNew(
  boxes: TableBox[],
  relations: ViewerRelation[],
  placed: Map<string, Position>
): Promise<Map<string, Position>> {
  const guide = await autoLayout(boxes, relations);
  const result = new Map<string, Position>();
  const byLower = new Map(boxes.map(b => [b.table.name.toLowerCase(), b]));
  let fallbackY = 0;
  let maxX = 0;
  for (const [name, p] of placed) {
    const b = byLower.get(name.toLowerCase());
    maxX = Math.max(maxX, p.x + (b?.w ?? 0));
  }

  for (const box of boxes) {
    const name = box.table.name;
    if (placed.has(name)) continue;

    const anchor = relations
      .flatMap(r => (r.from.table.toLowerCase() === name.toLowerCase() ? [r.to.table] : r.to.table.toLowerCase() === name.toLowerCase() ? [r.from.table] : []))
      .map(t => byLower.get(t.toLowerCase())?.table.name)
      .find(t => t !== undefined && placed.has(t));

    const g = guide.get(name)!;
    if (anchor) {
      const ga = guide.get(anchor)!;
      const pa = placed.get(anchor)!;
      result.set(name, { x: pa.x + (g.x - ga.x), y: pa.y + (g.y - ga.y) });
    } else {
      result.set(name, { x: maxX + 120, y: fallbackY });
      fallbackY += box.h + 30;
    }
  }

  return separate(boxes, placed, result);
}

/** Nudges new tables down until they do not overlap anything. */
function separate(boxes: TableBox[], placed: Map<string, Position>, added: Map<string, Position>): Map<string, Position> {
  const size = new Map(boxes.map(b => [b.table.name, b]));
  const taken: { x: number; y: number; w: number; h: number }[] = [];
  for (const [name, p] of placed) {
    const b = size.get(name);
    if (b) taken.push({ x: p.x, y: p.y, w: b.w, h: b.h });
  }
  for (const [name, p] of added) {
    const b = size.get(name)!;
    let y = p.y;
    for (let guard = 0; guard < 500; guard++) {
      const hit = taken.find(t => p.x < t.x + t.w + 20 && p.x + b.w + 20 > t.x && y < t.y + t.h + 20 && y + b.h + 20 > t.y);
      if (!hit) break;
      y = hit.y + hit.h + 24;
    }
    added.set(name, { x: p.x, y });
    taken.push({ x: p.x, y, w: b.w, h: b.h });
  }
  return added;
}
