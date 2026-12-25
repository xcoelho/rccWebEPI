// Teste e2e administrativo de biometria facial e pontos de entrega.
// Uso: node tests/e2e/biometria-admin.mjs
// Requer stack dev no ar (http://empresa-a.localhost:5080) com FaceEngine stub
// (FaceEngine:UseStub=true no web OU FACE_ENGINE_ALLOW_STUB=1 no container).
// Com o motor real (DeepFace) este script falha de propósito nos frames sintéticos.
const BASE = process.env.EPI_BASE_A || 'http://empresa-a.localhost:5080';
let falhas = 0;

const ok = (desc, cond, extra = '') => {
  if (cond) console.log(`OK   ${desc}`);
  else { falhas++; console.log(`FAIL ${desc}${extra ? ' — ' + extra : ''}`); }
};
const token = html => (html.match(/name="__RequestVerificationToken"[^>]*value="([^"]+)"/) || [])[1] || '';
const guid = '([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})';

class Sessao {
  constructor(base) { this.base = base; this.cookies = new Map(); }
  headers(extra = {}) {
    const h = { ...extra };
    if (this.cookies.size) h['Cookie'] = [...this.cookies].map(([k, v]) => `${k}=${v}`).join('; ');
    return h;
  }
  absorverCookies(res) {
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
    this.absorverCookies(res);
    return { status: res.status, location: res.headers.get('location') || '', headers: res.headers, text: await res.text() };
  }
  async json(path, obj, headers = {}) {
    const h = this.headers({ 'Content-Type': 'application/json', 'Accept': 'application/json', 'X-Requested-With': 'fetch', ...headers });
    const res = await fetch(this.base + path, { method: 'POST', headers: h, body: JSON.stringify(obj), redirect: 'manual' });
    this.absorverCookies(res);
    const text = await res.text();
    let parsed = null; try { parsed = JSON.parse(text); } catch (_) { }
    return { status: res.status, json: parsed, text };
  }
  async login(usuario, senha) {
    const r = await this.req('/entrar');
    return this.req('/entrar', { form: [['__RequestVerificationToken', token(r.text)], ['Usuario', usuario], ['Senha', senha]] });
  }
  async postForm(path, pageHtml, extra) {
    return this.req(path, { form: [['__RequestVerificationToken', token(pageHtml)], ...extra] });
  }
}

const b64 = texto => Buffer.from(texto, 'utf8').toString('base64');
const framesOk = [b64('frame-a'), b64('frame-b'), b64('frame-c')];

const s = new Sessao(BASE);
let falhouCedo = false;

try {
  const login = await s.login('admin', 'Admin@2026!');
  ok('Login admin empresa-a (302)', login.status === 302, `status=${login.status} loc=${login.location}`);
  if (login.status !== 302) { falhouCedo = true; throw new Error('login falhou'); }

  const bio = await s.req('/biometria');
  ok('GET /biometria (200)', bio.status === 200 && bio.text.includes('Parâmetros da empresa'));
  ok('Cabeçalho Permissions-Policy permite câmera própria', (bio.headers.get('permissions-policy') || '').includes('camera=(self)'), bio.headers.get('permissions-policy') || '');
  const csp = bio.headers.get('content-security-policy') || '';
  ok('CSP inclui worker-src e manifest-src self', csp.includes("worker-src 'self'") && csp.includes("manifest-src 'self'"), csp);
  ok('GET /biometria tem link de funcionários', /\/biometria\?funcionarioId=/.test(bio.text));

  const funcId = (bio.text.match(new RegExp(`/biometria\\?funcionarioId=${guid}`)) || [null])[0]?.split('funcionarioId=')[1];
  ok('Funcionário localizado na tela de biometria', !!funcId);
  if (!funcId) throw new Error('funcionario não localizado');

  const reqToken = token(bio.text);
  const semConsent = await s.json(`/biometria/${funcId}/capturar`, { consentimentoAceito: false, consentimentoVersao: '1.0', frames: framesOk }, { RequestVerificationToken: reqToken });
  ok('Captura sem consentimento é recusada (400)', semConsent.status === 400 && semConsent.json && semConsent.json.ok === false, `status=${semConsent.status} body=${semConsent.text.slice(0, 120)}`);

  const semFrames = await s.json(`/biometria/${funcId}/capturar`, { consentimentoAceito: true, consentimentoVersao: '1.0', frames: [framesOk[0]] }, { RequestVerificationToken: reqToken });
  ok('Captura com menos de 3 frames é recusada (400)', semFrames.status === 400 && semFrames.json && semFrames.json.ok === false, `status=${semFrames.status}`);

  const captura = await s.json(`/biometria/${funcId}/capturar`, { consentimentoAceito: true, consentimentoVersao: '1.0', frames: framesOk }, { RequestVerificationToken: reqToken });
  ok('Captura válida com 3 frames (200)', captura.status === 200 && captura.json && captura.json.ok === true && captura.json.quality >= 60, `status=${captura.status} body=${captura.text.slice(0, 160)}`);

  const det = await s.req(`/biometria?funcionarioId=${funcId}`);
  ok('Detalhe exibe biometria ativa', det.status === 200 && det.text.includes('Biometria ativa') && det.text.includes('Consentimento'));
  ok('Detalhe exibe termo de consentimento', det.text.includes('Termo de consentimento'));

  const revogar = await s.postForm(`/biometria/${funcId}/revogar`, det.text, [['motivo', 'Revogação automatizada']]);
  ok('POST revogar biometria (302)', revogar.status === 302 && revogar.location.includes('/biometria'), `status=${revogar.status} loc=${revogar.location}`);
  const aposRevogar = await s.req(`/biometria?funcionarioId=${funcId}`);
  ok('Biometria revogada aparece como pendente/revogada', aposRevogar.status === 200 && /Biometria (pendente|revogada)/i.test(aposRevogar.text));

  const recaptura = await s.json(`/biometria/${funcId}/capturar`, { consentimentoAceito: true, consentimentoVersao: '1.0', frames: framesOk }, { RequestVerificationToken: token(aposRevogar.text) });
  ok('Recadastro após revogação (200)', recaptura.status === 200 && recaptura.json && recaptura.json.ok === true, `status=${recaptura.status}`);

  const configPage = await s.req('/biometria');
  const configPost = await s.postForm('/biometria/config', configPage.text, [
    ['exigirConfirmacao', 'true'], ['limiarSimilaridade', '85'], ['exigirVivacidade', 'true'],
    ['permitirFallbackSenha', 'true'], ['permitirFallbackSupervisor', 'true']
  ]);
  ok('POST /biometria/config (302)', configPost.status === 302 && configPost.location.includes('/biometria'), `status=${configPost.status} loc=${configPost.location}`);
  const posConfig = await s.req('/biometria');
  ok('Parâmetros salvos exibem limiar 85 e exigir confirmação marcado',
    /name="limiarSimilaridade"[^>]*value="85"/.test(posConfig.text) && /name="exigirConfirmacao"[^>]*checked/.test(posConfig.text));

  const armazemId = (posConfig.text.match(/<option value="([^"]+)">Portaria Central/) || [])[1];
  const nomePonto = 'Posto E2E ' + Date.now();
  const criarPonto = await s.postForm('/biometria/pontos/salvar', posConfig.text, [['nome', nomePonto], ['armazemId', armazemId || '']]);
  ok('POST /biometria/pontos/salvar (302)', criarPonto.status === 302 && criarPonto.location.includes('/biometria'), `status=${criarPonto.status} loc=${criarPonto.location}`);

  const pontosPage = await s.req('/biometria');
  const blocoPonto = pontosPage.text.split('data-ponto-id=').find(b => b.includes(nomePonto));
  const pontoId = blocoPonto ? (blocoPonto.match(new RegExp(guid)) || [])[1] : (pontosPage.text.match(/data-ponto-id="([0-9a-f-]{36})"/) || [])[1];
  ok('Ponto de entrega criado e listado', !!pontoId);
  if (!pontoId) throw new Error('ponto não criado');

  const gerarCodigo = await s.postForm(`/biometria/pontos/${pontoId}/codigo`, pontosPage.text, []);
  ok('POST gerar código de pareamento (302)', gerarCodigo.status === 302, `status=${gerarCodigo.status} loc=${gerarCodigo.location}`);
  const codigoPage = await s.req('/biometria');
  const codigo = (codigoPage.text.match(/id="codigo-pareamento-valor"[^>]*>\s*([A-Z0-9-]+)/) || [])[1] || '';
  ok('Código de pareamento exibido (formato XXXX-XXXX-XXXX-XXXX, 64 bits)', /^[0-9A-F]{4}-[0-9A-F]{4}-[0-9A-F]{4}-[0-9A-F]{4}$/.test(codigo), `codigo=${codigo}`);

  // Câmera só é acessível em contexto seguro e pareamento é anônimo.
  const anon = new Sessao(BASE);
  const parearGet = await anon.req('/entrega/parear');
  ok('GET /entrega/parear acessível sem login (200)', parearGet.status === 200 && parearGet.text.includes('Parear este tablet'));
  const parearPost = await anon.req('/entrega/parear', { form: [['__RequestVerificationToken', token(parearGet.text)], ['codigo', codigo]] });
  ok('POST /entrega/parear com código grava cookie e redireciona ao login', parearPost.status === 302 && parearPost.location.includes('/entrar') && anon.cookies.has('epi_ponto_entrega'), `status=${parearPost.status} loc=${parearPost.location} cookie=${anon.cookies.has('epi_ponto_entrega')}`);
  const parearInvalido = await anon.req('/entrega/parear', { form: [['__RequestVerificationToken', token(parearGet.text)], ['codigo', 'FFFF-0000']] });
  ok('Código inválido/reutilizado é recusado (400)', parearInvalido.status === 400, `status=${parearInvalido.status}`);

  const manifest = await anon.req('/manifest.webmanifest');
  ok('manifest.webmanifest servido com content-type correto', manifest.status === 200 && (manifest.headers.get('content-type') || '').includes('manifest+json'), manifest.headers.get('content-type') || '');
  const sw = await anon.req('/sw.js');
  // Contrato atual (BUG-042): cacheia só /css/, /js/, /img/ e manifest; nunca /entrega ou /api.
  const precache = sw.text.split(/PRECACHE\s*=/)[1]?.split(';')[0] || '';
  ok('sw.js servido e sem cache de HTML autenticado/API', sw.status === 200 && /ehEstatico/.test(sw.text) && !precache.includes('/entrega') && !precache.includes('/api') && !precache.includes('.html'), `status=${sw.status}`);
  const camera = await anon.req('/js/camera.js');
  ok('camera.js servido', camera.status === 200 && camera.text.includes('getUserMedia'));
} catch (e) {
  falhas++;
  console.log('FAIL exceção: ' + (e && e.message ? e.message : e));
} finally {
  // Restaura a flag desligada para não afetar fluxos legados/regressão.
  try {
    const page = await s.req('/biometria');
    if (page.status === 200) {
      await s.postForm('/biometria/config', page.text, [
        ['limiarSimilaridade', '85'], ['exigirVivacidade', 'true']
      ]);
    }
  } catch (_) { }
}

console.log(`== Falhas: ${falhas} ==`);
process.exit(falhas === 0 ? 0 : 1);
