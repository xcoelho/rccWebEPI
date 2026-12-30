'use strict';
(function () {
  const $ = (s, r = document) => r.querySelector(s);
  const $$ = (s, r = document) => Array.from(r.querySelectorAll(s));

  /* ---------- Tema persistido ---------- */
  function aplicarTema(tema) {
    if (tema === 'light') document.documentElement.setAttribute('data-theme', 'light');
    else document.documentElement.removeAttribute('data-theme');
    $$('[data-theme-toggle]').forEach(b => {
      const light = tema === 'light';
      b.setAttribute('aria-pressed', light ? 'true' : 'false');
      b.setAttribute('aria-label', light ? 'Ativar tema escuro' : 'Ativar tema claro');
      b.setAttribute('title', light ? 'Ativar tema escuro' : 'Ativar tema claro');
    });
  }
  function temaAtual() { return document.documentElement.getAttribute('data-theme') === 'light' ? 'light' : 'dark'; }
  document.addEventListener('click', e => {
    const b = e.target.closest('[data-theme-toggle]');
    if (!b) return;
    const novo = temaAtual() === 'light' ? 'dark' : 'light';
    try { localStorage.setItem('epi_tema', novo); } catch (_) { }
    aplicarTema(novo);
  });
  aplicarTema(temaAtual());

  /* ---------- Sidebar mobile ---------- */
  document.addEventListener('click', e => {
    if (e.target.closest('[data-toggle-menu]')) {
      $('#sidebar')?.classList.toggle('open');
      $('#overlay')?.classList.toggle('show');
    }
    if (e.target.id === 'overlay') {
      $('#sidebar')?.classList.remove('open');
      $('#overlay')?.classList.remove('show');
    }
  });

  /* ---------- Dropdown ---------- */
  document.addEventListener('click', e => {
    const btn = e.target.closest('[data-dropdown]');
    if (btn) {
      e.preventDefault();
      const menu = btn.parentElement.querySelector('.dropdown-menu');
      const aberto = menu?.classList.contains('open');
      $$('.dropdown-menu.open').forEach(m => m.classList.remove('open'));
      if (menu && !aberto) menu.classList.add('open');
      return;
    }
    if (!e.target.closest('.dropdown-menu')) $$('.dropdown-menu.open').forEach(m => m.classList.remove('open'));
  });

  /* ---------- Modal / Drawer ---------- */
  function abrirPainel(el) {
    if (!el) return;
    el.classList.add('open');
    document.body.classList.add('no-scroll');
    const foco = el.querySelector('input:not([type=hidden]), select, textarea, button');
    setTimeout(() => foco?.focus?.(), 60);
  }
  function fecharPainel(el) {
    if (!el) return;
    el.classList.remove('open');
    if (el.classList.contains('drawer')) $('#drawer-backdrop')?.classList.remove('open');
    if (!$$('.modal-backdrop.open, .drawer.open').length) document.body.classList.remove('no-scroll');
  }
  function fecharTodos() {
    $$('.modal-backdrop.open').forEach(el => el.classList.remove('open'));
    $$('.drawer.open').forEach(el => el.classList.remove('open'));
    $$('.modal-backdrop.drawer-backdrop').forEach(el => el.classList.remove('open'));
    document.body.classList.remove('no-scroll');
  }
  document.addEventListener('click', async e => {
    const abrir = e.target.closest('[data-open]');
    if (abrir) {
      e.preventDefault();
      const sel = abrir.getAttribute('data-open');
      const alvo = sel === 'next' ? abrir.nextElementSibling : $(sel);
      if (alvo) abrirPainel(alvo);
      return;
    }
    const fechar = e.target.closest('[data-close]');
    if (fechar) {
      e.preventDefault();
      const alvo = fechar.closest('.modal-backdrop, .drawer');
      if (alvo) fecharPainel(alvo);
      const backdrop = fechar.closest('.drawer-backdrop');
      if (backdrop) fecharPainel(backdrop);
      return;
    }
    if (e.target.classList.contains('modal-backdrop') || e.target.classList.contains('drawer-backdrop')) {
      fecharPainel(e.target);
      if (e.target.id === 'drawer-backdrop') fecharPainel($('#app-drawer'));
      return;
    }
    const drawerBtn = e.target.closest('[data-drawer-url]');
    if (drawerBtn) {
      e.preventDefault();
      const url = drawerBtn.getAttribute('data-drawer-url');
      const titulo = drawerBtn.getAttribute('data-drawer-title') || 'Detalhes';
      const drawer = $('#app-drawer');
      if (!drawer) return;
      const body = drawer.querySelector('.drawer-body');
      const head = drawer.querySelector('.drawer-head h2');
      if (head) head.textContent = titulo;
      body.innerHTML = '<div class="empty"><span class="muted">Carregando…</span></div>';
      $('#drawer-backdrop')?.classList.add('open');
      abrirPainel(drawer);
      try {
        const resp = await fetch(url, { headers: { 'X-Requested-With': 'fetch' } });
        if (!resp.ok) throw new Error('HTTP ' + resp.status);
        body.innerHTML = await resp.text();
      } catch (_) {
        body.innerHTML = '<div class="alert danger">Não foi possível carregar os detalhes.</div>';
      }
      return;
    }
  });
  document.addEventListener('keydown', e => {
    if (e.key === 'Escape') fecharTodos();
  });

  /* ---------- Toasts ---------- */
  function ligarToast(t) {
    const fechar = () => { t.style.opacity = '0'; t.style.transform = 'translateY(-4px)'; setTimeout(() => t.remove(), 180); };
    t.querySelector('button')?.addEventListener('click', fechar);
    setTimeout(fechar, 6000);
  }
  $$('.toast').forEach(ligarToast);
  function mostrarToast(tipo, texto) {
    const root = $('.toast-root') || document.body;
    const div = document.createElement('div');
    div.className = 'toast ' + tipo;
    const span = document.createElement('span');
    span.textContent = texto;
    const btn = document.createElement('button');
    btn.type = 'button'; btn.setAttribute('aria-label', 'Fechar'); btn.textContent = '✕';
    div.append(span, btn);
    root.appendChild(div);
    ligarToast(div);
  }
  window.mostrarToast = mostrarToast;

  /* ---------- Validação do limiar facial (83–95): feedback claro ---------- */
  document.addEventListener('submit', e => {
    const form = e.target.closest('form[data-validar-limiar]');
    if (!form) return;
    const inp = form.querySelector('input[name=limiarSimilaridade]');
    if (!inp) return;
    const v = Number(inp.value);
    if (!Number.isFinite(v) || v < 83 || v > 95) {
      e.preventDefault();
      mostrarToast('error', 'O limiar mínimo de similaridade deve ficar entre 83 e 95.');
      inp.focus(); inp.select();
    }
  }, true);

  /* ---------- Validação de devolução (R07): só linhas marcadas; feedback claro antes do servidor ---------- */
  document.addEventListener('submit', e => {
    const form = e.target.closest('form[data-validar-devolucao]');
    if (!form) return;
    const qtys = $$('input[type=number][name^=quantidade_]', form);
    for (const inp of qtys) {
      const idx = inp.name.slice('quantidade_'.length);
      const chk = form.querySelector(`input[name="sel"][value="${idx}"]`);
      // BUG-135: linha desmarcada não participa da devolução e não bloqueia o envio.
      if (chk && !chk.checked) continue;
      const temMax = inp.max !== '' && inp.max != null;
      const max = temMax ? Number(inp.max) : NaN;
      const val = Number(inp.value);
      if (temMax && Number.isFinite(max) && Number.isFinite(val) && val > max) {
        e.preventDefault();
        mostrarToast('error', 'A quantidade a devolver não pode exceder o disponível (' + max + ') (R07).');
        inp.focus(); inp.select();
        return;
      }
      if (!(val > 0)) {
        e.preventDefault();
        mostrarToast('error', 'Informe uma quantidade maior que zero para devolver.');
        inp.focus();
        return;
      }
    }
  }, true);

  /* ---------- BUG-135: required só nas linhas marcadas (troca/retirada parciais) ---------- */
  function aplicarRequiredLinhas(form) {
    if (!form) return;
    // Troca: checkbox name="sel" value=i controla novoProduto_i / novoTamanho_i.
    $$('input[type=checkbox][name="sel"]', form).forEach(chk => {
      const i = chk.value;
      const prod = form.querySelector(`[name="novoProduto_${i}"]`);
      if (!prod) return;
      const tam = form.querySelector(`[name="novoTamanho_${i}"]`);
      if (chk.checked) { prod.setAttribute('required', 'required'); if (tam) tam.setAttribute('required', 'required'); }
      else { prod.removeAttribute('required'); if (tam) tam.removeAttribute('required'); }
    });
    // Retirada: checkbox name="item" value=produtoId controla tamanho_<pid>.
    $$('input[type=checkbox][name="item"]', form).forEach(chk => {
      const tam = form.querySelector(`[name="tamanho_${chk.value}"]`);
      if (!tam) return;
      if (chk.checked) tam.setAttribute('required', 'required'); else tam.removeAttribute('required');
    });
  }
  function aplicarRequiredEmTodos() {
    $$('form[action="/trocas/registrar"], form[action="/retiradas/registrar"]').forEach(aplicarRequiredLinhas);
  }
  document.addEventListener('change', e => {
    if (e.target.matches('input[type=checkbox][name="sel"], input[type=checkbox][name="item"]'))
      aplicarRequiredLinhas(e.target.closest('form'));
    if (e.target.matches('[data-produto-select]'))
      aplicarRequiredLinhas(e.target.closest('form'));
  });
  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', aplicarRequiredEmTodos);
  else aplicarRequiredEmTodos();

  /* ---------- Confirm ---------- */
  document.addEventListener('submit', e => {
    const form = e.target.closest('form[data-confirm]');
    if (!form) return;
    if (!window.confirm(form.getAttribute('data-confirm'))) { e.preventDefault(); e.stopImmediatePropagation(); }
  }, true);

  /* ---------- Tabs ---------- */
  function ativarTab(grupo, chave) {
    $$('[data-tab-btn]', grupo).forEach(b => b.classList.toggle('active', b.getAttribute('data-tab-btn') === chave));
    $$('[data-tab-panel]', grupo).forEach(p => p.classList.toggle('active', p.getAttribute('data-tab-panel') === chave));
    if (history.replaceState) {
      const u = new URL(location.href); u.searchParams.set('tab', chave); history.replaceState(null, '', u);
    }
  }
  document.addEventListener('click', e => {
    const b = e.target.closest('[data-tab-btn]');
    if (!b) return;
    e.preventDefault();
    const grupo = b.closest('[data-tabs]') || document;
    ativarTab(grupo, b.getAttribute('data-tab-btn'));
  });
  $$('[data-tabs]').forEach(g => {
    const btnAtivo = g.querySelector('[data-tab-btn].active');
    if (!btnAtivo) {
      const primeiro = g.querySelector('[data-tab-btn]');
      if (primeiro) ativarTab(g, primeiro.getAttribute('data-tab-btn'));
    }
  });

  /* ---------- Modais de edição (prefill via JSON) ---------- */
  document.addEventListener('click', e => {
    const btn = e.target.closest('[data-editar]');
    if (!btn) return;
    let dados;
    try { dados = JSON.parse(btn.getAttribute('data-editar')); } catch (_) { return; }
    const seletor = btn.getAttribute('data-open');
    const modal = seletor === 'next' ? btn.nextElementSibling : $(seletor);
    if (!modal) return;
    const form = modal.querySelector('form');
    if (form) {
      form.reset();
      if (dados._action) form.setAttribute('action', dados._action);
      Object.keys(dados).forEach(k => {
        if (k.startsWith('_')) return;
        const campo = form.querySelector('[name="' + k + '"]');
        if (!campo) return;
        if (campo.type === 'checkbox') campo.checked = !!dados[k];
        else if (campo.type === 'radio') { const r = form.querySelector('[name="' + k + '"][value="' + dados[k] + '"]'); if (r) r.checked = true; }
        else campo.value = dados[k] ?? '';
      });
      form.dispatchEvent(new Event('change', { bubbles: true }));
      if (form.id && typeof window.inicializarForm === 'function') window.inicializarForm(form);
    }
    const titulo = modal.querySelector('[data-modal-title]');
    if (titulo && dados._title) titulo.textContent = dados._title;
  });

  /* ---------- Copiar ---------- */
  document.addEventListener('click', async e => {
    const b = e.target.closest('[data-copy]');
    if (!b) return;
    const alvo = b.getAttribute('data-copy');
    const texto = alvo.startsWith('#') ? ($(alvo)?.textContent || '') : alvo;
    try {
      await navigator.clipboard.writeText(texto.trim());
      b.setAttribute('data-copy-ok', '1');
      const original = b.textContent;
      if (b.tagName === 'BUTTON') { b.textContent = 'Copiado!'; setTimeout(() => b.textContent = original, 1500); }
    } catch (_) { }
  });

  /* ---------- Produto → Tamanho ---------- */
  function initProdutoSelect(scope) {
    const dataEl = document.getElementById('produtos-data');
    if (!dataEl) return;
    let produtos = [];
    try { produtos = JSON.parse(dataEl.textContent); } catch (_) { return; }
    $$('[data-produto-select]', scope || document).forEach(sel => {
      if (sel.dataset.produtoInit) return;
      sel.dataset.produtoInit = '1';
      const container = sel.closest('[data-produto-scope]') || sel.closest('form') || document;
      const tamanhoSel = container.querySelector('[data-tamanho-select]');
      const certSel = container.querySelector('[data-certificado-select]');
      const atualizar = () => {
        const prod = produtos.find(p => p.id === sel.value);
        if (tamanhoSel) {
          const atual = tamanhoSel.getAttribute('data-selected') || tamanhoSel.value;
          tamanhoSel.replaceChildren(new Option('Selecione…', ''));
          if (prod) prod.tamanhos.forEach(t => {
            const rotulo = t.codigo ? `${t.nome} — ${t.codigo}` : String(t.nome);
            tamanhoSel.appendChild(new Option(rotulo, t.id));
          });
          if (atual && prod && prod.tamanhos.some(t => t.id === atual)) tamanhoSel.value = atual;
          else if (prod && prod.tamanhos.length === 1) tamanhoSel.value = prod.tamanhos[0].id;
        }
        if (certSel) {
          const atual = certSel.value;
          certSel.replaceChildren(new Option('Nenhum', ''));
          if (prod) prod.certificados.forEach(c => certSel.appendChild(new Option(String(c.numero), c.id)));
          if (atual && prod && prod.certificados.some(c => c.id === atual)) certSel.value = atual;
          else if (prod && prod.certificados.length === 1) certSel.value = prod.certificados[0].id;
        }
        sel.dispatchEvent(new CustomEvent('produto-change', { bubbles: true }));
      };
      sel.addEventListener('change', atualizar);
      if (sel.value) atualizar();
    });
  }
  window.initProdutoSelect = initProdutoSelect;
  initProdutoSelect(document);
  window.inicializarForm = initProdutoSelect;

  /* ---------- Auto submit ---------- */
  document.addEventListener('change', e => {
    if (e.target.matches('[data-auto-submit]')) e.target.closest('form')?.submit();
  });

  /* ---------- Polling exportações ---------- */
  const poll = document.querySelector('[data-poll-exportacoes]');
  if (poll) {
    let ultimo = -1;
    const timer = setInterval(async () => {
      try {
        const resp = await fetch('/exportacoes/status', { headers: { 'X-Requested-With': 'fetch' } });
        if (!resp.ok) return;
        const data = await resp.json();
        (data.itens || []).forEach(it => {
          const bar = document.querySelector(`[data-exp-bar="${it.id}"]`);
          if (bar) bar.style.width = (it.progresso || 0) + '%';
          const pct = document.querySelector(`[data-exp-pct="${it.id}"]`);
          if (pct) pct.textContent = (it.progresso || 0) + '%';
          const status = document.querySelector(`[data-exp-status="${it.id}"]`);
          if (status) status.textContent = it.status;
        });
        if (data.ativos === 0) {
          clearInterval(timer);
          if (ultimo >= 0) location.reload();
        }
        ultimo = data.ativos;
      } catch (_) { }
    }, 1500);
  }

  /* ---------- Chips de filtro (remover) ---------- */
  /* (os links de remoção são gerados no servidor com a querystring ajustada) */
})();
