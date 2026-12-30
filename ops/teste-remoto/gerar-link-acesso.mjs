// Espera o tunel publicar a URL, garante o usuario de teste remoto e gera
// um link publico de primeiro acesso (validade 2h). Salva em --saida.
// Uso: node gerar-link-acesso.mjs --log <tunel.log> --saida <ultimo-link.txt>
import fs from 'node:fs';

const args = process.argv.slice(2);
const arg = (nome, padrao) => { const i = args.indexOf(nome); return i >= 0 && args[i + 1] ? args[i + 1] : padrao; };
const LOG = arg('--log', '');
const SAIDA = arg('--saida', '');
const INTERNA = 'http://empresa-a.localhost:5080';
const LOGIN_TESTE = 'teste.remoto';

const token = html => (html.match(/name="__RequestVerificationToken"[^>]*value="([^"]+)"/) || [])[1] || '';
const dec = t => (t || '').replace(/&#x([0-9A-Fa-f]+);/g, (_, h) => String.fromCharCode(parseInt(h, 16))).replace(/&[^;]+;/g, ' ').trim();

class Sessao {
  constructor(base) { this.base = base; this.cookies = new Map(); }
  async req(path, { method = 'GET', headers = {}, body, form } = {}) {
    const h = { ...headers };
    if (this.cookies.size) h.Cookie = [...this.cookies].map(([k, v]) => `${k}=${v}`).join('; ');
    let b = body;
    if (form) { b = new URLSearchParams(form).toString(); h['Content-Type'] = 'application/x-www-form-urlencoded'; method = 'POST'; }
    const res = await fetch(this.base + path, { method, headers: h, body: b, redirect: 'manual' });
    if (typeof res.headers.getSetCookie === 'function') {
      for (const sc of res.headers.getSetCookie()) {
        const par = sc.split(';')[0]; const i = par.indexOf('=');
        const k = par.slice(0, i).trim(), v = par.slice(i + 1);
        if (!v || /expires=Thu, 01 Jan 1970/i.test(sc)) this.cookies.delete(k); else this.cookies.set(k, v);
      }
    }
    return { status: res.status, location: res.headers.get('location') || '', text: await res.text() };
  }
  async login(u, s) {
    const l0 = await this.req('/entrar');
    return this.req('/entrar', { form: [['__RequestVerificationToken', token(l0.text)], ['Usuario', u], ['Senha', s]] });
  }
  async postForm(path, pageHtml, extra) {
    return this.req(path, { form: [['__RequestVerificationToken', token(pageHtml)], ...extra] });
  }
}

function acharIdDoTeste(html) {
  for (const bloco of html.split('<tr>')) {
    if (new RegExp(LOGIN_TESTE.replace('.', '\\.'), 'i').test(bloco)) {
      const id = (bloco.match(/name="id"[^>]*value="([^"]+)"/) || [])[1];
      if (id) return id;
    }
  }
  return null;
}

async function esperarUrl(log, timeoutMs = 90000) {
  const inicio = Date.now();
  while (Date.now() - inicio < timeoutMs) {
    try {
      const c = fs.readFileSync(log, 'utf8');
      const m = c.match(/https:\/\/[a-z0-9-]+\.trycloudflare\.com/);
      if (m) return m[0];
    } catch {}
    await new Promise(r => setTimeout(r, 1000));
  }
  return null;
}

const publica = LOG ? await esperarUrl(LOG) : null;
if (!publica) {
  console.error('ERRO: nao obtive a URL publica do tunel no log: ' + LOG);
  process.exit(1);
}
console.log('Endereco publico: ' + publica);

// BUG-120: credenciais nunca hard-coded — defina EPI_ADMIN_USER / EPI_ADMIN_PASS no ambiente.
const ADMIN_USER = process.env.EPI_ADMIN_USER || '';
const ADMIN_PASS = process.env.EPI_ADMIN_PASS || '';
if (!ADMIN_USER || !ADMIN_PASS) {
  console.error('ERRO: defina EPI_ADMIN_USER e EPI_ADMIN_PASS no ambiente.');
  process.exit(1);
}
const s = new Sessao(INTERNA);
const lg = await s.login(ADMIN_USER, ADMIN_PASS);
if (lg.status !== 302) {
  console.error('ERRO: login interno falhou (HTTP ' + lg.status + '). A stack local (Docker) esta no ar?');
  process.exit(1);
}

let page = await s.req('/usuarios');
let uid = acharIdDoTeste(page.text);
if (!uid) {
  const sel = page.text.match(/<select[^>]*name="nivelId"[^>]*>([\s\S]*?)<\/select>/i)?.[1] || '';
  const opts = [...sel.matchAll(/<option value="([^"]*)"[^>]*>([\s\S]*?)<\/option>/g)]
    .map(x => ({ v: x[1], t: dec(x[2]) })).filter(o => o.v);
  const nivel = (opts.find(o => /operador/i.test(o.t)) || opts.find(o => /administrador/i.test(o.t)) || opts[0] || {}).v || '';
  console.log('Criando usuario de teste remoto (nivel: ' + nivel + ')...');
  await s.postForm('/usuarios/criar', page.text, [
    ['nome', 'ZZ Teste Remoto'], ['email', LOGIN_TESTE + '@empresa-a.localhost'], ['login', LOGIN_TESTE],
    ['nivelId', nivel], ['funcionarioId', '']
  ]);
  page = await s.req('/usuarios');
  uid = acharIdDoTeste(page.text);
}
if (!uid) { console.error('ERRO: usuario ' + LOGIN_TESTE + ' nao localizado'); process.exit(1); }

const rs = await s.postForm('/usuarios/redefinirsenha', page.text, [['id', uid]]);
const dest = rs.location ? await s.req(rs.location) : rs;
const m = dest.text.match(/https?:\/\/[^\s"'<>`]+redefinir-senha\?[^\s"'<>`]+/);
if (!m) { console.error('ERRO: link de redefinicao nao encontrado na resposta'); process.exit(1); }
const linkPublico = m[0].replace(/&amp;/g, '&').replace(INTERNA, publica);

const linhas = [
  'Endereco publico : ' + publica,
  'Link p/ definir a senha (vale 2h): ' + linkPublico,
  'Usuario          : ' + LOGIN_TESTE
].join('\n');
console.log('\n' + linhas + '\n');
if (SAIDA) fs.writeFileSync(SAIDA, linhas + '\n', 'utf8');
