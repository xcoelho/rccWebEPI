const BASE = process.env.EPI_BASE_A || 'http://empresa-a.localhost:5080';
const ROOT = process.env.EPI_BASE_ROOT || 'http://localhost:5080';
const token = h => (h.match(/name="__RequestVerificationToken"[^>]*value="([^"]+)"/) || [])[1] || '';
const guidRe = /[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}/;
const decodeHtml = s => s.replace(/&amp;/g, '&').replace(/&quot;/g, '"');
let total = 0, falhas = 0;
const ok = (d, c, extra = '') => { total++; if (c) console.log('OK  ', d); else { falhas++; console.log('FAIL', d, extra ? '— ' + extra : ''); } };

class Sessao {
  constructor(base) { this.base = base; this.cookies = new Map(); }
  headers(extra = {}) { const h = { ...extra }; if (this.cookies.size) h['Cookie'] = [...this.cookies].map(([k, v]) => `${k}=${v}`).join('; '); return h; }
  store(res) {
    if (typeof res.headers.getSetCookie !== 'function') return;
    for (const sc of res.headers.getSetCookie()) {
      const par = sc.split(';')[0]; const i = par.indexOf('=');
      const k = par.slice(0, i).trim(); const v = par.slice(i + 1);
      if (!v || /expires=Thu, 01 Jan 1970/i.test(sc)) this.cookies.delete(k); else this.cookies.set(k, v);
    }
  }
  async req(path, { method = 'GET', form, binary = false } = {}) {
    const h = this.headers(); let body;
    if (form) {
      const usp = new URLSearchParams();
      for (const [k, v] of form) usp.append(k, v);
      body = usp.toString(); h['Content-Type'] = 'application/x-www-form-urlencoded'; method = 'POST';
    }
    const res = await fetch(this.base + path, { method, headers: h, body, redirect: 'manual' });
    this.store(res);
    const out = { status: res.status, location: res.headers.get('location') || '', headers: res.headers };
    if (binary) { out.buf = Buffer.from(await res.arrayBuffer()); out.text = ''; return out; }
    out.text = await res.text();
    return out;
  }
  async login(usuario, senha, path = '/entrar') {
    const r = await this.req(path);
    return this.req(path, { form: [['__RequestVerificationToken', token(r.text)], ['Usuario', usuario], ['Senha', senha]] });
  }
  postForm(path, pageHtml, extra) { return this.req(path, { form: [['__RequestVerificationToken', token(pageHtml)], ...extra] }); }
  async multipart(path, fd) {
    const res = await fetch(this.base + path, { method: 'POST', headers: this.headers(), body: fd, redirect: 'manual' });
    this.store(res);
    return { status: res.status, location: res.headers.get('location') || '', text: await res.text() };
  }
}
const toast = (html, cls) => { const m = html.match(new RegExp(`<div class="toast ${cls}"><span>([\\s\\S]*?)<\\/span>`)); return m ? m[1].replace(/<[^>]+>/g, '').replace(/&quot;/g, '"').replace(/&#x([0-9a-f]+);/gi, (_, h) => String.fromCharCode(parseInt(h, 16))) : ''; };
const dataLinesCsv = res => { const buf = res.buf || Buffer.from(res.text || ''); return buf.toString('utf8').replace(/^\uFEFF/, '').split(/\r?\n/).filter(l => l.trim()); };
const tableRows = html => { const m = html.match(/<tbody>([\s\S]*?)<\/tbody>/); if (!m) return 0; return [...m[1].matchAll(/<tr[^>]*>([\s\S]*?)<\/tr>/g)].filter(x => !x[1].includes('class="empty"')).length; };

(async () => {
  const a = new Sessao(BASE);
  let r = await a.login('admin', 'Admin@2026!');
  ok('login admin empresa-a', r.status === 302 && r.location === '/', `status=${r.status} loc=${r.location}`);

  const funcPage = await a.req('/funcionarios');
  const funcs = {};
  for (const b of funcPage.text.split('<tr>')) {
    const mid = b.match(new RegExp(`/funcionarios/editar/(${guidRe.source})`)); const mat = (b.match(/>(\d{4})</) || [])[1];
    if (mid && mat) funcs[mat] = mid[1];
  }
  const carlos = funcs['1003'], maria = funcs['1002'];
  const armPage = await a.req('/armazens');
  const portaria = (() => { for (const b of armPage.text.split('<tr>')) if (b.includes('Portaria Central')) return (b.match(new RegExp(`/armazens/detalhe/(${guidRe.source})`)) || [])[1]; return null; })();
  ok('ids do seed localizados', !!carlos && !!maria && !!portaria);

  // A1 AdminRC
  {
    const rc = new Sessao(ROOT);
    const pg = await rc.req('/admin/entrar');
    const lr = await rc.req('/admin/entrar', { form: [['__RequestVerificationToken', token(pg.text)], ['Email', 'admin@adminrc.local'], ['Senha', 'AdminRC@2026!']] });
    ok('A1 AdminRC login redireciona para /admin', lr.status === 302 && (lr.location || '').startsWith('/admin'), `status=${lr.status} loc=${lr.location}`);
    const adm = await rc.req('/admin');
    ok('A1 AdminRC /admin responde 200', adm.status === 200 && !adm.text.includes('Erro interno'), `status=${adm.status}`);
  }

  // A2 redirects Funcionários
  {
    const suffix = Date.now().toString().slice(-6);
    const mat = `E2E${suffix}`;
    const r1 = await a.postForm('/funcionarios/criar', funcPage.text, [['nome', 'ZZ E2E Funcionario'], ['matricula', mat]]);
    const fid = (r1.location || '').match(new RegExp(`/funcionarios/editar/(${guidRe.source})`))?.[1];
    ok('A2 criar funcionário → /funcionarios/editar/{id}', r1.status === 302 && !!fid, `loc=${r1.location}`);
    if (fid) {
      const ed = await a.req(`/funcionarios/editar/${fid}`);
      ok('A2 destino do criar é 200', ed.status === 200, `status=${ed.status}`);
      const r2 = await a.postForm('/funcionarios/salvarbasico', ed.text, [['id', fid], ['nome', 'ZZ E2E Funcionario'], ['matricula', mat], ['situacao', '1'], ['tipoAcesso', '1']]);
      ok('A2 salvarbasico → /funcionarios/editar/{id}?tab=geral', r2.status === 302 && r2.location === `/funcionarios/editar/${fid}?tab=geral`, `loc=${r2.location}`);
      const del = await a.postForm('/funcionarios/excluir', ed.text, [['id', fid]]);
      ok('A2 cleanup excluir funcionário temporário', del.status === 302 && del.location === '/funcionarios', `status=${del.status}`);
    }
    const edMaria = await a.req(`/funcionarios/editar/${maria}`);
    const rex = await a.postForm('/funcionarios/excluir', edMaria.text, [['id', maria]]);
    const rexPg = rex.location ? await a.req(rex.location) : null;
    ok('A2 excluir bloqueado por histórico → editar/{id} com erro', rex.status === 302 && rex.location === `/funcionarios/editar/${maria}` && rexPg && toast(rexPg.text, 'error').includes('não pode ser excluído'), `loc=${rex.location}`);
  }

  // A7 convite de usuário
  {
    const page = await a.req('/usuarios');
    const nivelBlock = (page.text.match(/<select[^>]*name="nivelId"[^>]*>([\s\S]*?)<\/select>/) || [])[1] || '';
    const nivel = [...nivelBlock.matchAll(/<option value="([^"]+)"[^>]*>([^<]+)<\/option>/g)].find(x => x[2].includes('Administrador'))?.[1];
    const suf = Date.now().toString().slice(-6);
    const login = `e2e${suf}`, email = `${login}@empresa-a.com.br`;
    const cr = await a.postForm('/usuarios/criar', page.text, [['nome', 'ZZ E2E User'], ['email', email], ['login', login], ['nivelId', nivel], ['enviarConvite', 'true']]);
    const after = await a.req('/usuarios');
    const link = (after.text.match(/<code id="link-dev"[^>]*>([\s\S]*?)<\/code>/) || [])[1];
    ok('A7 convite gerado pelo modal de usuários', cr.status === 302 && !!link && decodeHtml(link).includes('/convite?token='), `status=${cr.status}`);
    let uid = null;
    for (const b of after.text.split('<tr>')) if (b.includes(login)) { uid = (b.match(new RegExp(`name="id" value="(${guidRe.source})"`)) || [])[1]; break; }
    if (uid) {
      const off = await a.postForm('/usuarios/alternarativo', after.text, [['id', uid]]);
      ok('A7 cleanup desativa usuário temporário', off.status === 302);
    }
  }

  // A8 alerta ativo
  {
    let page = await a.req('/notificacoes');
    const cr = await a.postForm('/notificacoes/salvar', page.text, [['nome', 'ZZ E2E Alerta'], ['tipo', '1'], ['emails', 'e2e@empresa-a.com.br'], ['ativo', 'true']]);
    page = await a.req('/notificacoes');
    let row = [...page.text.split('<tr>')].find(b => b.includes('ZZ E2E Alerta'));
    ok('A8 alerta criado com ativo=true fica Ativo', cr.status === 302 && !!row && row.includes('>Ativo<'));
    const aid = row ? (row.match(new RegExp(`name="id" value="(${guidRe.source})"`)) || [])[1] : null;
    if (aid) {
      const ed = await a.postForm('/notificacoes/salvar', page.text, [['id', aid], ['nome', 'ZZ E2E Alerta'], ['tipo', '1'], ['emails', 'e2e@empresa-a.com.br']]);
      page = await a.req('/notificacoes');
      row = [...page.text.split('<tr>')].find(b => b.includes('ZZ E2E Alerta')) || '';
      ok('A8 editar sem ativo deixa Inativo', ed.status === 302 && row.includes('>Inativo<'));
      const del = await a.postForm('/notificacoes/excluir', page.text, [['id', aid]]);
      ok('A8 cleanup exclui alerta', del.status === 302);
    }
  }

  // A3 restrição por setor
  {
    const s = new Sessao(BASE);
    const ls = await s.login('supervisora', 'Super@2026!');
    ok('A3 login supervisora', ls.status === 302);
    const det = await s.req(`/funcionarios/detalhes/${carlos}`);
    ok('A3 detalhes de Carlos negado (403)', det.status === 403, `status=${det.status}`);
    for (const [nome, path] of [['retiradas', `/retiradas/nova?funcionarioId=${carlos}&armazemId=${portaria}`], ['devolucoes', `/devolucoes/nova?funcionarioId=${carlos}&armazemId=${portaria}`], ['trocas', `/trocas/nova?funcionarioId=${carlos}&armazemId=${portaria}`]]) {
      const p = await s.req(path);
      ok(`A3 nova ${nome} não expõe Carlos`, p.status === 200 && !p.text.includes('Carlos Eduardo') && p.text.includes('fora dos setores'), `status=${p.status}`);
    }
    const tokPage = await s.req('/funcionarios');
    const postRet = await s.postForm('/retiradas/registrar', tokPage.text, [['funcionarioId', carlos], ['armazemId', portaria], ['item', '00000000-0000-0000-0000-000000000000'], ['tamanho_00000000-0000-0000-0000-000000000000', '00000000-0000-0000-0000-000000000000']]);
    ok('A3 POST retirada fora do setor → 403', postRet.status === 403, `status=${postRet.status}`);
    const fe = await s.req('/fichas/emitidas');
    ok('A3 fichas emitidas não mostram Carlos', fe.status === 200 && !fe.text.includes('Carlos Eduardo'));
    const edCar = await s.req(`/funcionarios/editar/${carlos}`);
    ok('A3 editar Carlos continua 403', edCar.status === 403);
    // BUG-067: detalhes de transações também respeitam o setor (antes retornavam 200).
    // Usa transações do Carlos (matrícula 1003, fora do setor da supervisora), não a 1ª da lista.
    const extrIdCarlos = (html, recurso) => {
      for (const bloco of html.split('<tr>')) {
        if (bloco.includes('1003')) { const m = bloco.match(new RegExp(`/${recurso}/detalhes/(${guidRe.source})`)); if (m) return m[1]; }
      }
      return (html.match(new RegExp(`/${recurso}/detalhes/(${guidRe.source})`)) || [])[1];
    };
    const acharIdCarlos = async (recurso) => {
      for (let pagina = 1; pagina <= 10; pagina++) {
        const id = extrIdCarlos((await a.req(`/${recurso}?texto=1003&pagina=${pagina}`)).text, recurso);
        if (id) return id;
      }
      return null;
    };
    const retId = await acharIdCarlos('retiradas');
    const troId = await acharIdCarlos('trocas');
    // Devoluções do Carlos não existem no seed: procura uma devolução de funcionário fora de
    // Produção (Manutenção) na lista; sem nenhuma, o cenário é pulado explicitamente.
    let devId = null;
    {
      const htmlDev = (await a.req('/devolucoes')).text;
      for (const bloco of htmlDev.split('<tr>')) {
        const m = bloco.match(new RegExp(`/devolucoes/detalhes/(${guidRe.source})`));
        if (m && !bloco.includes('João') && !bloco.includes('1001') && !bloco.includes('Maria') && !bloco.includes('1002')) { devId = m[1]; break; }
      }
    }
    ok('BUG-067 ids de transações localizados', !!(retId && troId), `sem devolução fora de Produção no seed: ${!devId}`);
    if (retId) { const d = await s.req(`/retiradas/detalhes/${retId}`); ok('BUG-067 detalhe retirada fora do setor → 403', d.status === 403, `status=${d.status}`); }
    if (devId) { const d = await s.req(`/devolucoes/detalhes/${devId}`); ok('BUG-067 detalhe devolução fora do setor → 403', d.status === 403, `status=${d.status}`); }
    else console.log('SKIP BUG-067 devolução: seed sem devolução fora de Produção (200 seria correto)');
    if (troId) { const d = await s.req(`/trocas/detalhes/${troId}`); ok('BUG-067 detalhe troca fora do setor → 403', d.status === 403, `status=${d.status}`); }
  }
  {
    const page = await a.req('/niveis-acesso');
    const cr = await a.postForm('/niveis-acesso/salvar', page.text, [['nome', 'ZZ E2E Nivel Vazio'], ['todosSetores', ''], ['setoresJson', '[]'], ['permissoesJson', '{}']]);
    const after = await a.req('/niveis-acesso');
    ok('A3 nível sem setores é rejeitado', cr.status === 302 && !after.text.includes('ZZ E2E Nivel Vazio'), `status=${cr.status}`);
  }

  // A4 elegibilidade pós-troca
  {
    const devCarlos = await a.req(`/devolucoes/nova?funcionarioId=${carlos}&armazemId=${portaria}`);
    ok('A4 devolução Carlos não lista Botina 41 (trocada)', !devCarlos.text.includes('Tamanho: 41'));
    const troCarlos = await a.req(`/trocas/nova?funcionarioId=${carlos}&armazemId=${portaria}`);
    ok('A4 troca Carlos não lista Botina 41 (trocada)', !troCarlos.text.includes('Tamanho: 41'));
    const bot = await a.req('/produtos?busca=Botina');
    const botId = (bot.text.match(new RegExp(`/produtos/detalhe/(${guidRe.source})`)) || [])[1];
    const edCar = await a.req(`/funcionarios/editar/${carlos}?tab=tamanhos`);
    const selBot = (edCar.text.match(new RegExp(`<select[^>]*name="tamanho_${botId}"[^>]*>([\\s\\S]*?)</select>`)) || [])[1] || '';
    const tam41 = [...selBot.matchAll(/<option value="([0-9a-f-]{36})"[^>]*>41[^<]*</g)].map(x => x[1])[0];
    if (botId && tam41) {
      const devPage = await a.req(`/devolucoes/nova?funcionarioId=${carlos}&armazemId=${portaria}`);
      const post = await a.postForm('/devolucoes/registrar', devPage.text, [['funcionarioId', carlos], ['armazemId', portaria], ['sel', '0'], ['produto_0', botId], ['tamanho_0', tam41], ['certificado_0', ''], ['quantidade_0', '1']]);
      const errPg = post.location ? await a.req(post.location) : null;
      ok('A4 POST devolução de Botina 41 é rejeitado (R07)', post.status === 302 && post.location.includes('/devolucoes/nova') && errPg && /excede/i.test(errPg.text));
    } else ok('A4 ids Botina/41 localizados', false);
  }

  // A9 exportações
  {
    const laExp = await a.req('/logs-auditoria/exportar?formato=2&acao=Login');
    const laLines = dataLinesCsv(laExp).slice(1);
    ok('A9 logs auditoria export respeita acao=Login', laLines.length > 0 && laLines.every(l => l.split(';')[1] === 'Login'), `linhas=${laLines.length}`);
    const dPag = await a.req('/devolucoes?texto=zzzz_nao_existe');
    const dExp = await a.req('/devolucoes/exportar?formato=2&texto=zzzz_nao_existe');
    ok('A9 devoluções export respeita texto', dPag.text.includes('Nenhuma devolução encontrada') && dataLinesCsv(dExp).length === 1);
    const tPag = await a.req('/trocas?texto=zzzz_nao_existe');
    const tExp = await a.req('/trocas/exportar?formato=2&texto=zzzz_nao_existe');
    ok('A9 trocas export respeita texto', tPag.text.includes('Nenhuma troca encontrada') && dataLinesCsv(tExp).length === 1);
    const setManutOpt = [...funcPage.text.matchAll(/<option value="([0-9a-f-]{36})"[^>]*>([^<]*)<\/option>/g)].find(m => m[2].startsWith('Manuten'));
    const setManut = setManutOpt && setManutOpt[1];
    ok('A9 setor Manutenção localizado', !!setManut);
    if (setManut) {
      const trPag = await a.req(`/relatorios/registros-treinamento?setorId=${setManut}`);
      const trExp = await a.req(`/relatorios/exportar-registros-treinamento?formato=2&setorId=${setManut}`);
      ok('A9 treinamentos export respeita setor', tableRows(trPag.text) === dataLinesCsv(trExp).length - 1, `page=${tableRows(trPag.text)} csv=${dataLinesCsv(trExp).length - 1}`);
    } else ok('A9 treinamentos export respeita setor', false);
    const tuPage = await a.req('/relatorios/tempo-uso');
    await a.postForm('/relatorios/recalcular-tempo-uso', tuPage.text, []);
    const tuPag = await a.req('/relatorios/tempo-uso?texto=zzzz_nao_existe');
    const tuExp = await a.req('/relatorios/exportar-tempo-uso?formato=2&texto=zzzz_nao_existe');
    ok('A9 tempo de uso export respeita texto', tuPag.text.includes('Nenhum registro de tempo de uso') && dataLinesCsv(tuExp).length === 1);
    const loPag = await a.req('/logs-operacionais?origem=3');
    const linkExp = (loPag.text.match(/href="([^"]*\/logs-operacionais\/exportar\?[^"]*)"/) || [])[1] || '';
    ok('A9 link export operacionais inclui origem', linkExp.includes('origem=3'), linkExp);
    const loExp = await a.req('/logs-operacionais/exportar?formato=2&origem=3');
    const loLines = dataLinesCsv(loExp).slice(1);
    ok('A9 logs operacionais export respeita origem', loLines.length > 0 && loLines.every(l => /^(Máquina|Maquina)$/.test(l.split(';')[5])), `linhas=${loLines.length}`);
  }

  // A10 limite R05
  {
    const prodPage = await a.req('/produtos');
    const criados = [];
    try {
      for (let i = 1; i <= 4; i++) {
        const rr = await a.postForm('/produtos/criar', prodPage.text, [['nome', `ZZ-E2E-BLOQ-${Date.now()}-${i}`], ['tempoMaximoUsoDias', '30'], ['retiradaObrigatoria', '0'], ['unidadesPorEmbalagem', ''], ['unidadeMedida', 'UN'], ['permiteDevolucao', 'true']]);
        const id = (rr.location || '').match(new RegExp(`/produtos/detalhe/(${guidRe.source})`))?.[1];
        if (id) criados.push(id);
      }
      const allProd = await a.req('/produtos');
      const prodIds = [...new Set([...allProd.text.matchAll(new RegExp(`/produtos/detalhe/(${guidRe.source})`, 'g'))].map(m => m[1]))];
      const edJoao = await a.req(`/funcionarios/editar/${funcs['1001']}?tab=bloqueios`);
      await a.postForm('/funcionarios/salvarbloqueios', edJoao.text, [['id', funcs['1001']], ...prodIds.map(id => ['bloqueados', id])]);
      const after = await a.req(`/funcionarios/editar/${funcs['1001']}?tab=bloqueios`);
      const checked = [...after.text.matchAll(/<input[^>]*name="bloqueados"[^>]*>/g)].filter(m => /\bchecked\b/.test(m[0])).length;
      ok('A10 bloqueio >10 é rejeitado (permanece 1)', prodIds.length >= 11 && checked <= 1, `produtos=${prodIds.length} marcados=${checked}`);
      const prot = (await a.req('/produtos?busca=Protetor')).text.match(new RegExp(`/produtos/detalhe/(${guidRe.source})`))?.[1];
      if (prot) await a.postForm('/funcionarios/salvarbloqueios', after.text, [['id', funcs['1001']], ['bloqueados', prot]]);
    } finally {
      const p = await a.req('/produtos');
      for (const id of criados) await a.postForm('/produtos/excluir', p.text, [['id', id]]);
    }
  }

  // A13 vídeo treinamento
  {
    const tr = await a.req('/treinamentos');
    const tid = (tr.text.match(new RegExp(`/treinamentos/detalhe/(${guidRe.source})`)) || [])[1];
    if (tid) {
      const det = await a.req(`/treinamentos/detalhe/${tid}?tab=materiais`);
      const webm = Buffer.concat([Buffer.from([0x1A, 0x45, 0xDF, 0xA3]), Buffer.alloc(2048)]);
      const fd = new FormData();
      fd.append('__RequestVerificationToken', token(det.text));
      fd.append('id', tid);
      fd.append('arquivo', new Blob([webm], { type: 'video/webm' }), 'e2e-verify.webm');
      await a.multipart('/treinamentos/uploadvideo', fd);
      const p2 = await a.req(`/treinamentos/detalhe/${tid}?tab=materiais`);
      ok('A13 página de treinamento sem .ToString literal', !p2.text.includes('.ToString(') && p2.text.includes('MB') && p2.text.includes('e2e-verify.webm'));
      let vidId = null;
      for (const b of p2.text.split('<tr>')) if (b.includes('e2e-verify.webm')) { vidId = (b.match(new RegExp(`videoId=(${guidRe.source})`)) || [])[1]; break; }
      if (vidId) {
        const del = await a.postForm('/treinamentos/excluirvideo', p2.text, [['id', tid], ['videoId', vidId]]);
        ok('A13 cleanup vídeo', del.status === 302);
      }
    }
  }

  // A15 docs
  {
    const anon = await fetch(BASE + '/api/docs', { redirect: 'manual' });
    ok('A15 /api/docs em tenant exige login', anon.status === 302 && (anon.headers.get('location') || '').startsWith('/entrar'), `status=${anon.status}`);
    const adm = await a.req('/api/docs');
    ok('A15 /api/docs autenticado admin → 200', adm.status === 200 && adm.text.includes('Documentação da API'), `status=${adm.status}`);
    const rootDocs = await fetch(ROOT + '/api/docs', { redirect: 'manual' });
    ok('A15 /api/docs em host AdminRC público', rootDocs.status === 200, `status=${rootDocs.status}`);
  }

  console.log(`\n== Regressão varredura: ${total} verificações, Falhas: ${falhas} ==`);
  process.exit(falhas === 0 ? 0 : 1);
})();
