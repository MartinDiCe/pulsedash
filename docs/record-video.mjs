// Records a walkthrough of the PulseDash demo: board tour, editor tour, building an indicator and the result.
import { chromium } from 'playwright';

const BASE = process.env.BASE || 'http://frontend';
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
const pause = ms => page.waitForTimeout(ms);
async function moveTo(locator) {
  await locator.scrollIntoViewIfNeeded();
  const box = await locator.boundingBox();
  await page.mouse.move(box.x + box.width / 2, box.y + box.height / 2, { steps: 25 });
  return box;
}
async function click(locator, wait = 600) { await moveTo(locator); await pause(250); await locator.click(); await pause(wait); }
async function tourNext(times, each) { for (let i = 0; i < times; i++) { await pause(each); await click(page.locator('.tour-actions .primary'), 200); } }

// 1. Board tour (starts by itself on the first visit).
await page.goto(BASE);
await page.locator('.tour-pop').waitFor({ timeout: 20000 });
await pause(2500);
await tourNext(12, 3400);
await pause(2500);
await click(page.locator('.tour-actions .primary'), 1200);

// 2. Open the MongoDB report in the editor: its own tour starts.
await click(page.locator('[data-tour="customize"]'), 900);
const orders = page.locator('.report-section').nth(1);
await click(orders.locator('.heading button', { hasText: 'Editar' }), 1500);
await page.locator('.tour-pop').waitFor({ timeout: 10000 });
await tourNext(6, 3400);
await pause(2500);
await click(page.locator('.tour-actions .primary'), 1000);

// 3. Build a new indicator and watch its live preview.
await page.locator('.tour-pop').waitFor({ state: 'detached' });
const editors = page.locator('.drawer .editor');
const existing = await editors.count();
await click(page.locator('[data-tour="cards"] button'), 900);
await page.waitForFunction(n => document.querySelectorAll('.drawer .editor').length > n, existing);
const editor = editors.nth(existing);
if ((await editor.locator('input').first().inputValue()) !== 'Nuevo indicador') throw new Error('the new indicator editor was not found');
await editor.scrollIntoViewIfNeeded();
const title = editor.locator('input').first();
await click(title, 200);
await title.fill('');
await title.pressSequentially('Ventas por canal', { delay: 70 });
await pause(500);
const selects = editor.locator('.grid select');
await moveTo(selects.nth(0)); await selects.nth(0).selectOption('sum'); await pause(900);
await moveTo(selects.nth(1)); await selects.nth(1).selectOption('Total'); await pause(900);
await moveTo(selects.nth(2)); await selects.nth(2).selectOption('Channel'); await pause(900);
await moveTo(editor.locator('.card-preview'));
await pause(4000);

// 4. Save: the editor closes and the board shows the new indicator.
await click(page.locator('[data-tour="save"]'), 3000);
await click(page.locator('[data-tour="customize"]'), 800);
const newCard = page.locator('ui-metric-card', { hasText: 'Ventas por canal' }).first();
await newCard.scrollIntoViewIfNeeded();
await moveTo(newCard);
await pause(4000);

// 5. Same board in English and in dark mode.
await page.evaluate(() => scrollTo({ top: 0, behavior: 'smooth' }));
await pause(1200);
await moveTo(page.locator('.lang select'));
await page.locator('.lang select').selectOption('en');
await pause(2500);
await click(page.locator('.theme-btn'), 400);
await click(page.locator('.theme-btn'), 2500);
await page.mouse.wheel(0, 900);
await pause(3000);

await context.close();
await browser.close();
console.log('ok');
