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
  // BUG-058 (Onda 3): URL loopback/privada é rejeitada no cadastro (anti-SSRF) — comportamento correto.
  const nomeSsrf = 'E2E Webhook SSRF ' + Date.now();
  const chSsrf = await a.postForm('/integracao-api/criarwebhook', integ.text, [
    ['nome', nomeSsrf], ['url', 'http://127.0.0.1:9099/hook'], ['eventos', 'retirada.criada'], ['segredo', 'segredo-e2e-123']
  ]);
  const pgSsrf = await a.req('/integracao-api');
  ok('BUG-058 URL loopback rejeitada no cadastro', chSsrf.status === 302 && !pgSsrf.text.includes(nomeSsrf));
  // BUG-133: host que não resolve no DNS é rejeitado já no cadastro (antes só o literal era checado).
  const nomeDns = 'E2E Webhook DNS ' + Date.now();
  const chDns = await a.postForm('/integracao-api/criarwebhook', integ.text, [
    ['nome', nomeDns], ['url', 'https://host-inexistente-auditoria.invalid/hook'], ['eventos', 'retirada.criada'], ['segredo', 'segredo-e2e-123']
  ]);
  const pgDns = await a.req('/integracao-api');
  ok('BUG-133 host sem DNS é rejeitado no cadastro', chDns.status === 302 && !pgDns.text.includes(nomeDns));
  // URL pública real (example.com resolve para IP público): cadastro aceito; entrega é validada de novo no connect.
  const nome1 = 'E2E Webhook Pub ' + Date.now();
  const ch1 = await a.postForm('/integracao-api/criarwebhook', integ.text, [
    ['nome', nome1], ['url', 'https://example.com/hook'], ['eventos', 'retirada.criada'], ['segredo', 'segredo-e2e-123']
  ]);
  const pg1 = await a.req('/integracao-api');
  ok('webhook público criado e segredo exibido uma vez', ch1.status === 302 && pg1.text.includes('segredo-e2e-123'));
  const pg = pg1;
  const webhookIds = [];
  for (const bloco of pg.text.split('<tr>')) {
    if (bloco.includes(nome1)) {
      const m = bloco.match(new RegExp(`name="id" value="(${guidRe.source})"`));
      if (m) webhookIds.push(m[1]);
    }
  }
  ok('webhook público localizado na lista', webhookIds.length >= 1, JSON.stringify(webhookIds));

  // ficha.emitida
  {
    const emitPage = await a.req('/fichas/emitir');
    const modOpt = (emitPage.text.match(/<select[^>]*name="modeloId"[^>]*>([\s\S]*?)<\/select>/) || [])[1] || '';
    const modeloId = (modOpt.match(/value="([0-9a-f-]{36})"/) || [])[1];
    const emit = await a.postForm('/fichas/emitir', emitPage.text, [['funcionarioId', joao], ['modeloId', modeloId], ['baixar', 'true']]);
    ok('emissão de ficha para disparar webhook', emit.status === 200 && String(emit.headers.get('content-type') || '').includes('pdf'), `status=${emit.status}`);
  }

  // retirada.criada + estoque.baixo (funcionário temporário sem histórico:
  // com o R05, a Juliana do seed já tem todos os EPIs dentro do período)
  {
    const matriculaTemp = '96' + String(Date.now()).slice(-4);
    const grupoOpId = (funcsPage.text.match(/name="grupoId"[\s\S]*?<option value="([^"]*)">Operacionais/) || [])[1] || '';
    const crW = await a.postForm('/funcionarios/criar', funcsPage.text, [
      ['nome', 'ZZ Webhook Teste ' + matriculaTemp], ['matricula', matriculaTemp], ['email', 'zzhook' + matriculaTemp + '@empresa-a.com.br'],
      ['dataAdmissao', ''], ['setorId', ''], ['funcaoId', ''], ['centroCustoId', ''], ['centroCusto2Id', ''],
      ['grupoId', grupoOpId], ['tipoAcesso', 'Funcionario']
    ]);
    const alvoW = (crW.location.match(/editar\/([0-9a-fA-F-]{36})/) || [])[1] || juliana;
    // Setup: garantir saldo do protetor na Portaria (rodadas repetidas esgotam o seed -> R06).
    {
      const mov = await a.req('/movimentacoes/nova');
      const pjW = mov.text.match(/id="produtos-data">([\s\S]*?)<\/script>/);
      let prodsW = []; try { prodsW = JSON.parse(pjW ? pjW[1] : '[]'); } catch (_) {}
      const protW = prodsW.find(p => /Protetor Auricular/i.test(p.nome || ''));
      if (protW) {
        const formSetup = [['tipo', 'entrada'], ['armazemId', armazem], ['armazemDestinoId', ''], ['produtoId', protW.id],
          ['tamanhoId', protW.tamanhos[0].id], ['certificadoId', protW.certificados && protW.certificados.length ? protW.certificados[0].id : ''], ['quantidade', '10'], ['novaQuantidade', '10'], ['motivo', 'E2E webhook setup saldo']];
        await a.postForm('/movimentacoes/executar', mov.text, formSetup);
      }
    }
    const nova = await a.req(`/retiradas/nova?funcionarioId=${alvoW}&armazemId=${armazem}`);
    const bloco = nova.text.split('<tr>').find(b => b.includes('Protetor Auricular'));
    const pid = bloco ? (bloco.match(/name="item" value="([0-9a-f-]{36})"/) || [])[1] : null;
    const selTam = bloco ? (bloco.match(new RegExp(`<select[^>]*name="tamanho_${pid}"[^>]*>([\\s\\S]*?)<\\/select>`)) || [])[1] || '' : '';
    const tam = [...selTam.matchAll(/<option[^>]*value="([^"]+)"[^>]*>/g)].map(x => x[1]).find(v => v !== '');
    const selCert = bloco ? (bloco.match(new RegExp(`<select[^>]*name="certificado_${pid}"[^>]*>([\\s\\S]*?)<\\/select>`)) || [])[1] || '' : '';
    const cert = [...selCert.matchAll(/<option[^>]*value="([^"]+)"[^>]*>/g)].map(x => x[1]).find(v => v !== '') || '';
    ok('dados da retirada de Protetor', !!pid && !!tam, JSON.stringify({ pid, tam }));
    if (pid && tam) {
      const form = [['funcionarioId', alvoW], ['armazemId', armazem], ['observacao', 'E2E webhook retirada'], ['item', pid], [`tamanho_${pid}`, tam], [`quantidade_${pid}`, '1']];
      if (cert) form.push([`certificado_${pid}`, cert]);
      let r = await a.postForm('/retiradas/registrar', nova.text, form);
      if (!(r.status === 302 && r.location === '/retiradas')) {
        // R05 (período mínimo): se a Juliana já tem o protetor dentro do período,
        // tentar qualquer outro item não bloqueado do preparo dela.
        const blocosAlt = nova.text.split('<tr>').filter(b => /name="item"/.test(b) && !/Bloqueado \(R05\)/.test(b));
        for (const b2 of blocosAlt) {
          const pid2 = (b2.match(/name="item" value="([0-9a-f-]{36})"/) || [])[1];
          if (!pid2 || pid2 === pid) continue;
          const sel2 = (b2.match(new RegExp(`<select[^>]*name="tamanho_${pid2}"[^>]*>([\\s\\S]*?)<\\/select>`)) || [])[1] || '';
          const tam2 = [...sel2.matchAll(/<option[^>]*value="([^"]+)"[^>]*>/g)].map(x => x[1]).find(v => v !== '');
          if (!tam2) continue;
          const selC2 = (b2.match(new RegExp(`<select[^>]*name="certificado_${pid2}"[^>]*>([\\s\\S]*?)<\\/select>`)) || [])[1] || '';
          const cert2 = [...selC2.matchAll(/<option[^>]*value="([^"]+)"[^>]*>/g)].map(x => x[1]).find(v => v !== '') || '';
          const form2 = [['funcionarioId', alvoW], ['armazemId', armazem], ['observacao', 'E2E webhook retirada (fallback)'], ['item', pid2], [`tamanho_${pid2}`, tam2], [`quantidade_${pid2}`, '1']];
          if (cert2) form2.push([`certificado_${pid2}`, cert2]);
          r = await a.postForm('/retiradas/registrar', nova.text, form2);
          if (r.status === 302 && r.location === '/retiradas') break;
        }
      }
      ok('retirada registrada para disparar webhooks', r.status === 302 && r.location === '/retiradas', `status=${r.status} loc=${r.location}`);
    }
  }

  // BUG-058: com anti-SSRF, nenhum evento é entregue a loopback (correto). A entrega com
  // assinatura t=ts,v1=HMAC(ts.nonce.payload) e o retry são validados nos unitários
  // (WebhookSegurancaTests) e na entrega real requer destino público acessível.
  await sleep(3000);
  const hookReqs = requests.filter(r => r.url.startsWith('/hook'));
  ok('BUG-058 nenhuma entrega a loopback', hookReqs.length === 0, `recebidas=${hookReqs.length}`);

  const pg2 = await a.req('/integracao-api');
  for (const id of webhookIds) {
    const del = await a.postForm('/integracao-api/excluirwebhook', pg2.text, [['id', id]]);
    ok('cleanup webhook ' + id.slice(0, 8), del.status === 302);
  }

  console.log(`\n== Regressão webhooks: ${total} verificações, Falhas: ${falhas} ==`);
  server.close();
  process.exit(falhas === 0 ? 0 : 1);
})();
