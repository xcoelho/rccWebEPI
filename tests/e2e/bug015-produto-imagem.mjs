// BUG-015: salvar produto com imagem redirecionava para /produtos/{id} (404).
// Valida: login -> GET detalhe -> POST salvarbasico (multipart com PNG) -> 302 p/ /produtos/detalhe/{id} -> GET detalhe 200 -> GET imagem 200.
const BASE = process.env.EPI_BASE_A || 'http://empresa-a.localhost:5080';
// O seed gera IDs dinâmicos (Guid v7); localiza a Botina na lista de produtos em vez de fixar um ID.
let PRODUTO_ID = process.env.EPI_PRODUTO_BOTINA_ID || '';
let falhas = 0;
const ok = (d, c, e = '') => { console.log(`${c ? 'OK  ' : 'FAIL'} ${d}${e ? ' — ' + e : ''}`); if (!c) falhas++; };
const token = h => (h.match(/name="__RequestVerificationToken"[^>]*value="([^"]+)"/) || [])[1] || '';

// PNG 1x1 válido (header + IDAT mínimo)
const png1x1 = Buffer.from(
  'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8Xw8AAwMCAO+ip1sAAAAASUVORK5CYII=',
  'base64');

class Sessao {
  constructor(base) { this.base = base; this.cookies = new Map(); }
  headers(extra = {}) {
    const h = { ...extra };
    if (this.cookies.size) h['Cookie'] = [...this.cookies].map(([k, v]) => `${k}=${v}`).join('; ');
    return h;
  }
  gravarCookies(res) {
    if (typeof res.headers.getSetCookie !== 'function') return;
    for (const sc of res.headers.getSetCookie()) {
      const par = sc.split(';')[0]; const i = par.indexOf('=');
      const k = par.slice(0, i).trim(); const v = par.slice(i + 1);
      if (!v || /expires=Thu, 01 Jan 1970/i.test(sc)) this.cookies.delete(k); else this.cookies.set(k, v);
    }
  }
}

const s = new Sessao(BASE);

// login
{
  const g = await fetch(BASE + '/entrar', { headers: s.headers(), redirect: 'manual' });
  s.gravarCookies(g);
  const html = await g.text();
  const body = new URLSearchParams({ __RequestVerificationToken: token(html), Usuario: 'admin', Senha: 'Admin@2026!' });
  const p = await fetch(BASE + '/entrar', { method: 'POST', headers: s.headers({ 'Content-Type': 'application/x-www-form-urlencoded' }), body: body.toString(), redirect: 'manual' });
  s.gravarCookies(p);
  ok('login admin (302)', p.status === 302, `status=${p.status}`);
}

// localiza a Botina na lista (seed usa IDs dinâmicos; o nome vem com entidade HTML)
if (!PRODUTO_ID) {
  const lista = await fetch(BASE + '/produtos', { headers: s.headers(), redirect: 'manual' });
  s.gravarCookies(lista);
  const listaHtml = await lista.text();
  const mBotina = listaHtml.match(/href="\/produtos\/detalhe\/([0-9a-fA-F-]{36})"[^>]*>\s*Botina/);
  PRODUTO_ID = mBotina ? mBotina[1] : '';
  ok('Botina localizada na lista de produtos', !!PRODUTO_ID);
}

// detalhe atual (pega token + valores atuais dos campos)
const det = await fetch(`${BASE}/produtos/detalhe/${PRODUTO_ID}`, { headers: s.headers(), redirect: 'manual' });
s.gravarCookies(det);
const detHtml = await det.text();
ok('GET /produtos/detalhe/{id} (200)', det.status === 200, `status=${det.status}`);
const tok = token(detHtml);
const campo = n => (detHtml.match(new RegExp(`name="${n}"[^>]*value="([^"]*)"`)) || [])[1] || '';
const nomeProduto = campo('nome');
const tempo = campo('tempoMaximoUsoDias') || '365';
const unidade = campo('unidadeMedida') || 'PAR';
const embalagem = campo('unidadesPorEmbalagem') || '1';
ok('detalhe contém token antiforgery', !!tok);

// POST salvarbasico com imagem (multipart)
const boundary = '----BUG015' + Date.now();
const partes = [];
const campoTxt = (n, v) => partes.push(Buffer.from(`--${boundary}\r\nContent-Disposition: form-data; name="${n}"\r\n\r\n${v}\r\n`));
campoTxt('__RequestVerificationToken', tok);
campoTxt('id', PRODUTO_ID);
campoTxt('nome', nomeProduto);
campoTxt('tempoMaximoUsoDias', tempo);
campoTxt('retiradaObrigatoria', '0');
campoTxt('unidadesPorEmbalagem', embalagem);
campoTxt('unidadeMedida', unidade);
campoTxt('estoqueMinimo', '5');
campoTxt('permiteDevolucao', 'true');
campoTxt('ativo', 'true');
partes.push(Buffer.from(`--${boundary}\r\nContent-Disposition: form-data; name="imagem"; filename="botina-teste.png"\r\nContent-Type: image/png\r\n\r\n`));
partes.push(png1x1);
partes.push(Buffer.from(`\r\n--${boundary}--\r\n`));
const corpo = Buffer.concat(partes);

const post = await fetch(BASE + '/produtos/salvarbasico', {
  method: 'POST',
  headers: s.headers({ 'Content-Type': `multipart/form-data; boundary=${boundary}` }),
  body: corpo,
  redirect: 'manual'
});
s.gravarCookies(post);
const loc = post.headers.get('location') || '';
console.log(`     POST /produtos/salvarbasico -> ${post.status} Location: ${loc}`);
ok('POST salvarbasico retorna 302', post.status === 302, `status=${post.status}`);
ok('BUG-015: Location aponta p/ /produtos/detalhe/{id} (não /produtos/{id})',
  loc.includes(`/produtos/detalhe/${PRODUTO_ID}`), `loc=${loc}`);

// seguir o redirect
if (loc) {
  const seg = await fetch(BASE + loc.replace(BASE, ''), { headers: s.headers(), redirect: 'manual' });
  s.gravarCookies(seg);
  const txt = await seg.text();
  ok('GET destino do redirect (200)', seg.status === 200, `status=${seg.status}`);
  ok('destino mostra produto + sem erro 404', seg.status === 200 && txt.includes('Salvar alterações'), `status=${seg.status}`);
}

// imagem salva e servida
const img = await fetch(`${BASE}/produtos/imagem/${PRODUTO_ID}`, { headers: s.headers(), redirect: 'manual' });
const ct = img.headers.get('content-type') || '';
const bytes = Buffer.from(await img.arrayBuffer());
ok('GET /produtos/imagem/{id} retorna imagem', img.status === 200 && ct.includes('image'), `status=${img.status} ct=${ct} bytes=${bytes.length}`);

console.log(`\n== BUG-015 validação: Falhas: ${falhas} ==`);
process.exit(falhas === 0 ? 0 : 1);
