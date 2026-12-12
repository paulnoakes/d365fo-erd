// Bundles src/main.ts and copies the page and styles into dist/. The VSIX packs dist/ as its Viewer folder.
import * as esbuild from 'esbuild';
import { cpSync, mkdirSync, rmSync } from 'node:fs';

const watch = process.argv.includes('--watch');
rmSync('dist', { recursive: true, force: true });
mkdirSync('dist', { recursive: true });
const copy = () => {
  cpSync('src/index.html', 'dist/index.html');
  cpSync('src/styles.css', 'dist/styles.css');
  cpSync('sample', 'dist/sample', { recursive: true });
  cpSync('node_modules/elkjs/LICENSE.md', 'dist/THIRD-PARTY-elkjs-LICENSE.md');
};

const options = {
  entryPoints: ['src/main.ts'],
  bundle: true,
  format: 'iife',
  target: 'chrome110',
  outfile: 'dist/viewer.js',
  minify: !watch,
  sourcemap: watch ? 'inline' : false,
  legalComments: 'linked',
  logLevel: 'info'
};

copy();
if (watch) {
  const ctx = await esbuild.context(options);
  await ctx.watch();
} else {
  await esbuild.build(options);
}
