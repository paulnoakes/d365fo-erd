import type { HostMessage, ViewerMessage, Diagram, Catalog } from './contract';

interface WebView {
  postMessage(message: unknown): void;
  addEventListener(type: 'message', listener: (e: { data: unknown }) => void): void;
}

const webview: WebView | undefined = (window as unknown as { chrome?: { webview?: WebView } }).chrome?.webview;

/** True inside Visual Studio (WebView2); false in a plain browser, where the sample diagram is shown. */
export const hosted = webview !== undefined;

export function send(message: ViewerMessage): void {
  if (webview) {
    webview.postMessage(message);
  } else {
    console.log('viewer -> host', message);
  }
}

export function onMessage(handler: (message: HostMessage) => void): void {
  if (webview) {
    webview.addEventListener('message', e => handler(e.data as HostMessage));
  }
}

/** In a browser: load the sample files so the viewer can be developed without Visual Studio. */
export async function loadSample(handler: (message: HostMessage) => void): Promise<void> {
  const [diagram, catalog] = await Promise.all([
    fetch('sample/sample-diagram.json').then(r => r.json() as Promise<Diagram>),
    fetch('sample/sample-catalog.json').then(r => (r.ok ? (r.json() as Promise<Catalog>) : { tables: [], models: [] }))
  ]);
  handler({ type: 'catalog', catalog });
  handler({ type: 'load', diagram });
}
