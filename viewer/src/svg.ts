const NS = 'http://www.w3.org/2000/svg';

export function el<K extends keyof SVGElementTagNameMap>(
  tag: K,
  attrs: Record<string, string | number> = {},
  parent?: Element
): SVGElementTagNameMap[K] {
  const node = document.createElementNS(NS, tag);
  for (const [k, v] of Object.entries(attrs)) node.setAttribute(k, String(v));
  parent?.appendChild(node);
  return node;
}

export function text(parent: Element, x: number, y: number, value: string, cls: string): SVGTextElement {
  const t = el('text', { x, y, class: cls }, parent);
  t.textContent = value;
  return t;
}

/** Shortens text with an ellipsis to fit a width, using the element's own measurement. */
export function fit(t: SVGTextElement, width: number): void {
  if (t.getComputedTextLength() <= width) return;
  const full = t.textContent ?? '';
  let lo = 0, hi = full.length;
  while (lo < hi) {
    const mid = (lo + hi + 1) >> 1;
    t.textContent = full.slice(0, mid) + '…';
    if (t.getComputedTextLength() <= width) lo = mid; else hi = mid - 1;
  }
  t.textContent = full.slice(0, lo) + '…';
  const title = el('title', {}, t);
  title.textContent = full;
}
