// Generate the 50-frame Plymouth/app loading loop from the approved kiosk boot design.
// Usage: node scripts/frames.mjs
// Writes deploy/plymouth/hydrotronics/loading-XXX.png and src/Hydroponics.App/Assets/Boot/loading/loading-XXX.png
import { chromium } from './boot/node_modules/playwright-core/index.mjs';
import fs from 'fs';
import path from 'path';
import { fileURLToPath, pathToFileURL } from 'url';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const bootDir = path.join(root, 'scripts/boot');
const plymouthDir = path.join(root, 'deploy/plymouth/hydrotronics');
const appDir = path.join(root, 'src/Hydroponics.App/Assets/Boot/loading');
fs.mkdirSync(plymouthDir, { recursive: true });
fs.mkdirSync(appDir, { recursive: true });

const html = pathToFileURL(path.join(bootDir, 'kiosk-boot.html')).href;
const chrome = process.env.CHROME || '/usr/bin/google-chrome';
const browser = await chromium.launch({ executablePath: chrome, args: ['--font-render-hinting=none'] });
const page = await browser.newPage({ viewport: { width: 800, height: 480 }, deviceScaleFactor: 1 });
await page.addInitScript(() => {
  window.LAYOUT = 'kiosk';
  window.MODE = 'loop';
  window.VERSION_TEXT = 'Hydrotronics';
  window.STATUS_TEXT = 'Starting system';
});
await page.goto(html);
await page.evaluate(() => {
  window.MODE = 'loop';
  window.VERSION_TEXT = 'Hydrotronics';
  window.STATUS_TEXT = 'Starting system';
  window.seek(0);
});

const frames = 50;
for (let i = 0; i < frames; i++) {
  const t = i / 25;
  await page.evaluate((tt) => window.seek(tt), t);
  const name = `loading-${String(i).padStart(3, '0')}.png`;
  const plymouthPath = path.join(plymouthDir, name);
  await page.screenshot({ path: plymouthPath, type: 'png' });
  fs.copyFileSync(plymouthPath, path.join(appDir, name));
}

const readyPage = await browser.newPage({ viewport: { width: 800, height: 480 }, deviceScaleFactor: 1 });
await readyPage.addInitScript(() => {
  window.LAYOUT = 'kiosk';
  window.MODE = 'boot';
  window.TIMELINE = { ready: 0, hold: 1.1, fade: 0.5 };
  window.VERSION_TEXT = 'Hydrotronics';
});
await readyPage.goto(html);
await readyPage.evaluate(() => {
  window.MODE = 'boot';
  window.TIMELINE = { ready: 0, hold: 1.1, fade: 0.5 };
  window.VERSION_TEXT = 'Hydrotronics';
  window.STATUS_TEXT = '';
  window.seek(0.9);
});
await readyPage.screenshot({ path: path.join(appDir, 'ready.png'), type: 'png' });
await readyPage.close();

await browser.close();
console.log(`wrote ${frames} loading frames and ready.png`);
