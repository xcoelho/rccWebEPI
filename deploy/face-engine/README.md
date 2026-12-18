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
  `{ "template": "...", "frames": ["<base64 jpeg>", ...], "threshold": 70-95, "requireLiveness": true }`
  → `{ "score": 0-100, "liveness": true|false, "engine": "...", "modelVersion": "...", "quality": 0-100 }`
  ou erro (`5xx` em indisponibilidade — o NewWebEpi falha fechado, sem bypass).

Nenhum frame é gravado em disco/log; os bytes ficam em memória durante a requisição.
O template só trafega entre backend e engine na rede interna e é cifrado no banco
(Data Protection, propósito `NewWebEpi.BiometriaTemplate.v1`).

## Placeholder atual (fase de homologação)

O `main.py` atual é um **stub determinístico** que valida o contrato e a integração
(marcadores `DEV_LIVENESS_FAIL`, `DEV_LOW_SCORE`, `DEV_ERROR`, `DEV_ENROLL_FAIL`).
Ele **não** faz reconhecimento facial nem anti-spoofing e **não deve ir para produção**.

Antes do piloto/produção:
1. Homologar motor com licença comercial adequada: detecção/alinhamento, embedding 1:1
   (comparação com template) e vivacidade/anti-spoofing.
2. Validar acurácia com óculos de proteção, capacete, barba e iluminação industrial.
3. Medir latência em CPU no container (limites de 512–1024 MB / 1–1.5 CPU nos compose).
4. Substituir `inscrever()`/`verificar()` mantendo o contrato HTTP e registrar
   `Engine`/`ModeloVersao` homologados; recalibrar o limiar inicial (85).
5. Configurar `FACE_ENGINE_API_KEY` no `.env` (produção exige valor não vazio) e
   `FaceEngine__UseStub=false` / `FaceEngine__BaseUrl=${FACE_ENGINE_URL:-http://face-engine:8000}` no web.
   Defina `FACE_ENGINE_NAME` e `FACE_ENGINE_MODEL_VERSION` com a identificação do modelo
   homologado; esses valores ficam registrados em `VerificacoesFaciais` e na auditoria.

## Local

```bash
docker build -t newwebepi-face-engine:local deploy/face-engine
docker run --rm -p 8000:8000 -e FACE_ENGINE_API_KEY=dev-internal-key newwebepi-face-engine:local
```
