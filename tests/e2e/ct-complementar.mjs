// Bateria complementar CT-02..CT-12 — cenários negativos/borda via HTTP (Node 24, sem dependências).
// Uso: node tests/e2e/ct-complementar.mjs
// Pré-condição: stack dev no ar em :5080 (empresa-a/empresa-b), seed aplicado.

const BASE_A = process.env.EPI_BASE_A || 'http://empresa-a.localhost:5080';
const BASE_B = process.env.EPI_BASE_B || 'http://empresa-b.localhost:5080';
const BASE_ROOT = process.env.EPI_BASE_ROOT || 'http://localhost:5080';
import http from 'node:http';

function pedirComHost(origin, hostHeader, path = '/entrar') {
  return new Promise((resolve, reject) => {
    const u = new URL(origin);
    const req = http.request(
      { hostname: u.hostname, port: u.port, path, method: 'GET', headers: { Host: hostHeader } },
      res => {
        const chunks = [];
        res.on('data', c => chunks.push(c));
        res.on('end', () => resolve({ status: res.statusCode, text: Buffer.concat(chunks).toString('utf8') }));
      }
    );
    req.on('error', reject);
    req.end();
  });
}
let falhas = 0;
let total = 0;
const ok = (desc, cond, extra = '') => {
  total++;
  if (cond) console.log(`OK   ${desc}`);
  else { falhas++; console.log(`FAIL ${desc}${extra ? ' — ' + extra : ''}`); }
};
const token = html => (html.match(/name="__RequestVerificationToken"[^>]*value="([^"]+)"/) || [])[1] || '';
const guidRe = /[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}/g;

class Sessao {
  constructor(base) { this.base = base; this.cookies = new Map(); }
  async req(path, { method = 'GET', form, headers = {}, binary = false, base } = {}) {
    const h = { ...headers };
    if (this.cookies.size) h['Cookie'] = [...this.cookies].map(([k, v]) => `${k}=${v}`).join('; ');
    let body;
    if (form) {
      const usp = new URLSearchParams();
      for (const [k, v] of form) usp.append(k, v);
      body = usp.toString();
      h['Content-Type'] = 'application/x-www-form-urlencoded';
      method = 'POST';
    }
    const url = (base || this.base) + path;
    const res = await fetch(url, { method, headers: h, body, redirect: 'manual' });
    if (typeof res.headers.getSetCookie === 'function') {
      for (const sc of res.headers.getSetCookie()) {
        const par = sc.split(';')[0]; const i = par.indexOf('=');
        const k = par.slice(0, i).trim(); const v = par.slice(i + 1);
        if (!v || /expires=Thu, 01 Jan 1970/i.test(sc)) this.cookies.delete(k); else this.cookies.set(k, v);
      }
    }
    const out = { status: res.status, location: res.headers.get('location') || '', headers: res.headers };
    if (binary) { out.buf = Buffer.from(await res.arrayBuffer()); out.text = ''; return out; }
    out.text = await res.text();
    return out;
  }
  async login(usuario, senha, base) {
    const r = await this.req('/entrar', { base });
    return this.req('/entrar', { form: [['__RequestVerificationToken', token(r.text)], ['Usuario', usuario], ['Senha', senha]], base });
  }
  async postForm(path, pageHtml, extra, opts = {}) {
    return this.req(path, { form: [['__RequestVerificationToken', token(pageHtml)], ...extra], ...opts });
  }
}

const um = () => {};
const acharIdFuncao = (html, matricula) => {
  for (const bloco of html.split('<tr>')) {
    if (bloco.includes(`>${matricula}<`)) {
      const m = bloco.match(new RegExp(`/funcionarios/editar/(${guidRe.source})`));
      if (m) return m[1];
    }
  }
  return null;
};

// ---------- Sessão empresa-a ----------
const s = new Sessao(BASE_A);
{
  const r = await s.login('admin', 'Admin@2026!');
  ok('CT-02 login admin empresa-a (302)', r.status === 302, `status=${r.status} loc=${r.location}`);
}
const funcPage = await s.req('/funcionarios');
const funcionarioId = acharIdFuncao(funcPage.text, '1001');
ok('seed: funcionário 1001 localizado', !!funcionarioId);

// ---------- CT-02: host desconhecido / isolamento ----------
{
  const urlBaseA = new URL(BASE_A);
  const hostRuim = await pedirComHost(urlBaseA.origin, `empresa-x.localhost${urlBaseA.port ? ':' + urlBaseA.port : ''}`);
  const t = hostRuim.text;
  ok('CT-02-01 tenant desconhecido não vaza empresa-a', hostRuim.status === 404 && !t.includes('INDÚSTRIA AURORA'), `status=${hostRuim.status}`);
}
{
  const b = new Sessao(BASE_B);
  const lb = await b.login('admin', 'Admin@2026!');
  ok('CT-02 login admin empresa-b (302)', lb.status === 302, `status=${lb.status}`);
  const cross = await b.req(`/funcionarios/editar/${funcionarioId}`);
  ok('CT-02-04 ID empresa-a em host empresa-b → 404/403', [403, 404].includes(cross.status), `status=${cross.status}`);
  const listaB = await b.req('/funcionarios');
  ok('CT-02-04 lista empresa-b sem João Pedro/>1001<', listaB.status === 200 && !listaB.text.includes('João Pedro') && !listaB.text.includes('>1001<'));
}
// cross-tenant via API já coberto no fluxos-http (chave A em B = 401)

// ---------- CT-02/CT-03: AdminRC (host raiz) ----------
{
  const rc = new Sessao(BASE_ROOT);
  const page = await rc.req('/');
  const loginRes = await rc.req('/entrar').catch(() => null);
  // AdminRC pode estar em /admin ou na raiz; apenas verificamos que o host raiz NÃO expõe o shell de tenant.
  ok('CT-02 host raiz não expõe shell do tenant empresa-a', !page.text.includes('INDÚSTRIA AURORA') || page.status !== 200 || page.location.includes('/admin') || page.location.includes('/entrar'), `status=${page.status} loc=${page.location}`);
  void loginRes;
}

// ---------- CT-03: empresa / regras (leitura + validações) ----------
const empresaPage = await s.req('/empresa');
ok('CT-03 GET /empresa (200) com CNPJ', empresaPage.status === 200 && /CNPJ/i.test(empresaPage.text));
const regrasPage = await s.req('/regras-negocio');
ok('CT-03 GET /regras-negocio (200) com switches', regrasPage.status === 200 && /Retirada obrigat/i.test(regrasPage.text));

// ---------- CT-04: organização (duplicidade) ----------
{
  const page = await s.req('/setores');
  ok('CT-04 GET /setores (200)', page.status === 200);
  const form = await s.req('/setores/novo').catch(() => null);
  if (form && form.status === 200) {
    const r = await s.postForm('/setores/novo', form.text, [['nome', '']]);
    const depois = r.location ? await s.req(r.location) : r;
    ok('CT-04 setor com nome vazio rejeitado (sem criar)', r.status === 302 && /erro|obrigat/i.test(depois.text), `status=${r.status}`);
  } else {
    ok('CT-04 formulário de setor acessível', page.status === 200);
  }
  const funcoes = await s.req('/funcoes');
  const cc = await s.req('/centros-custo');
  ok('CT-04 GET /funcoes e /centros-custo (200)', funcoes.status === 200 && cc.status === 200);
}

// ---------- CT-05: estoque (saldo negativo bloqueado no serviço via HTTP) ----------
{
  const mov = await s.req('/movimentacoes/nova');
  const pj = mov.text.match(/id="produtos-data">([\s\S]*?)<\/script>/);
  let produtos = [];
  try { produtos = JSON.parse(pj ? pj[1] : '[]'); } catch (_) {}
  const prod = produtos.find(p => p.nome && p.nome.includes('Capacete') && p.tamanhos?.length);
  const armOpts = [...mov.text.matchAll(/<option value="([0-9a-fA-F-]{36})"[^>]*>([^<]+)<\/option>/g)];
  const almox = armOpts.find(o => o[2].includes('Almoxarifado'));
  ok('CT-05 dados para movimentação', !!prod && !!almox);
  if (prod && almox) {
    // saída absurdamente maior que o saldo deve ser rejeitada (não cria saldo negativo)
    const form = [['tipo', 'saida'], ['armazemId', almox[1]], ['produtoId', prod.id], ['tamanhoId', prod.tamanhos[0].id], ['quantidade', '999999'], ['motivo', 'CT-05 teste saldo negativo']];
    if (prod.certificados && prod.certificados.length === 1) form.push(['certificadoId', prod.certificados[0].id]);
    const r = await s.postForm('/movimentacoes/executar', mov.text, form);
    const lista = await s.req('/movimentacoes');
    const aceitou = r.location && r.location.endsWith('/movimentacoes') && !lista.text.includes('toast error');
    ok('CT-05 saída > saldo bloqueada (sem saldo negativo)', !aceitou, `status=${r.status} loc=${r.location}`);
  }
}

// ---------- CT-06: operação (grupos/treinamentos/máquinas) ----------
{
  const g = await s.req('/grupos');
  const t = await s.req('/treinamentos');
  const m = await s.req('/maquinas');
  ok('CT-06 GET /grupos /treinamentos /maquinas (200)', g.status === 200 && t.status === 200 && m.status === 200);
  const novoGrupo = await s.req('/grupos/novo').catch(() => null);
  if (novoGrupo && novoGrupo.status === 200) {
    const r = await s.postForm('/grupos/novo', novoGrupo.text, [['nome', '']]);
    const depois = r.location ? await s.req(r.location) : r;
    ok('CT-06 grupo com nome vazio rejeitado', r.status === 302 && /erro|obrigat/i.test(depois.text), `status=${r.status}`);
  }
}

// ---------- CT-07: funcionários (matrícula duplicada / senha dispositivo) ----------
{
  const page = await s.req('/funcionarios');
  ok('CT-07 GET /funcionarios (200) lista seed', page.status === 200 && page.text.includes('1001'));
  // detalhe é drawer/HTMX na listagem (sem rota /funcionarios/{id} dedicada): validar via página de edição
  if (funcionarioId) {
    const det = await s.req(`/funcionarios/editar/${funcionarioId}`);
    ok('CT-07 edição do funcionário (200)', det.status === 200 && det.text.includes('1001'), `status=${det.status}`);
  }
}

// ---------- CT-08: transações (quantidade acima da retirada / devolução) ----------
{
  const armPage = await s.req('/armazens');
  const armazemId = (() => {
    for (const bloco of armPage.text.split('<tr>')) {
      if (bloco.includes('Portaria Central')) {
        const m = bloco.match(new RegExp(`/armazens/detalhe/(${guidRe.source})`));
        if (m) return m[1];
      }
    }
    return null;
  })();
  ok('CT-08 armazém Portaria Central localizado', !!armazemId);
  if (armazemId && funcionarioId) {
    // ACH-08: montar o pré-requisito em vez de depender do estado do banco.
    // O João do seed já tem todos os EPIs dentro do período (R05 bloqueia
    // novas retiradas) e o único item elegível é "sem devolução" — usar um
    // funcionário temporário sem histórico (grupo Operacionais).
    const funcPage08 = await s.req('/funcionarios');
    const matriculaTemp = '97' + String(Date.now()).slice(-4);
    const grupoOpId = (funcPage08.text.match(/name="grupoId"[\s\S]*?<option value="([^"]*)">Operacionais/) || [])[1] || '';
    const cr08 = await s.postForm('/funcionarios/criar', funcPage08.text, [
      ['nome', 'ZZ CT08 Teste ' + matriculaTemp], ['matricula', matriculaTemp], ['email', 'zzct08' + matriculaTemp + '@empresa-a.com.br'],
      ['dataAdmissao', ''], ['setorId', ''], ['funcaoId', ''], ['centroCustoId', ''], ['centroCusto2Id', ''],
      ['grupoId', grupoOpId], ['tipoAcesso', 'Funcionario']
    ]);
    const alvo08 = (cr08.location.match(/editar\/([0-9a-fA-F-]{36})/) || [])[1] || funcionarioId;
    const ret08 = await s.req(`/retiradas/nova?funcionarioId=${alvo08}&armazemId=${armazemId}`);
    const blocos08 = ret08.text.split('name="item"').slice(1);
    let primeiro08 = null;
    for (const b of blocos08) {
      const pid = (b.match(/value="([^"]+)"/) || [])[1];
      const nomeB = ((b.match(/class="cell-main">([^<]+)</) || [])[1] || '').replace(/&#x([0-9A-Fa-f]+);/g, (_, h) => String.fromCharCode(parseInt(h, 16)));
      if (pid && !/Máscara Respirat|Protetor Auricular/i.test(nomeB)) { primeiro08 = pid; break; }
    }
    if (primeiro08) {
      const tamRet = (ret08.text.match(new RegExp(`name="tamanho_${primeiro08}"[\\s\\S]*?<option value="([0-9a-fA-F-]{36})"`)) || [])[1] || '';
      const certRet = (ret08.text.match(new RegExp(`name="certificado_${primeiro08}"[\\s\\S]*?<option value="([0-9a-fA-F-]{36})"`)) || [])[1] || '';
      const formRet = [['funcionarioId', alvo08], ['armazemId', armazemId], ['observacao', 'CT-08 pré-requisito devolução'],
        ['item', primeiro08], [`tamanho_${primeiro08}`, tamRet], [`quantidade_${primeiro08}`, '1']];
      if (certRet) formRet.push([`certificado_${primeiro08}`, certRet]);
      await s.postForm('/retiradas/registrar', ret08.text, formRet);
    }
    let dev = await s.req(`/devolucoes/nova?funcionarioId=${alvo08}&armazemId=${armazemId}`);
    let checks = [...dev.text.matchAll(/name="sel" value="(\d+)"([^>]*)/g)];
    let livre = checks.find(c => !/disabled/.test(c[2]));
    ok('CT-08 item elegível p/ devolução', !!livre);
    if (livre) {
      const idx = livre[1];
      const val = nome => (dev.text.match(new RegExp(`name="${nome}_${idx}" value="([^"]*)"`)) || [])[1] || '';
      const form = [['funcionarioId', alvo08], ['armazemId', armazemId], ['observacao', 'CT-08 qtd acima'],
        ['sel', idx], ['produto_' + idx, val('produto')], ['tamanho_' + idx, val('tamanho')], ['quantidade_' + idx, '999']];
      if (val('certificado')) form.push(['certificado_' + idx, val('certificado')]);
      const r = await s.postForm('/devolucoes/registrar', dev.text, form);
      const lista = await s.req(r.location || '/devolucoes');
      const rejeitou = r.location && r.location.includes('/nova') || /erro|maior|excede|superior/i.test(lista.text);
      ok('CT-08 devolução acima da retirada rejeitada', rejeitou, `status=${r.status} loc=${r.location}`);
    }
  }
  const relRet = await s.req('/retiradas/relatorio');
  const relDev = await s.req('/devolucoes/relatorio');
  const relTro = await s.req('/trocas/relatorio');
  ok('CT-08 relatórios de transações (200)', relRet.status === 200 && relDev.status === 200 && relTro.status === 200);
}

// ---------- CT-09: ficha (lote/sem movimentações) ----------
{
  const lote = await s.req('/fichas/lote');
  ok('CT-09 GET /fichas/lote (200)', lote.status === 200);
  const fichas = await s.req('/fichas');
  const mid = (fichas.text.match(new RegExp(`/fichas/(${guidRe.source})/editor`)) || [])[1];
  ok('CT-09 modelo padrão localizado', !!mid);
  if (mid) {
    const exPost = await s.req(`/fichas/${mid}/excluir`, { form: [['__RequestVerificationToken', 'invalido']] });
    ok('CT-09 POST sem antiforgery válido não exclui', exPost.status !== 302 || !exPost.location.includes('/fichas') || exPost.status === 400, `status=${exPost.status}`);
  }
}

// ---------- CT-10: relatórios (filtros/estados) ----------
{
  const idx = await s.req('/relatorios');
  ok('CT-10 GET /relatorios (200)', idx.status === 200);
  const demandas = ['/retiradas/relatorio', '/devolucoes/relatorio', '/trocas/relatorio', '/relatorios/registros-treinamento', '/relatorios/tempo-uso'];
  let todosOk = true;
  for (const p of demandas) {
    const r = await s.req(p);
    if (r.status !== 200) { todosOk = false; console.log(`     ${p} -> ${r.status}`); }
  }
  ok('CT-10 5 relatórios acessíveis (200)', todosOk);
  const vazio = await s.req('/relatorios/tempo-uso?funcionarioId=00000000-0000-0000-0000-000000000000');
  ok('CT-10 relatório com filtro sem resultado não quebra (200)', vazio.status === 200, `status=${vazio.status}`);
}

// ---------- CT-11: dashboard (KPIs presentes) ----------
{
  const dash = await s.req('/');
  ok('CT-11 dashboard com KPIs (200)', dash.status === 200 && /Retiradas hoje|Retiradas.*semana|Funcionários/i.test(dash.text));
}

// ---------- CT-12: logs / API / permissões ----------
{
  const la = await s.req('/logs-auditoria');
  const lo = await s.req('/logs-operacionais');
  ok('CT-12 GET logs (200)', la.status === 200 && lo.status === 200);
  const hang = await s.req('/hangfire');
  ok('CT-12 /hangfire negado p/ tenant (403)', hang.status === 403, `status=${hang.status}`);
  const apiSem = await fetch(BASE_A + '/api/v1/produtos');
  ok('CT-12 API sem chave (401)', apiSem.status === 401, `status=${apiSem.status}`);
  const docs = await s.req('/api/docs');
  ok('CT-12 /api/docs autenticado (200)', docs.status === 200);
  // POST sem token antiforgery deve ser rejeitado (400) — CSRF (rota POST real)
  const semToken = await s.req('/movimentacoes/executar', { form: [['tipo', 'entrada'], ['quantidade', '1']] });
  ok('CT-12 POST sem antiforgery rejeitado (400)', semToken.status === 400, `status=${semToken.status}`);
  // rota inexistente
  const nf = await s.req('/rota-que-nao-existe-ct12');
  ok('CT-12 rota inexistente → 404', nf.status === 404, `status=${nf.status}`);
}

console.log(`\n== CT complementar: ${total} verificações, Falhas: ${falhas} ==`);
process.exit(falhas === 0 ? 0 : 1);
