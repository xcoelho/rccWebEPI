'use strict';
(function () {
  var dataEl = document.getElementById('biometria-data');
  if (!dataEl) return;
  var data = {};
  try { data = JSON.parse(dataEl.textContent || '{}'); } catch (_) { return; }

  var tokenInput = document.querySelector('#bio-antiforgery input[name="__RequestVerificationToken"]');
  var antiforgery = tokenInput ? tokenInput.value : '';
  var btn = document.getElementById('bio-btn-capturar');
  var consent = document.getElementById('bio-consent');
  var video = document.getElementById('bio-video');
  var canvas = document.getElementById('bio-canvas');
  var placeholder = document.getElementById('bio-placeholder');
  var cameraStatus = document.getElementById('bio-camera-status');
  var status = document.getElementById('bio-status');
  var error = document.getElementById('bio-error');

  function setStatus(msg) { if (status) status.textContent = msg || ''; }
  function setError(msg) { if (error) { error.textContent = msg || ''; error.hidden = !msg; } }
  function cameraUi(active, text) {
    if (video) video.hidden = !active;
    if (placeholder) placeholder.hidden = !!active;
    if (cameraStatus) cameraStatus.textContent = text || 'Câmera aguardando';
  }
  var nomesCamera = ['InsecureContext', 'NotAllowedError', 'NotFoundError', 'OverconstrainedError', 'DevicesNotFoundError', 'NotReadableError', 'TrackStartError', 'TimeoutError', 'SecurityError'];

  if (!btn) return;
  btn.addEventListener('click', async function () {
    if (!data.temSelecionado || btn.disabled) return;
    setError('');
    if (!consent || !consent.checked) {
      setError('Marque o aceite do termo de consentimento para liberar o cadastro facial.');
      if (consent) consent.focus();
      return;
    }
    if (!window.EpiCamera) { setError('Componente de câmera não carregado. Recarregue a página.'); return; }
    btn.disabled = true;
    setStatus('Iniciando câmera...');
    cameraUi(false, 'Iniciando câmera...');
    var stream = null;
    try {
      stream = await window.EpiCamera.iniciar(video);
      cameraUi(true, 'Câmera ativa');
      setStatus('Capturando 3 frames de referência...');
      var frames = await window.EpiCamera.capturarSequencia(video, canvas, 3, 200);
      window.EpiCamera.parar(stream, video);
      stream = null;
      cameraUi(false, 'Câmera parada');
      setStatus('Enviando captura para processamento seguro...');
      var resp = await fetch(data.urlCapturar, {
        method: 'POST',
        headers: {
          'Content-Type': 'application/json',
          'Accept': 'application/json',
          'X-Requested-With': 'fetch',
          'RequestVerificationToken': antiforgery
        },
        body: JSON.stringify({ consentimentoAceito: true, consentimentoVersao: data.consentimentoVersao, frames: frames })
      });
      var json = {};
      try { json = await resp.json(); } catch (_) { json = {}; }
      if (!resp.ok || !json.ok) throw new Error(json.mensagem || 'Não foi possível cadastrar a biometria.');
      setStatus('Biometria cadastrada com sucesso' + (json.quality ? ' (qualidade ' + json.quality + '/100)' : '') + '. Atualizando a lista...');
      setTimeout(function () { window.location.reload(); }, 900);
    } catch (err) {
      if (stream && window.EpiCamera) window.EpiCamera.parar(stream, video);
      cameraUi(false, 'Câmera parada');
      setStatus('');
      var msg = (err && err.message) || 'Falha na captura facial. Tente novamente.';
      if (err && nomesCamera.indexOf(err.name) >= 0 && window.EpiCamera) msg = window.EpiCamera.erroAmigavel(err);
      setError(msg);
    } finally {
      btn.disabled = false;
    }
  });
})();
