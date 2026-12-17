import http from 'node:http';
import crypto from 'node:crypto';
const BASE = process.env.EPI_BASE_A || 'http://empresa-a.localhost:5080';
const token = h => (h.match(/name="__RequestVerificationToken"[^>]*value="([^"]+)"/) || [])[1] || '';
const guidRe = /[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}/;
let total = 0, falhas = 0;
const ok = (d, c, extra = '') => { total++; if (c) console.log('OK  ', d); else { falhas++; console.log('FAIL', d, extra ? '— ' + extra : ''); } };
const sleep = ms => new Promise(r => setTimeout(r, ms));
async function waitFor(cond, ms = 40000) { const t0 = Date.now(); while (Date.now() - t0 < ms) { if (cond()) return true; await sleep(500); } return cond(); }

class Sessao {
  constructor(base) { this.base = base; this.cookies = new Map(); }
  headers(extra = {}) { const h = { ...extra }; if (this.cookies.size) h['Cookie'] = [...this.cookies].map(([k, v]) => `${k}=${v}`).join('; '); return h; }
  store(res) {
    if (typeof res.headers.getSetCookie !== 'function') return;
    for (const sc of res.headers.getSetCookie()) {
      const par = sc.split(';')[0]; const i = par.indexOf('='); const k = par.slice(0, i).trim(); const v = par.slice(i + 1);
      if (!v || /expires=Thu, 01 Jan 1970/i.test(sc)) this.cookies.delete(k); else this.cookies.set(k, v);
    }
  }
  async req(path, { method = 'GET', form } = {}) {
    const h = this.headers(); let body;
    if (form) { const usp = new URLSearchParams(); for (const [k, v] of form) usp.append(k, v); body = usp.toString(); h['Content-Type'] = 'application/x-www-form-urlencoded'; method = 'POST'; }
    const res = await fetch(this.base + path, { method, headers: h, body, redirect: 'manual' });
    this.store(res);
    return { status: res.status, location: res.headers.get('location') || '', text: await res.text(), headers: res.headers };
  }
  async login(usuario, senha) { const r = await this.req('/entrar'); return this.req('/entrar', { form: [['__RequestVerificationToken', token(r.text)], ['Usuario', usuario], ['Senha', senha]] }); }
  postForm(path, pageHtml, extra) { return this.req(path, { form: [['__RequestVerificationToken', token(pageHtml)], ...extra] }); }
}

(async () => {
  const requests = [];
  let retryFails = 0;
  const server = http.createServer((req, res) => {
    let body = '';
    req.on('data', c => body += c);
    req.on('end', () => {
      const rec = { url: req.url, headers: req.headers, body };
      if (req.url.startsWith('/retry') && retryFails === 0) { retryFails++; rec.respondido = 500; res.statusCode = 500; res.end('falha'); }
      else { rec.respondido = 200; res.statusCode = 200; res.end('ok'); }
      requests.push(rec);
    });
  });
  await new Promise(r => server.listen(9099, '127.0.0.1', r));

  const a = new Sessao(BASE);
  const lr = await a.login('admin', 'Admin@2026!');
  ok('login admin', lr.status === 302);

  const funcsPage = await a.req('/funcionarios');
  let joao = null, juliana = null;
  for (const b of funcsPage.text.split('<tr>')) {
    if (b.includes('>1001<')) joao = (b.match(new RegExp(`/funcionarios/editar/(${guidRe.source})`)) || [])[1];
    if (b.includes('>1008<')) juliana = (b.match(new RegExp(`/funcionarios/editar/(${guidRe.source})`)) || [])[1];
  }
  const armPage = await a.req('/armazens');
  let armazem = null;
  for (const b of armPage.text.split('<tr>')) if (b.includes('Portaria Central')) armazem = (b.match(new RegExp(`/armazens/detalhe/(${guidRe.source})`)) || [])[1];
  ok('ids seed localizados', !!joao && !!juliana && !!armazem);

  const integ = await a.req('/integracao-api');
  const nome1 = 'E2E Webhook ' + Date.now();
  const ch1 = await a.postForm('/integracao-api/criarwebhook', integ.text, [
    ['nome', nome1], ['url', 'http://127.0.0.1:9099/hook'], ['eventos', 'retirada.criada,estoque.baixo,ficha.emitida'], ['segredo', 'segredo-e2e-123']
  ]);
  const pg1 = await a.req('/integracao-api');
  ok('webhook principal criado e segredo exibido uma vez', ch1.status === 302 && pg1.text.includes('segredo-e2e-123'));
  const nome2 = 'E2E Webhook Retry ' + Date.now();
  await a.postForm('/integracao-api/criarwebhook', pg1.text, [
    ['nome', nome2], ['url', 'http://127.0.0.1:9099/retry'], ['eventos', 'ficha.emitida'], ['segredo', 'segredo-e2e-123']
  ]);
  const pg = await a.req('/integracao-api');
  const webhookIds = [];
  for (const bloco of pg.text.split('<tr>')) {
    if (bloco.includes(nome1) || bloco.includes(nome2)) {
      const m = bloco.match(new RegExp(`name="id" value="(${guidRe.source})"`));
      if (m) webhookIds.push(m[1]);
    }
  }
  ok('dois webhooks localizados na lista', webhookIds.length >= 2, JSON.stringify(webhookIds));

  // ficha.emitida
  {
    const emitPage = await a.req('/fichas/emitir');
    const modOpt = (emitPage.text.match(/<select[^>]*name="modeloId"[^>]*>([\s\S]*?)<\/select>/) || [])[1] || '';
    const modeloId = (modOpt.match(/value="([0-9a-f-]{36})"/) || [])[1];
    const emit = await a.postForm('/fichas/emitir', emitPage.text, [['funcionarioId', joao], ['modeloId', modeloId], ['baixar', 'true']]);
    ok('emissão de ficha para disparar webhook', emit.status === 200 && String(emit.headers.get('content-type') || '').includes('pdf'), `status=${emit.status}`);
  }

  // retirada.criada + estoque.baixo (Juliana / Protetor Auricular)
  {
    const nova = await a.req(`/retiradas/nova?funcionarioId=${juliana}&armazemId=${armazem}`);
    const bloco = nova.text.split('<tr>').find(b => b.includes('Protetor Auricular'));
    const pid = bloco ? (bloco.match(/name="item" value="([0-9a-f-]{36})"/) || [])[1] : null;
    const selTam = bloco ? (bloco.match(new RegExp(`<select[^>]*name="tamanho_${pid}"[^>]*>([\\s\\S]*?)<\\/select>`)) || [])[1] || '' : '';
    const tam = [...selTam.matchAll(/<option[^>]*value="([^"]+)"[^>]*>/g)].map(x => x[1]).find(v => v !== '');
    const selCert = bloco ? (bloco.match(new RegExp(`<select[^>]*name="certificado_${pid}"[^>]*>([\\s\\S]*?)<\\/select>`)) || [])[1] || '' : '';
    const cert = [...selCert.matchAll(/<option[^>]*value="([^"]+)"[^>]*>/g)].map(x => x[1]).find(v => v !== '') || '';
    ok('dados da retirada de Protetor', !!pid && !!tam, JSON.stringify({ pid, tam }));
    if (pid && tam) {
      const form = [['funcionarioId', juliana], ['armazemId', armazem], ['observacao', 'E2E webhook retirada'], ['item', pid], [`tamanho_${pid}`, tam], [`quantidade_${pid}`, '1']];
      if (cert) form.push([`certificado_${pid}`, cert]);
      const r = await a.postForm('/retiradas/registrar', nova.text, form);
      ok('retirada registrada para disparar webhooks', r.status === 302 && r.location === '/retiradas', `status=${r.status} loc=${r.location}`);
    }
  }

  const waitEvents = await waitFor(() => {
    const evs = requests.filter(r => r.url.startsWith('/hook')).map(r => r.headers['x-webhook-event']);
    return ['ficha.emitida', 'retirada.criada', 'estoque.baixo'].every(e => evs.includes(e));
  }, 40000);
  const hookReqs = requests.filter(r => r.url.startsWith('/hook'));
  ok('eventos ficha.emitida, retirada.criada e estoque.baixo entregues', waitEvents, JSON.stringify(hookReqs.map(r => r.headers['x-webhook-event'])));
  ok('entregas assinadas com HMAC-SHA256 correto', hookReqs.length >= 3 && hookReqs.every(r => {
    const esp = crypto.createHmac('sha256', 'segredo-e2e-123').update(r.body).digest('hex');
    return r.headers['x-webhook-signature'] === esp;
  }));
  ok('payload contém evento e dados', hookReqs.every(r => { try { const j = JSON.parse(r.body); return j.evento === r.headers['x-webhook-event'] && j.dados && typeof j.dados === 'object'; } catch { return false; } }));

  const retryReqs = () => requests.filter(r => r.url.startsWith('/retry'));
  const retryOk = await waitFor(() => retryReqs().length >= 2, 30000);
  ok('webhook com falha sofre nova tentativa via Hangfire', retryOk && retryReqs()[0].respondido === 500 && retryReqs()[1].respondido === 200, `tentativas=${retryReqs().length}`);

  const pg2 = await a.req('/integracao-api');
  for (const id of webhookIds) {
    const del = await a.postForm('/integracao-api/excluirwebhook', pg2.text, [['id', id]]);
    ok('cleanup webhook ' + id.slice(0, 8), del.status === 302);
  }

  console.log(`\n== Regressão webhooks: ${total} verificações, Falhas: ${falhas} ==`);
  server.close();
  process.exit(falhas === 0 ? 0 : 1);
})();
