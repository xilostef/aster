"""Private, offline Piper worker.

One-shot: UTF-8 text on stdin, a WAV stream on stdout.
--serve: one line of UTF-8 text per request; each reply is a 4-byte little-endian length and a WAV.
The voice stays loaded between requests so replies start quickly.
"""
import io
from pathlib import Path
import struct
import sys
import wave

import os
root = Path(os.environ.get("ASTER_MODELS") or Path(__file__).resolve().parent.parent / "Local")
sys.path.insert(0, str(root / "speech"))
from piper_tts import PiperVoice, SynthesisConfig

voice = PiperVoice.load(root / "british.onnx")
config = SynthesisConfig(length_scale=1.03, noise_scale=0.45, noise_w_scale=0.33)


def render(text):
    buffer = io.BytesIO()
    with wave.open(buffer, "wb") as wav:
        voice.synthesize_wav(text.strip(), wav, syn_config=config)
    return buffer.getvalue()


if "--serve" in sys.argv:
    out = sys.stdout.buffer
    out.write(struct.pack("<I", 0))
    out.flush()
    for line in sys.stdin.buffer:
        text = line.decode("utf-8", "replace").strip()
        data = render(text) if text else b""
        out.write(struct.pack("<I", len(data)) + data)
        out.flush()
else:
    sys.stdout.buffer.write(render(sys.stdin.buffer.read().decode("utf-8")))
