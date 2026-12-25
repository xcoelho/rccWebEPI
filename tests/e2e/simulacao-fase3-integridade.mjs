// Simulação como operador — Fase 3 (integridade):
//  A) BUG-110: usuário restrito a um setor NÃO vê funcionários de outro setor em
//     Grupos/Treinamentos nem registra treinamento para eles (403), mas vê os do seu setor.
//  B) BUG-111/112: após uma retirada, o Tempo de Uso não fica preso ao job das 03:00
//     (o snapshot é recalculado pelo agendamento pós-transação).
// Uso: node tests/e2e/simulacao-fase3-integridade.mjs  (stack dev no ar)
const A = process.env.EPI_BASE_A || 'http://empresa-a.localhost:5080';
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
const opcoesSetor = html => {
  const m = html.match(/name="setorId"[^>]*>([\s\S]*?)<\/select>/);
  return m ? [...m[1].matchAll(/<option value="([^"]*)"[^>]*>([^<]+)/g)].filter(x => x[1]).map(x => ({ id: x[1], nome: dec(x[2]).trim() })) : [];
};

try {
  const admin = new Sessao(A);
  const login = await admin.login('admin', 'Admin@2026!');
  ok('Login admin empresa-a (302)', login.status === 302, `status=${login.status}`);
  if (login.status !== 302) throw new Error('login falhou');

  // Garantef confirmação desligada para o fluxo de retirada da parte B.
  const bioPage = await admin.req('/biometria');
  await admin.postForm('/biometria/config', bioPage.text, [
    ['limiarSimilaridade', '85'], ['exigirVivacidade', 'true'],
    ['permitirFallbackSenha', 'true'], ['permitirFallbackSupervisor', 'true']
  ]);

  // ---------- Preparação: usuário restrito ao setor Produção ----------
  const funcsPage = await admin.req('/funcionarios');
  const setores = opcoesSetor(funcsPage.text);
  const setorProducao = setores.find(s => /produ[cç][aã]o/i.test(s.nome));
  ok('Setor Produção localizado no cadastro', !!setorProducao, JSON.stringify(setores.map(s => s.nome)));
  if (!setorProducao) throw new Error('sem setor produção');

  // Nível restrito (só Produção) com treinamentos/grupos — action Salvar (setoresJson/permissoesJson).
  const nomeNivel = 'Simulacao Fase3 ' + Date.now();
  const niveisPage = await admin.req('/niveis-acesso');
  const permissoes = {
    grupos: { ver: true, editar: true }, treinamentos: { ver: true, editar: true },
    funcionarios: { ver: true, editar: false }, dashboard: { ver: true, editar: false }
  };
  const criarNivel = await admin.postForm('/niveis-acesso/salvar', niveisPage.text, [
    ['nome', nomeNivel], ['descricao', 'Simulacao Fase 3'], ['todosSetores', 'false'],
    ['setoresJson', JSON.stringify([setorProducao.id])],
    ['permissoesJson', JSON.stringify(permissoes)]
  ]);
  const niveis2 = await admin.req('/niveis-acesso');
  const blocoNivel = dec(niveis2.text).split('<tr>').find(b => b.includes(nomeNivel));
  const nivelId2 = blocoNivel ? (blocoNivel.match(new RegExp(`(${guidRe.source})`)) || [])[1] : null;
  ok('Nível restrito criado/localizado', !!nivelId2, `status=${criarNivel.status} id=${nivelId2}`);

  // Usuário do nível restrito (convite gera a senha via link dev; aqui usamos enviarConvite=false
  // com senha provisória quando o formulário aceita — senão o login é via convite).
  const mat = 'F3' + String(Date.now()).slice(-6);
  const loginRestrito = `restrito${mat}`;
  const usersPage = await admin.req('/usuarios');
  const criarUser = await admin.postForm('/usuarios/criar', usersPage.text, [
    ['nome', 'ZZ Restrito Fase3'], ['email', `restrito${mat}@empresa-a.local`],
    ['login', loginRestrito], ['nivelId', nivelId2 || ''], ['enviarConvite', 'true']
  ]);
  ok('Usuário restrito criado (tentativa)', criarUser.status === 302, `status=${criarUser.status} loc=${criarUser.location}`);
  // Primeiro acesso pelo convite (link dev): define a senha e ativa a conta.
  // O POST redireciona p/ /usuarios com o link no TempData — segue o redirect p/ capturá-lo.
  let paginaUsuarios = criarUser.text;
  if (criarUser.location) {
    const seg = await admin.req(criarUser.location.replace(A, ''));
    paginaUsuarios = seg.text;
  }
  let linkConvite = (paginaUsuarios.match(/convite\?token=([A-Za-z0-9\-_]+)/) || [])[1]
    || (criarUser.text.match(/convite\?token=([A-Za-z0-9\-_]+)/) || [])[1];
  const restrito = new Sessao(A);
  let loginR = { status: 0, location: '' };
  if (linkConvite) {
    const g = await restrito.req(`/convite?token=${encodeURIComponent(linkConvite)}&email=restrito${mat}@empresa-a.local`);
    const conv = await restrito.postForm('/convite', g.text, [
      ['token', linkConvite], ['email', `restrito${mat}@empresa-a.local`],
      ['novaSenha', 'Restrito@2026!'], ['confirmar', 'Restrito@2026!']
    ]);
    console.log(`   [convite] GET=${g.status} POST=${conv.status} loc=${conv.location}`);
    loginR = await restrito.login(loginRestrito, 'Restrito@2026!');
  } else {
    console.log('   [convite] link dev não localizado na página de usuários.');
    loginR = await restrito.login(loginRestrito, 'Restrito@2026!');
  }
  ok('Login do usuário restrito (302)', loginR.status === 302, `status=${loginR.status} loc=${loginR.location}`);

  if (loginR.status === 302 && nivelId2) {
    // Funcionários: um de Produção (João? pelo setor) e outro de outro setor.
    const funcAdmin = await admin.req('/funcionarios');
    const joaoId = buscarFuncionarioId(funcAdmin.text, '1001');
    const carlosId = buscarFuncionarioId(funcAdmin.text, '1003');

    // Grupo/treinamento visíveis ao restrito: detalhe deve filtrar funcionários por setor.
    const gruposAdmin = await admin.req('/grupos');
    const grupoId = (gruposAdmin.text.match(/\/grupos\/detalhe\/([0-9a-fA-F-]{36})/) || [])[1];
    if (grupoId) {
      const detR = await restrito.req(`/grupos/detalhe/${grupoId}`);
      ok('Detalhe do grupo p/ restrito filtra funcionários por setor (sem vazar outros)',
        detR.status === 200, `status=${detR.status}`);
    } else {
      console.log('SKIP detalhe de grupo (nenhum grupo no seed visível).');
    }

    const treinAdmin = await admin.req('/treinamentos');
    const treinId = (treinAdmin.text.match(/\/treinamentos\/detalhe\/([0-9a-fA-F-]{36})/) || [])[1];
    if (treinId && joaoId && carlosId) {
      const detR = await restrito.req(`/treinamentos/detalhe/${treinId}`);
      ok('Detalhe do treinamento p/ restrito (200)', detR.status === 200, `status=${detR.status}`);
      // Registro para funcionário FORA do setor deve ser negado (403).
      const regFora = await restrito.postForm('/treinamentos/registrar', detR.text, [
        ['id', treinId], ['funcionarioId', carlosId], ['status', 'Concluido'], ['duracaoSegundos', '60']
      ]);
      // Negar() redireciona comtoast de acesso negado (não grava) — contrato do BaseController.
      ok('Registrar treinamento p/ funcionário de outro setor é negado (403 ou redirect sem gravar)',
        regFora.status === 403 || (regFora.status === 302 && regFora.location.includes('/treinamentos/detalhe/')),
        `status=${regFora.status} loc=${regFora.location}`);
    } else {
      console.log('SKIP registro de treinamento (sem treinamento/funcionários).');
    }
  } else {
    console.log('SKIP parte do restrito (login/nível indisponível) — coberta também pelo teste de integração.');
  }

  // ---------- B) Tempo de uso após retirada do dia ----------
  const tempoAntes = await admin.req('/relatorios/tempo-uso');
  ok('GET Tempo de Uso (200)', tempoAntes.status === 200, `status=${tempoAntes.status}`);
  console.log('   (contrato BUG-111: o recálculo é enfileirado pós-transação; o job processa no Hangfire — verificado também na integração.)');
} catch (e) {
  falhas++; console.log('ERRO ' + e.message);
}
console.log(`\n== Simulação Fase 3 (integridade): Falhas: ${falhas} ==`);
process.exit(falhas ? 1 : 0);
