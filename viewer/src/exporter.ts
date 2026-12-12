import { bounds, type TableBox } from './geometry';

/** Self-contained SVG of the whole diagram: computed colours inlined, sized to the content. */
export function toSvg(svg: SVGSVGElement, boxes: Iterable<TableBox>): string {
  const b = bounds(boxes);
  const margin = 24;
  const clone = svg.cloneNode(true) as SVGSVGElement;
  inlineStyles(svg, clone);
  const viewport = clone.querySelector('#viewport');
  viewport?.removeAttribute('transform');
  clone.setAttribute('xmlns', 'http://www.w3.org/2000/svg');
  clone.setAttribute('viewBox', `${b.x - margin} ${b.y - margin} ${b.w + margin * 2} ${b.h + margin * 2}`);
  clone.setAttribute('width', String(Math.ceil(b.w + margin * 2)));
  clone.setAttribute('height', String(Math.ceil(b.h + margin * 2)));
  clone.removeAttribute('class');
  const bg = getComputedStyle(document.body).getPropertyValue('--canvas').trim() || '#ffffff';
  clone.setAttribute('style', `background:${bg}`);
  const rect = document.createElementNS('http://www.w3.org/2000/svg', 'rect');
  rect.setAttribute('x', String(b.x - margin));
  rect.setAttribute('y', String(b.y - margin));
  rect.setAttribute('width', String(b.w + margin * 2));
  rect.setAttribute('height', String(b.h + margin * 2));
  rect.setAttribute('fill', bg);
  clone.insertBefore(rect, clone.firstChild);
  return '<?xml version="1.0" encoding="UTF-8"?>\n' + new XMLSerializer().serializeToString(clone);
}

/** PNG data URL of the SVG, at up to 2x scale and within canvas limits. */
export async function toPng(svgText: string): Promise<string> {
  const img = new Image();
  const url = URL.createObjectURL(new Blob([svgText], { type: 'image/svg+xml' }));
  try {
    await new Promise<void>((resolve, reject) => {
      img.onload = () => resolve();
      img.onerror = () => reject(new Error('The diagram could not be drawn as an image.'));
      img.src = url;
    });
    const maxSide = 16000;
    const scale = Math.min(2, maxSide / img.width, maxSide / img.height);
    const canvas = document.createElement('canvas');
    canvas.width = Math.ceil(img.width * scale);
    canvas.height = Math.ceil(img.height * scale);
    const ctx = canvas.getContext('2d')!;
    ctx.scale(scale, scale);
    ctx.drawImage(img, 0, 0);
    return canvas.toDataURL('image/png');
  } finally {
    URL.revokeObjectURL(url);
  }
}

const PROPS = ['fill', 'stroke', 'stroke-width', 'stroke-dasharray', 'opacity', 'font-family', 'font-size', 'font-weight', 'font-style', 'text-anchor', 'dominant-baseline', 'visibility'];

function inlineStyles(source: Element, target: Element): void {
  const style = getComputedStyle(source);
  const inline = PROPS.map(p => `${p}:${style.getPropertyValue(p)}`).join(';');
  target.setAttribute('style', inline);
  target.removeAttribute('class');
  for (let i = 0; i < source.children.length; i++) {
    inlineStyles(source.children[i], target.children[i]);
  }
}
