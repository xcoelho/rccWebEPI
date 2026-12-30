# face-engine (serviço interno de reconhecimento facial)

Container HTTP interno, **sem porta pública**, consumido pelo `HttpFaceBiometriaService`
(NewWebEpi) via `FaceEngine:BaseUrl` e `FaceEngine:ApiKey`. Roda na mesma rede Docker do
compose (dev/prod); o web só alcança `http://face-engine:8000`.

## Contrato

- `GET /health` → `{ "status": "ok", "engine": "...", "modelVersion": "..." }` (usado pelo healthcheck do compose).
- `POST /v1/enroll` (header `X-API-Key`): `{ "frames": ["<base64 jpeg>", ...] }` (3 frames)
  → `{ "template": "...", "engine": "...", "modelVersion": "...", "quality": 0-100 }`
  ou erro (`4xx`/`5xx` com `detail`).
- `POST /v1/verify` (header `X-API-Key`):
  `{ "template": "...", "frames": ["<base64 jpeg>", ...], "threshold": 83-95, "requireLiveness": true }`
  → `{ "score": 0-100, "liveness": true|false, "engine": "...", "modelVersion": "...", "quality": 0-100 }`
  ou erro (`5xx` em indisponibilidade — o NewWebEpi falha fechado, sem bypass).

Nenhum frame é gravado em disco/log; os bytes ficam em memória durante a requisição.
O template só trafega entre backend e engine na rede interna e é cifrado no banco
(Data Protection, propósito `NewWebEpi.BiometriaTemplate.v1`).

## Motor atual (DeepFace/ONNX) e modo stub

O `main.py` roda o **DeepFace 0.0.106 (backend ONNX)** com os pesos baixados no build
(Facenet512 + detector YuNet + MiniFASNet anti-spoofing + cascades Haar de fallback),
gravados em `/home/engine/.deepface/weights` — o runtime é offline por padrão.

- `FACE_ENGINE_MODEL`: `Facenet512` (padrão; também aceita `Facenet`/`SFace`).
- `FACE_ENGINE_DETECTOR`: `yunet` (padrão; fallback automático para Haar `opencv`).
- `FACE_ENGINE_LIVENESS`: `on` (MiniFASNet) ou `off`.
- Template: JSON `{"v":1,"model":"Facenet512","dim":512,"emb":[...]}` — embedding médio
  L2-normalizado dos 3 frames; o `score` 0–100 é `(cosine+1)/2*100` (comparado ao limiar
  83–95 configurado na empresa).

Sem os pesos, o serviço só entra em modo stub determinístico (marcadores `DEV_*`) se
`FACE_ENGINE_ALLOW_STUB=1` (dev/CI). Fora isso, `/health` reporta `"status":"erro"` com
`"mode":"unavailable"` e enroll/verify retornam **503** (falha fechada, sem bypass).

Antes do piloto/produção em larga escala:
1. Validar acurácia com óculos de proteção, capacete, barba e iluminação industrial.
2. Medir latência/memória em CPU (compose atual: 1536 MB / 2 CPUs para o face-engine).
3. Recalibrar o limiar inicial (85) com dados reais; registrar `Engine`/`ModeloVersao`.
4. Configurar `FACE_ENGINE_API_KEY` no `.env` (produção exige valor não vazio) e
   `FaceEngine__UseStub=false` / `FaceEngine__BaseUrl=${FACE_ENGINE_URL:-http://face-engine:8000}` no web.
   Defina `FACE_ENGINE_NAME`/`FACE_ENGINE_MODEL_VERSION` com a identificação homologada;
   esses valores ficam registrados em `VerificacoesFaciais` e na auditoria.

## Local

```bash
docker build -t newwebepi-face-engine:local deploy/face-engine
docker run --rm -p 8000:8000 -e FACE_ENGINE_API_KEY=dev-internal-key newwebepi-face-engine:local
```
