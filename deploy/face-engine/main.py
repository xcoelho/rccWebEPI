"""face-engine — contrato HTTP interno para cadastro e verificação facial 1:1.

ATENÇÃO: esta implementação é um STUB determinístico para desenvolvimento e homologação
do contrato. Ela NÃO realiza reconhecimento facial real nem anti-spoofing. Antes de
qualquer rollout em produção, substitua as funções `inscrever()` e `verificar()` por um
motor homologado (detecção/alinhamento + embedding 1:1 + vivacidade) com licença comercial
adequada, mantendo o mesmo contrato de entrada/saída.

Endpoints:
  GET  /health       -> {"status":"ok"}
  POST /v1/enroll    -> {"template","engine","modelVersion","quality"} | {"erro"}
  POST /v1/verify    -> {"score","liveness","engine","modelVersion","quality"} | {"erro"}

Autenticação interna: cabeçalho X-API-Key (quando FACE_ENGINE_API_KEY estiver definida).
Nenhum frame é persistido; os bytes ficam apenas em memória durante a requisição.
"""
import base64
import hashlib
import os
from typing import List

from fastapi import FastAPI, Header, HTTPException
from pydantic import BaseModel

API_KEY = os.environ.get("FACE_ENGINE_API_KEY", "")
# BUG-048: identidade fixa do stub (não vem do ambiente) — renomear não engana a guarda.
ENGINE = "face-engine-placeholder"
MODEL_VERSION = "placeholder-1.0"

app = FastAPI(title="NewWebEpi face-engine", docs_url=None, redoc_url=None)


class EnrollRequest(BaseModel):
    frames: List[str] = []


class VerifyRequest(BaseModel):
    template: str = ""
    frames: List[str] = []
    threshold: int = 85
    requireLiveness: bool = True


def verificar_chave(x_api_key: str | None) -> None:
    if API_KEY and x_api_key != API_KEY:
        raise HTTPException(status_code=401, detail="API key inválida.")


def decodificar_frame(frame: str) -> bytes:
    if not frame or not isinstance(frame, str):
        raise ValueError("frame vazio")
    limpo = frame.strip()
    if limpo.startswith("data:") and "," in limpo:
        limpo = limpo.split(",", 1)[1]
    try:
        dados = base64.b64decode(limpo)
    except (base64.binascii.Error, ValueError):
        raise ValueError("frame não é base64 válido")
    if not dados:
        raise ValueError("frame vazio")
    return dados


def contem(dados: bytes, marcador: str) -> bool:
    return marcador.encode("ascii") in dados


def inscrever(frames: List[str]):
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


def verificar(template: str, frames: List[str], threshold: int):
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


@app.get("/health")
def health():
    return {"status": "ok", "engine": ENGINE, "modelVersion": MODEL_VERSION}


@app.post("/v1/enroll")
def enroll(req: EnrollRequest, x_api_key: str | None = Header(default=None)):
    verificar_chave(x_api_key)
    template, erro = inscrever(req.frames)
    if erro:
        raise HTTPException(status_code=422, detail=erro)
    return {"template": template, "engine": ENGINE, "modelVersion": MODEL_VERSION, "quality": 90}


@app.post("/v1/verify")
def verify(req: VerifyRequest, x_api_key: str | None = Header(default=None)):
    verificar_chave(x_api_key)
    resultado, erro = verificar(req.template, req.frames, req.threshold)
    if erro:
        # BUG-084: erro de entrada/validação é 422 (não conta no circuit breaker do cliente).
        raise HTTPException(status_code=422, detail=erro)
    return {**resultado, "engine": ENGINE, "modelVersion": MODEL_VERSION}
