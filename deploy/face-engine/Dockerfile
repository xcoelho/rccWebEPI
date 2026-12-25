FROM python:3.12-slim

ENV PYTHONDONTWRITEBYTECODE=1 \
    PYTHONUNBUFFERED=1 \
    DEEPFACE_BACKEND_ENGINE=onnx
WORKDIR /app

COPY requirements.txt .
RUN pip install --no-cache-dir -r requirements.txt

COPY main.py .

RUN useradd --create-home --uid 10001 engine \
    && mkdir -p /home/engine/.deepface/weights \
    && chown -R engine:engine /home/engine

# Baixa os pesos no build (runtime offline / sem download na subida).
# Facenet512 + detector YuNet + MiniFASNet (anti-spoofing).
# ATENÇÃO: gravar em /home/engine (usuário do serviço), não no HOME do root.
RUN python - <<'PY'
import os, requests
base = "https://huggingface.co/serengil/deepface/resolve/main"
zoo = "https://github.com/opencv/opencv_zoo/raw/main/models"
files = {
    f"{base}/facenet512_weights.onnx": "facenet512_weights.onnx",
    f"{zoo}/face_detection_yunet/face_detection_yunet_2023mar.onnx": "face_detection_yunet_2023mar.onnx",
    f"{base}/2.7_80x80_MiniFASNetV2.onnx": "2.7_80x80_MiniFASNetV2.onnx",
    f"{base}/4_0_0_80x80_MiniFASNetV1SE.onnx": "4_0_0_80x80_MiniFASNetV1SE.onnx",
    # cascades Haar (fallback do detector; DeepFace 0.0.106 baixa se faltarem)
    "https://github.com/opencv/opencv/raw/4.9.0/data/haarcascades/haarcascade_frontalface_default.xml": "haarcascade_frontalface_default.xml",
    "https://github.com/opencv/opencv/raw/4.9.0/data/haarcascades/haarcascade_eye.xml": "haarcascade_eye.xml",
}
out = "/home/engine/.deepface/weights"
os.makedirs(out, exist_ok=True)
for url, name in files.items():
    dest = os.path.join(out, name)
    if not os.path.isfile(dest):
        print(f"baixando {name} ...")
        r = requests.get(url, timeout=600)
        r.raise_for_status()
        with open(dest, "wb") as f:
            f.write(r.content)
    print(name, os.path.getsize(dest))
PY
RUN chown -R engine:engine /home/engine/.deepface

USER engine

EXPOSE 8000
CMD ["uvicorn", "main:app", "--host", "0.0.0.0", "--port", "8000"]
