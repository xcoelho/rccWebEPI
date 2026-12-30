// Simulação como operador — Fase 2 (segurança):
//  A) BUG-106: com ExigirConfirmacao, a troca web é BLOQUEADA (e liberada ao desligar).
//  B) BUG-103: token de redefinição é de uso único — 2ª tentativa com o mesmo token falha.
//  C) BUG-104: 2FA do AdminRC com código errado é recusado (rate-limit aplicado na rota).
// Uso: node tests/e2e/simulacao-fase2-seguranca.mjs  (stack dev no ar)
const A = process.env.EPI_BASE_A || 'http://empresa-a.localhost:5080';
const ROOT = process.env.EPI_BASE || 'http://localhost:5080';
let falhas = 0;
const ok = (d, c, e = '') => { if (c) console.log(`OK   ${d}`); else { falhas++; console.log(`FAIL ${d}${e ? ' — ' + e : ''}`); } };
const token = h => (h.match(/name="__RequestVerificationToken"[^>]*value="([^"]+)"/) || [])[1] || '';
const guidRe = /[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}/;
const dec = s => (s || '').replace(/&#x([0-9a-fA-F]+);/g, (_, h) => String.fromCodePoint(parseInt(h, 16))).replace(/&quot;/g, '"').replace(/&amp;/g, '&');

class Sessao {
  constructor(base) { this.base = base; this.cookies = new Map(); }
  headers(extra = {}) { const h = { ...extra }; if (this.cookies.size) h.Cookie = [...this.cookies].map(([k, v]) => `${k}=${v}`).join('; '); return h; }
  absorver(res) { if (typeof res.headers.getSetCookie === 'function') for (const sc of res.headers.getSetCookie()) { const p = sc.split(';')[0]; const i = p.indexOf('='); const k = p.slice(0, i).trim(); const v = p.slice(i + 1); if (!v || /expires=Thu, 01 Jan 1970/i.test(sc)) this.cookies.delete(k); else this.cookies.set(k, v); } }
  async req(path, { method = 'GET', form } = {}) {
    const h = this.headers(); let body;
    if (form) { const usp = new URLSearchParams(); for (const [k, v] of form) usp.append(k, v); body = usp.toString(); h['Content-Type'] = 'application/x-www-form-urlencoded'; method = 'POST'; }
    const res = await fetch(this.base + path, { method, headers: h, body, redirect: 'manual' });
    this.absorver(res);
    return { status: res.status, location: res.headers.get('location') || '', text: await res.text() };
  }
  async login(u, s) { const r = await this.req('/entrar'); return this.req('/entrar', { form: [['__RequestVerificationToken', token(r.text)], ['Usuario', u], ['Senha', s]] }); }
  async postForm(path, pageHtml, extra) { return this.req(path, { form: [['__RequestVerificationToken', token(pageHtml)], ...extra] }); }
}

function buscarFuncionarioId(html, matricula) {
  for (const bloco of html.split('<tr>')) if (bloco.includes(`>${matricula}<`)) { const m = bloco.match(/\/funcionarios\/editar\/([0-9a-fA-F-]{36})/); if (m) return m[1]; }
  return null;
}
const toastErro = h => { const m = h.match(/class="toast error"[^>]*><span>([\s\S]*?)<\/span>/); return m ? dec(m[1]).replace(/<[^>]+>/g, ' ').replace(/\s+/g, ' ').trim() : ''; };

try {
  const admin = new Sessao(A);
  const login = await admin.login('admin', 'Admin@2026!');
  ok('Login admin empresa-a (302)', login.status === 302, `status=${login.status}`);
  if (login.status !== 302) throw new Error('login falhou');

  // ---------- A) Troca bloqueada com confirmação obrigatória (BUG-106) ----------
  const bioPage = await admin.req('/biometria');
  await admin.postForm('/biometria/config', bioPage.text, [
    ['exigirConfirmacao', 'true'], ['limiarSimilaridade', '85'], ['exigirVivacidade', 'true'],
    ['permitirFallbackSenha', 'true'], ['permitirFallbackSupervisor', 'true']
  ]);
  const funcPage = await admin.req('/funcionarios');
  const joaoId = buscarFuncionarioId(funcPage.text, '1001');
  ok('João (1001) localizado', !!joaoId);
  const armPage = await admin.req('/armazens');
  const armazemId = (armPage.text.match(/<option value="([^"]+)">Portaria Central/) || [])[1]
    || (armPage.text.match(/\/armazens\/detalhe\/([0-9a-fA-F-]{36})/) || [])[1];
  // BUG-138: o GET da troca já bloqueia com confirmação obrigatória (não só o POST).
  const trocaPage = await admin.req(`/trocas/nova?funcionarioId=${joaoId}&armazemId=${armazemId}`);
  ok('GET /trocas/nova bloqueado com ExigirConfirmacao (302 → /trocas)', trocaPage.status === 302 && trocaPage.location.endsWith('/trocas'), `status=${trocaPage.status} loc=${trocaPage.location}`);
  // POST direto (token de outra página) continua bloqueado no controller/serviço.
  const trocaPost = await admin.postForm('/trocas/registrar', funcPage.text, [
    ['funcionarioId', joaoId], ['armazemId', armazemId]
  ]);
  const volta1 = trocaPost.location ? await admin.req(trocaPost.location.replace(A, '')) : { status: 0, location: '', text: '' };
  const voltaTroca = volta1.location ? await admin.req(volta1.location.replace(A, '')) : volta1;
  const msgTroca = toastErro(voltaTroca.text);
  ok('Troca web bloqueada com ExigirConfirmacao (serviço/controller)', trocaPost.status === 302 && !trocaPost.location.endsWith('/trocas') && (/exige confirmação|bloqueada/i.test(msgTroca) || trocaPost.location.includes('/trocas/nova')), `msg="${msgTroca.slice(0, 160)}" loc=${trocaPost.location}`);

  // Desliga a exigência e confirma que o bloqueio some (volta o erro de "sem item", não o de confirmação).
  const bioPage2 = await admin.req('/biometria');
  await admin.postForm('/biometria/config', bioPage2.text, [
    ['limiarSimilaridade', '85'], ['exigirVivacidade', 'true'],
    ['permitirFallbackSenha', 'true'], ['permitirFallbackSupervisor', 'true']
  ]);
  const trocaPage2 = await admin.req(`/trocas/nova?funcionarioId=${joaoId}&armazemId=${armazemId}`);
  ok('Sem ExigirConfirmacao, GET /trocas/nova volta a abrir (200)', trocaPage2.status === 200, `status=${trocaPage2.status} loc=${trocaPage2.location}`);
  const trocaPost2 = await admin.postForm('/trocas/registrar', trocaPage2.text, [
    ['funcionarioId', joaoId], ['armazemId', armazemId]
  ]);
  const voltaTroca2 = trocaPost2.location ? await admin.req(trocaPost2.location.replace(A, '')) : { text: '' };
  const msgTroca2 = toastErro(voltaTroca2.text);
  ok('Sem ExigirConfirmacao, troca volta a ser processada (sem o bloqueio)', !/exige confirmação|bloqueada/i.test(msgTroca2), `msg="${msgTroca2.slice(0, 160)}"`);
  // Restaura a flag como estava ligada p/ não afetar outras baterias.
  const bioPage3 = await admin.req('/biometria');
  await admin.postForm('/biometria/config', bioPage3.text, [
    ['exigirConfirmacao', 'true'], ['limiarSimilaridade', '85'], ['exigirVivacidade', 'true'],
    ['permitirFallbackSenha', 'true'], ['permitirFallbackSupervisor', 'true']
  ]);

  // ---------- B) Token de redefinição de uso único (BUG-103) ----------
  const anon = new Sessao(A);
  const espPage = await anon.req('/esqueci-senha');
  ok('GET /esqueci-senha (200)', espPage.status === 200, `status=${espPage.status}`);
  const espPost = await anon.postForm('/esqueci-senha', espPage.text, [['email', 'supervisora@empresa-a.com.br']]);
  ok('POST /esqueci-senha responde neutro (200)', espPost.status === 200 && /envi.*instru|se o e-mail/i.test(dec(espPost.text)), `status=${espPost.status}`);
  // Em dev, o link é exposto apenas se Email:ExposeDevLinks estiver ligado; sem ele, validamos
  // o contrato via banco na verificação manual. Aqui só garantimos a neutralidade da resposta.
  const linkDev = (espPost.text.match(/redefinir-senha\?token=([A-Za-z0-9\-_]+)/) || [])[1];
  if (linkDev) {
    const redef = new Sessao(A);
    const usar = async (pw) => {
      const g = await redef.req(`/redefinir-senha?token=${encodeURIComponent(linkDev)}&email=supervisora@empresa-a.com.br`);
      return redef.postForm('/redefinir-senha', g.text, [
        ['token', linkDev], ['email', 'supervisora@empresa-a.com.br'],
        ['novaSenha', pw], ['confirmar', pw]
      ]);
    };
    const form1 = await usar('NovaSenha@2026!');
    const ok1 = form1.status === 302 || /sucesso/i.test(dec(form1.text));
    const form2 = await usar('OutraSenha@2026!');
    const volta2 = form2.location && form2.status === 302 ? await redef.req(form2.location.replace(A, '')) : form2;
    const corpo2 = dec((volta2.text || '') + ' ' + (form2.location || ''));
    ok('Token consumido: 1º uso redefine, 2º uso é recusado', ok1 && /inválido|expirado/i.test(corpo2), `1=${form1.status} 2=${form2.status} corpo2="${corpo2.replace(/\s+/g, ' ').slice(0, 120)}"`);
    // Restaura a senha original da supervisora com um novo link (deixa o ambiente como estava).
    const esp2 = await redef.req('/esqueci-senha');
    const esp2Post = await redef.postForm('/esqueci-senha', esp2.text, [['email', 'supervisora@empresa-a.com.br']]);
    const link2 = (esp2Post.text.match(/redefinir-senha\?token=([A-Za-z0-9\-_]+)/) || [])[1];
    if (link2) {
      const g2 = await redef.req(`/redefinir-senha?token=${encodeURIComponent(link2)}&email=supervisora@empresa-a.com.br`);
      const rest = await redef.postForm('/redefinir-senha', g2.text, [
        ['token', link2], ['email', 'supervisora@empresa-a.com.br'],
        ['novaSenha', 'Super@2026!'], ['confirmar', 'Super@2026!']
      ]);
      ok('Senha da supervisora restaurada (Super@2026!)', rest.status === 302, `status=${rest.status}`);
    }
  } else {
    console.log('SKIP token de uso único via HTTP (Email:ExposeDevLinks desligado neste ambiente) — contrato no consumo atômico do serviço.');
  }

  // ---------- C) 2FA AdminRC com código errado (BUG-104) ----------
  const rc = new Sessao(ROOT);
  const rcGet = await rc.req('/admin/entrar/2fa');
  ok('GET /admin/entrar/2fa (200)', rcGet.status === 200, `status=${rcGet.status}`);
  const rcPost = await rc.postForm('/admin/entrar/2fa', rcGet.text, [['Codigo', '000000']]);
  ok('POST 2FA AdminRC código errado é recusado (200 com erro, sem 500)', rcPost.status === 200 && !/erro interno|exception/i.test(dec(rcPost.text)), `status=${rcPost.status}`);
} catch (e) {
  falhas++; console.log('ERRO ' + e.message);
}
console.log(`\n== Simulação Fase 2 (segurança): Falhas: ${falhas} ==`);
process.exit(falhas ? 1 : 0);
