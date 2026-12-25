// Teste de fluxos principais do NewWebEpi via HTTP (Node 24, sem dependências).
// Uso: node tests/e2e/fluxos-http.mjs
// Variáveis: EPI_BASE_A (padrão http://empresa-a.localhost:5080), EPI_BASE_B (http://empresa-b.localhost:5080)

const BASE_A = process.env.EPI_BASE_A || 'http://empresa-a.localhost:5080';
const BASE_B = process.env.EPI_BASE_B || 'http://empresa-b.localhost:5080';
let falhas = 0;

const ok = (desc, cond, extra = '') => {
  if (cond) console.log(`OK   ${desc}`);
  else { falhas++; console.log(`FAIL ${desc}${extra ? ' — ' + extra : ''}`); }
};
const token = html => (html.match(/name="__RequestVerificationToken"[^>]*value="([^"]+)"/) || [])[1] || '';
const toastErro = html => { const m = html.match(/<div class="toast error"><span>([\s\S]*?)<\/span>/); return m ? m[1].trim() : '(sem toast de erro)'; };
const guidRe = /[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}/;

class Sessao {
  constructor(base) { this.base = base; this.cookies = new Map(); this.nome = base; }
  async req(path, { method = 'GET', form, headers = {}, binary = false } = {}) {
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
    const res = await fetch(this.base + path, { method, headers: h, body, redirect: 'manual' });
    if (typeof res.headers.getSetCookie === 'function') {
      for (const sc of res.headers.getSetCookie()) {
        const par = sc.split(';')[0]; const i = par.indexOf('=');
        const k = par.slice(0, i).trim(); const v = par.slice(i + 1);
        if (!v || /expires=Thu, 01 Jan 1970/i.test(sc)) this.cookies.delete(k); else this.cookies.set(k, v);
      }
    }
    const base = { status: res.status, location: res.headers.get('location') || '', headers: res.headers };
    if (binary) { base.buf = Buffer.from(await res.arrayBuffer()); base.text = ''; return base; }
    base.text = await res.text();
    return base;
  }
  async login(usuario, senha) {
    const r = await this.req('/entrar');
    return this.req('/entrar', { form: [['__RequestVerificationToken', token(r.text)], ['Usuario', usuario], ['Senha', senha]] });
  }
  async postForm(path, pageHtml, extra, opts = {}) {
    return this.req(path, { form: [['__RequestVerificationToken', token(pageHtml)], ...extra], ...opts });
  }
}

const acharIdNaLinha = (html, contem, padrao) => {
  for (const bloco of html.split('<tr>')) {
    if (bloco.includes(contem)) { const m = bloco.match(padrao); if (m) return m[1]; }
  }
  return null;
};
const opcoesSelect = (html, nomeSelect) => {
  const m = html.match(new RegExp(`name="${nomeSelect}"[^>]*>([\\s\\S]*?)<\\/select>`));
  if (!m) return [];
  return [...m[1].matchAll(/<option[^>]*value="([^"]*)"[^>]*>/g)].map(x => x[1]).filter(Boolean);
};

const s = new Sessao(BASE_A);

// ---------- Login ----------
{
  const r = await s.login('admin', 'Admin@2026!');
  ok('Login admin empresa-a (302)', r.status === 302, `status=${r.status} loc=${r.location}`);
  const home = await s.req('/');
  ok('Dashboard acessível após login', home.status === 200 && home.text.includes('Dashboard'));
}

// ---------- Descoberta de dados do seed ----------
const funcPage = await s.req('/funcionarios');
const funcionarioId = acharIdNaLinha(funcPage.text, '>1001<', /\/funcionarios\/editar\/([0-9a-fA-F-]{36})/);
ok('Funcionário João Pedro (matrícula 1001) localizado', !!funcionarioId);

const armPage = await s.req('/armazens');
const armazemId = acharIdNaLinha(armPage.text, 'Portaria Central', /\/armazens\/detalhe\/([0-9a-fA-F-]{36})/);
ok('Armazém Portaria Central localizado', !!armazemId);

if (!funcionarioId || !armazemId) { console.log('Pré-condições não atendidas; encerrando.'); process.exit(1); }

// Funcionário temporário SEM histórico: com o R05 (período mínimo), o João do
// seed já tem todos os EPIs dentro do período e nenhuma retirada nova passa —
// o fluxo retirada→devolução precisa de alguém sem entregas anteriores.
let funcionarioFluxoId = funcionarioId;
{
  const matriculaTemp = '98' + String(Date.now()).slice(-4);
  const grupoOperacionais = (funcPage.text.match(/name="grupoId"[\s\S]*?<option value="([^"]*)">Operacionais/) || [])[1] || '';
  const cr = await s.postForm('/funcionarios/criar', funcPage.text, [
    ['nome', 'ZZ Fluxo Teste ' + matriculaTemp], ['matricula', matriculaTemp], ['email', 'zzfluxo' + matriculaTemp + '@empresa-a.com.br'],
    ['dataAdmissao', ''], ['setorId', ''], ['funcaoId', ''], ['centroCustoId', ''], ['centroCusto2Id', ''],
    ['grupoId', grupoOperacionais], ['tipoAcesso', 'Funcionario']
  ]);
  const novoId = (cr.location.match(/editar\/([0-9a-fA-F-]{36})/) || [])[1];
  if (novoId) { funcionarioFluxoId = novoId; console.log(`     → funcionário temporário ${matriculaTemp} (${novoId})`); }
  else console.log('     (aviso) não criou funcionário temporário; usando o do seed:', cr.status, cr.location);
}

// ---------- 1. Retirada ----------
{
  const nova = await s.req(`/retiradas/nova?funcionarioId=${funcionarioFluxoId}&armazemId=${armazemId}`);
  ok('GET /retiradas/nova com funcionário', nova.status === 200 && nova.text.includes('name="item"'));
  const blocos = nova.text.split('name="item"').slice(1);
  const candidatos = [];
  for (const b of blocos) {
    const mv = b.match(/value="([^"]+)"/); if (!mv) continue;
    const pid = mv[1];
    const marcado = /^[^>]*checked/.test(b);
    const bloqueado = b.includes('Bloqueado (R05)');
    const nome = (b.match(/class="cell-main">([^<]+)</) || [])[1] || '?';
    const selTam = b.match(/name="tamanho_[^"]+"[^>]*>([\s\S]*?)<\/select>/);
    const optsTam = selTam ? [...selTam[1].matchAll(/<option[^>]*value="([^"]*)"[^>]*>/g)].filter(x => x[1]).map(x => x[1]) : [];
    const tamSelEl = selTam ? selTam[1].match(/<option[^>]*value="([^"]+)"[^>]*selected/) : null;
    const selCert = b.match(/name="certificado_[^"]+"[^>]*>([\s\S]*?)<\/select>/);
    const optsCert = selCert ? [...selCert[1].matchAll(/<option[^>]*value="([^"]*)"[^>]*>/g)].filter(x => x[1]).map(x => x[1]) : [];
    const certSelEl = selCert ? selCert[1].match(/<option[^>]*value="([^"]+)"[^>]*selected/) : null;
    const qtd = (b.match(/name="quantidade_[^"]+"[^>]*value="([^"]*)"/) || [])[1] || '1';
    const nomeDec = nome.replace(/&#x([0-9A-Fa-f]+);/g, (_, h) => String.fromCharCode(parseInt(h, 16)));
    const semDevolucao = /Sem devolução/i.test(b) || /Máscara Respirat|Protetor Auricular/i.test(nomeDec);
    if (optsTam.length) candidatos.push({ pid, nome, marcado, bloqueado, semDevolucao, tamanho: tamSelEl ? tamSelEl[1] : optsTam[0], certificado: certSelEl ? certSelEl[1] : (optsCert[0] || ''), qtd });
  }
  // A regra R02 exige repor os EPIs vencidos: a página marca os devidos. Com o
  // R05 de período mínimo, um item já entregue há pouco é recusado — tentar os
  // candidatos um a um (devolvíveis primeiro) até um registrar.
  const ordenados = [...candidatos.filter(c => c.marcado && !c.bloqueado), ...candidatos.filter(c => !c.marcado && !c.bloqueado)]
    .sort((a, b2) => (a.semDevolucao === b2.semDevolucao ? 0 : a.semDevolucao ? 1 : -1));
  ok('Itens de retirada encontrados', ordenados.length > 0, JSON.stringify(candidatos.map(c => `${c.nome} (marcado=${c.marcado}, bloqueado=${c.bloqueado}, semDev=${c.semDevolucao})`)));
  const gruposTentativa = [];
  for (const c of ordenados.filter(x => !x.semDevolucao)) gruposTentativa.push([c]);
  const loteMarcados = ordenados.filter(c => c.marcado && !c.bloqueado);
  if (loteMarcados.length) gruposTentativa.push(loteMarcados);
  for (const c of ordenados) if (!gruposTentativa.some(g => g.some(x => x.pid === c.pid))) gruposTentativa.push([c]);
  let registrada = false;
  for (const escolhidos of gruposTentativa) {
    if (!escolhidos.length || registrada) continue;
    console.log(`     → retirada de: ${escolhidos.map(c => c.nome).join(', ')}`);
    const form = [['funcionarioId', funcionarioFluxoId], ['armazemId', armazemId], ['observacao', 'Teste automatizado']];
    for (const c of escolhidos) {
      form.push(['item', c.pid], ['tamanho_' + c.pid, c.tamanho], ['quantidade_' + c.pid, c.qtd]);
      if (c.certificado) form.push(['certificado_' + c.pid, c.certificado]);
    }
    const r = await s.postForm('/retiradas/registrar', nova.text, form);
    if (r.status === 302 && r.location.endsWith('/retiradas')) {
      registrada = true;
      ok('POST /retiradas/registrar → /retiradas', true, `status=${r.status} via=${escolhidos.map(c => c.pid).join(',')}`);
    } else {
      console.log('     erro retirada (tentativa):', toastErro((await s.req(r.location || '/retiradas/nova')).text));
    }
  }
  ok('POST /retiradas/registrar → /retiradas', registrada);
  if (registrada) {
    const lista = await s.req('/retiradas');
    ok('GET /retiradas após registro', lista.status === 200 && !lista.text.includes('toast error'));
  }
}

// ---------- 2. Devolução ----------
{
  const dev = await s.req(`/devolucoes/nova?funcionarioId=${funcionarioFluxoId}&armazemId=${armazemId}`);
  ok('GET /devolucoes/nova com funcionário', dev.status === 200);
  const checks = [...dev.text.matchAll(/name="sel" value="(\d+)"([^>]*)/g)];
  const livre = checks.find(c => !/disabled/.test(c[2]));
  ok('Item elegível para devolução', !!livre, `checks=${checks.length}`);
  if (livre) {
    const idx = livre[1];
    const val = nome => (dev.text.match(new RegExp(`name="${nome}_${idx}" value="([^"]*)"`)) || [])[1] || '';
    const produtoId = val('produto'), tamanhoId = val('tamanho'), certificadoId = val('certificado');
    const armzDest = opcoesSelect(dev.text, 'armazemId')[0] || armazemId;
    console.log(`     → devolução idx=${idx} produto=${produtoId} tamanho=${tamanhoId}`);
    const form = [['funcionarioId', funcionarioFluxoId], ['armazemId', armzDest], ['observacao', 'Teste automatizado'],
      ['sel', idx], ['produto_' + idx, produtoId], ['tamanho_' + idx, tamanhoId], ['quantidade_' + idx, '1']];
    if (certificadoId) form.push(['certificado_' + idx, certificadoId]);
    const r = await s.postForm('/devolucoes/registrar', dev.text, form);
    ok('POST /devolucoes/registrar → /devolucoes', r.status === 302 && r.location.endsWith('/devolucoes'), `status=${r.status} loc=${r.location}`);
    ok('GET /devolucoes após registro', (await s.req('/devolucoes')).status === 200);
  }
}

// ---------- 3. Troca ----------
// A troca usa o João do seed: ele tem saldo histórico elegível (o temporário
// já devolveu o único item e não teria o que trocar).
{
  const tro = await s.req(`/trocas/nova?funcionarioId=${funcionarioId}&armazemId=${armazemId}`);
  ok('GET /trocas/nova com funcionário', tro.status === 200);
  const checks = [...tro.text.matchAll(/name="sel" value="(\d+)"([^>]*)/g)];
  const livre = checks.find(c => !/disabled/.test(c[2]));
  const pj = tro.text.match(/id="produtos-data">([\s\S]*?)<\/script>/);
  let produtos = [];
  try { produtos = JSON.parse(pj ? pj[1] : '[]'); } catch (_) { }
  ok('Produtos disponíveis para troca', produtos.length > 0, `total=${produtos.length}`);
  if (livre && produtos.length) {
    const idx = livre[1];
    const devProduto = (tro.text.match(new RegExp(`name="devProduto_${idx}" value="([^"]*)"`)) || [])[1];
    const devTamanho = (tro.text.match(new RegExp(`name="devTamanho_${idx}" value="([^"]*)"`)) || [])[1];
    // BUG-051 (Onda 3): troca usando o tamanho FIXADO do funcionário p/ esse produto (sem R03),
    // lido da tela do funcionário; sem fixo, usa o tamanho devolvido.
    const edTam = await s.req(`/funcionarios/editar/${funcionarioId}?tab=tamanhos`);
    const selFix = (edTam.text.match(new RegExp(`<select[^>]*name="tamanho_${devProduto}"[^>]*>([\\s\\S]*?)</select>`)) || [])[1] || '';
    const tamFixoSel = (selFix.match(/<option[^>]*value="([^"]+)"[^>]*selected/) || [])[1];
    const novo = produtos.find(p => p.id === devProduto && p.tamanhos?.length)
      || produtos.find(p => p.tamanhos?.length);
    const tam = (tamFixoSel && novo?.tamanhos?.some(t => t.id === tamFixoSel)) ? tamFixoSel
      : (novo && novo.tamanhos.some(t => t.id === devTamanho)) ? devTamanho : novo?.tamanhos?.[0]?.id;
    if (novo && tam) {
      console.log(`     → troca idx=${idx} dev=${devProduto} novo=${novo.nome} (${novo.id})`);
      const devCert = (tro.text.match(new RegExp(`name="devCertificado_${idx}" value="([^"]*)"`)) || [])[1] || '';
      const form = [['funcionarioId', funcionarioId], ['armazemId', armazemId], ['observacao', 'Teste automatizado'],
        ['sel', idx], ['devProduto_' + idx, devProduto], ['devTamanho_' + idx, devTamanho], ['devCertificado_' + idx, devCert],
        ['novoProduto_' + idx, novo.id], ['novoTamanho_' + idx, tam], ['quantidade_' + idx, '1']];
      if (novo.certificados && novo.certificados.length) form.push(['novoCertificado_' + idx, (novo.certificados.find(c => c.id === devCert) || novo.certificados[0]).id]);
      const r = await s.postForm('/trocas/registrar', tro.text, form);
      ok('POST /trocas/registrar → /trocas', r.status === 302 && r.location.endsWith('/trocas'), `status=${r.status} loc=${r.location}`);
      ok('GET /trocas após registro', (await s.req('/trocas')).status === 200);
    } else {
      ok('Produto novo para troca encontrado', false);
    }
  }
}

// ---------- 4. Movimentação de estoque (entrada) ----------
{
  const mov = await s.req('/movimentacoes/nova');
  ok('GET /movimentacoes/nova', mov.status === 200);
  const pj = mov.text.match(/id="produtos-data">([\s\S]*?)<\/script>/);
  let produtos = [];
  try { produtos = JSON.parse(pj ? pj[1] : '[]'); } catch (_) { }
  const armOpts = [...mov.text.matchAll(/<option value="([0-9a-fA-F-]{36})"[^>]*>([^<]+)<\/option>/g)];
  const almox = armOpts.find(o => o[2].includes('Almoxarifado Central'));
  const prod = produtos.find(p => p.nome && p.nome.includes('Capacete') && p.tamanhos?.length) || produtos.find(p => p.tamanhos?.length);
  ok('Dados para movimentação (armazém + produto)', !!almox && !!prod);
  if (almox && prod) {
    console.log(`     → entrada de 5 × ${prod.nome} em ${almox[2]}`);
    const formMov = [['tipo', 'entrada'], ['armazemId', almox[1]], ['produtoId', prod.id], ['tamanhoId', prod.tamanhos[0].id], ['quantidade', '5'], ['motivo', 'Teste automatizado']];
    if (prod.certificados && prod.certificados.length === 1) formMov.push(['certificadoId', prod.certificados[0].id]);
    const r = await s.postForm('/movimentacoes/executar', mov.text, formMov);
    ok('POST /movimentacoes/executar → /movimentacoes', r.status === 302 && r.location.endsWith('/movimentacoes'), `status=${r.status} loc=${r.location}`);
    ok('GET /movimentacoes após registro', (await s.req('/movimentacoes')).status === 200);
  }
}

// ---------- 5. Fichas: editor, teste PDF, emissão, verificação, download ----------
{
  const fichas = await s.req('/fichas');
  const mid = (fichas.text.match(/\/fichas\/([0-9a-fA-F-]{36})\/editor/) || [])[1];
  ok('Modelo de ficha localizado', !!mid);
  if (mid) {
    const editor = await s.req(`/fichas/${mid}/editor`);
    ok('GET editor de ficha', editor.status === 200 && editor.text.includes('id="ficha-config"') && editor.text.includes('ficha-editor.js') && editor.text.includes('ficha-editor.js'));
    const secoes = [
      { tipo: 1, opcoes: { titulo: 'Ficha de Controle de EPI', mostrarLogo: true, mostrarCodigo: true } },
      { tipo: 2, opcoes: { campos: ['nome', 'matricula', 'funcao', 'setor', 'data_admissao'] } },
      { tipo: 5, opcoes: { colunas: ['produto', 'tamanho', 'data', 'qtd'], tipos: ['retirada', 'devolucao', 'troca'], agrupado: false, ordenacao: 'data_desc', mostrarHorario: true, mostrarRotulos: true } },
      { tipo: 6, opcoes: { assinantes: ['funcionario', 'supervisor'], rotuloFuncionario: 'Assinatura do Funcionário', rotuloSupervisor: 'Assinatura do Supervisor', mostrarData: true } }
    ];
    const r = await s.postForm(`/fichas/${mid}/editor`, editor.text, [
      ['nome', 'Ficha Smoke'], ['titulo', 'Ficha de Controle de EPI'], ['pagina', 'A4'], ['orientacao', 'Portrait'],
      ['margemSuperior', '36'], ['margemInferior', '36'], ['margemLateral', '36'],
      ['corPrimaria', '#127a3c'], ['corSecundaria', '#10273d'], ['fonte', 'Arial'], ['secoesJson', JSON.stringify(secoes)]
    ]);
    ok('POST salvar modelo de ficha → editor', r.status === 302 && r.location.includes(`/fichas/${mid}/editor`), `status=${r.status} loc=${r.location}`);
    const teste = await s.req(`/fichas/${mid}/teste-pdf`, { binary: true });
    ok('GET teste PDF retorna application/pdf com %PDF', teste.status === 200 && String(teste.headers.get('content-type')).includes('pdf') && teste.buf.subarray(0, 4).toString() === '%PDF', `status=${teste.status} ct=${teste.headers.get('content-type')}`);
    const emitirPage = await s.req('/fichas/emitir');
    const emit = await s.postForm('/fichas/emitir', emitirPage.text, [['funcionarioId', funcionarioId], ['modeloId', mid], ['baixar', 'true']], { binary: true });
    ok('POST /fichas/emitir retorna PDF', emit.status === 200 && String(emit.headers.get('content-type')).includes('pdf') && !!emit.buf && emit.buf.subarray(0, 4).toString() === '%PDF', `status=${emit.status} loc=${emit.location}`);
    if (emit.status !== 200) console.log('     erro emissão:', toastErro((await s.req('/fichas/emitir')).text));
    const emitidas = await s.req('/fichas/emitidas');
    const codigo = (emitidas.text.match(/\/fichas\/verificar\/([A-Za-z0-9-]+)/) || [])[1];
    const fichaId = (emitidas.text.match(/\/fichas\/download\/([0-9a-fA-F-]{36})/) || [])[1];
    ok('Ficha listada em Fichas Emitidas (código + download)', !!codigo && !!fichaId);
    if (codigo) {
      const ver = await s.req(`/fichas/verificar/${codigo}`);
      ok('GET /fichas/verificar/{codigo} confirma autenticidade', ver.status === 200 && ver.text.includes('autêntica') && ver.text.includes(codigo));
    }
    if (fichaId) {
      const dl = await s.req(`/fichas/download/${fichaId}`, { binary: true });
      ok('GET download da ficha emitida retorna PDF', dl.status === 200 && dl.buf.subarray(0, 4).toString() === '%PDF');
    }
  }
}

// ---------- 6. Exportação em segundo plano (Hangfire) ----------
{
  const rel = await s.req('/relatorios');
  const r = await s.postForm('/relatorios/agendar', rel.text, [['tipo', 'retiradas'], ['formato', '1']]);
  ok('POST /relatorios/agendar → /exportacoes', r.status === 302 && r.location.endsWith('/exportacoes'), `status=${r.status} loc=${r.location}`);
  let concluida = null;
  for (let i = 0; i < 45 && !concluida; i++) {
    await new Promise(res => setTimeout(res, 1000));
    const st = await s.req('/exportacoes/status', { headers: { 'X-Requested-With': 'fetch' } });
    if (st.status !== 200) continue;
    let json; try { json = JSON.parse(st.text); } catch (_) { continue; }
    const item = (json.itens || []).find(x => x.baixarUrl && (x.nomeArquivo || '').toLowerCase().endsWith('.xlsx'));
    if (item) concluida = item;
  }
  ok('Exportação XLSX concluída em background', !!concluida);
  if (concluida) {
    const dl = await s.req(concluida.baixarUrl, { binary: true });
    ok('Download da exportação retorna XLSX (PK)', dl.status === 200 && dl.buf.subarray(0, 2).toString() === 'PK', `status=${dl.status}`);
    const expPage = await s.req('/exportacoes');
    ok('GET /exportacoes lista o arquivo', expPage.status === 200 && expPage.text.includes(concluida.nomeArquivo));
  }
}

// ---------- 7. Integração de API (chave + consulta + isolamento) ----------
{
  const integ = await s.req('/integracao-api');
  const r = await s.postForm('/integracao-api/criarchave', integ.text, [['nome', 'Smoke API'], ['validadeDias', ''], ['ipsPermitidos', '']]);
  ok('POST /integracao-api/criarchave → /integracao-api', r.status === 302 && r.location.endsWith('/integracao-api'), `status=${r.status} loc=${r.location}`);
  const integ2 = await s.req('/integracao-api');
  const chave = ((integ2.text.match(/id="nova-chave"[^>]*>([^<]+)</) || [])[1] || '').trim();
  ok('Chave de API exibida uma vez', chave.startsWith('epi_'));
  if (chave) {
    const api = await fetch(BASE_A + '/api/v1/produtos?pageSize=5', { headers: { Authorization: `Bearer ${chave}` } });
    const json = await api.json().catch(() => ({}));
    ok('GET /api/v1/produtos com Bearer (200, items)', api.status === 200 && Array.isArray(json.items) && json.items.length > 0, `status=${api.status}`);
    const apiB = await fetch(BASE_B + '/api/v1/produtos', { headers: { Authorization: `Bearer ${chave}` } });
    ok('Chave da empresa-a rejeitada na empresa-b (401)', apiB.status === 401, `status=${apiB.status}`);
    const semChave = await fetch(BASE_A + '/api/v1/estoque');
    ok('GET /api/v1/estoque sem chave (401)', semChave.status === 401);
  }
}

// ---------- 8. Isolamento entre tenants (empresa-b) ----------
{
  const b = new Sessao(BASE_B);
  const login = await b.login('admin', 'Admin@2026!');
  ok('Login admin empresa-b (302)', login.status === 302, `status=${login.status} loc=${login.location}`);
  const fb = await b.req('/funcionarios');
  ok('empresa-b não vê funcionários da empresa-a', fb.status === 200 && !fb.text.includes('João Pedro') && !fb.text.includes('>1001<'));
  const pb = await b.req('/produtos');
  ok('empresa-b não vê produtos da empresa-a', pb.status === 200 && !pb.text.includes('Capacete de Segurança'));
}

console.log(`\n== Falhas: ${falhas} ==`);
process.exit(falhas === 0 ? 0 : 1);
