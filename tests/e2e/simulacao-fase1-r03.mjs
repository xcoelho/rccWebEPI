// Simulação como operador — BUG-101 (Fase 1): entrega com tamanho autorizado (R03)
// no Ponto de Entrega. Prepara com supervisor autenticado e confirma por fallback de
// supervisor, provando que a confirmação NÃO volta a pedir a senha da R03 e que o
// nome gravado é o do supervisor autenticado (não o texto do formulário).
// Uso: node tests/e2e/simulacao-fase1-r03.mjs  (stack dev com stub facial no ar)
const BASE = process.env.EPI_BASE_A || 'http://empresa-a.localhost:5080';
let falhas = 0;
const ok = (d, c, e = '') => { if (c) console.log(`OK   ${d}`); else { falhas++; console.log(`FAIL ${d}${e ? ' — ' + e : ''}`); } };
const token = h => (h.match(/name="__RequestVerificationToken"[^>]*value="([^"]+)"/) || [])[1] || '';
const guidRe = /[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}/;
const b64 = t => Buffer.from(t, 'utf8').toString('base64');
const dec = s => (s || '').replace(/&#x([0-9a-fA-F]+);/g, (_, h) => String.fromCodePoint(parseInt(h, 16))).replace(/&quot;/g, '"').replace(/&amp;/g, '&');

class Sessao {
  constructor(base) { this.base = base; this.cookies = new Map(); }
  headers(extra = {}) { const h = { ...extra }; if (this.cookies.size) h.Cookie = [...this.cookies].map(([k, v]) => `${k}=${v}`).join('; '); return h; }
  absorver(res) { if (typeof res.headers.getSetCookie === 'function') for (const sc of res.headers.getSetCookie()) { const p = sc.split(';')[0]; const i = p.indexOf('='); const k = p.slice(0, i).trim(); const v = p.slice(i + 1); if (!v || /expires=Thu, 01 Jan 1970/i.test(sc)) this.cookies.delete(k); else this.cookies.set(k, v); } }
  async req(path, { method = 'GET', form, headers = {} } = {}) {
    const h = this.headers(headers); let body;
    if (form) { const usp = new URLSearchParams(); for (const [k, v] of form) usp.append(k, v); body = usp.toString(); h['Content-Type'] = 'application/x-www-form-urlencoded'; method = 'POST'; }
    const res = await fetch(this.base + path, { method, headers: h, body, redirect: 'manual' });
    this.absorver(res);
    return { status: res.status, location: res.headers.get('location') || '', text: await res.text() };
  }
  async postJson(path, obj, tokenValue) {
    const h = this.headers({ 'Content-Type': 'application/json', Accept: 'application/json', 'X-Requested-With': 'fetch', RequestVerificationToken: tokenValue || '' });
    const res = await fetch(this.base + path, { method: 'POST', headers: h, body: JSON.stringify(obj), redirect: 'manual' });
    this.absorver(res); const text = await res.text(); let json = null; try { json = JSON.parse(text); } catch (_) { }
    return { status: res.status, json, text };
  }
  async login(u, s) { const r = await this.req('/entrar'); return this.req('/entrar', { form: [['__RequestVerificationToken', token(r.text)], ['Usuario', u], ['Senha', s]] }); }
  async postForm(path, pageHtml, extra) { return this.req(path, { form: [['__RequestVerificationToken', token(pageHtml)], ...extra] }); }
}

function buscarFuncionarioId(html, matricula) {
  for (const bloco of html.split('<tr>')) if (bloco.includes(`>${matricula}<`)) { const m = bloco.match(/\/funcionarios\/editar\/([0-9a-fA-F-]{36})/); if (m) return m[1]; }
  return null;
}

try {
  const admin = new Sessao(BASE);
  const login = await admin.login('admin', 'Admin@2026!');
  ok('Login admin empresa-a (302)', login.status === 302, `status=${login.status}`);

  const bioPage = await admin.req('/biometria');
  await admin.postForm('/biometria/config', bioPage.text, [
    ['exigirConfirmacao', 'true'], ['limiarSimilaridade', '85'], ['exigirVivacidade', 'true'],
    ['permitirFallbackSenha', 'true'], ['permitirFallbackSupervisor', 'true']
  ]);
  const armazemId = (bioPage.text.match(/<option value="([^"]+)">Portaria Central/) || [])[1];
  const nomePonto = 'Posto R03 Fase1 ' + Date.now();
  await admin.postForm('/biometria/pontos/salvar', bioPage.text, [['nome', nomePonto], ['armazemId', armazemId || '']]);
  const pontosPage = await admin.req('/biometria');
  const blocoPonto = pontosPage.text.split('data-ponto-id=').find(b => b.includes(nomePonto));
  const pontoId = blocoPonto ? (blocoPonto.match(guidRe) || [])[0] : null;
  ok('Ponto de entrega criado', !!pontoId);
  if (!pontoId) throw new Error('sem ponto');
  await admin.postForm(`/biometria/pontos/${pontoId}/codigo`, pontosPage.text, []);
  const codigoPage = await admin.req('/biometria');
  const codigo = (codigoPage.text.match(/id="codigo-pareamento-valor"[^>]*>\s*([A-Z0-9-]+)/) || [])[1] || '';

  // Supervisor (Marina) com permissão de edição: localizar o usuário pelo nome/e-mail na tela de usuários.
  const usersPage = await admin.req('/usuarios');
  const supMatch = usersPage.text.match(/supervisora@empresa-a\.com\.br/);
  ok('Usuário supervisora localizado na tela', !!supMatch);

  const funcsPage = await admin.req('/funcionarios');
  // Funcionário temporário SEM histórico: o João do seed está com todos os EPIs
  // dentro do período mínimo (R05) após as baterias — sem entregas prévias o
  // cenário R03 fica deterministicamente elegível (mesmo padrão de fluxos-http).
  const matriculaTemp = '97' + String(Date.now()).slice(-4);
  const grupoOperacionais = (funcsPage.text.match(/name="grupoId"[\s\S]*?<option value="([^"]*)">Operacionais/) || [])[1] || '';
  const cr = await admin.postForm('/funcionarios/criar', funcsPage.text, [
    ['nome', 'ZZ R03 Teste ' + matriculaTemp], ['matricula', matriculaTemp], ['email', 'zzr03' + matriculaTemp + '@empresa-a.com.br'],
    ['dataAdmissao', ''], ['setorId', ''], ['funcaoId', ''], ['centroCustoId', ''], ['centroCusto2Id', ''],
    ['grupoId', grupoOperacionais], ['tipoAcesso', 'Funcionario']
  ]);
  const joaoId = (cr.location.match(/editar\/([0-9a-fA-F-]{36})/) || [])[1] || buscarFuncionarioId(funcsPage.text, '1001');
  ok('Funcionário temporário p/ R03 localizado', !!joaoId, `matricula=${matriculaTemp}`);

  // Biometria + senha do dispositivo (para o fluxo estar completo).
  const bioJoao = await admin.req(`/biometria?funcionarioId=${joaoId}`);
  await admin.postJson(`/biometria/${joaoId}/capturar`, { consentimentoAceito: true, consentimentoVersao: '1.0', frames: [b64('frame-a'), b64('frame-b'), b64('frame-c')] }, token(bioJoao.text));

  // Tablet pareado + logado.
  const tablet = new Sessao(BASE);
  const parearGet = await tablet.req('/entrega/parear');
  await tablet.req('/entrega/parear', { form: [['__RequestVerificationToken', token(parearGet.text)], ['codigo', codigo]] });
  const loginTablet = await tablet.login('admin', 'Admin@2026!');
  ok('Login operador no tablet (302)', loginTablet.status === 302);

  // GET preparar: um item do grupo com 2+ tamanhos (para divergir do fixado).
  const prepGet = await tablet.req(`/entrega/preparar?funcionarioId=${joaoId}`);
  ok('GET /entrega/preparar (200)', prepGet.status === 200, `status=${prepGet.status}`);
  const blocos = dec(prepGet.text).split('name="item"').slice(1);
  const candidatos = [];
  for (const b of blocos) {
    const pid = (b.match(/value="([^"]+)"/) || [])[1]; if (!pid) continue;
    const selTam = b.match(/name="tamanho_[^"]+"[^>]*>([\s\S]*?)<\/select>/);
    const optsTam = selTam ? [...selTam[1].matchAll(/<option[^>]*value="([^"]*)"[^>]*>/g)].map(x => x[1]).filter(Boolean) : [];
    const tamSel = selTam ? selTam[1].match(/<option[^>]*value="([^"]+)"[^>]*selected/) : null;
    const selCert = b.match(/name="certificado_[^"]+"[^>]*>([\s\S]*?)<\/select>/);
    const optsCert = selCert ? [...selCert[1].matchAll(/<option[^>]*value="([^"]*)"[^>]*>/g)].map(x => x[1]).filter(Boolean) : [];
    const certSel = selCert ? selCert[1].match(/<option[^>]*value="([^"]+)"[^>]*selected/) : null;
    const selSup = b.match(/name="supervisor_[^"]+"[\s\S]*?<\/select>/);
    const optsSup = selSup ? [...selSup[0].matchAll(/<option[^>]*value="([^"]*)"[^>]*>([^<]+)/g)].map(mm => ({ id: mm[1], nome: dec(mm[2]).trim() })).filter(o => o.id) : [];
    const supOk = optsSup.find(o => !/administrador|admin/i.test(o.nome)) || optsSup[0];
    if (optsTam.length >= 2 && supOk) {
      const divergente = optsTam.find(t => tamSel && t !== tamSel[1]) || optsTam[0];
      candidatos.push({ pid, tamanhoDivergente: divergente, certificado: certSel ? certSel[1] : (optsCert[0] || ''), sup: supOk });
    }
  }
  ok('Itens com tamanho divergente + supervisor selecionável localizados', candidatos.length >= 1, `qtd=${candidatos.length}`);
  if (candidatos.length === 0) throw new Error('sem item R03');

  // Tenta cada candidato até o preparo ser aceito (alguns estão em período mínimo R05 no seed).
  let prepPost = null; let m = null;
  for (const alvo of candidatos) {
    prepPost = await tablet.postForm('/entrega/preparar', prepGet.text, [
      ['funcionarioId', joaoId], ['observacao', 'Simulacao Fase1 R03'],
      ['item', alvo.pid],
      [`tamanho_${alvo.pid}`, alvo.tamanhoDivergente],
      [`quantidade_${alvo.pid}`, '1'],
      ...(alvo.certificado ? [[`certificado_${alvo.pid}`, alvo.certificado]] : []),
      [`autorizado_${alvo.pid}`, 'true'],
      [`supervisor_${alvo.pid}`, alvo.sup.id],
      [`supervisorSenha_${alvo.pid}`, 'Super@2026!'],
      [`motivo_${alvo.pid}`, 'Troca de tamanho autorizada (simulacao Fase 1)']
    ]);
    m = prepPost.location.match(new RegExp(`/entrega/(${guidRe.source})/confirmar`));
    if (m) { console.log(`   [preparo aceito] item=${alvo.pid}`); break; }
    const volta = await tablet.req(prepPost.location.replace(BASE, ''));
    const toast = volta.text.match(/class="toast error"[^>]*><span>([\s\S]*?)<\/span>/);
    console.log('   [preparo recusado p/ ' + alvo.pid.slice(0, 8) + '] ' + dec((toast && toast[1]) || '').replace(/<[^>]+>/g, ' ').replace(/\s+/g, ' ').trim().slice(0, 260));
    // Recarrega a página (token de formulário pode rotacionar após POST).
    const nova = await tablet.req(`/entrega/preparar?funcionarioId=${joaoId}`);
    if (nova.status === 200) prepGet.text = nova.text;
  }
  ok('Preparar com R03 cria sessão e redireciona p/ confirmação (302)', prepPost && prepPost.status === 302 && !!m, `status=${prepPost && prepPost.status} loc=${prepPost && prepPost.location}`);
  if (!m) throw new Error('preparo R03 falhou para todos os candidatos');
  const entregaId = m[1];

  // Confirmação por fallback de supervisor (sem pedir a senha da R03 de novo).
  const confGet = await tablet.req(`/entrega/${entregaId}/confirmar`);
  ok('GET confirmar da sessão R03 (200)', confGet.status === 200, `status=${confGet.status}`);
  const dataMatch = confGet.text.match(/<script id="entrega-data" type="application\/json">([\s\S]*?)<\/script>/);
  let data = {}; try { data = JSON.parse(dataMatch ? dataMatch[1] : '{}'); } catch (_) { }
  const fb = await tablet.postJson(data.urlFallback, {
    metodo: 'supervisor', supervisorEmail: 'supervisora@empresa-a.com.br', supervisorSenha: 'Super@2026!', motivo: 'Confirmacao da simulacao Fase 1'
  }, token(confGet.text));
  ok('Confirmar entrega R03 via fallback supervisor (200, sem nova senha R03)', fb.status === 200 && fb.json && fb.json.ok === true, `status=${fb.status} body=${fb.text.slice(0, 220)}`);

  if (fb.json && fb.json.ok) {
    const comp = await tablet.req(fb.json.comprovanteUrl || `/entrega/${entregaId}/comprovante`);
    ok('Comprovante (200) exibe supervisor autenticado', comp.status === 200 && dec(comp.text).includes('Marina Supervisora'), `status=${comp.status}`);
    // Cancela nada: sessão já confirmada. Limpa o ponto criado.
    const bio2 = await admin.req('/biometria');
    await admin.postForm(`/biometria/pontos/${pontoId}/revogar`, bio2.text, [['motivo', 'Limpeza simulacao Fase 1']]);
  }
} catch (e) {
  falhas++; console.log('ERRO ' + e.message);
}
console.log(`\n== Simulação Fase 1 (R03): Falhas: ${falhas} ==`);
process.exit(falhas ? 1 : 0);
