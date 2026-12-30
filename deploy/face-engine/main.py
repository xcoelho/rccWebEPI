"""face-engine — contrato HTTP interno para cadastro e verificação facial 1:1.

Motor real (DeepFace/ONNX) quando os pesos estão presentes em
``$DEEPFACE_HOME/.deepface/weights`` (baixados no build da imagem):

- Reconhecimento: FaceNet512 (embedding 512d) + detector YuNet (alinhamento por olhos).
- Vivacidade: MiniFASNet (MiniVision, Apache 2.0) — ``FACE_ENGINE_LIVENESS=on|off``.
- Template persistido no web: JSON ``{"v":1,"model":"Facenet512","dim":512,"emb":[...]}``
  (embedding médio L2-normalizado dos 3 frames do cadastro). Nenhuma imagem é gravada.

Sem os pesos, o serviço entra em **modo stub determinístico** (mesma semântica dos
marcadores ``DEV_*``) apenas se ``FACE_ENGINE_ALLOW_STUB=1`` — pensado para CI/dev.
Fora isso, ``/health`` reporta erro e enroll/verify retornam 503 (falha fechada).

Endpoints:
  GET  /health       -> {"status":"ok"|"erro","engine":...,"modelVersion":...,"mode":...}
  POST /v1/enroll    -> {"template","engine","modelVersion","quality"} | {"erro"}
  POST /v1/verify    -> {"score","liveness","engine","modelVersion","quality"} | {"erro"}

Autenticação interna: cabeçalho X-API-Key (quando FACE_ENGINE_API_KEY estiver definida).
Nenhum frame é persistido; os bytes ficam apenas em memória durante a requisição.
"""
import base64
import hashlib
import hmac
import json
import logging
import os
import statistics
import threading
from typing import Any, Dict, List, Tuple

from fastapi import FastAPI, Header, HTTPException
from pydantic import BaseModel, Field, field_validator

log = logging.getLogger("face-engine")
logging.basicConfig(level=logging.INFO)

API_KEY = os.environ.get("FACE_ENGINE_API_KEY", "")
ALLOW_STUB = os.environ.get("FACE_ENGINE_ALLOW_STUB", "").strip().lower() in ("1", "true", "yes")

ENGINE_NAME = os.environ.get("FACE_ENGINE_NAME", "deepface-onnx")
MODEL_VERSION = os.environ.get("FACE_ENGINE_MODEL_VERSION", "facenet512-yunet-2023mar")
MODEL_NAME = os.environ.get("FACE_ENGINE_MODEL", "Facenet512")  # ex.: Facenet, Facenet512, SFace
DETECTOR_BACKEND = os.environ.get("FACE_ENGINE_DETECTOR", "yunet")
LIVENESS_MODE = os.environ.get("FACE_ENGINE_LIVENESS", "on").strip().lower()  # on|off

STUB_ENGINE = "face-engine-placeholder"
STUB_MODEL_VERSION = "placeholder-1.0"

app = FastAPI(title="NewWebEpi face-engine", docs_url=None, redoc_url=None)

_state: Dict[str, Any] = {"mode": "uninitialized", "error": None, "deepface": None}
_init_lock = threading.Lock()

# BUG-141: teto de frames e de tamanho por frame (o cliente envia 3; o contrato interno é fechado).
MAX_FRAMES = 10
MAX_FRAME_CHARS = 8_000_000


class EnrollRequest(BaseModel):
    frames: List[str] = Field(default_factory=list, max_length=MAX_FRAMES)

    @field_validator("frames")
    @classmethod
    def _limitar_frames(cls, v: List[str]) -> List[str]:
        if any(len(f) > MAX_FRAME_CHARS for f in v):
            raise ValueError("frame excede o tamanho máximo permitido")
        return v


class VerifyRequest(BaseModel):
    template: str = ""
    frames: List[str] = Field(default_factory=list, max_length=MAX_FRAMES)
    threshold: int = 85
    requireLiveness: bool = True

    @field_validator("frames")
    @classmethod
    def _limitar_frames(cls, v: List[str]) -> List[str]:
        if any(len(f) > MAX_FRAME_CHARS for f in v):
            raise ValueError("frame excede o tamanho máximo permitido")
        return v


def verificar_chave(x_api_key: str | None) -> None:
    # BUG-141: comparação em tempo constante e falha fechada quando a chave não está configurada
    # (exceto em modo stub explícito de dev/CI, onde a rede não é pública).
    if not API_KEY:
        if ALLOW_STUB:
            return
        raise HTTPException(status_code=503, detail="FACE_ENGINE_API_KEY não configurada.")
    if not x_api_key or not hmac.compare_digest(x_api_key, API_KEY):
        raise HTTPException(status_code=401, detail="API key inválida.")


def decodificar_frame(frame: str) -> bytes:
    if not frame or not isinstance(frame, str):
        raise ValueError("frame vazio")
    limpo = frame.strip()
    if limpo.startswith("data:") and "," in limpo:
        limpo = limpo.split(",", 1)[1]
    try:
        dados = base64.b64decode(limpo, validate=False)
    except (base64.binascii.Error, ValueError):
        raise ValueError("frame não é base64 válido")
    if not dados:
        raise ValueError("frame vazio")
    return dados


def contem(dados: bytes, marcador: str) -> bool:
    return marcador.encode("ascii") in dados


# ---------------------------------------------------------------------------
# Stub determinístico (somente dev/CI, opt-in via FACE_ENGINE_ALLOW_STUB=1)
# ---------------------------------------------------------------------------

def inscrever_stub(frames: List[str]):
    if len(frames) != 3:
        return None, "São necessários 3 frames para o cadastro facial."
    acumulado = hashlib.sha256()
    for f in frames:
        try:
            dados = decodificar_frame(f)
        except ValueError as exc:
            return None, str(exc)
        if contem(dados, "DEV_ENROLL_FAIL") or contem(dados, "DEV_ERROR"):
            return None, "Captura facial recusada pelo stub do face-engine."
        acumulado.update(dados)
    return "engine-v1:" + acumulado.hexdigest(), None


def verificar_stub(template: str, frames: List[str], threshold: int):
    if not template:
        return None, "Template ausente."
    if not frames:
        return None, "Frames ausentes."
    liveness = True
    baixo_score = False
    for f in frames:
        try:
            dados = decodificar_frame(f)
        except ValueError as exc:
            return None, str(exc)
        if contem(dados, "DEV_ERROR"):
            return None, "Falha simulada do motor facial."
        if contem(dados, "DEV_LIVENESS_FAIL"):
            liveness = False
        if contem(dados, "DEV_LOW_SCORE"):
            baixo_score = True
    score = max(0, threshold - 20) if baixo_score else 96
    return {"score": score, "liveness": liveness, "quality": 91}, None


# ---------------------------------------------------------------------------
# Motor real (DeepFace / ONNX Runtime)
# ---------------------------------------------------------------------------

def _weights_dir() -> str:
    home = os.environ.get("DEEPFACE_HOME") or os.path.expanduser("~")
    return os.path.join(home, ".deepface", "weights")


def _required_weight_files() -> List[str]:
    files = {
        "Facenet": "facenet_weights.onnx",
        "Facenet512": "facenet512_weights.onnx",
        "SFace": "face_recognition_sface_2021dec.onnx",
    }
    req = [files.get(MODEL_NAME, "facenet512_weights.onnx")]
    if DETECTOR_BACKEND == "yunet":
        req.append("face_detection_yunet_2023mar.onnx")
    if LIVENESS_MODE == "on":
        req += ["2.7_80x80_MiniFASNetV2.onnx", "4_0_0_80x80_MiniFASNetV1SE.onnx"]
    return req


def _missing_weights() -> List[str]:
    directory = _weights_dir()
    return [f for f in _required_weight_files() if not os.path.isfile(os.path.join(directory, f))]


def _try_init_deepface() -> None:
    faltantes = _missing_weights()
    if faltantes:
        _state["mode"] = "stub" if ALLOW_STUB else "unavailable"
        _state["error"] = f"pesos ausentes: {', '.join(faltantes)}"
        log.warning("face-engine sem pesos (%s) -> modo %s", _state["error"], _state["mode"])
        return
    try:
        os.environ.setdefault("DEEPFACE_BACKEND_ENGINE", "onnx")
        from deepface import DeepFace  # noqa: WPS433 (import tardio: só quando há pesos)

        # BUG-141: aquecimento com imagem ndarray válida (o placeholder antigo era uma lista inválida
        # que sempre lançava exceção e nunca carregava detector+modelo no boot).
        import numpy as np
        _cinza = np.full((160, 160, 3), 255, dtype=np.uint8)
        DeepFace.represent(
            img_path=_cinza,
            model_name=MODEL_NAME,
            detector_backend=DETECTOR_BACKEND,
            enforce_detection=False,
            align=True,
        )
    except Exception:
        # O aquecimento com imagem sintética pode falhar por forma; o teste real
        # acontece na primeira chamada. Mantém o modo real se o import funcionou.
        try:
            from deepface import DeepFace  # noqa: F401
        except Exception as exc:  # pragma: no cover
            _state["mode"] = "stub" if ALLOW_STUB else "unavailable"
            _state["error"] = f"falha ao importar deepface: {exc}"
            log.warning("face-engine modo %s: %s", _state["mode"], _state["error"])
            return
    _state["mode"] = "real"
    _state["error"] = None
    _state["deepface"] = DeepFace
    log.info("face-engine real pronto (modelo=%s detector=%s liveness=%s)", MODEL_NAME, DETECTOR_BACKEND, LIVENESS_MODE)


def _ensure_initialized() -> None:
    if _state["mode"] != "uninitialized":
        return
    # BUG-141: lock — endpoints síncronos do FastAPI rodam concorrentes no threadpool; sem lock
    # duas chamadas simultâneas inicializavam o DeepFace em paralelo.
    with _init_lock:
        if _state["mode"] == "uninitialized":
            _try_init_deepface()


def _identity() -> Tuple[str, str]:
    if _state["mode"] == "stub":
        return STUB_ENGINE, STUB_MODEL_VERSION
    return ENGINE_NAME, MODEL_VERSION


def _decode_frames(frames: List[str]) -> List[bytes]:
    return [decodificar_frame(f) for f in frames]


def _represent_one(DeepFace, img_bgr, detector: str | None = None, enforce_detection: bool = True):
    """DeepFace.represent com tolerância: rosto não detectado vira lista vazia (não exceção)."""
    try:
        return DeepFace.represent(
            img_path=img_bgr,
            model_name=MODEL_NAME,
            detector_backend=detector or DETECTOR_BACKEND,
            enforce_detection=enforce_detection,
            align=True,
            anti_spoofing=False,
        )
    except Exception:
        return []


def _represent_embeddings(images: List[bytes]) -> List[Tuple[List[float], float]]:
    """Roda DeepFace.represent frame a frame; retorna (embedding, confiança do detector).

    Tenta o detector configurado (YuNet) e, se não achar rosto, faz fallback
    para o Haar do OpenCV — câmera de tablet/notebook com pouca luz ou rosto
    pequeno costuma ser melhor atendida pelo segundo.
    """
    import numpy as np  # import tardio, só no caminho real

    DeepFace = _state["deepface"]
    out: List[Tuple[List[float], float]] = []
    for dados in images:
        arr = np.frombuffer(dados, dtype=np.uint8)
        img_bgr = _cv2_imdecode(arr)
        res = _represent_one(DeepFace, img_bgr)
        if not res and DETECTOR_BACKEND != "opencv":
            res = _represent_one(DeepFace, img_bgr, detector="opencv")
        if not res:
            raise ValueError("Nenhum rosto detectado no frame.")
        # Maior rosto (represent já ordena pela detecção); confiança do detector p/ qualidade.
        best = min(res, key=lambda r: -(r.get("facial_area", {}).get("w", 0) * r.get("facial_area", {}).get("h", 0)))
        out.append(([float(x) for x in best["embedding"]], float(best.get("face_confidence") or 0.0)))
    return out


def _cv2_imdecode(arr):
    import cv2  # import tardio

    img = cv2.imdecode(arr, cv2.IMREAD_COLOR)
    if img is None:
        raise ValueError("Frame não é uma imagem JPEG válida.")
    return img


def _l2_normalize(vec: List[float]) -> List[float]:
    import math

    norm = math.sqrt(sum(v * v for v in vec)) or 1.0
    return [v / norm for v in vec]


def _mean_embedding(embeddings: List[List[float]]) -> List[float]:
    dim = len(embeddings[0])
    mean = [sum(e[i] for e in embeddings) / len(embeddings) for i in range(dim)]
    return _l2_normalize(mean)


def _parse_template(template: str) -> List[float] | None:
    try:
        data = json.loads(template)
        emb = data.get("emb") if isinstance(data, dict) else None
        if isinstance(emb, list) and emb and all(isinstance(x, (int, float)) for x in emb):
            return [float(x) for x in emb]
    except Exception:
        return None
    return None


def _cosine_similarity(a: List[float], b: List[float]) -> float:
    import math

    if len(a) != len(b) or not a:
        return 0.0
    dot = sum(x * y for x, y in zip(a, b))
    na = math.sqrt(sum(x * x for x in a)) or 1.0
    nb = math.sqrt(sum(y * y for y in b)) or 1.0
    return max(-1.0, min(1.0, dot / (na * nb)))


def _quality_from_confidences(confidences: List[float]) -> int:
    if not confidences:
        return 0
    # DeepFace/YuNet devolve confiança 0..1 (opencv haar pode variar). Normaliza p/ 0..100.
    vals = [c * 100 if c <= 1.0 else c for c in confidences]
    q = int(round(statistics.median(vals)))
    return max(0, min(100, q))


def _check_liveness(images: List[bytes]) -> bool:
    """MiniFASNet: todos os frames precisam parecer reais (is_real == True; falha fechada)."""
    import numpy as np

    DeepFace = _state["deepface"]
    detector = DETECTOR_BACKEND
    for dados in images:
        arr = np.frombuffer(dados, dtype=np.uint8)
        img_bgr = _cv2_imdecode(arr)
        faces: List[Dict[str, Any]] = []
        try:
            faces = DeepFace.extract_faces(
                img_path=img_bgr,
                detector_backend=detector,
                enforce_detection=True,
                align=False,
                anti_spoofing=True,
            )
        except Exception:
            faces = []
        if not faces and detector != "opencv":
            # BUG-141: mesmo fallback de detector usado nos embeddings (YuNet pode não achar rosto pequeno/escuro).
            try:
                faces = DeepFace.extract_faces(
                    img_path=img_bgr,
                    detector_backend="opencv",
                    enforce_detection=True,
                    align=False,
                    anti_spoofing=True,
                )
            except Exception:
                faces = []
        # BUG-141: fail-closed — se is_real não vier explicitamente como True, o frame não é aceito.
        if not faces or not all(f.get("is_real") is True for f in faces):
            return False
    return True


def inscrever_real(frames: List[str]):
    if len(frames) != 3:
        return None, "São necessários 3 frames para o cadastro facial.", 0
    try:
        images = _decode_frames(frames)
        reps = _represent_embeddings(images)
    except ValueError as exc:
        return None, str(exc), 0
    except Exception:
        log.exception("falha no enroll real")
        return None, "Falha ao processar a captura facial.", 0
    mean = _mean_embedding([e for e, _ in reps])
    template = json.dumps(
        {"v": 1, "model": MODEL_NAME, "dim": len(mean), "emb": [round(v, 6) for v in mean]},
        separators=(",", ":"),
        ensure_ascii=False,
    )
    quality = _quality_from_confidences([c for _, c in reps])
    return template, None, quality


def verificar_real(template: str, frames: List[str], threshold: int, require_liveness: bool):
    stored = _parse_template(template)
    if stored is None:
        return None, "Template biométrico inválido ou de outro motor."
    if not frames:
        return None, "Frames ausentes."
    try:
        images = _decode_frames(frames)
        reps = _represent_embeddings(images)
        live = _check_liveness(images) if (require_liveness and LIVENESS_MODE == "on") else True
    except ValueError as exc:
        return None, str(exc)
    except Exception:
        log.exception("falha no verify real")
        return None, "Falha ao processar a verificação facial."
    sims = [_cosine_similarity(stored, e) for e, _ in reps]
    # BUG-141: mediana das capturas — um único frame parecido entre os 3 não aprova a verificação.
    best = statistics.median(sims) if sims else -1.0
    # Converte cosine [-1,1] para a escala 0..100 usada pelo limiar da empresa (83..95).
    score = int(round(max(0.0, min(1.0, (best + 1.0) / 2.0)) * 100))
    # Qualidade da melhor captura (confiança do detector).
    quality = _quality_from_confidences([c for _, c in reps])
    return {"score": score, "liveness": bool(live), "quality": quality}, None


# ---------------------------------------------------------------------------
# HTTP
# ---------------------------------------------------------------------------

@app.get("/health")
def health():
    _ensure_initialized()
    engine, version = _identity()
    status = "ok" if _state["mode"] in ("real", "stub") else "erro"
    return {"status": status, "engine": engine, "modelVersion": version, "mode": _state["mode"]}


@app.post("/v1/enroll")
def enroll(req: EnrollRequest, x_api_key: str | None = Header(default=None)):
    verificar_chave(x_api_key)
    _ensure_initialized()
    if _state["mode"] == "stub":
        template, erro = inscrever_stub(req.frames)
        if erro:
            raise HTTPException(status_code=422, detail=erro)
        return {"template": template, "engine": STUB_ENGINE, "modelVersion": STUB_MODEL_VERSION, "quality": 90}
    if _state["mode"] != "real":
        raise HTTPException(status_code=503, detail=f"Motor facial indisponível: {_state['error']}")
    template, erro, quality = inscrever_real(req.frames)
    if erro:
        raise HTTPException(status_code=422, detail=erro)
    return {"template": template, "engine": ENGINE_NAME, "modelVersion": MODEL_VERSION, "quality": quality}


@app.post("/v1/verify")
def verify(req: VerifyRequest, x_api_key: str | None = Header(default=None)):
    verificar_chave(x_api_key)
    _ensure_initialized()
    if _state["mode"] == "stub":
        resultado, erro = verificar_stub(req.template, req.frames, req.threshold)
        if erro:
            raise HTTPException(status_code=422, detail=erro)
        return {**resultado, "engine": STUB_ENGINE, "modelVersion": STUB_MODEL_VERSION}
    if _state["mode"] != "real":
        raise HTTPException(status_code=503, detail=f"Motor facial indisponível: {_state['error']}")
    resultado, erro = verificar_real(req.template, req.frames, req.threshold, req.requireLiveness)
    if erro:
        # Erros de entrada/validação (rosto não detectado, template incompatível) são 422
        # e NÃO devem abrir o circuit breaker do cliente (BUG-084).
        raise HTTPException(status_code=422, detail=erro)
    return {**resultado, "engine": ENGINE_NAME, "modelVersion": MODEL_VERSION}
