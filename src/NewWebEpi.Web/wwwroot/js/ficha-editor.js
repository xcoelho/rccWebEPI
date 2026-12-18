'use strict';
(function () {
  const cfgEl = document.getElementById('ficha-config');
  const form = document.getElementById('ficha-form');
  if (!cfgEl || !form) return;

  let cfg;
  try { cfg = JSON.parse(cfgEl.textContent); } catch (_) { return; }
  const podeEditar = cfg.podeEditar !== false;
  const container = document.getElementById('secoes-container');
  const preview = document.getElementById('ficha-preview');
  const hiddenJson = document.getElementById('secoes-json');

  const CAMPOS_FUNC = [
    ['nome', 'Nome'], ['matricula', 'Matrícula'], ['funcao', 'Função'], ['setor', 'Setor'],
    ['centro_custo', 'Centro de custo'], ['centro_custo2', 'Centro de custo 2'], ['data_admissao', 'Admissão'], ['grupo', 'Grupo']
  ];
  const COLUNAS = [
    ['produto', 'Produto'], ['codigo', 'Código'], ['tamanho', 'Tamanho'], ['certificado', 'Certificado'],
    ['data', 'Data de entrega'], ['tempo_max', 'Tempo máx. de uso'], ['local', 'Local de solicitação'],
    ['autorizacao', 'Autorização'], ['qtd', 'Qtd'], ['total', 'Total'], ['tipo_entrega', 'Tipo de entrega'],
    ['status', 'Status'], ['confirmado_por', 'Confirmado por'], ['observacao', 'Observação']
  ];
  const TIPOS_TRANS = [['retirada', 'Retiradas'], ['devolucao', 'Devoluções'], ['troca', 'Trocas']];
  const TIPOS = {
    1: { nome: 'Cabeçalho', padrao: () => ({ titulo: cfg.titulo || 'Ficha de Controle de EPI', mostrarLogo: true, mostrarCodigo: true }) },
    2: { nome: 'Dados do funcionário', padrao: () => ({ campos: ['nome', 'matricula', 'funcao', 'setor', 'centro_custo', 'data_admissao'] }) },
    3: { nome: 'Quebra de página', padrao: () => ({}) },
    4: { nome: 'Texto livre', padrao: () => ({ titulo: '', texto: '', alinhamento: 'left', tamanhoFonte: 10, novaPagina: false }) },
    5: {
      nome: 'Tabela de transações',
      padrao: () => ({
        colunas: ['produto', 'codigo', 'tamanho', 'certificado', 'data', 'tempo_max', 'local', 'autorizacao'],
        tipos: ['retirada', 'devolucao', 'troca'], agrupado: false, ordenacao: 'data_desc', mostrarHorario: true, mostrarRotulos: true
      })
    },
    6: {
      nome: 'Assinatura',
      padrao: () => ({ assinantes: ['funcionario', 'supervisor'], rotuloFuncionario: 'Assinatura do Funcionário', rotuloSupervisor: 'Assinatura do Supervisor', mostrarData: true, novaPagina: false })
    }
  };

  const MOV_EXEMPLO = [
    { tipo: 'retirada', produto: 'Capacete de Segurança Classe B', codigo: 'T01', tamanho: 'Único', certificado: 'CA 31.470', quando: '10/03/2026 08:15', tempo_max: '730 dias', local: 'Portaria Central', autorizacao: '-', qtd: '1', total: '1', tipo_entrega: 'Normal', status: 'Entregue', confirmado_por: 'Biometria facial — Operador', observacao: '' },
    { tipo: 'retirada', produto: 'Luva de Vaqueta', codigo: 'T02', tamanho: 'M', certificado: 'CA 27.894', quando: '10/03/2026 08:15', tempo_max: '90 dias', local: 'Portaria Central', autorizacao: 'Supervisor — tamanho diferente', qtd: '2', total: '2', tipo_entrega: 'Normal', status: 'Entregue', confirmado_por: '-', observacao: '' },
    { tipo: 'troca', produto: 'Botina de Segurança Bico Composite', codigo: 'T05', tamanho: '41', certificado: '-', quando: '18/04/2026 10:40', tempo_max: '-', local: 'Portaria Central', autorizacao: '-', qtd: '1', total: '1', tipo_entrega: '-', status: 'Entregue', confirmado_por: '-', observacao: 'Devolvido: Botina (40)' },
    { tipo: 'devolucao', produto: 'Óculos de Proteção Incolor', codigo: 'T01', tamanho: 'Único', certificado: '-', quando: '02/05/2026 14:05', tempo_max: '-', local: 'Portaria Central', autorizacao: '-', qtd: '1', total: '1', tipo_entrega: '-', status: 'Entregue', observacao: '' }
  ];

  function parseOpcoes(o) {
    if (o == null) return {};
    if (typeof o === 'string') {
      try { const v = JSON.parse(o); return v && typeof v === 'object' && !Array.isArray(v) ? v : {}; } catch (_) { return {}; }
    }
    return Object.assign({}, o);
  }
  function esc(s) {
    return String(s == null ? '' : s).replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
  }
  function cfgVal(name, def) {
    const el = form.querySelector('[name="' + name + '"]');
    return el ? el.value : def;
  }

  const state = {
    secoes: (Array.isArray(cfg.secoes) ? cfg.secoes : []).map(s => ({ tipo: Number(s.tipo), opcoes: parseOpcoes(s.opcoes) }))
  };
  if (state.secoes.length === 0) state.secoes.push({ tipo: 1, opcoes: TIPOS[1].padrao() });
  state.secoes.forEach(s => { if (!TIPOS[s.tipo]) s.tipo = 1; if (!s.opcoes || typeof s.opcoes !== 'object') s.opcoes = {}; });

  /* ---------- Editor de seções ---------- */
  function checkList(name, listName, opcoes, disabled) {
    const atual = Array.isArray(opcoes[listName]) ? opcoes[listName] : [];
    return '<div class="chips-placeholder">' + name.map(([val, rot]) =>
      '<label class="check-field"><input type="checkbox" data-list="' + listName + '" value="' + val + '"' +
      (atual.indexOf(val) >= 0 ? ' checked' : '') + (disabled ? ' disabled' : '') + ' /> ' + esc(rot) + '</label>'
    ).join('') + '</div>';
  }
  function boolOpt(label, key, opcoes, disabled) {
    return '<label class="check-field"><input type="checkbox" data-opt="' + key + '" data-tipo="bool"' +
      (opcoes[key] ? ' checked' : '') + (disabled ? ' disabled' : '') + ' /> ' + esc(label) + '</label>';
  }

  function corpoSecao(tipo, o, disabled) {
    const d = disabled ? ' disabled' : '';
    if (tipo === 1) {
      return '<div class="form-grid">' +
        '<label class="field span-2"><span>Título do cabeçalho</span><input data-opt="titulo" value="' + esc(o.titulo != null ? o.titulo : cfg.titulo) + '"' + d + ' /></label>' +
        boolOpt('Mostrar logotipo', 'mostrarLogo', o, disabled) +
        boolOpt('Mostrar QR Code / código de verificação', 'mostrarCodigo', o, disabled) +
        '</div>';
    }
    if (tipo === 2) {
      return '<div class="field"><span>Campos exibidos</span>' + checkList(CAMPOS_FUNC, 'campos', o, disabled) + '</div>';
    }
    if (tipo === 3) {
      return '<p class="muted small">Insere uma quebra de página antes da próxima seção.</p>';
    }
    if (tipo === 4) {
      const align = o.alinhamento || 'left';
      return '<div class="form-grid">' +
        '<label class="field span-2"><span>Título (opcional)</span><input data-opt="titulo" value="' + esc(o.titulo || '') + '"' + d + ' /></label>' +
        '<label class="field span-2"><span>Texto</span><textarea data-opt="texto" rows="4" placeholder="Use {{nome}}, {{matricula}}, {{setor}}, {{funcao}}, {{cliente}} e {{data}}"' + d + '>' + esc(o.texto || '') + '</textarea></label>' +
        '<label class="field"><span>Alinhamento</span><select data-opt="alinhamento"' + d + '>' +
        ['left|Esquerda', 'center|Centro', 'right|Direita'].map(x => { const p = x.split('|'); return '<option value="' + p[0] + '"' + (align === p[0] ? ' selected' : '') + '>' + p[1] + '</option>'; }).join('') +
        '</select></label>' +
        '<label class="field"><span>Tamanho da fonte (6 a 20)</span><input type="number" min="6" max="20" data-opt="tamanhoFonte" data-tipo="int" value="' + (o.tamanhoFonte || 10) + '"' + d + ' /></label>' +
        boolOpt('Iniciar em nova página', 'novaPagina', o, disabled) +
        '</div>';
    }
    if (tipo === 5) {
      const ord = o.ordenacao || 'data_desc';
      return '<div class="field"><span>Colunas</span>' + checkList(COLUNAS, 'colunas', o, disabled) + '</div>' +
        '<div class="field"><span>Tipos de transação incluídos</span>' + checkList(TIPOS_TRANS, 'tipos', o, disabled) + '</div>' +
        '<div class="form-grid">' +
        '<label class="field"><span>Ordenação</span><select data-opt="ordenacao"' + d + '>' +
        '<option value="data_desc"' + (ord === 'data_desc' ? ' selected' : '') + '>Data (mais recente primeiro)</option>' +
        '<option value="data_asc"' + (ord === 'data_asc' ? ' selected' : '') + '>Data (mais antiga primeiro)</option>' +
        '</select></label>' +
        boolOpt('Agrupar linhas por produto', 'agrupado', o, disabled) +
        boolOpt('Mostrar horário na data', 'mostrarHorario', o, disabled) +
        boolOpt('Mostrar cabeçalho das colunas', 'mostrarRotulos', o, disabled) +
        '</div>';
    }
    if (tipo === 6) {
      return '<div class="form-grid">' +
        '<div class="field span-2"><span>Assinantes</span>' + checkList([['funcionario', 'Funcionário'], ['supervisor', 'Supervisor']], 'assinantes', o, disabled) + '</div>' +
        '<label class="field"><span>Rótulo do funcionário</span><input data-opt="rotuloFuncionario" value="' + esc(o.rotuloFuncionario || 'Assinatura do Funcionário') + '"' + d + ' /></label>' +
        '<label class="field"><span>Rótulo do supervisor</span><input data-opt="rotuloSupervisor" value="' + esc(o.rotuloSupervisor || 'Assinatura do Supervisor') + '"' + d + ' /></label>' +
        boolOpt('Mostrar campo de data', 'mostrarData', o, disabled) +
        boolOpt('Iniciar em nova página', 'novaPagina', o, disabled) +
        '</div>';
    }
    return '';
  }

  function renderSecoes() {
    if (!container) return;
    container.innerHTML = state.secoes.map((s, i) => {
      const t = TIPOS[s.tipo] || TIPOS[1];
      const botoes = podeEditar
        ? '<button type="button" class="icon-btn" data-move="-1" title="Subir"' + (i === 0 ? ' disabled' : '') + '>↑</button>' +
          '<button type="button" class="icon-btn" data-move="1" title="Descer"' + (i === state.secoes.length - 1 ? ' disabled' : '') + '>↓</button>' +
          '<button type="button" class="icon-btn" data-remove title="Remover">✕</button>'
        : '';
      return '<div class="ficha-section" data-sec-idx="' + i + '">' +
        '<div class="ficha-section-head"><strong>' + (i + 1) + '. ' + esc(t.nome) + '</strong>' + botoes + '</div>' +
        '<div class="ficha-section-body">' + corpoSecao(s.tipo, s.opcoes, !podeEditar) + '</div>' +
        '</div>';
    }).join('');
    if (state.secoes.length === 0 && container) {
      container.innerHTML = '<div class="alert warn">Adicione ao menos uma seção ao modelo.</div>';
    }
  }

  /* ---------- Preview ---------- */
  function previewTabela(o) {
    const colunas = (Array.isArray(o.colunas) ? o.colunas : ['produto']).filter(c => COLUNAS.some(x => x[0] === c));
    if (colunas.length === 0) colunas.push('produto');
    const tipos = Array.isArray(o.tipos) && o.tipos.length ? o.tipos.map(t => String(t).toLowerCase()) : ['retirada', 'devolucao', 'troca'];
    let linhas = MOV_EXEMPLO.filter(l => tipos.indexOf(l.tipo) >= 0);
    linhas = (o.ordenacao === 'data_asc' ? linhas.slice() : linhas.slice().reverse());
    const rotuloCol = c => (COLUNAS.find(x => x[0] === c) || [c, c])[1];
    const valorCol = (l, c) => {
      if (c === 'data') return o.mostrarHorario === false ? String(l.data).slice(0, 10) : l.data;
      return l[c] != null ? l[c] : '';
    };
    const ths = colunas.map(c => '<th>' + esc(rotuloCol(c)) + '</th>').join('');
    let html = '<table>';
    if (o.mostrarRotulos !== false) html += '<thead><tr>' + ths + '</tr></thead>';
    html += '<tbody>';
    if (linhas.length === 0) {
      html += '<tr><td colspan="' + colunas.length + '" style="text-align:center;color:#64748b">Nenhuma movimentação no período.</td></tr>';
    } else if (o.agrupado) {
      const grupos = {};
      linhas.forEach(l => { (grupos[l.produto] = grupos[l.produto] || []).push(l); });
      Object.keys(grupos).forEach(p => {
        html += '<tr><td class="pv-group" colspan="' + colunas.length + '">' + esc(p) + '</td></tr>';
        grupos[p].forEach(l => { html += '<tr>' + colunas.map(c => '<td>' + esc(valorCol(l, c)) + '</td>').join('') + '</tr>'; });
      });
    } else {
      linhas.forEach(l => { html += '<tr>' + colunas.map(c => '<td>' + esc(valorCol(l, c)) + '</td>').join('') + '</tr>'; });
    }
    html += '</tbody></table>';
    return html;
  }

  function renderPreview() {
    if (!preview) return;
    const primaria = cfgVal('corPrimaria', '#127a3c') || '#127a3c';
    const secundaria = cfgVal('corSecundaria', '#10273d') || '#10273d';
    const fonte = cfgVal('fonte', 'Arial') || 'Arial';
    const orientacao = cfgVal('orientacao', 'Portrait');
    const titulo = cfgVal('titulo', cfg.titulo || 'Ficha de Controle de EPI');
    const mSup = Number(cfgVal('margemSuperior', 36)) || 36;
    const mLat = Number(cfgVal('margemLateral', 36)) || 36;
    preview.style.setProperty('--prim', primaria);
    preview.style.fontFamily = '"' + fonte + '", Arial, sans-serif';
    preview.style.color = secundaria;
    preview.style.padding = Math.max(8, Math.min(34, Math.round(mSup / 3))) + 'px ' + Math.max(8, Math.min(38, Math.round(mLat / 2.6))) + 'px';
    preview.style.maxWidth = orientacao === 'Landscape' ? '100%' : '520px';
    preview.style.minHeight = '320px';

    const f = cfg.funcionario || {};
    const valoresFunc = {
      nome: f.nome, matricula: f.matricula, funcao: f.funcao, setor: f.setor,
      centro_custo: f.centroCusto, centro_custo2: f.centroCusto2, data_admissao: f.dataAdmissao, grupo: f.grupo
    };
    const placeholders = txt => String(txt || '')
      .replace(/\{\{nome\}\}/gi, f.nome || '').replace(/\{\{matricula\}\}/gi, f.matricula || '')
      .replace(/\{\{matrícula\}\}/gi, f.matricula || '').replace(/\{\{setor\}\}/gi, f.setor || '')
      .replace(/\{\{funcao\}\}/gi, f.funcao || '').replace(/\{\{função\}\}/gi, f.funcao || '')
      .replace(/\{\{cliente\}\}/gi, cfg.empresa || '').replace(/\{\{data\}\}/gi, new Date().toLocaleDateString('pt-BR'));

    let html = '';
    state.secoes.forEach(s => {
      const o = s.opcoes || {};
      if (s.tipo === 1) {
        const comLogo = o.mostrarLogo !== false && cfg.logoUrl;
        html += '<div class="pv-header">' +
          (comLogo ? '<img src="' + esc(cfg.logoUrl) + '" alt="" style="height:30px" onerror="this.style.display=\'none\'" />' : '') +
          '<div style="flex:1"><div class="pv-title">' + esc(o.titulo || titulo) + '</div><div class="pv-company">' + esc(cfg.empresa || '') + '</div></div>' +
          (o.mostrarCodigo !== false ? '<div class="pv-qr">QR<br/>código</div>' : '') + '</div>';
      } else if (s.tipo === 2) {
        const campos = (Array.isArray(o.campos) ? o.campos : []).filter(c => valoresFunc.hasOwnProperty(c));
        const lista = campos.length ? campos : ['nome', 'matricula', 'funcao', 'setor', 'centro_custo', 'data_admissao'];
        html += '<div class="pv-sec-title">Dados do funcionário</div><div class="pv-kv">' +
          lista.map(c => '<span class="lbl">' + esc((CAMPOS_FUNC.find(x => x[0] === c) || [c, c])[1]) + ':</span><span>' + esc(valoresFunc[c] || '-') + '</span>').join('') + '</div>';
      } else if (s.tipo === 3) {
        html += '<div class="pv-pagebreak">--- quebra de página ---</div>';
      } else if (s.tipo === 4) {
        if (o.novaPagina) html += '<div class="pv-pagebreak">--- nova página ---</div>';
        if (o.titulo) html += '<div class="pv-sec-title">' + esc(o.titulo) + '</div>';
        if (o.texto) {
          const align = o.alinhamento === 'center' ? 'center' : o.alinhamento === 'right' ? 'right' : 'left';
          const size = Math.max(6, Math.min(20, Number(o.tamanhoFonte) || 10));
          html += '<div class="pv-text" style="text-align:' + align + ';font-size:' + (size * 0.72 + 1.5).toFixed(1) + 'px">' + esc(placeholders(o.texto)) + '</div>';
        }
      } else if (s.tipo === 5) {
        html += previewTabela(o);
      } else if (s.tipo === 6) {
        if (o.novaPagina) html += '<div class="pv-pagebreak">--- nova página ---</div>';
        const assinantes = Array.isArray(o.assinantes) && o.assinantes.length ? o.assinantes : ['funcionario', 'supervisor'];
        html += '<div class="pv-sig">' + assinantes.map(a =>
          '<div>' + (o.mostrarData !== false ? '<div style="border:0;text-align:right;margin-bottom:2px">Data: ____/____/______</div>' : '') +
          esc(a === 'supervisor' ? (o.rotuloSupervisor || 'Assinatura do Supervisor') : (o.rotuloFuncionario || 'Assinatura do Funcionário')) + '</div>'
        ).join('') + '</div>';
      }
    });
    html += '<div class="pv-foot">Página 1 · Código de verificação EPI-EXEMPLO · Emitido em ' + new Date().toLocaleDateString('pt-BR') + '</div>';
    preview.innerHTML = html;
  }

  /* ---------- Eventos ---------- */
  container.addEventListener('input', e => {
    const card = e.target.closest('[data-sec-idx]');
    if (!card) return;
    atualizarOpcao(card, e.target);
  });
  container.addEventListener('change', e => {
    const card = e.target.closest('[data-sec-idx]');
    if (!card) return;
    atualizarOpcao(card, e.target);
  });
  function atualizarOpcao(card, el) {
    const idx = Number(card.getAttribute('data-sec-idx'));
    const sec = state.secoes[idx];
    if (!sec) return;
    if (el.hasAttribute('data-list')) {
      const key = el.getAttribute('data-list');
      const lista = Array.isArray(sec.opcoes[key]) ? sec.opcoes[key].slice() : [];
      if (el.checked) { if (lista.indexOf(el.value) < 0) lista.push(el.value); }
      else { const p = lista.indexOf(el.value); if (p >= 0) lista.splice(p, 1); }
      sec.opcoes[key] = lista;
    } else if (el.hasAttribute('data-opt')) {
      const key = el.getAttribute('data-opt');
      if (el.type === 'checkbox') sec.opcoes[key] = el.checked;
      else if (el.getAttribute('data-tipo') === 'int') sec.opcoes[key] = parseInt(el.value, 10) || 0;
      else sec.opcoes[key] = el.value;
    }
    renderPreview();
  }
  container.addEventListener('click', e => {
    if (!podeEditar) return;
    const card = e.target.closest('[data-sec-idx]');
    if (!card) return;
    const idx = Number(card.getAttribute('data-sec-idx'));
    if (e.target.closest('[data-remove]')) {
      state.secoes.splice(idx, 1);
      renderSecoes();
      renderPreview();
      return;
    }
    const mover = e.target.closest('[data-move]');
    if (mover) {
      const dir = Number(mover.getAttribute('data-move'));
      const alvo = idx + dir;
      if (alvo < 0 || alvo >= state.secoes.length) return;
      const tmp = state.secoes[idx];
      state.secoes[idx] = state.secoes[alvo];
      state.secoes[alvo] = tmp;
      renderSecoes();
      renderPreview();
    }
  });
  const btnAdd = document.getElementById('add-secao');
  if (btnAdd) {
    btnAdd.addEventListener('click', () => {
      const sel = document.getElementById('add-tipo');
      const tipo = Number(sel ? sel.value : 1);
      const def = TIPOS[tipo] || TIPOS[1];
      state.secoes.push({ tipo, opcoes: def.padrao() });
      renderSecoes();
      renderPreview();
      container.lastElementChild?.scrollIntoView({ behavior: 'smooth', block: 'nearest' });
    });
  }

  form.addEventListener('input', renderPreview);
  form.addEventListener('change', renderPreview);
  form.addEventListener('submit', () => {
    if (hiddenJson) {
      hiddenJson.value = JSON.stringify(state.secoes.map(s => ({ tipo: s.tipo, opcoes: s.opcoes })));
    }
  });

  renderSecoes();
  renderPreview();
})();
