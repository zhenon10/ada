"""
Ada local-ai-service: a small local sidecar exposing local speech-to-text (faster-whisper) and
local text-to-speech (Piper) over HTTP, so Ada.Voice's LocalVoiceAgent (.NET) never needs to
embed Python itself. Intentionally minimal — one process, three endpoints, no persistence, no
auth (loopback-only by convention; see README "Local endpoints" note).

Run with:  uvicorn app:app --host 127.0.0.1 --port 8100

Configuration is via environment variables only (never hardcoded), matching the .NET side's
Ada:LocalAI:* documentation values:
  ADA_STT_MODEL          faster-whisper model size/name (default: "base" as of v0.2.2 — ~3x
                         faster than "small" at comparable Turkish accuracy, see README benchmark)
  ADA_STT_DEVICE         "cpu" or "cuda" (default: "cpu")
  ADA_STT_COMPUTE_TYPE   ctranslate2 compute type (default: "int8", fast on CPU)
  ADA_STT_BEAM_SIZE      beam search width; 1 = greedy decoding, fastest (default: 1)
  ADA_STT_VAD_FILTER     "true" to let faster-whisper's own VAD trim leading/trailing silence
                         before decoding (default: "false" — Ada.Voice already VAD-gates what
                         it sends, so this is normally redundant work)
  ADA_PIPER_EXE          path to piper.exe (default: ./piper/piper/piper.exe)
  ADA_PIPER_VOICE        path to the Piper .onnx voice model (default: ./models/tr_TR-dfki-medium.onnx)

Performance note (v0.2.2): Piper is kept running as a single persistent subprocess for the life
of this service (see PersistentPiper below), rather than spawning a fresh piper.exe per request.
Spawning fresh cost ~0.3-0.4s of voice-model load time on every single call, which was a fixed
tax on every turn's TTS latency for no benefit — the model never changes at runtime.
"""

import asyncio
import io
import json
import os
import subprocess
import threading
import time
import wave
from pathlib import Path

import numpy as np
from fastapi import FastAPI, Request, Response
from fastapi.responses import JSONResponse

BASE_DIR = Path(__file__).resolve().parent
STT_MODEL_NAME = os.environ.get("ADA_STT_MODEL", "base")
STT_DEVICE = os.environ.get("ADA_STT_DEVICE", "cpu")
STT_COMPUTE_TYPE = os.environ.get("ADA_STT_COMPUTE_TYPE", "int8")
STT_BEAM_SIZE = int(os.environ.get("ADA_STT_BEAM_SIZE", "1"))
STT_VAD_FILTER = os.environ.get("ADA_STT_VAD_FILTER", "false").strip().lower() == "true"
PIPER_EXE = Path(os.environ.get("ADA_PIPER_EXE", str(BASE_DIR / "piper" / "piper" / "piper.exe")))
PIPER_VOICE = Path(os.environ.get("ADA_PIPER_VOICE", str(BASE_DIR / "models" / "tr_TR-dfki-medium.onnx")))
PIPER_OUTPUT_DIR = BASE_DIR / ".piper_tmp"

app = FastAPI(title="Ada Local AI Service")

_whisper_model = None
_whisper_load_error: str | None = None


def _load_whisper():
    global _whisper_model, _whisper_load_error
    try:
        from faster_whisper import WhisperModel

        _whisper_model = WhisperModel(STT_MODEL_NAME, device=STT_DEVICE, compute_type=STT_COMPUTE_TYPE)
    except Exception as exc:  # noqa: BLE001 - reported via /health, never crashes the process
        _whisper_load_error = str(exc)


class PersistentPiper:
    """
    Keeps one piper.exe process alive for the service's whole lifetime, feeding it one JSON
    line per utterance (--json-input) instead of spawning + reloading the voice model on every
    call. Piper writes each utterance's audio to its own WAV file and prints that file's path to
    stdout once synthesis is done, which is what we wait on. Serialized with a lock: Piper's
    stdin/stdout protocol is strictly one-request-at-a-time, matching this project's explicit
    single-user scope.
    """

    def __init__(self, exe_path: Path, voice_path: Path, output_dir: Path):
        self._exe_path = exe_path
        self._voice_path = voice_path
        self._output_dir = output_dir
        self._output_dir.mkdir(exist_ok=True)
        self._lock = threading.Lock()
        self._counter = 0
        self._process: subprocess.Popen | None = None
        self.load_error: str | None = None
        self._start()

    def _start(self) -> None:
        try:
            self._process = subprocess.Popen(
                [str(self._exe_path), "-m", str(self._voice_path), "--json-input", "-q"],
                stdin=subprocess.PIPE,
                stdout=subprocess.PIPE,
                stderr=subprocess.PIPE,
                text=True,
                encoding="utf-8",
                bufsize=1,
            )
            self.load_error = None
        except Exception as exc:  # noqa: BLE001
            self._process = None
            self.load_error = str(exc)

    @property
    def is_alive(self) -> bool:
        return self._process is not None and self._process.poll() is None

    def synthesize(self, text: str) -> bytes:
        with self._lock:
            if not self.is_alive:
                # Piper died (or never started) — try once to bring it back up rather than
                # permanently failing every request for the rest of the process's life.
                self._start()
                if not self.is_alive:
                    raise RuntimeError(f"Piper process is not running: {self.load_error}")

            self._counter += 1
            out_path = self._output_dir / f"tts_{self._counter}.wav"
            request_line = json.dumps({"text": text, "output_file": str(out_path)})

            assert self._process is not None
            self._process.stdin.write(request_line + "\n")
            self._process.stdin.flush()

            confirmation = self._process.stdout.readline()
            if not confirmation:
                stderr_tail = self._process.stderr.read(500) if self._process.stderr else ""
                raise RuntimeError(f"Piper process closed unexpectedly: {stderr_tail}")

            try:
                with open(out_path, "rb") as f:
                    return f.read()
            finally:
                try:
                    out_path.unlink(missing_ok=True)
                except OSError:
                    pass

    def shutdown(self) -> None:
        if self._process is not None and self._process.poll() is None:
            try:
                self._process.stdin.close()
                self._process.wait(timeout=5)
            except Exception:  # noqa: BLE001
                self._process.kill()


_piper: PersistentPiper | None = None


@app.on_event("startup")
async def on_startup():
    global _piper
    # Loading the Whisper model and starting Piper are independent and both take real time;
    # do them concurrently rather than one after the other.
    await asyncio.to_thread(_load_whisper)
    if PIPER_EXE.exists() and PIPER_VOICE.exists():
        _piper = await asyncio.to_thread(PersistentPiper, PIPER_EXE, PIPER_VOICE, PIPER_OUTPUT_DIR)


@app.on_event("shutdown")
async def on_shutdown():
    if _piper is not None:
        _piper.shutdown()


@app.get("/health")
async def health():
    stt_ok = _whisper_model is not None
    tts_ok = _piper is not None and _piper.is_alive
    status = 200 if stt_ok and tts_ok else 503
    return JSONResponse(
        status_code=status,
        content={
            "stt": {"ok": stt_ok, "model": STT_MODEL_NAME, "error": _whisper_load_error},
            "tts": {
                "ok": tts_ok,
                "voice": PIPER_VOICE.name,
                "piperFound": PIPER_EXE.exists(),
                "error": None if _piper is None else _piper.load_error,
            },
        },
    )


@app.post("/stt")
async def speech_to_text(request: Request):
    """Body: raw PCM16 little-endian mono audio at 16000 Hz. Returns {"text": "...", "ms": N}."""
    started = time.monotonic()

    if _whisper_model is None:
        return JSONResponse(status_code=503, content={"error": f"STT model not loaded: {_whisper_load_error}"})

    raw = await request.body()
    if len(raw) < 2:
        return {"text": "", "ms": 0}

    samples = np.frombuffer(raw, dtype="<i2").astype(np.float32) / 32768.0

    def _transcribe():
        segments, _info = _whisper_model.transcribe(
            samples, language="tr", beam_size=STT_BEAM_SIZE, vad_filter=STT_VAD_FILTER
        )
        return "".join(segment.text for segment in segments).strip()

    text = await asyncio.to_thread(_transcribe)
    return {"text": text, "ms": int((time.monotonic() - started) * 1000)}


@app.post("/tts")
async def text_to_speech(request: Request):
    """Body: JSON {"text": "..."}. Returns raw PCM16 mono audio at the voice's native rate
    (22050 Hz for tr_TR-dfki-medium) with that rate in the X-Sample-Rate response header —
    Ada.Voice resamples to 24kHz to match the browser's fixed audio contract."""
    started = time.monotonic()
    body = await request.json()
    text = (body or {}).get("text", "").strip()

    if not text:
        return Response(content=b"", media_type="application/octet-stream", headers={"X-Sample-Rate": "0"})

    if _piper is None:
        return JSONResponse(status_code=503, content={"error": "Piper executable or voice model not found."})

    try:
        wav_bytes = await asyncio.to_thread(_piper.synthesize, text)
    except Exception as exc:  # noqa: BLE001
        return JSONResponse(status_code=502, content={"error": str(exc)})

    pcm_bytes, sample_rate = _read_wav_pcm16(wav_bytes)
    return Response(
        content=pcm_bytes,
        media_type="application/octet-stream",
        headers={"X-Sample-Rate": str(sample_rate), "X-Synthesis-Ms": str(int((time.monotonic() - started) * 1000))},
    )


def _read_wav_pcm16(wav_bytes: bytes) -> tuple[bytes, int]:
    """Piper's --output_file always writes a standard WAV; parse it properly instead of assuming
    a fixed 44-byte header, and read the real sample rate from the file itself rather than a
    cached copy of the voice's config JSON."""
    with wave.open(io.BytesIO(wav_bytes), "rb") as wav_file:
        sample_rate = wav_file.getframerate()
        pcm_bytes = wav_file.readframes(wav_file.getnframes())
    return pcm_bytes, sample_rate
