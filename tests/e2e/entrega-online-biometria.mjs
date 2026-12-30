// E2E do Ponto de Entrega com confirmação facial (stub de desenvolvimento).
// Uso: node tests/e2e/entrega-online-biometria.mjs
// Requer stack dev no ar (http://empresa-a.localhost:5080), ambiente Development e FaceEngine stub
// (FaceEngine:UseStub=true no web OU FACE_ENGINE_ALLOW_STUB=1 no container).
// Com o motor real (DeepFace) este script falha de propósito nos frames sintéticos/DEV_*.
const BASE = process.env.EPI_BASE_A || 'http://empresa-a.localhost:5080';
let falhas = 0;
let admin = null;
let pontoId = null;

const ok = (desc, cond, extra = '') => {
  if (cond) console.log(`OK   ${desc}`);
  else { falhas++; console.log(`FAIL ${desc}${extra ? ' — ' + extra : ''}`); }
};
const token = html => (html.match(/name="__RequestVerificationToken"[^>]*value="([^"]+)"/) || [])[1] || '';
const guidRe = /[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}/;
const b64 = texto => Buffer.from(texto, 'utf8').toString('base64');
const framesOk = [b64('frame-a'), b64('frame-b'), b64('frame-c')];
const framesLivenessFail = [b64('DEV_LIVENESS_FAIL'), b64('frame-b'), b64('frame-c')];
const dec = s => (s || '')
  .replace(/&#x([0-9a-fA-F]+);/g, (_, h) => String.fromCodePoint(parseInt(h, 16)))
  .replace(/&#(\d+);/g, (_, d) => String.fromCodePoint(parseInt(d, 10)))
  .replace(/&quot;/g, '"').replace(/&#39;/g, "'").replace(/&lt;/g, '<').replace(/&gt;/g, '>').replace(/&amp;/g, '&');

class Sessao {
  constructor(base) { this.base = base; this.cookies = new Map(); }
  headers(extra = {}) {
    const h = { ...extra };
    if (this.cookies.size) h['Cookie'] = [...this.cookies].map(([k, v]) => `${k}=${v}`).join('; ');
    return h;
  }
  absorver(res) {
    if (typeof res.headers.getSetCookie === 'function') {
      for (const sc of res.headers.getSetCookie()) {
        const par = sc.split(';')[0]; const i = par.indexOf('=');
        const k = par.slice(0, i).trim(); const v = par.slice(i + 1);
        if (!v || /expires=Thu, 01 Jan 1970/i.test(sc)) this.cookies.delete(k); else this.cookies.set(k, v);
      }
    }
  }
  async req(path, { method = 'GET', form, headers = {} } = {}) {
    const h = this.headers(headers);
    let body;
    if (form) {
      const usp = new URLSearchParams();
      for (const [k, v] of form) usp.append(k, v);
      body = usp.toString();
      h['Content-Type'] = 'application/x-www-form-urlencoded';
      method = 'POST';
    }
    const res = await fetch(this.base + path, { method, headers: h, body, redirect: 'manual' });
    this.absorver(res);
    return { status: res.status, location: res.headers.get('location') || '', headers: res.headers, text: await res.text() };
  }
  async postJson(path, obj, tokenValue) {
    const h = this.headers({
      'Content-Type': 'application/json', 'Accept': 'application/json', 'X-Requested-With': 'fetch',
      'RequestVerificationToken': tokenValue || ''
    });
    const res = await fetch(this.base + path, { method: 'POST', headers: h, body: JSON.stringify(obj), redirect: 'manual' });
    this.absorver(res);
    const text = await res.text();
    let json = null; try { json = JSON.parse(text); } catch (_) { }
    return { status: res.status, json, text };
  }
  async login(usuario, senha) {
    const r = await this.req('/entrar');
    return this.req('/entrar', { form: [['__RequestVerificationToken', token(r.text)], ['Usuario', usuario], ['Senha', senha]] });
  }
  async postForm(path, pageHtml, extra) {
    return this.req(path, { form: [['__RequestVerificationToken', token(pageHtml)], ...extra] });
  }
}

function parseItensPreparo(html) {
  const blocos = html.split('name="item"').slice(1);
  const itens = [];
  for (const b of blocos) {
    const mv = b.match(/value="([^"]+)"/); if (!mv) continue;
    const pid = mv[1];
    const marcado = /^[^>]*checked/.test(b);
    const bloqueado = b.includes('Bloqueado (R05)');
    const nome = (b.match(/class="cell-main">([^<]+)</) || [])[1] || '?';
    const selTam = b.match(/name="tamanho_[^"]+"[^>]*>([\s\S]*?)<\/select>/);
    const optsTam = selTam ? [...selTam[1].matchAll(/<option[^>]*value="([^"]*)"[^>]*>/g)].map(x => x[1]).filter(Boolean) : [];
    const tamSel = selTam ? selTam[1].match(/<option[^>]*value="([^"]+)"[^>]*selected/) : null;
    const selCert = b.match(/name="certificado_[^"]+"[^>]*>([\s\S]*?)<\/select>/);
    const optsCert = selCert ? [...selCert[1].matchAll(/<option[^>]*value="([^"]*)"[^>]*>/g)].map(x => x[1]).filter(Boolean) : [];
    const certSel = selCert ? selCert[1].match(/<option[^>]*value="([^"]+)"[^>]*selected/) : null;
    const qtd = (b.match(/name="quantidade_[^"]+"[^>]*value="([^"]*)"/) || [])[1] || '1';
    if (optsTam.length) itens.push({ pid, nome, marcado, bloqueado, tamanho: tamSel ? tamSel[1] : optsTam[0], certificado: certSel ? certSel[1] : (optsCert[0] || ''), qtd });
  }
  return itens;
}

async function prepararEntrega(session, funcId, { quantidadeOverride = null, observacao = 'E2E Ponto de Entrega' } = {}) {
  const page = await session.req(`/entrega/preparar?funcionarioId=${funcId}`);
  if (page.status !== 200) return { ok: false, page, motivo: `GET preparar status=${page.status} loc=${page.location}` };
  const candidatos = parseItensPreparo(page.text);
  let escolhidos = candidatos.filter(c => c.marcado && !c.bloqueado);
  if (escolhidos.length === 0) {
    const alt = candidatos.find(c => !c.bloqueado);
    if (alt) escolhidos = [alt];
  }
  if (escolhidos.length === 0) return { ok: false, page, motivo: 'sem itens disponíveis para preparo' };
  const form = [['funcionarioId', funcId], ['observacao', observacao]];
  escolhidos.forEach((c, idx) => {
    const qtd = quantidadeOverride != null && idx === 0 ? String(quantidadeOverride) : c.qtd;
    form.push(['item', c.pid], ['tamanho_' + c.pid, c.tamanho], ['quantidade_' + c.pid, qtd]);
    if (c.certificado) form.push(['certificado_' + c.pid, c.certificado]);
  });
  const r = await session.postForm('/entrega/preparar', page.text, form);
  const m = r.location.match(new RegExp(`/entrega/(${guidRe.source})/confirmar`));
  return { ok: r.status === 302 && !!m, status: r.status, location: r.location, pageToken: token(page.text), escolhidos, entregaId: m ? m[1] : null };
}

async function abrirConfirmacao(session, entregaId) {
  const page = await session.req(`/entrega/${entregaId}/confirmar`);
  if (page.status !== 200) return { ok: false, page, status: page.status, location: page.location };
  const dataMatch = page.text.match(/<script id="entrega-data" type="application\/json">([\s\S]*?)<\/script>/);
  let data = {}; try { data = JSON.parse(dataMatch ? dataMatch[1] : '{}'); } catch (_) { }
  // BUG-087: o GET não cria desafio; POST /desafio cria (1 por início de captura).
  if (data.podeFacial && data.urlDesafio) {
    const d = await session.postJson(data.urlDesafio, {}, token(page.text));
    if (d.status === 200 && d.json?.desafioId) data.desafioId = d.json.desafioId;
  }
  return { ok: true, page, data, token: token(page.text) };
}

async function buscarFuncionarioId(pageHtml, matricula) {
  for (const bloco of pageHtml.split('<tr>')) {
    if (bloco.includes(`>${matricula}<`)) {
      const m = bloco.match(/\/funcionarios\/editar\/([0-9a-fA-F-]{36})/);
      if (m) return m[1];
    }
  }
  return null;
}

try {
  admin = new Sessao(BASE);
  const login = await admin.login('admin', 'Admin@2026!');
  ok('Login admin empresa-a (302)', login.status === 302, `status=${login.status} loc=${login.location}`);
  if (login.status !== 302) throw new Error('login admin falhou');

  // Configura parâmetros para o fluxo.
  const bioPage = await admin.req('/biometria');
  ok('GET /biometria (admin)', bioPage.status === 200, `status=${bioPage.status}`);
  const cfg = await admin.postForm('/biometria/config', bioPage.text, [
    ['exigirConfirmacao', 'true'], ['limiarSimilaridade', '85'], ['exigirVivacidade', 'true'],
    ['permitirFallbackSenha', 'true'], ['permitirFallbackSupervisor', 'true']
  ]);
  ok('Configuração com ExigirConfirmacao e fallbacks (302)', cfg.status === 302, `status=${cfg.status}`);

  // Ponto de entrega + código de pareamento.
  const armazemId = (bioPage.text.match(/<option value="([^"]+)">Portaria Central/) || [])[1];
  const nomePonto = 'Posto Entrega E2E ' + Date.now();
  const criarPonto = await admin.postForm('/biometria/pontos/salvar', bioPage.text, [['nome', nomePonto], ['armazemId', armazemId || '']]);
  ok('Cria ponto de entrega (302)', criarPonto.status === 302, `status=${criarPonto.status}`);
  const pontosPage = await admin.req('/biometria');
  const blocoPonto = pontosPage.text.split('data-ponto-id=').find(b => b.includes(nomePonto));
  pontoId = blocoPonto ? (blocoPonto.match(guidRe) || [])[0] : null;
  ok('Ponto de entrega listado', !!pontoId, `pontoId=${pontoId}`);
  if (!pontoId) throw new Error('ponto de entrega não criado');
  const gerar = await admin.postForm(`/biometria/pontos/${pontoId}/codigo`, pontosPage.text, []);
  ok('Gera código de pareamento (302)', gerar.status === 302, `status=${gerar.status}`);
  const codigoPage = await admin.req('/biometria');
  const codigo = (codigoPage.text.match(/id="codigo-pareamento-valor"[^>]*>\s*([A-Z0-9-]+)/) || [])[1] || '';
  ok('Código de pareamento capturado', /^[0-9A-F]{4}-[0-9A-F]{4}-[0-9A-F]{4}-[0-9A-F]{4}$/.test(codigo), `codigo=${codigo}`);

  // Funcionários do seed.
  const funcsPage = await admin.req('/funcionarios');
  const joaoId = await buscarFuncionarioId(funcsPage.text, '1001');
  const carlosId = await buscarFuncionarioId(funcsPage.text, '1003');
  ok('Funcionários João (1001) e Carlos (1003) localizados', !!joaoId && !!carlosId);

  const rotaLegada = await admin.req(`/retiradas/nova?funcionarioId=${joaoId}`);
  ok('Rota legada de retirada redireciona para /entrega com a flag ligada (302)',
    rotaLegada.status === 302 && rotaLegada.location.endsWith('/entrega'),
    `status=${rotaLegada.status} loc=${rotaLegada.location}`);
  const paginaToken = await admin.req('/biometria');
  const registroLegado = await admin.postForm('/retiradas/registrar', paginaToken.text, [
    ['funcionarioId', joaoId], ['armazemId', armazemId || '00000000-0000-0000-0000-000000000000']
  ]);
  ok('POST legado /retiradas/registrar redireciona para /entrega com a flag ligada (302)',
    registroLegado.status === 302 && registroLegado.location.endsWith('/entrega'),
    `status=${registroLegado.status} loc=${registroLegado.location}`);

  // Garante biometria ativa do João e senha do dispositivo.
  const bioJoao = await admin.req(`/biometria?funcionarioId=${joaoId}`);
  const captura = await admin.postJson(`/biometria/${joaoId}/capturar`, { consentimentoAceito: true, consentimentoVersao: '1.0', frames: framesOk }, token(bioJoao.text));
  ok('Biometria do João cadastrada (200)', captura.status === 200 && captura.json && captura.json.ok === true, `status=${captura.status} body=${captura.text.slice(0, 120)}`);
  const editarAcesso = await admin.req(`/funcionarios/editar/${joaoId}?tab=acesso`);
  const senhaDisp = await admin.postForm('/funcionarios/salvardispositivo', editarAcesso.text, [['id', joaoId], ['senhaDispositivo', 'abc123']]);
  ok('Senha do dispositivo do João definida (302)', senhaDisp.status === 302, `status=${senhaDisp.status} loc=${senhaDisp.location}`);

  // Tablet: parear + login + fila.
  const tablet = new Sessao(BASE);
  const parearGet = await tablet.req('/entrega/parear');
  ok('GET /entrega/parear (200)', parearGet.status === 200);
  const parearPost = await tablet.req('/entrega/parear', { form: [['__RequestVerificationToken', token(parearGet.text)], ['codigo', codigo]] });
  ok('Pareamento grava cookie do posto e redireciona ao login (302)',
    parearPost.status === 302 && parearPost.location.includes('/entrar') && tablet.cookies.has('epi_ponto_entrega'),
    `status=${parearPost.status} loc=${parearPost.location}`);
  const loginTablet = await tablet.login('admin', 'Admin@2026!');
  ok('Login operador no tablet (302)', loginTablet.status === 302, `status=${loginTablet.status}`);
  const fila0 = await tablet.req('/entrega');
  ok('GET /entrega autenticado e pareado (200)', fila0.status === 200 && fila0.text.includes('Entregas pendentes'), `status=${fila0.status} loc=${fila0.location}`);

  // 1) Preparar + conferir + facial aprovada + comprovante.
  const prep1 = await prepararEntrega(tablet, joaoId);
  ok('Preparar entrega do João cria sessão e redireciona p/ confirmação', prep1.ok, prep1.motivo || `status=${prep1.status} loc=${prep1.location}`);
  if (!prep1.ok) throw new Error('preparo 1 falhou: ' + (prep1.motivo || prep1.location));
  const m1 = prep1.location.match(new RegExp(`/entrega/(${guidRe.source})/confirmar`));
  const entrega1 = m1[1];
  await tablet.req('/entrega'); // mantém fila atualizada

  const conf1 = await abrirConfirmacao(tablet, entrega1);
  ok('GET confirmação da entrega (200)', conf1.ok && dec(conf1.page.text).includes('Conferência'), `ok=${conf1.ok} status=${conf1.status || (conf1.page && conf1.page.status)}`);
  ok('Confirmar sem biometria usa PodeFacial e desafio', conf1.data && conf1.data.podeFacial === true && !!conf1.data.desafioId, JSON.stringify({ podeFacial: conf1.data?.podeFacial, desafioId: !!conf1.data?.desafioId }));

  // BUG-144: sem desafioId explícito o facial é recusado (não cria verificação avulsa).
  const semDesafio = await tablet.postJson(conf1.data.urlFacial, { frames: framesOk }, conf1.token);
  ok('POST /facial sem desafioId é recusado (400 desafio_invalido)', semDesafio.status === 400 && semDesafio.json && semDesafio.json.erro === 'desafio_invalido', `status=${semDesafio.status} body=${semDesafio.text.slice(0, 140)}`);

  const facial = await tablet.postJson(conf1.data.urlFacial, { desafioId: conf1.data.desafioId, frames: framesOk }, conf1.token);
  ok('POST /entrega/{id}/facial aprovado pelo stub (200)', facial.status === 200 && facial.json && facial.json.aprovado === true && !!facial.json.verificacaoId,
    `status=${facial.status} body=${facial.text.slice(0, 180)}`);
  if (!facial.json || !facial.json.verificacaoId) throw new Error('facial aprovada não retornou verificacaoId');

  const reuse = await tablet.postJson(conf1.data.urlFacial, { desafioId: conf1.data.desafioId, frames: framesOk }, conf1.token);
  ok('Reutilizar o mesmo desafio é recusado (409)', reuse.status === 409 && reuse.json && reuse.json.ok === false, `status=${reuse.status} body=${reuse.text.slice(0, 120)}`);

  const confirm1 = await tablet.postJson(conf1.data.urlConfirmar, { verificacaoId: facial.json.verificacaoId }, conf1.token);
  ok('POST /entrega/{id}/confirmar grava a retirada e retorna comprovante (200)',
    confirm1.status === 200 && confirm1.json && confirm1.json.ok === true && /^EPI-[A-Z2-9]{4}-[A-Z2-9]{4}$/.test(confirm1.json.codigoVerificacao || ''),
    `status=${confirm1.status} body=${confirm1.text.slice(0, 180)}`);
  const comp1 = await tablet.req(confirm1.json.comprovanteUrl || `/entrega/${entrega1}/comprovante`);
  ok('Comprovante exibe funcionário, código e biometria facial',
    comp1.status === 200 && dec(comp1.text).includes('João Pedro Silva') && comp1.text.includes(confirm1.json.codigoVerificacao) && dec(comp1.text).includes('Biometria facial'),
    `status=${comp1.status}`);
  const fila1 = await tablet.req('/entrega');
  ok('Entrega confirmada sai da fila', fila1.status === 200 && !fila1.text.includes(`/entrega/${entrega1}/confirmar`));

  const listaConf = await admin.req(`/retiradas?funcionarioId=${joaoId}&comConfirmacao=true`);
  ok('Listagem de retiradas exibe coluna/filtro de confirmação',
    listaConf.status === 200 && dec(listaConf.text).includes(confirm1.json.codigoVerificacao) && dec(listaConf.text).includes('Biometria facial'),
    `status=${listaConf.status}`);
  const listaSemConf = await admin.req(`/retiradas?funcionarioId=${joaoId}&comConfirmacao=false`);
  ok('Filtro "sem confirmação" exclui a retirada confirmada',
    listaSemConf.status === 200 && !listaSemConf.text.includes(confirm1.json.codigoVerificacao),
    `status=${listaSemConf.status}`);
  const csvConf = await admin.req(`/retiradas/exportar?formato=2&funcionarioId=${joaoId}&comConfirmacao=true`);
  ok('Exportação CSV respeita filtro de confirmação e inclui o código',
    csvConf.status === 200 && csvConf.text.includes(confirm1.json.codigoVerificacao),
    `status=${csvConf.status} trecho=${csvConf.text.slice(0, 80)}`);

  // 2) Vivacidade recusada + fallback supervisor.
  const prep2 = await prepararEntrega(tablet, joaoId);
  ok('Segundo preparo (João)', prep2.ok, prep2.motivo || prep2.location);
  if (!prep2.ok) throw new Error('preparo 2 falhou: ' + (prep2.motivo || prep2.location));
  const entrega2 = prep2.location.match(new RegExp(`/entrega/(${guidRe.source})/confirmar`))[1];
  const conf2 = await abrirConfirmacao(tablet, entrega2);
  const facialFail = await tablet.postJson(conf2.data.urlFacial, { desafioId: conf2.data.desafioId, frames: framesLivenessFail }, conf2.token);
  ok('Vivacidade recusada retorna aprovado=false/motivo=vivacidade',
    facialFail.status === 200 && facialFail.json && facialFail.json.aprovado === false && facialFail.json.motivo === 'vivacidade',
    `status=${facialFail.status} body=${facialFail.text.slice(0, 180)}`);

  const fbSup = await tablet.postJson(conf2.data.urlFallback, {
    metodo: 'supervisor', supervisorEmail: 'supervisora@empresa-a.com.br', supervisorSenha: 'Super@2026!', motivo: 'Teste e2e fallback supervisor'
  }, conf2.token);
  ok('Fallback supervisor com credencial válida confirma (200)', fbSup.status === 200 && fbSup.json && fbSup.json.ok === true, `status=${fbSup.status} body=${fbSup.text.slice(0, 200)}`);
  const comp2 = await tablet.req(fbSup.json.comprovanteUrl || `/entrega/${entrega2}/comprovante`);
  ok('Comprovante do fallback mostra autorização do supervisor e motivo',
    comp2.status === 200 && dec(comp2.text).includes('Autorização do supervisor') && dec(comp2.text).includes('Marina Supervisora') && dec(comp2.text).includes('Teste e2e fallback supervisor'),
    `status=${comp2.status}`);

  // 3) Fallback senha do dispositivo (errada recusa, correta confirma).
  const prep3 = await prepararEntrega(tablet, joaoId);
  ok('Terceiro preparo (João)', prep3.ok, prep3.motivo || prep3.location);
  if (!prep3.ok) throw new Error('preparo 3 falhou: ' + (prep3.motivo || prep3.location));
  const entrega3 = prep3.location.match(new RegExp(`/entrega/(${guidRe.source})/confirmar`))[1];
  const conf3 = await abrirConfirmacao(tablet, entrega3);
  const fbSenhaErrada = await tablet.postJson(conf3.data.urlFallback, { metodo: 'senha', senhaDispositivo: 'xxxxxx' }, conf3.token);
  ok('Fallback senha errada é recusado (400)', fbSenhaErrada.status === 400 && fbSenhaErrada.json && fbSenhaErrada.json.ok === false, `status=${fbSenhaErrada.status}`);
  const fbSenha = await tablet.postJson(conf3.data.urlFallback, { metodo: 'senha', senhaDispositivo: 'abc123' }, conf3.token);
  ok('Fallback senha correta confirma (200)', fbSenha.status === 200 && fbSenha.json && fbSenha.json.ok === true, `status=${fbSenha.status} body=${fbSenha.text.slice(0, 180)}`);
  const comp3 = await tablet.req(fbSenha.json.comprovanteUrl || `/entrega/${entrega3}/comprovante`);
  ok('Comprovante do fallback mostra senha do dispositivo', comp3.status === 200 && dec(comp3.text).includes('Senha do dispositivo'));

  // 4) Funcionário sem biometria (Carlos) + cancelamento.
  const bioCarlos = await admin.req(`/biometria?funcionarioId=${carlosId}`);
  await admin.postForm(`/biometria/${carlosId}/revogar`, bioCarlos.text, [['motivo', 'Teste e2e sem cadastro']]);
  const prep4 = await prepararEntrega(tablet, carlosId);
  ok('Preparo para funcionário sem biometria (Carlos)', prep4.ok, prep4.motivo || prep4.location);
  if (prep4.ok) {
    const entrega4 = prep4.location.match(new RegExp(`/entrega/(${guidRe.source})/confirmar`))[1];
    const conf4 = await abrirConfirmacao(tablet, entrega4);
    ok('Confirmação sem biometria marca podeFacial=false e mostra estado sem cadastro',
      conf4.ok && conf4.data.podeFacial === false && dec(conf4.page.text).includes('Biometria facial não cadastrada'),
      `status=${conf4.status} podeFacial=${conf4.data?.podeFacial}`);
    const facialSem = await tablet.postJson(conf4.data.urlFacial, { frames: framesOk }, conf4.token);
    ok('POST facial sem cadastro retorna motivo sem_cadastro',
      facialSem.status === 200 && facialSem.json && facialSem.json.aprovado === false && facialSem.json.motivo === 'sem_cadastro',
      `status=${facialSem.status} body=${facialSem.text.slice(0, 160)}`);
    const cancelar = await tablet.postForm(`/entrega/${entrega4}/cancelar`, conf4.page.text, []);
    ok('Cancelar sessão redireciona para a fila (302)', cancelar.status === 302 && cancelar.location.endsWith('/entrega'), `status=${cancelar.status} loc=${cancelar.location}`);
    const filaCancel = await tablet.req('/entrega');
    ok('Sessão cancelada não aparece mais na fila', filaCancel.status === 200 && !filaCancel.text.includes(`/entrega/${entrega4}/confirmar`));
  }

  // 5) Pré-validação de estoque no preparo.
  const prepEstoque = await prepararEntrega(tablet, joaoId, { quantidadeOverride: 99999 });
  ok('Preparo com quantidade acima do estoque é recusado antes da câmera', !prepEstoque.ok && prepEstoque.status === 302 && prepEstoque.location.includes('/entrega/preparar'), `status=${prepEstoque.status} loc=${prepEstoque.location}`);
  if (!prepEstoque.ok && prepEstoque.location) {
    const errPage = await tablet.req(prepEstoque.location.replace(BASE, ''));
    ok('Erro de estoque exibido no retorno do preparo', errPage.status === 200 && errPage.text.includes('Estoque insuficiente'), `status=${errPage.status}`);
  }

  // 5b) Limite de tentativas faciais por sessão (5) + tentativa seguinte bloqueada (429).
  const prepLimite = await prepararEntrega(tablet, joaoId);
  ok('Preparo para teste de limite de tentativas faciais', prepLimite.ok, prepLimite.motivo || prepLimite.location);
  if (prepLimite.ok) {
    const entregaLimite = prepLimite.location.match(new RegExp(`/entrega/(${guidRe.source})/confirmar`))[1];
    const confLimite = await abrirConfirmacao(tablet, entregaLimite);
    let ultimaStatus = 0, ultimoMotivo = '', recusadas = 0;
    for (let i = 0; i < 5; i++) {
      // Cada tentativa começa com um desafio novo (BUG-087); sem ele o facial
      // cria verificação avulsa e a rajada estoura a janela do rate-limit.
      if (i > 0 && confLimite.data.urlDesafio) {
        const d = await tablet.postJson(confLimite.data.urlDesafio, {}, confLimite.token);
        if (d.status === 200 && d.json?.desafioId) { confLimite.data.desafioId = d.json.desafioId; await new Promise(r => setTimeout(r, 1300)); }
      }
      const payload = { desafioId: confLimite.data.desafioId, frames: framesLivenessFail };
      const tentativa = await tablet.postJson(confLimite.data.urlFacial, payload, confLimite.token);
      ultimaStatus = tentativa.status; ultimoMotivo = tentativa.json?.motivo || '';
      if (tentativa.status === 200 && tentativa.json?.aprovado === false) recusadas++;
      else break;
    }
    // O contador (5 scope funcionário+ponto) pode já vir quente de rodadas
    // anteriores do mesmo funcionário: o contrato é recusar por vivacidade
    // até bloquear; a última resposta do loop pode ser o próprio 429 do limite.
    ok('Tentativas faciais recusadas retornam aprovado=false/vivacidade até o bloqueio',
      recusadas >= 1 && (ultimoMotivo === 'vivacidade' || ultimaStatus === 429), `recusadas=${recusadas} status=${ultimaStatus} motivo=${ultimoMotivo}`);
    const sexta = await tablet.postJson(confLimite.data.urlFacial, { frames: framesLivenessFail }, confLimite.token);
    ok('Sexta tentativa facial é bloqueada (429 limite_tentativas)',
      sexta.status === 429 && sexta.json && sexta.json.erro === 'limite_tentativas',
      `status=${sexta.status} body=${sexta.text.slice(0, 140)}`);
    const cancelLimite = await tablet.postForm(`/entrega/${entregaLimite}/cancelar`, confLimite.page.text, []);
    ok('Cancela a sessão do teste de limite de tentativas (302)',
      cancelLimite.status === 302 && cancelLimite.location.endsWith('/entrega'), `status=${cancelLimite.status}`);
  }

  // 6) Ponto revogado: tablet perde acesso e JSON retorna 401.
  const revogarPonto = await admin.postForm(`/biometria/pontos/${pontoId}/revogar`, await admin.req('/biometria').then(r => r.text), []);
  ok('Revogar ponto de entrega (302)', revogarPonto.status === 302, `status=${revogarPonto.status}`);
  const filaRevogado = await tablet.req('/entrega');
  ok('Tablet de posto revogado redireciona para pareamento (302)', filaRevogado.status === 302 && filaRevogado.location.includes('/entrega/parear'), `status=${filaRevogado.status} loc=${filaRevogado.location}`);
  const facialRevogado = await tablet.postJson(`/entrega/${entrega1}/facial`, { frames: framesOk }, conf1.token);
  ok('API facial com posto revogado retorna 401 posto_nao_pareado',
    facialRevogado.status === 401 && facialRevogado.json && facialRevogado.json.erro === 'posto_nao_pareado',
    `status=${facialRevogado.status} body=${facialRevogado.text.slice(0, 140)}`);
} catch (e) {
  falhas++;
  console.log('FAIL exceção: ' + (e && e.stack ? e.stack.split('\n')[0] : e));
} finally {
  try {
    if (admin) {
      const page = await admin.req('/biometria');
      if (page.status === 200) {
        await admin.postForm('/biometria/config', page.text, [['limiarSimilaridade', '85'], ['exigirVivacidade', 'true']]);
      }
      if (pontoId) {
        const p2 = await admin.req('/biometria');
        await admin.postForm(`/biometria/pontos/${pontoId}/revogar`, p2.text, []);
      }
    }
  } catch (_) { }
}

console.log(`== Falhas: ${falhas} ==`);
process.exit(falhas === 0 ? 0 : 1);
