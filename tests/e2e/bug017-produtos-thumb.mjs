// Valida miniaturas maiores na lista de Produtos (BUG-017/melhorias): .thumb 68px dentro de .produtos-lista.
import { chromium } from 'playwright-core';

const BASE = process.env.EPI_BASE_A || 'http://empresa-a.localhost:5080';
const browser = await chromium.launch({ headless: true });
const ctx = await browser.newContext({ viewport: { width: 1440, height: 900 } });
const page = await ctx.newPage();

// login
await page.goto(BASE + '/entrar', { waitUntil: 'domcontentloaded' });
await page.fill('input[name="Usuario"]', 'admin').catch(async () => { await page.fill('input[name="usuario"]', 'admin'); });
await page.fill('input[name="Senha"]', 'Admin@2026!').catch(async () => { await page.fill('input[name="senha"]', 'Admin@2026!'); });
await Promise.all([page.waitForLoadState('domcontentloaded'), page.click('button[type="submit"], input[type="submit"]')]).catch(() => {});
await page.waitForTimeout(1500);

await page.goto(BASE + '/produtos', { waitUntil: 'domcontentloaded' });
await page.waitForTimeout(1500);

const med = await page.evaluate(() => {
  const img = document.querySelector('.produtos-lista .thumb');
  const ph = document.querySelector('.produtos-lista .thumb-ph');
  function tam(el) { if (!el) return null; const r = el.getBoundingClientRect(); const cs = getComputedStyle(el); return { w: Math.round(r.width), h: Math.round(r.height), cssW: cs.width }; }
  return { img: tam(img), ph: tam(ph), titulo: document.title };
});
console.log('thumb (img):', JSON.stringify(med.img));
console.log('thumb-ph   :', JSON.stringify(med.ph));
// Produtos sem imagem usam o placeholder .thumb-ph (68px); com imagem, .thumb.
const alvo = med.img || med.ph;
const okSize = alvo && alvo.w >= 68 && alvo.h >= 68;
console.log(okSize ? 'OK   miniatura >=68px (~80% maior que 38px)' : 'FAIL miniatura menor que 68px');

await page.screenshot({ path: 'tests/evidence/etapa-05/produtos-lista-thumb-68px.png', fullPage: false }).catch(() => {});
console.log('print: tests/evidence/etapa-05/produtos-lista-thumb-68px.png');
await browser.close();
process.exit(okSize ? 0 : 1);
