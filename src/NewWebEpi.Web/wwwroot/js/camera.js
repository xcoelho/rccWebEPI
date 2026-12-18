'use strict';
(function () {
  function erroAmigavel(err) {
    var name = (err && err.name) || '';
    if (!window.isSecureContext || name === 'InsecureContext') {
      return 'A câmera exige conexão HTTPS. Abra o sistema pelo endereço seguro da empresa.';
    }
    if (name === 'NotAllowedError' || name === 'SecurityError') {
      return 'Permissão de câmera negada. Autorize o acesso à câmera nas configurações do navegador e tente novamente.';
    }
    if (name === 'NotFoundError' || name === 'OverconstrainedError' || name === 'DevicesNotFoundError') {
      return 'Nenhuma câmera foi encontrada neste dispositivo.';
    }
    if (name === 'NotReadableError' || name === 'TrackStartError') {
      return 'A câmera está em uso por outro aplicativo ou não pôde ser iniciada.';
    }
    if (name === 'TimeoutError') return 'A câmera demorou para iniciar. Verifique o dispositivo e tente novamente.';
    return 'Não foi possível acessar a câmera: ' + ((err && err.message) || 'erro desconhecido') + '.';
  }

  function disponivel() {
    return !!(navigator.mediaDevices && navigator.mediaDevices.getUserMedia) && window.isSecureContext;
  }

  function aguardarFrame(video) {
    return new Promise(function (resolve, reject) {
      var inicio = Date.now();
      (function verificar() {
        if (video.readyState >= 2 && video.videoWidth > 0 && video.videoHeight > 0) return resolve();
        if (Date.now() - inicio > 8000) return reject({ name: 'TimeoutError' });
        setTimeout(verificar, 80);
      })();
    });
  }

  async function iniciar(video) {
    if (!disponivel()) {
      throw { name: window.isSecureContext ? 'NotFoundError' : 'InsecureContext' };
    }
    var stream = await navigator.mediaDevices.getUserMedia({
      audio: false,
      video: { facingMode: 'user', width: { ideal: 640 }, height: { ideal: 480 } }
    });
    video.srcObject = stream;
    video.hidden = false;
    video.muted = true;
    video.playsInline = true;
    try { await video.play(); } catch (_) { }
    try { await aguardarFrame(video); } catch (e) {
      parar(stream, video);
      throw e;
    }
    return stream;
  }

  function capturar(video, canvas, qualidade) {
    var w = video.videoWidth || 640;
    var h = video.videoHeight || 480;
    var escala = Math.min(1, 640 / w);
    canvas.width = Math.max(1, Math.round(w * escala));
    canvas.height = Math.max(1, Math.round(h * escala));
    var ctx = canvas.getContext('2d');
    ctx.drawImage(video, 0, 0, canvas.width, canvas.height);
    var dataUrl = canvas.toDataURL('image/jpeg', qualidade || 0.82);
    return dataUrl.slice(dataUrl.indexOf(',') + 1);
  }

  async function capturarSequencia(video, canvas, quantidade, intervaloMs) {
    var total = quantidade || 3;
    var intervalo = intervaloMs == null ? 180 : intervaloMs;
    var frames = [];
    for (var i = 0; i < total; i++) {
      frames.push(capturar(video, canvas, 0.82));
      if (i < total - 1) await new Promise(function (r) { setTimeout(r, intervalo); });
    }
    return frames;
  }

  function parar(stream, video) {
    if (stream) {
      try { stream.getTracks().forEach(function (t) { t.stop(); }); } catch (_) { }
    }
    if (video) {
      try { video.pause(); } catch (_) { }
      try { video.srcObject = null; } catch (_) { }
      video.hidden = true;
    }
  }

  window.EpiCamera = { iniciar: iniciar, capturar: capturar, capturarSequencia: capturarSequencia, parar: parar, erroAmigavel: erroAmigavel, disponivel: disponivel };
})();
