// Records a walkthrough of the PulseDash demo (board tour, editor tour, building an indicator, result) and writes the
// subtitles timeline: each caption from narration.json starts when its step appears and stays long enough to read it.
import { chromium } from 'playwright';
import fs from 'node:fs';

const BASE = process.env.BASE || 'http://frontend';
const captions = Object.fromEntries(JSON.parse(fs.readFileSync('narration.json', 'utf8')).map(c => [c.id, c.text]));
// Reading time: about 3 words per second plus a margin, never under 3.4 seconds.
const readTime = id => Math.max(3400, Math.round((captions[id].split(/\s+/).length / 3) * 1000) + 1300);

const browser = await chromium.launch();
const context = await browser.newContext({
  viewport: { width: 1280, height: 720 }, deviceScaleFactor: 1, locale: 'es-AR', colorScheme: 'light',
  recordVideo: { dir: '/work/raw', size: { width: 1280, height: 720 } },
});
// Visible pointer, since recorded videos do not show the mouse.
await context.addInitScript(() => {
  addEventListener('DOMContentLoaded', () => {
    const dot = document.createElement('div');
    dot.style.cssText = 'position:fixed;z-index:99999;width:22px;height:22px;margin:-11px 0 0 -11px;border-radius:50%;background:rgba(37,99,235,.35);border:2px solid #2563eb;pointer-events:none;transition:transform .15s;left:-50px;top:-50px';
    document.body.appendChild(dot);
    addEventListener('mousemove', e => { dot.style.left = e.clientX + 'px'; dot.style.top = e.clientY + 'px'; }, true);
    addEventListener('mousedown', () => { dot.style.transform = 'scale(.7)'; }, true);
    addEventListener('mouseup', () => { dot.style.transform = 'scale(1)'; }, true);
  });
});
const page = await context.newPage();
const t0 = Date.now();
const timeline = [];
const mark = id => timeline.push({ id, at: Date.now() - t0 });
const pause = ms => page.waitForTimeout(ms);
async function moveTo(locator) {
  await locator.scrollIntoViewIfNeeded();
  const box = await locator.boundingBox();
  await page.mouse.move(box.x + box.width / 2, box.y + box.height / 2, { steps: 25 });
  return box;
}
async function click(locator, wait = 600) { await moveTo(locator); await pause(250); await locator.click(); await pause(wait); }
// Shows each tour step for as long as its caption needs, then presses Next.
async function tour(ids) {
  for (const id of ids) {
    await pause(700);                     // let the spotlight settle before the caption appears
    mark(id);
    await pause(readTime(id));
    await click(page.locator('.tour-actions .primary'), 200);
  }
}

// 1. Board tour (starts by itself on the first visit).
await page.goto(BASE);
await page.locator('.tour-pop').waitFor({ timeout: 20000 });
await tour(['b01', 'b02', 'b03', 'b04', 'b05', 'b06', 'b07', 'b08', 'b09', 'b10', 'b11', 'b12', 'b13']);
await pause(800);

// 2. Open the MongoDB report in the editor: its own tour starts.
await click(page.locator('[data-tour="customize"]'), 900);
const orders = page.locator('.report-section').nth(1);
await click(orders.locator('.heading button', { hasText: 'Editar' }), 1500);
await page.locator('.tour-pop').waitFor({ timeout: 10000 });
await tour(['e01', 'e02', 'e03', 'e04', 'e05', 'e06', 'e07']);
await page.locator('.tour-pop').waitFor({ state: 'detached' });

// 3. Build a new indicator and watch its live preview.
mark('c01');
const editors = page.locator('.drawer .editor');
const existing = await editors.count();
await click(page.locator('[data-tour="cards"] button'), 900);
await page.waitForFunction(n => document.querySelectorAll('.drawer .editor').length > n, existing);
const editor = editors.nth(existing);
const title = editor.locator('input').first();
await click(title, 200);
await title.fill('');
await title.pressSequentially('Ventas por canal', { delay: 70 });
await pause(500);
const selects = editor.locator('.grid select');
await moveTo(selects.nth(0)); await selects.nth(0).selectOption('sum'); await pause(1000);
await moveTo(selects.nth(1)); await selects.nth(1).selectOption('Total'); await pause(1000);
await moveTo(selects.nth(2)); await selects.nth(2).selectOption('Channel'); await pause(1000);
await moveTo(editor.locator('.card-preview'));
mark('c02');
await pause(readTime('c02') + 800);

// 4. Save: the editor closes and the board shows the new indicator.
await click(page.locator('[data-tour="save"]'), 2500);
await click(page.locator('[data-tour="customize"]'), 600);
const newCard = page.locator('ui-metric-card', { hasText: 'Ventas por canal' }).first();
await newCard.scrollIntoViewIfNeeded();
await moveTo(newCard);
mark('c03');
await pause(readTime('c03') + 600);

// 5. Same board in English and dark mode, with the closing caption.
await page.evaluate(() => scrollTo({ top: 0, behavior: 'smooth' }));
await pause(1000);
mark('c04');
await moveTo(page.locator('.lang select'));
await page.locator('.lang select').selectOption('en');
await pause(2200);
await click(page.locator('.theme-btn'), 400);
await click(page.locator('.theme-btn'), 1500);
await page.mouse.wheel(0, 700);
await pause(Math.max(2500, readTime('c04') - 4500));
mark('end');

await context.close();
await browser.close();
fs.writeFileSync('timeline.json', JSON.stringify(timeline, null, 1));
console.log('ok', timeline.length);
