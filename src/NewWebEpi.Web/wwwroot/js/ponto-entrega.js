'use strict';
(function () {
  function $(sel, root) { return (root || document).querySelector(sel); }
  function $$(sel, root) { return Array.from((root || document).querySelectorAll(sel)); }
  function announce(msg) {
    var el = $('#pe-live');
    if (!el) return;
    el.textContent = '';
    setTimeout(function () { el.textContent = msg; }, 20);
  }

  if ('serviceWorker' in navigator && window.isSecureContext) {
    window.addEventListener('load', function () {
      var meta = document.querySelector('meta[name="app-version"]');
      var versao = encodeURIComponent((meta && meta.getAttribute('content')) || '1');
      navigator.serviceWorker.register('/sw.js?v=' + versao, { scope: '/entrega' }).catch(function () { });
    });
  }

  $$('.toast').forEach(function (t) {
    var fechar = function () { t.style.opacity = '0'; setTimeout(function () { t.remove(); }, 180); };
    var b = t.querySelector('button');
    if (b) b.addEventListener('click', fechar);
    setTimeout(fechar, 6000);
  });

  function atualizarExpiracoes() {
    var agora = Date.now();
    $$('[data-expira-utc]').forEach(function (el) {
      var t = Date.parse(el.getAttribute('data-expira-utc'));
      if (isNaN(t)) return;
      var seg = Math.round((t - agora) / 1000);
      var texto = seg > 0 ? ('expira em ' + Math.max(1, Math.ceil(seg / 60)) + ' min') : 'expirada';
      if (el.classList.contains('pe-expiry-note') && seg <= 0) texto = 'sessão expirada';
      el.textContent = texto;
    });
  }
  atualizarExpiracoes();
  setInterval(atualizarExpiracoes, 15000);

  var btnPrint = $('#pe-btn-print');
  if (btnPrint) btnPrint.addEventListener('click', function () { window.print(); });

  $$('form[data-pe-confirm-cancel]').forEach(function (form) {
    form.addEventListener('submit', function (ev) {
      if (!window.confirm('Cancelar esta entrega? Esta ação encerra a sessão preparada sem registrar retirada.')) ev.preventDefault();
    });
  });

  var root = $('[data-pe-confirm]');
  if (!root) return;

  var dataEl = $('#entrega-data');
  var data = {};
  try { data = JSON.parse(dataEl ? dataEl.textContent : '{}'); } catch (_) { return; }
  var tokenInput = $('#pe-antiforgery input[name="__RequestVerificationToken"]');
  var antiforgery = tokenInput ? tokenInput.value : '';

  var video = $('#pe-video');
  var canvas = $('#pe-canvas');
  var placeholder = $('#pe-camera-placeholder');
  var scanLine = $('#pe-scan-line');
  var cameraView = $('#pe-camera-view');
  var cameraStatus = $('#pe-camera-status');
  var states = ['pe-start-state', 'pe-noenroll-state', 'pe-scanning-state', 'pe-success-state', 'pe-error-state']
    .map(function (id) { return document.getElementById(id); }).filter(Boolean);
  var modal = $('#pe-fallback-modal');
  var lastFocus = null;
  var stream = null;
  var busy = false;
  var desafioId = data.desafioId || null;
  var verificacaoId = null;
  var expirado = false;

  function mostrarEstado(id) {
    states.forEach(function (s) { s.hidden = s.id !== id; });
  }
  function setCameraVisual(modo, status) {
    if (cameraView) {
      cameraView.classList.remove('success', 'error', 'warn');
      if (modo) cameraView.classList.add(modo);
    }
    if (cameraStatus) cameraStatus.textContent = status || 'Câmera aguardando';
    if (placeholder) placeholder.hidden = !!stream;
    if (video) video.hidden = !stream;
    if (scanLine) scanLine.hidden = !(stream && modo === 'scan');
  }
  function pararCamera() {
    if (window.EpiCamera) window.EpiCamera.parar(stream, video);
    stream = null;
    setCameraVisual('', 'Câmera parada');
  }
  function travarBotoes(desabilitar) {
    $$('#pe-btn-iniciar, #pe-btn-retentar, #pe-btn-confirmar, #pe-fb-submit').forEach(function (b) { b.disabled = !!desabilitar; });
  }
  function sessaoExpirada() {
    if (expirado) return;
    expirado = true;
    travarBotoes(true);
    var note = $('.pe-expiry-note');
    if (note) note.textContent = 'sessão expirada';
    announce('Sessão de entrega expirada. Volte à fila e prepare a entrega novamente.');
  }
  function verificarExpiracao() {
    var t = Date.parse(data.expiraEmUtc || '');
    if (!isNaN(t) && Date.now() > t) sessaoExpirada();
    return expirado;
  }

  async function postJson(url, payload) {
    var resp = await fetch(url, {
      method: 'POST',
      headers: {
        'Content-Type': 'application/json',
        'Accept': 'application/json',
        'X-Requested-With': 'fetch',
        'RequestVerificationToken': antiforgery
      },
      body: JSON.stringify(payload)
    });
    var json = {};
    try { json = await resp.json(); } catch (_) { json = {}; }
    if (!resp.ok || json.ok === false) {
      var erro = new Error(json.mensagem || 'Não foi possível concluir a solicitação.');
      erro.status = resp.status;
      erro.motivo = json.erro || json.motivo || '';
      throw erro;
    }
    return json;
  }

  function mostrarErro(titulo, mensagem) {
    mostrarEstado('pe-error-state');
    var t = $('#pe-error-title');
    var m = $('#pe-error-msg');
    if (t) t.textContent = titulo || 'Não foi possível confirmar';
    if (m) m.textContent = mensagem || 'Tente novamente.';
    setCameraVisual('error', 'Câmera parada');
    announce((titulo || 'Não foi possível confirmar') + '. ' + (mensagem || ''));
  }

  async function tentarFacial() {
    if (busy || verificarExpiracao()) return;
    busy = true;
    travarBotoes(true);
    mostrarEstado('pe-scanning-state');
    setCameraVisual('scan', 'Iniciando câmera...');
    announce('Aguardando confirmação facial.');
    try {
      stream = await window.EpiCamera.iniciar(video);
      setCameraVisual('scan', 'Câmera ativa');
      // BUG-087/BUG-144: desafio criado por POST ao iniciar a captura; falha aqui aborta a tentativa
      // (o servidor não aceita mais verificação sem desafio explícito).
      if (!desafioId && data.urlDesafio) {
        var d = await postJson(data.urlDesafio, {});
        desafioId = d.desafioId || null;
        if (!desafioId) {
          var erroDesafio = new Error('Não foi possível iniciar o desafio de verificação. Recarregue a tela e tente novamente.');
          erroDesafio.status = 400;
          throw erroDesafio;
        }
      }
      var frames = await window.EpiCamera.capturarSequencia(video, canvas, 3, 180);
      pararCamera();
      var payload = { desafioId: desafioId, frames: frames };
      desafioId = null;
      var json = await postJson(data.urlFacial, payload);
      if (json.aprovado) {
        verificacaoId = json.verificacaoId || null;
        var scoreEl = $('#pe-score');
        var liveEl = $('#pe-liveness');
        if (scoreEl) scoreEl.textContent = Math.round(Number(json.score) || 0) + '%';
        if (liveEl) liveEl.textContent = json.vivacidade ? 'Aprovada' : (data.exigirVivacidade ? 'Recusada' : 'Não exigida');
        mostrarEstado('pe-success-state');
        setCameraVisual('success', 'Identidade confirmada');
        announce('Identidade confirmada. Revise e confirme a entrega.');
      } else if (json.motivo === 'sem_cadastro') {
        mostrarEstado('pe-noenroll-state');
        setCameraVisual('warn', 'Biometria não cadastrada');
        announce(json.mensagem || 'Biometria facial não cadastrada.');
      } else {
        var titulos = {
          vivacidade: 'Vivacidade não aprovada',
          similaridade: 'Similaridade abaixo do limiar',
          frames_invalidos: 'Captura facial inválida',
          erro_engine: 'Serviço de reconhecimento indisponível',
          template_invalido: 'Template biométrico inválido'
        };
        mostrarErro(titulos[json.motivo] || 'Não foi possível confirmar a identidade', json.mensagem || 'Tente novamente.');
      }
    } catch (err) {
      pararCamera();
      if (err && err.status) {
        if (err.status === 401 || err.motivo === 'posto_nao_pareado') mostrarErro('Tablet não pareado', err.message);
        else if (err.status === 429 || err.motivo === 'limite_tentativas') mostrarErro('Limite de tentativas atingido', err.message);
        else mostrarErro('Não foi possível verificar a identidade', err.message);
      } else {
        mostrarErro('Câmera indisponível', window.EpiCamera ? window.EpiCamera.erroAmigavel(err) : 'Não foi possível acessar a câmera.');
      }
    } finally {
      busy = false;
      if (!expirado) travarBotoes(false);
    }
  }

  async function confirmarEntrega() {
    if (busy || verificarExpiracao()) return;
    if (!verificacaoId) {
      mostrarErro('Verificação ausente', 'Refaça a confirmação facial antes de confirmar a entrega.');
      return;
    }
    busy = true;
    travarBotoes(true);
    announce('Confirmando a entrega...');
    try {
      var json = await postJson(data.urlConfirmar, { verificacaoId: verificacaoId });
      announce('Entrega confirmada.');
      window.location.href = json.comprovanteUrl || data.urlComprovante;
    } catch (err) {
      busy = false;
      if (err && err.status === 401) mostrarErro('Tablet não pareado', err.message);
      else mostrarErro('Não foi possível confirmar a entrega', (err && err.message) || 'Tente novamente.');
      if (!expirado) travarBotoes(false);
    }
  }

  function atualizarMetodo() {
    if (!modal) return;
    var escolhido = modal.querySelector('input[name="pe-metodo"]:checked');
    var metodo = escolhido ? escolhido.value : 'senha';
    var senhaFields = $('#pe-fb-senha-fields');
    var supFields = $('#pe-fb-supervisor-fields');
    if (senhaFields) senhaFields.hidden = metodo !== 'senha';
    if (supFields) supFields.hidden = metodo !== 'supervisor';
  }
  function openFallback() {
    if (!modal || verificarExpiracao()) return;
    lastFocus = document.activeElement;
    var err = $('#pe-fb-error');
    if (err) { err.hidden = true; err.textContent = ''; }
    ['#pe-fb-senha', '#pe-fb-supervisor-email', '#pe-fb-supervisor-senha', '#pe-fb-motivo'].forEach(function (sel) {
      var el = $(sel);
      if (el) el.value = '';
    });
    modal.hidden = false;
    root.inert = true;
    atualizarMetodo();
    var foco = modal.querySelector('input[type=radio]:checked') || modal.querySelector('input, textarea, button');
    if (foco) foco.focus();
  }
  function closeFallback(restaurar) {
    if (!modal) return;
    modal.hidden = true;
    root.inert = false;
    if (restaurar !== false && lastFocus && lastFocus.focus) lastFocus.focus();
  }
  async function enviarFallback(ev) {
    ev.preventDefault();
    if (busy || verificarExpiracao()) return;
    var err = $('#pe-fb-error');
    var escolhido = modal.querySelector('input[name="pe-metodo"]:checked');
    var metodo = escolhido ? escolhido.value : '';
    var payload = { metodo: metodo };
    if (metodo === 'senha') {
      var senha = (($('#pe-fb-senha') || {}).value || '').trim();
      if (!senha) {
        if (err) { err.textContent = 'Digite a senha do dispositivo do funcionário.'; err.hidden = false; }
        var s = $('#pe-fb-senha');
        if (s) s.focus();
        return;
      }
      payload.senhaDispositivo = senha;
    } else if (metodo === 'supervisor') {
      var email = (($('#pe-fb-supervisor-email') || {}).value || '').trim();
      var supSenha = ($('#pe-fb-supervisor-senha') || {}).value || '';
      var motivo = (($('#pe-fb-motivo') || {}).value || '').trim();
      if (!email || !supSenha || !motivo) {
        if (err) { err.textContent = 'Informe e-mail/login, senha e motivo do supervisor.'; err.hidden = false; }
        return;
      }
      payload.supervisorEmail = email;
      payload.supervisorSenha = supSenha;
      payload.motivo = motivo;
    } else {
      if (err) { err.textContent = 'Escolha um método de confirmação.'; err.hidden = false; }
      return;
    }
    busy = true;
    travarBotoes(true);
    if (err) err.hidden = true;
    try {
      var json = await postJson(data.urlFallback, payload);
      announce('Entrega confirmada.');
      window.location.href = json.comprovanteUrl || data.urlComprovante;
    } catch (e2) {
      busy = false;
      if (err) { err.textContent = (e2 && e2.message) || 'Não foi possível confirmar.'; err.hidden = false; }
      if (!expirado) travarBotoes(false);
    }
  }

  var btnIniciar = $('#pe-btn-iniciar');
  if (btnIniciar) btnIniciar.addEventListener('click', tentarFacial);
  var btnRetentar = $('#pe-btn-retentar');
  if (btnRetentar) btnRetentar.addEventListener('click', tentarFacial);
  var btnConfirmar = $('#pe-btn-confirmar');
  if (btnConfirmar) btnConfirmar.addEventListener('click', confirmarEntrega);
  $$('[data-pe-fallback]').forEach(function (b) { b.addEventListener('click', openFallback); });
  if (modal) {
    var cancel = $('#pe-fb-cancel');
    if (cancel) cancel.addEventListener('click', function () { closeFallback(); });
    var submit = $('#pe-fb-submit');
    if (submit) submit.addEventListener('click', enviarFallback);
    modal.querySelectorAll('input[name="pe-metodo"]').forEach(function (r) { r.addEventListener('change', atualizarMetodo); });
    modal.addEventListener('keydown', function (ev) {
      if (ev.key === 'Escape') { ev.preventDefault(); closeFallback(); return; }
      if (ev.key !== 'Tab') return;
      var foco = Array.from(modal.querySelectorAll('button, input, textarea, select'))
        .filter(function (el) { return !el.disabled && el.offsetParent !== null; });
      if (!foco.length) return;
      var primeiro = foco[0];
      var ultimo = foco[foco.length - 1];
      if (ev.shiftKey && document.activeElement === primeiro) { ev.preventDefault(); ultimo.focus(); }
      else if (!ev.shiftKey && document.activeElement === ultimo) { ev.preventDefault(); primeiro.focus(); }
    });
    modal.addEventListener('click', function (ev) { if (ev.target === modal) closeFallback(); });
  }

  setInterval(function () { if (!expirado) verificarExpiracao(); }, 1000);
})();
