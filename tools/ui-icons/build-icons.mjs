import { Resvg } from '@resvg/resvg-js';
import { mkdir, readFile, writeFile } from 'node:fs/promises';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { execFile } from 'node:child_process';
import { promisify } from 'node:util';

const run = promisify(execFile);

const root = resolve(dirname(fileURLToPath(import.meta.url)), '../..');
const assets = resolve(root, 'Assets/UI/Icons');
const notices = resolve(root, 'ThirdPartyNotices/Icons');
const sources = resolve(notices, 'source');
const partsOnly = process.argv.includes('--parts-only');
const commits = {
  lucide: '7faf87628a1ad6175975bc595344337ce14a7db4',
  game: '82d948812bfe3f269ef8f731dcdb07b08160edc4',
  health: 'd99f11de2fb66364d2e0fddbcc245e7235e7597a',
};
const lucideIcons = {
  pencil: 'pencil', sword: 'sword', eraser: 'eraser', eyedropper: 'pipette', fill: 'paint-bucket',
  line: 'slash', rectangle: 'square', ellipse: 'circle',
  'select-move': 'square-dashed-mouse-pointer', 'select-copy': 'copy-plus',
  save: 'save', export: 'file-output', reload: 'refresh-cw', exit: 'log-out',
  mirror: 'triangles-centerline-dashed-vertical', isolate: 'focus', highlight: 'scan-line',
  grid: 'grid-2x2', background: 'square-dashed', fit: 'scan',
  check: 'check', cancel: 'x', 'chevron-down': 'chevron-down', 'chevron-right': 'chevron-right',
  'chevron-left': 'chevron-left', 'chevron-up': 'chevron-up', 'arrow-up': 'arrow-up', 'arrow-down': 'arrow-down',
  minimize: 'minus', maximize: 'maximize-2', 'circle-check': 'circle-check',
  undo: 'undo-2', redo: 'redo-2', image: 'image', opacity: 'blend', eye: 'eye', 'eye-off': 'eye-off',
  palette: 'palette',
  library: 'book-open', projects: 'folder-pen', import: 'file-plus',
  'folder-plus': 'folder-plus', trash: 'trash', info: 'info',
  restore: 'undo-2', folder: 'folder-open', edit: 'pencil', use: 'shirt',
};
const partIcons = [
  ['head', 'head', false], ['torso', 'torso', false],
  ['shoulder-front', 'shoulder', false], ['shoulder-back', 'shoulder', true],
  ['arm-front', 'arm', false], ['arm-back', 'arm', true], ['legs', 'legs', false],
];
const partDescriptions = {
  head: 'Emoji-like round smiling head.',
  torso: 'Simple T-shirt outline.',
  shoulder: 'Simple shoulder sleeve outline.',
  arm: 'Hand outer contour only; wrist up toward shoulder, fingers down; no internal finger divider or palm detail lines.',
  legs: 'Single sneaker outline with sole line; represents the existing legs layer.',
};
const repos = { lucide: 'lucide-icons/lucide', game: 'game-icons/icons', health: 'resolvetosavelives/healthicons' };
const licenses = { lucide: 'ISC', game: 'CC-BY-3.0', health: 'CC0-1.0' };
await Promise.all([mkdir(assets, { recursive: true }), mkdir(sources, { recursive: true })]);

async function obtain(library, path) {
  const cached = resolve(sources, `${library}-${path.split('/').at(-1)}`);
  let svg;
  try { svg = await readFile(cached, 'utf8'); }
  catch {
    const url = `https://raw.githubusercontent.com/${repos[library]}/${commits[library]}/${path}`;
    if (process.env.ALL_PROXY) {
      const result = await run(process.platform === 'win32' ? 'curl.exe' : 'curl',
        ['--proxy', process.env.ALL_PROXY, '--fail', '--silent', '--show-error', '--location',
          '--retry', '2', '--max-time', '45', url], { maxBuffer: 4 * 1024 * 1024 });
      svg = result.stdout;
    } else {
      const response = await fetch(url);
      if (!response.ok) throw new Error(`Download ${url}: ${response.status}`);
      svg = await response.text();
    }
    await writeFile(cached, svg, 'utf8');
  }
  return svg;
}

function element(svg, mirror = false) {
  const match = svg.match(/<svg\b([^>]*)>([\s\S]*)<\/svg>/i);
  if (!match) throw new Error('SVG root not found');
  let attributes = match[1];
  const viewBox = attributes.match(/viewBox="([^"]+)"/i)?.[1] ?? '0 0 24 24';
  const [x, y, w, h] = viewBox.split(/[ ,]+/).map(Number);
  let body = match[2].replace(/<path\b(?=[^>]*\bd="M0 0h512v512H0z")[^>]*\/>/i, '');
  attributes = attributes.replace(/(?:^|\s)(?:xmlns|width|height|viewBox)="[^"]*"/gi, ' ');
  const transform = mirror ? `translate(${2 * x + w},0) scale(-1,1)` : '';
  return `<svg x="2" y="2" width="28" height="28" viewBox="${viewBox}" ${attributes}><g transform="${transform}">${body}</g></svg>`
    .replaceAll('currentColor', '#ffffff');
}

async function render(name, svg, library, path, mirror = false) {
  const prepared = `<svg xmlns="http://www.w3.org/2000/svg" width="32" height="32" viewBox="0 0 32 32">${element(svg, mirror)}</svg>`;
  const rendered = new Resvg(prepared, { fitTo: { mode: 'width', value: 32 } }).render();
  await writeFile(resolve(assets, `${name}.png`), rendered.asPng());
  return { name, file: `Assets/UI/Icons/${name}.png`, size: 32, library, license: licenses[library],
    source: `https://github.com/${repos[library]}/blob/${commits[library]}/${path}`,
    modifications: mirror ? 'White, transparent background, resized, mirrored.' : 'White, transparent background, resized.' };
}

const manifest = [];
const originals = new Map();
for (const [name, upstream] of Object.entries(partsOnly ? {} : lucideIcons)) {
  const path = `icons/${upstream}.svg`;
  const svg = await obtain('lucide', path);
  originals.set(name, svg);
  manifest.push(await render(name, svg, 'lucide', path));
  console.log(`Built ${name}`);
}
for (const [name, base, mirror] of partIcons) {
  const svg = await readFile(resolve(root, 'tools/ui-icons/parts', `${base}.svg`), 'utf8');
  const prepared = `<svg xmlns="http://www.w3.org/2000/svg" width="64" height="64" viewBox="0 0 32 32">${element(svg, mirror)}</svg>`;
  await writeFile(resolve(assets, `${name}.png`), new Resvg(prepared, { fitTo: { mode: 'width', value: 64 } }).render().asPng());
  manifest.push({ name, file: `Assets/UI/Icons/${name}.png`, size: 64, library: 'customskin',
    license: 'Original CustomSkin project artwork', source: `tools/ui-icons/parts/${base}.svg`,
    glyph: partDescriptions[base],
    modifications: `Original 32x32-viewBox SVG, 2.2px rounded stroke, no fill; white, transparent, rendered at 64x64${mirror ? ', mirrored' : ''}.` });
}
if (!partsOnly) {
const saveBase = element(originals.get('save'));
const check = element(originals.get('circle-check'));
const composed = `<svg xmlns="http://www.w3.org/2000/svg" width="32" height="32" viewBox="0 0 32 32">${saveBase}<svg x="17" y="17" width="15" height="15" viewBox="0 0 32 32">${check}</svg></svg>`;
await writeFile(resolve(assets, 'save-apply.png'), new Resvg(composed).render().asPng());
manifest.push({ name: 'save-apply', file: 'Assets/UI/Icons/save-apply.png', size: 32, library: 'lucide', license: 'ISC',
  source: ['icons/save.svg', 'icons/circle-check.svg'].map(path => `https://github.com/${repos.lucide}/blob/${commits.lucide}/${path}`),
  modifications: 'White, transparent background, resized; save and circle-check composed.' });

for (const [library, path, file] of [
  ['lucide', 'LICENSE', 'Lucide-LICENSE.txt'],
  ['game', 'license.txt', 'GameIcons-LICENSE.txt'],
  ['health', 'LICENSE', 'HealthIcons-LICENSE.txt'],
  ['health', 'README.md', 'HealthIcons-README.md'],
]) {
  const content = await obtain(library, path);
  await writeFile(resolve(notices, file), content, 'utf8');
}
}
let outputIcons = manifest;
if (partsOnly) {
  const existing = JSON.parse(await readFile(resolve(notices, 'manifest.json'), 'utf8'));
  const builtParts = new Map(manifest.map(icon => [icon.name, icon]));
  outputIcons = existing.icons.map(icon => builtParts.get(icon.name) ?? icon);
  const existingNames = new Set(existing.icons.map(icon => icon.name));
  outputIcons.push(...manifest.filter(icon => !existingNames.has(icon.name)));
}
await writeFile(resolve(notices, 'manifest.json'), JSON.stringify({ size: 32, partSize: 64, commits, icons: outputIcons }, null, 2) + '\n', 'utf8');
console.log(`Built ${manifest.length} transparent PNG icons (${partsOnly ? 'SVG line-art parts 64x64 only' : 'tools 32x32; SVG line-art parts 64x64'}).`);
