// BUG-016: sidebar marcava todos os itens de Relatórios/Fichas como active.
// Valida que, em cada página, o grupo tem no máximo 1 nav-item.active (o da própria página).
const BASE = process.env.EPI_BASE_A || 'http://empresa-a.localhost:5080';
let falhas = 0;
const ok = (d, c, e = '') => { console.log(`${c ? 'OK  ' : 'FAIL'} ${d}${e ? ' — ' + e : ''}`); if (!c) falhas++; };
const token = h => (h.match(/name="__RequestVerificationToken"[^>]*value="([^"]+)"/) || [])[1] || '';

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
  async get(path) {
    const r = await fetch(this.base + path, { headers: this.headers(), redirect: 'manual' });
    this.gravarCookies(r);
    return { status: r.status, text: await r.text() };
  }
}

const s = new Sessao(BASE);
{
  const g = await s.get('/entrar');
  const body = new URLSearchParams({ __RequestVerificationToken: token(g.text), Usuario: 'admin', Senha: 'Admin@2026!' });
  const p = await fetch(BASE + '/entrar', { method: 'POST', headers: s.headers({ 'Content-Type': 'application/x-www-form-urlencoded' }), body: body.toString(), redirect: 'manual' });
  s.gravarCookies(p);
  ok('login admin (302)', p.status === 302, `status=${p.status}`);
}

// grupo -> substring do summary que o abre
const GRUPOS = [
  ['Organização', 'Organização'],
  ['Estoque', 'Estoque'],
  ['Operações', 'Operações'],
  ['Transações', 'Transações'],
  ['Relatórios', '(?:Relatórios|Relatorios)'],
  ['Fichas', 'Fichas'],
  ['Configurações', 'Configurações'],
];

function contarAtivos(html, nomeGrupo, padraoGrupo) {
  const re = new RegExp(`<summary[^>]*>[\\s\\S]*?${padraoGrupo}[\\s\\S]*?</summary>\\s*<div class="nav-sub">([\\s\\S]*?)</div>`);
  const m = html.match(re);
  if (!m) return { total: null, ativos: [] };
  const bloco = m[1];
  const ativos = [...bloco.matchAll(/<a class="nav-item active"[^>]*>([^<]+)<\/a>/g)].map(x => x[1].trim());
  const total = (bloco.match(/class="nav-item/g) || []).length;
  return { total, ativos };
}

const PAGINAS = [
  // [url, grupoEsperado, itemEsperadoNoGrupo]
  ['/retiradas/relatorio', 'Relatórios', 'Retiradas'],
  ['/devolucoes/relatorio', 'Relatórios', 'Devoluções'],
  ['/trocas/relatorio', 'Relatórios', 'Trocas'],
  ['/relatorios/registros-treinamento', 'Relatórios', 'Registros de Treinamento'],
  ['/relatorios/tempo-uso', 'Relatórios', 'Tempo de Uso de EPI'],
  ['/exportacoes', 'Relatórios', 'Exportações'],
  ['/fichas', 'Fichas', 'Modelos de Ficha'],
  ['/fichas/emitir', 'Fichas', 'Emitir Ficha'],
  ['/fichas/lote', 'Fichas', 'Fichas em Lote'],
  ['/fichas/emitidas', 'Fichas', 'Fichas Emitidas'],
  ['/produtos', 'Estoque', 'Produtos'],
  ['/retiradas', 'Transações', 'Retiradas'],
];

for (const [url, grupo, item] of PAGINAS) {
  const r = await s.get(url);
  if (r.status !== 200) { ok(`${url} (200)`, false, `status=${r.status}`); continue; }
  const padrao = GRUPOS.find(g => g[0] === grupo)[1];
  const { total, ativos } = contarAtivos(r.text, grupo, padrao);
  const unicos = [...new Set(ativos)];
  ok(`${url}: grupo ${grupo} tem exatamente 1 active (${item})`,
    unicos.length === 1 && unicos[0] === item,
    `ativos=[${ativos.join(', ')}] totalItens=${total}`);
}

console.log(`\n== BUG-016 validação sidebar: Falhas: ${falhas} ==`);
process.exit(falhas === 0 ? 0 : 1);
