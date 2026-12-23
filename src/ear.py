"""Offline wake word and voice activity worker.

Aster writes 16 kHz mono 16-bit PCM to stdin in 1280-sample frames (80 ms). For every frame this
prints one line: "<wake score> <speech probability> <rms>". Audio never leaves the process and is
never written to disk. Models are openWakeWord v0.5.1 (hey_jarvis, melspectrogram, embedding) and
the Silero VAD bundled with it.
"""
import sys
from pathlib import Path

import os
root = Path(os.environ.get("ASTER_MODELS") or Path(__file__).resolve().parent.parent / "Local")
sys.path.insert(0, str(root / "speech"))
import numpy as np
import onnxruntime as ort

models = root / "wake"
options = ort.SessionOptions()
options.inter_op_num_threads = 1
options.intra_op_num_threads = 1
options.log_severity_level = 3


def session(name):
    return ort.InferenceSession(str(models / name), sess_options=options, providers=["CPUExecutionProvider"])


mel = session("melspectrogram.onnx")
embed = session("embedding_model.onnx")
wake = session("hey_jarvis_v0.1.onnx")
vad = session("silero_vad.onnx")
mel_in, embed_in, wake_in = mel.get_inputs()[0].name, embed.get_inputs()[0].name, wake.get_inputs()[0].name
FRAME = 1280


def melspec(samples):
    out = mel.run(None, {mel_in: samples.astype(np.float32)[None, :]})[0]
    return np.squeeze(out) / 10 + 2


def embedding(window):
    return embed.run(None, {embed_in: window.astype(np.float32)[None, :, :, None]})[0].reshape(-1)


# Prime the feature history with low-level noise, as openWakeWord does, so early frames score near zero.
rng = np.random.default_rng(7)
noise = rng.integers(-1000, 1000, 16000 * 4).astype(np.int16)
spectrum = melspec(noise)
features = [embedding(spectrum[i:i + 76]) for i in range(0, spectrum.shape[0] - 76 + 1, 8)][-16:]
spectrum = np.ones((76, 32), dtype=np.float32)
raw = np.zeros(FRAME + 480, dtype=np.int16)
h = np.zeros((2, 1, 64), dtype=np.float32)
c = np.zeros((2, 1, 64), dtype=np.float32)
rate = np.array(16000, dtype=np.int64)
seen = 0
stdin, stdout = sys.stdin.buffer, sys.stdout
stdout.write("ready\n")
stdout.flush()
while True:
    data = stdin.read(FRAME * 2)
    if not data or len(data) < FRAME * 2:
        break
    frame = np.frombuffer(data, dtype=np.int16)
    raw = np.concatenate((raw[FRAME:], frame))
    spectrum = np.vstack((spectrum, melspec(raw)))[-120:]
    features = (features + [embedding(spectrum[-76:])])[-16:]
    seen += 1
    score = 0.0
    if seen >= 5:
        score = float(wake.run(None, {wake_in: np.array(features, dtype=np.float32)[None, :, :]})[0].reshape(-1)[0])
    speech = 0.0
    scaled = frame.astype(np.float32) / 32767
    for i in range(0, FRAME - 479, 480):
        out, h, c = vad.run(None, {"input": scaled[i:i + 480][None, :], "h": h, "c": c, "sr": rate})
        speech = max(speech, float(out.reshape(-1)[0]))
    rms = float(np.sqrt(np.mean(np.square(scaled))))
    stdout.write("%.3f %.3f %.4f\n" % (score, speech, rms))
    stdout.flush()
