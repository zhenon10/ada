# Ada — AI Voice Sales Assistant (v0.2.2)

Ada is MBFTech's AI voice assistant. The goal so far, across four shipped increments:

- **v0.1** — real-time Turkish voice conversation over the browser microphone, via the OpenAI
  Realtime API.
- **v0.2** — the **Sales Brain**: a provider-independent sales conversation state machine, lead
  context, and lead scoring layered on top of the same voice pipeline.
- **v0.2.1** — a **local voice pipeline** (STT/LLM/TTS/VAD, no OpenAI dependency) that drives the
  exact same Sales Brain, selectable alongside OpenAI via configuration.
- **v0.2.2** — local pipeline **performance work**: a persistent Piper process (no more
  per-request model reload), tunable STT parameters, structured per-turn/per-session latency
  logging (`[VOICE_TURN]` / `[VOICE_SESSION]`), and a browser UI pipeline-stage/latency display.
  See [Local AI performance](#local-ai-performance-v022) below for real measured numbers.

There is still no telephony/SIP/Asterisk integration, CRM, calendar, authentication, or payment
— this remains a browser-only technical preview.

## Requirements

- .NET 8 SDK
- A modern Chromium-based browser (Chrome or Edge) — needed for `AudioWorklet` microphone
  capture
- For the **OpenAI** voice provider: an OpenAI API key with access to the Realtime API
- For the **Local** voice provider (optional): see [Local AI Setup](#local-ai-setup) below —
  Ollama, a Python 3.10+ environment, and the model/voice assets described there

## Architecture

```
Browser mic → Ada.Api WebSocket (/ws/voice) → IVoiceAgent ─┬─ OpenAIRealtimeVoiceAgent → OpenAI Realtime API
                                                            └─ LocalVoiceAgent → Silero VAD (in-proc)
                                                                              → local-ai-service (faster-whisper, Piper)
                                                                              → Ollama (Qwen3)
Browser speaker ← Ada.Api WebSocket (/ws/voice) ← IVoiceAgent (same as above, reversed)

Both agents drive the same Ada.Core.Sales.SalesConversationTracker (state machine, lead context,
lead scoring) — the Sales Brain itself is provider-independent.
```

| Project              | Responsibility                                                                 |
|----------------------|---------------------------------------------------------------------------------|
| `Ada.Api`            | ASP.NET Core host: `/ws/voice` WebSocket relay, `/health`, `/health/local-ai`, static test UI |
| `Ada.Core`           | Provider-agnostic domain model: `IVoiceAgent`, `IConversationSession`, the internal `VoiceSessionEvent` model, the Sales Brain (`Ada.Core.Sales`), Ada's system prompt configuration |
| `Ada.Infrastructure` | Cross-cutting infrastructure: Serilog configuration                            |
| `Ada.Voice`          | Both voice provider integrations: `OpenAIRealtimeVoiceAgent` (OpenAI Realtime API) and `LocalVoiceAgent` (Ollama + local-ai-service + in-process Silero VAD), plus the fallback wrapper between them |
| `Ada.Tests`          | xUnit tests for configuration, session lifecycle, event mapping, cancellation, the Sales Brain, and the local pipeline's wire formats |
| `local-ai-service`   | Small Python (FastAPI) sidecar hosting local STT (faster-whisper) and local TTS (Piper) over HTTP — see [Local AI Setup](#local-ai-setup) |

Neither provider's secrets ever reach the browser. The browser only ever talks to `Ada.Api` over
a same-origin WebSocket, exchanging the exact same `VoiceSessionEvent` JSON/binary protocol
regardless of which provider is active — the browser client (`wwwroot/`) needed **zero changes**
to support the local provider.

Internally, each provider maps its own protocol onto Ada's own event model
(`VoiceSessionStarted`, `UserSpeechStarted`, `UserTranscriptReceived`, `AssistantTranscriptDelta`,
`VoiceErrorOccurred`, etc. — see `Ada.Core/Events`), and both providers report sales information
through the same `Ada.Core.Sales.SalesContextUpdate` / `SalesConversationTracker` types:

- **OpenAI** reports it via a native Realtime API tool call (`update_sales_context`, defined in
  `RealtimeOutgoingEvents.cs`, handled in `OpenAIRealtimeVoiceAgent.cs`).
- **Local** reports it via a structured JSON envelope the local LLM is instructed to always reply
  with (`{"response": "...", "context_updates": {...}}`), parsed defensively in
  `LocalLlmResponseParser.cs` and mapped through `LocalLlmUpdateMapper.cs` — chosen over forcing
  Ollama tool-calling because a small local model's tool-calling reliability is not guaranteed,
  per the project's own v0.2.1 brief. Every field from the LLM is validated/sanitized (trimmed,
  length-capped, unknown enum values dropped) before it ever reaches the shared tracker.

The four-part system prompt (`AdaIdentityPrompt` / `AdaSalesPrompt` / `AdaBehaviorRules` /
`AdaComplianceRules`, in `Ada.Core.Configuration.AdaAgentOptions`) is identical for both
providers — Local only appends one additional technical instruction block describing the JSON
output format, never a competing sales prompt.

## Setup (Windows PowerShell)

1. Clone/open the project, then set your OpenAI API key for the current shell session:

   ```powershell
   $env:OPENAI_API_KEY = "sk-..."
   ```

   Optionally override the realtime model (defaults to `gpt-realtime`):

   ```powershell
   $env:OPENAI_REALTIME_MODEL = "gpt-realtime"
   ```

   See `.env.example` for the full list of supported variables. Ada does not read `.env` files
   automatically — it only documents which variables to set. Never commit a real key; `.env` is
   git-ignored.

2. Restore and build:

   ```powershell
   dotnet restore
   dotnet build
   ```

3. Run the API:

   ```powershell
   dotnet run --project src/Ada.Api
   ```

   By default this listens on `http://localhost:5036`, uses the **OpenAI** voice provider, and
   opens your browser automatically.

4. In the browser, click **"Konuşmaya Başla"**, allow microphone access, and say
   *"Merhaba Ada."* Ada should reply in Turkish. Click **"Durdur"** to end the conversation.

### Running the tests

```powershell
dotnet test
```

## Configuration reference

Bound via strongly-typed options, configurable through `appsettings.json` or environment
variables (standard ASP.NET Core `Section__Key` double-underscore form, e.g.
`Ada__Voice__Provider`, except `OPENAI_API_KEY`/`OPENAI_REALTIME_MODEL`, which use the flat names
below for convenience):

| Setting                        | Environment variable      | Default                                   | Notes                                     |
|---------------------------------|----------------------------|---------------------------------------------|----------------------------------------------|
| `OpenAI:ApiKey`                 | `OPENAI_API_KEY`           | *(required if OpenAI is used)*               | Never logged, never sent to the browser. Not required at all if `Ada:Voice:Provider=Local` and fallback is off |
| `OpenAI:RealtimeModel`          | `OPENAI_REALTIME_MODEL`    | `gpt-realtime`                               | See note below on model names               |
| `OpenAI:BaseUrl`                | —                           | `wss://api.openai.com/v1/realtime`           | Realtime WebSocket endpoint                 |
| `OpenAI:Voice`                  | —                           | `marin`                                      | One of OpenAI's realtime voices             |
| `OpenAI:SampleRateHz`           | —                           | `24000`                                      | Must be 16000, 24000, or 48000              |
| `Ada:Agent:IdentityPrompt`      | —                           | See `AdaAgentOptions.DefaultIdentityPrompt`  | Who Ada is (shared by both providers)       |
| `Ada:Agent:SalesPrompt`         | —                           | See `AdaAgentOptions.DefaultSalesPrompt`     | The sales conversation goal/flow (shared)   |
| `Ada:Agent:BehaviorRules`       | —                           | See `AdaAgentOptions.DefaultBehaviorRules`   | Tone/pacing rules (shared)                  |
| `Ada:Agent:ComplianceRules`     | —                           | See `AdaAgentOptions.DefaultComplianceRules` | Hard boundaries (shared)                    |
| `Ada:Agent:Greeting`            | —                           | `"Merhaba, ben Ada. ..."`                    | Reference greeting shown in the empty UI    |
| `Ada:Voice:Provider`            | —                           | `OpenAI`                                     | `OpenAI` or `Local`                         |
| `Ada:Voice:FallbackToOpenAI`    | —                           | `false`                                      | If `Local` fails to start, fall back to OpenAI (logged, never silent) |
| `Ada:LocalAI:Enabled`           | —                           | `false`                                      | Must be `true` to use the local provider    |
| `Ada:LocalAI:LlmBaseUrl`        | —                           | `http://localhost:11434`                     | Ollama's HTTP API                           |
| `Ada:LocalAI:LlmModel`          | —                           | `qwen3:8b`                                   | Any Ollama-pulled Qwen3 model               |
| `Ada:LocalAI:LocalServiceBaseUrl`| —                          | `http://localhost:8100`                      | The `local-ai-service` sidecar              |
| `Ada:LocalAI:VadModelPath`      | —                           | `../../local-ai-service/models/silero_vad.onnx` | Path to the Silero VAD ONNX file, relative to `src/Ada.Api` when run via `dotnet run --project src/Ada.Api` from the repo root |
| `Ada:LocalAI:VadSilenceDurationMs` | —                        | `700`                                        | Silence after speech before a turn is considered finished |
| `Ada:LocalAI:SttProvider` / `SttModel` | —                     | `FasterWhisper` / `small`                    | Informational — must match how `local-ai-service` was started (see below) |
| `Ada:LocalAI:TtsProvider` / `TtsVoice` | —                     | `Piper` / `tr_TR-dfki-medium`                | Informational — must match how `local-ai-service` was started |
| `Ada:LocalAI:VadProvider`       | —                           | `Silero`                                     | Informational                               |

Configuration is validated on startup (`ValidateOnStart`) — the app fails fast with a clear error
if required settings for whichever provider is actually in play (including the fallback target,
if enabled) are missing, rather than starting in a broken state. If `Ada:Voice:Provider=Local`
and fallback is off, **no OpenAI configuration is required at all**.

**On the model name:** OpenAI updates its realtime model lineup periodically. `gpt-realtime` is
the current general-availability alias at the time of writing; if OpenAI ships a newer model,
set `OPENAI_REALTIME_MODEL` rather than editing code.

## Endpoints

- `GET /health` — liveness check, returns `200 OK` with a small JSON body. Does not call OpenAI
  or the local stack.
- `GET /health/local-ai` — reports whether Ollama and `local-ai-service` (STT/TTS) are actually
  reachable and healthy right now, with a `503` if any part is down. Never crashes the app if the
  local stack isn't running — that's an expected, reportable state, not a bug.
- `GET /` — the browser test client (static HTML/CSS/JS, no build step, no framework).
- `WS /ws/voice` — the voice session WebSocket. Binary frames are raw PCM16 mono audio at
  24 kHz in both directions (regardless of which provider is active — `LocalVoiceAgent` resamples
  internally); JSON text frames carry Ada's internal lifecycle/transcript events. Rejects
  cross-origin upgrade attempts and caps individual messages at 1 MB.

---

## Local AI Setup

This lets Ada run the whole voice pipeline (speech-to-text, the conversational LLM, and
text-to-speech) **without any OpenAI dependency**, using Ollama + Qwen3 for the LLM,
faster-whisper for STT, and Piper for TTS, with voice-activity detection (Silero VAD) running
in-process in .NET. It's an *alternative* to the OpenAI provider, not a replacement — switch
back any time by setting `Ada:Voice:Provider=OpenAI` (the default).

### 1. Install Ollama

```powershell
winget install --id Ollama.Ollama -e
```

This installs Ollama as a background service exposing its API at `http://localhost:11434`. Verify:

```powershell
curl.exe http://localhost:11434/api/version
```

### 2. Pull the model

```powershell
ollama pull qwen3:8b
```

This downloads ~5 GB. Any other Qwen3 size works too (e.g. `qwen3:4b` for a lighter/faster
option on more constrained hardware) — just set `Ada:LocalAI:LlmModel` to match.

### 3. Set up the local-ai-service Python sidecar (STT)

From the repo root:

```powershell
cd local-ai-service
python -m venv .venv
.venv\Scripts\pip install -r requirements.txt
```

This installs FastAPI, uvicorn, and faster-whisper (which will download its model — `small` by
default — from Hugging Face the first time it's used).

### 4. Set up Piper (TTS)

Download the Windows build and a Turkish voice:

```powershell
# Piper binary (official rhasspy/piper GitHub release)
Invoke-WebRequest -Uri "https://github.com/rhasspy/piper/releases/download/2023.11.14-2/piper_windows_amd64.zip" -OutFile piper.zip
Expand-Archive piper.zip -DestinationPath local-ai-service\piper -Force

# Turkish voice model (MIT-licensed, from rhasspy/piper-voices on Hugging Face)
New-Item -ItemType Directory -Force local-ai-service\models | Out-Null
Invoke-WebRequest -Uri "https://huggingface.co/rhasspy/piper-voices/resolve/main/tr/tr_TR/dfki/medium/tr_TR-dfki-medium.onnx" -OutFile local-ai-service\models\tr_TR-dfki-medium.onnx
Invoke-WebRequest -Uri "https://huggingface.co/rhasspy/piper-voices/resolve/main/tr/tr_TR/dfki/medium/tr_TR-dfki-medium.onnx.json" -OutFile local-ai-service\models\tr_TR-dfki-medium.onnx.json
```

`tr_TR-dfki-medium` is currently the only Turkish voice published in `piper-voices`; it's a
medium-quality neural voice, not studio quality, but intelligible and fast (real-time factor
~0.09 on this project's dev CPU — i.e. it synthesizes about 11x faster than real time).

### 5. Set up Silero VAD (voice activity detection)

Download the ONNX model (MIT-licensed, from the official `snakers4/silero-vad` repo) into the
same `models` folder — this one runs **in-process in .NET** via ONNX Runtime, not through the
Python sidecar, to keep per-chunk VAD latency low:

```powershell
Invoke-WebRequest -Uri "https://github.com/snakers4/silero-vad/raw/master/src/silero_vad/data/silero_vad.onnx" -OutFile local-ai-service\models\silero_vad.onnx
```

> **Implementation note:** current Silero VAD ONNX builds require each 512-sample inference call
> to be prefixed with a 64-sample rolling context window carried over from the previous call —
> this isn't obvious from the model's input signature (which allows any length) and isn't
> mentioned in most third-party integration guides; skipping it silently produces near-zero,
> meaningless probabilities for real speech instead of an error. `Ada.Voice.Local.SileroVad`
> implements this correctly (cross-checked against the reference `silero-vad` Python package's
> `OnnxWrapper`) — worth knowing if you ever touch that file.

### 6. Start the local-ai-service sidecar

```powershell
cd local-ai-service
$env:ADA_STT_MODEL = "small"
.venv\Scripts\python -m uvicorn app:app --host 127.0.0.1 --port 8100
```

Leave this running in its own terminal. Verify:

```powershell
curl.exe http://127.0.0.1:8100/health
```

### 7. Run Ada with the local provider

In a separate terminal, from the repo root:

```powershell
$env:Ada__Voice__Provider = "Local"
$env:Ada__LocalAI__Enabled = "true"
dotnet run --project src/Ada.Api
```

Check `http://localhost:5036/health/local-ai` — all three of `llm`, `stt`, `tts` should report
`"status": "OK"`. Then open the browser UI exactly as with OpenAI; no frontend changes are needed.

### Testing with a real microphone

Open `http://localhost:5036` in Chrome or Edge, click **"Konuşmaya Başla"**, and allow
microphone access when prompted. The **"Pipeline Durumu"** panel lights up each stage
(Mikrofon → WebSocket → VAD → STT → LLM → TTS) live as a turn moves through it, and shows the
last turn's actual STT/LLM/TTS/Total latency in milliseconds — the same numbers that land in the
server's `[VOICE_TURN]` log line. This works identically for both providers; OpenAI just never
populates the latency numbers, since its Realtime API has no equivalent discrete per-stage
timing to report.

A natural first conversation to try (doesn't have to be read verbatim):
> *"Merhaba Ada." → "Tabii." → "Excel ve WhatsApp kullanıyoruz." → "Siparişleri ve müşterileri
> takip etmek zor oluyor."*

Click **"Durdur"** to end — the mic track stops, the WebSocket closes with code 1000, and the
local voice session and provider connection are torn down cleanly (see the `[VOICE_SESSION]`
summary line in the server log for that session's turn count and average/p95 latency).

### 8. Back to OpenAI

Just unset the two environment variables (or set `Ada__Voice__Provider=OpenAI`) and restart —
`local-ai-service`/Ollama can keep running in the background harmlessly, or be stopped.

### Optional: automatic fallback

```powershell
$env:Ada__Voice__FallbackToOpenAI = "true"
```

If the local provider fails to start (Ollama down, `local-ai-service` down, VAD model missing),
Ada falls back to OpenAI for that session instead of failing outright — and logs it loudly:

```
[WRN] Ada.Voice.VoiceProviderFallback: VoiceProviderFallback From=Local To=OpenAI SessionId=... Reason=...
```

This requires a valid `OPENAI_API_KEY` to actually be available at fallback time.

### Troubleshooting

| Symptom | Likely cause |
|---|---|
| `/health/local-ai` shows `"llm":{"ok":false}` | Ollama isn't running, or `Ada:LocalAI:LlmBaseUrl` is wrong. Check `ollama ps` / `curl http://localhost:11434/api/version`. |
| `/health/local-ai` shows `"stt":{"ok":false}` | `local-ai-service` isn't running, or the Whisper model failed to download (check its console output for a Hugging Face error). |
| `/health/local-ai` shows `"tts":{"ok":false}` | Piper binary or voice model path wrong — check `Ada:LocalAI:*` paths resolve from `local-ai-service`'s working directory. |
| Startup fails with `VadModelPath does not point to an existing file` | Fix `Ada:LocalAI:VadModelPath` — it's relative to `src/Ada.Api`'s working directory (i.e. relative to where `dotnet run --project src/Ada.Api` was launched from), not the repo root. |
| Ada never seems to hear you (no `UserSpeechStarted` in the browser) | VAD isn't detecting speech. Try speaking louder/closer to the mic, or lower `Ada:LocalAI:VadSilenceDurationMs`. If it *never* triggers even on loud clear speech, re-check the VAD implementation note above — this exact symptom is what the missing-context-window bug looked like. |
| Local model occasionally says something in English or a JSON fragment out loud | The structured-JSON contract is instruction-following, not guaranteed, for a smaller local model. `LocalLlmResponseParser` degrades gracefully rather than crashing, but occasional oddities are a known characteristic of `qwen3:8b`, not a bug — try a larger model if it happens often. |
| Responses take 10+ seconds | Expected on CPU-only hardware without a supported GPU backend for Ollama; see hardware notes below. |

### Minimum hardware

- 16 GB RAM
- 4 CPU cores
- ~15 GB free disk (Ollama + Qwen3:8b ~5.5 GB, PyTorch/faster-whisper deps + Whisper model
  ~2–3 GB, Piper + voice ~90 MB, misc.)
- No GPU required — Ollama will run Qwen3:8b on CPU, at the cost of latency (see below)

### Recommended hardware

- A GPU Ollama can actually accelerate on (recent NVIDIA/CUDA, or newer AMD/ROCm — see Ollama's
  supported-GPU list) with **8 GB+ VRAM** for comfortably fast responses
- 32 GB system RAM if also running other local AI workloads concurrently

### Measured on this project's actual dev machine

CPU: 6-core, GPU: AMD Radeon RX 580 (4 GB VRAM, not on Ollama's officially supported ROCm list).
Despite that, `ollama ps` reported `qwen3:8b` running `100% GPU` — Ollama evidently found a usable
acceleration path for it. Real, live measurements from an actual multi-turn Turkish conversation
(not synthetic benchmarks):

| Turn | STT | LLM | TTS | Total |
|---|---:|---:|---:|---:|
| Greeting (cold model load) | 0 ms | 13,620 ms | 3,256 ms | 16,876 ms |
| 2 | 1,944 ms | 7,280 ms | 3,794 ms | 13,018 ms |
| 3 | 1,968 ms | 4,647 ms | 1,282 ms | 7,897 ms |
| 4 | 2,012 ms | 4,072 ms | 1,086 ms | 7,170 ms |
| 5 | 1,978 ms | 3,777 ms | 1,005 ms | 6,760 ms |

Latency drops turn-over-turn as Ollama's prompt cache fills in and the model stays warm in
memory — steady-state is roughly **7–8 seconds per turn** on this hardware. That's usable for a
turn-based conversation but a noticeable pause compared to OpenAI Realtime's much lower
streaming latency. Piper's TTS itself is fast in isolation (real-time factor ~0.09); most of the
per-turn time is the LLM call.

*(This table is the original v0.2.1 baseline, kept for history. See [Local AI performance
(v0.2.2)](#local-ai-performance-v022) below for the optimized numbers — steady-state total
dropped to ~5.9s/turn.)*

### License notes — read before any commercial use

This is informational, not legal advice; get real legal review before shipping any of this in a
commercial SaaS or telephony product, as the brief for this local pipeline explicitly anticipates.

- **Ollama**: MIT license.
- **Qwen3** (`qwen3:8b`, `qwen3:1.7b`, and the rest of the family): Apache 2.0 — generally
  commercial-friendly. Always check the specific size/variant you use, as Alibaba has
  occasionally shipped model variants under different terms.
- **Phi-3.5** (evaluated as an alternative, not used as the default): MIT license (Microsoft).
  Ruled out on Turkish-quality grounds in this project (see model comparison below), not license.
- **faster-whisper**: MIT license. The underlying Whisper model weights (via `Systran/faster-whisper-*`
  on Hugging Face, a CTranslate2 port of OpenAI's Whisper) trace back to OpenAI's Whisper, released
  under MIT.
- **Piper (the software)**: the original `rhasspy/piper` was MIT-licensed but was **archived
  October 2025**; active development continued at `OHF-Voice/piper1-gpl` under **GPL-3.0-or-later**.
  This project's setup instructions above use the last MIT-licensed prebuilt Windows binary
  (`2023.11.14-2`). Running either version as a backend service you don't distribute is generally
  fine under GPL terms (the copyleft obligation is triggered by *distributing* the software, not
  by running it as a server) — but if you later upgrade to a GPL build, distribution of that
  binary alongside a closed product would need real review.
- **Piper voice models**: licensed **per voice**, not uniformly — check the `MODEL_CARD` for
  whichever voice you use. `piper-voices`' own top-level license is MIT; individual voices have
  been released under everything from CC0 to CC-BY to others.
- **Silero VAD**: MIT license, no usage restrictions.
- **.NET runtime, ASP.NET Core, ONNX Runtime**: MIT license.

None of the above is a license Ada currently depends on that is unclear or unsuitable for
evaluation/development use. The one item genuinely worth a lawyer's eyes before commercial
telephony use is the Piper software license transition (MIT → GPL-3.0) described above, and
confirming the specific Piper voice model's license if a different voice is swapped in later.

---

## Local AI performance (v0.2.2)

### What changed from v0.2.1

- **TTS**: `local-ai-service` now keeps a single `piper.exe` process alive for its whole
  lifetime (fed one JSON line per utterance via `--json-input`) instead of spawning a fresh
  process per request. Spawning fresh cost ~0.3–0.4s of voice-model reload on *every single
  turn* for no benefit — the voice never changes at runtime.
- **STT**: default model dropped from `small` to `base` (see benchmark below), with
  `Ada:LocalAI:SttComputeType` / `SttBeamSize` / `SttVadFilter` now exposed as configuration
  (informational — set the matching `ADA_STT_*` env var when starting `local-ai-service`).
- **Logging**: every local turn now logs a structured `[VOICE_TURN]` block (turn number,
  stt_ms/llm_ms/tts_ms/total_ms, model — no conversation content), and `[VOICE_SESSION]` on
  session end (turn count, average and p95 total latency).
- **Browser UI**: a new "Pipeline Durumu" panel shows live Mikrofon/WebSocket/VAD/STT/LLM/TTS
  stage indicators and the last turn's latency breakdown (works for either provider; OpenAI just
  never populates the latency numbers since it has no discrete per-stage timing to report).

### STT parameter benchmark

Measured on this project's dev machine, transcribing the same ~4.75s Turkish utterance
("müşterileri ve servis kayıtlarını Excel'de takip ediyoruz"):

| Config | Model load | Inference |
|---|---:|---:|
| small, beam=1 | 1,860 ms | 1,843 ms |
| small, beam=5 | 1,344 ms | 2,047 ms |
| **base, beam=1** | 15,875 ms (first load only — one-time cost) | **609 ms** |
| small, beam=1, vad_filter=true | 1,329 ms | 2,343 ms |

`base` is ~3x faster at inference than `small` for comparable Turkish accuracy on this test
utterance (both produced essentially the same transcript, with the same expected minor Whisper
quirks on borrowed words like "Excel"). Model load only happens once at `local-ai-service`
startup, not per turn, so `base`'s longer one-time load is irrelevant to per-turn latency — this
is why the default changed. Enabling faster-whisper's own `vad_filter` made things slower, not
faster, since Ada's own Silero VAD already gates what audio gets sent — redundant work.

### Local LLM model comparison

Benchmarked with two methods: (1) a 3-turn scripted comparison across all four models using a
condensed system prompt (isolates raw speed + basic JSON-format compliance), and (2) a full
5-turn live conversation through the real production pipeline (real prompt, real Sales Brain,
real TTS/STT) for the most promising fast candidate, to check whether a weaker benchmark result
was an artifact of the condensed prompt or a real quality gap.

| Model | Size | License | Steady-state total/turn | JSON-format reliability (this test) | Turkish quality |
|---|---:|---|---:|---|---|
| **qwen3:8b (kept as default)** | 5.2 GB | Apache 2.0 | ~5,900 ms | Good, not perfect — occasionally still copies an example sentence verbatim despite explicit anti-copying instructions (stochastic, not deterministic) | Fluent, natural, contextually accurate |
| qwen3:1.7b | 1.4 GB | Apache 2.0 | ~3,700 ms (~2x faster) | Noticeably worse — in a live 5-turn test, repeated the *identical* reply verbatim for two different user inputs, and once echoed unrelated objection-handling script text when no objection was raised | Understandable but terser |
| qwen3:4b | 2.5 GB | Apache 2.0 | 56,000–115,000 ms (worse than the 8b baseline) | Failed on every turn — visible English chain-of-thought reasoning leaked into the reply even with `"think": false` set | N/A — never produced valid output |
| phi3.5:3.8b | 2.2 GB | MIT | ~10,700 ms | Partial — produced valid JSON on 2/3 turns | Weak — grammatically broken Turkish sentences, unlike either Qwen3 size |

**Decision: kept `qwen3:8b` as the default.** `qwen3:1.7b` is genuinely ~2x faster and is a
reasonable choice if you value latency over reliability, but in real (not synthetic) testing it
produced two clearly wrong responses in a five-turn conversation — for a sales conversation,
where trust and coherence matter, that's a worse tradeoff than the extra ~2 seconds per turn.
`qwen3:4b` performed *worse* than the model it was meant to replace — its chain-of-thought
wasn't being suppressed the way `qwen3:8b`'s was, making it both slower and unreliable; ruled
out. `phi3.5:3.8b`'s Turkish fluency was clearly inferior to either Qwen3 size, consistent with
it being a primarily English-trained model; ruled out on quality grounds regardless of speed.
Staying within the Qwen3 family for the fast alternative was deliberate: it isolates the effect
of parameter count from also introducing an unproven tokenizer/instruction-tuning difference.

To try the faster, less reliable option yourself: `$env:Ada__LocalAI__LlmModel = "qwen3:1.7b"`.

### Baseline vs. after optimization

Both measured as real steady-state averages (turns 2 onward, excluding the one-time cold-start
turn) from a live 5-turn Turkish sales conversation through the actual `/ws/voice` pipeline —
not synthetic/isolated benchmarks. Same hardware, same `qwen3:8b` model in both rows; only the
STT model and TTS process lifecycle changed.

| Stage | v0.2.1 baseline | v0.2.2 (optimized) | Improvement |
|---|---:|---:|---:|
| STT | ~2,000 ms (small) | ~824 ms (base) | **−58.8%** |
| LLM | ~4,200 ms | ~4,324 ms | ~unchanged (not this phase's target; model itself untouched) |
| TTS | ~1,100 ms (fresh Piper process per call) | ~739 ms (persistent Piper process) | **−32.8%** |
| **Total** | **~7,270 ms** | **~5,886 ms** | **−19.0%** |

The original ~2,000–3,500 ms total-latency target from this phase's brief was not reached —
LLM inference is the dominant cost (~74% of the per-turn total) and this phase deliberately did
not replace it (the smaller/faster alternatives were measurably less reliable, see above). STT
and TTS, which *were* optimized, improved by 33–59% each. Reaching the original target would
need either a genuinely fast *and* reliable small model (not found among the four tested here)
or a capable GPU Ollama can reliably accelerate — this RX 580 already surprised us by getting
`qwen3:8b` running at "100% GPU" per `ollama ps` despite not being on Ollama's official support
list, but a supported card would likely do meaningfully better.

---

## Known limitations (by design, for v0.2.2)

- No telephony/SIP/Asterisk, no CRM, no calendar, no lead scoring exposed to the prospect, no
  authentication, no payment, no outbound campaign engine — see `ada.md`/`ada2.md`/`ada3.md` for
  the full deferred lists at each stage.
- No automatic reconnect if the OpenAI connection drops mid-conversation; the session simply
  ends and the browser UI returns to "Bağlı değil". Reconnect/resilience beyond the
  Local→OpenAI fallback is still a future concern.
- The local pipeline is turn-based (STT → LLM → TTS → playback), not streaming — see `ada3.md`
  section 13. This is by design for the first local implementation; the abstractions don't block
  adding streaming later.
- Both providers' structured sales-reporting (OpenAI's tool call, Local's JSON envelope) is
  driven by the LLM choosing to report something — in practice, both reliably *use* context in
  their spoken replies, but don't always *also* report every fact through the structured
  side-channel on the same turn. The Sales Brain mechanism itself is fully tested and correct
  when invoked; getting either model to invoke it more consistently is a prompt-tuning
  opportunity, not a structural defect.
- Local voice occasionally copies a sentence from its own prompt instructions near-verbatim
  instead of generating a fresh one, despite an explicit instruction not to (observed with both
  `qwen3:8b` and `qwen3:1.7b`; stochastic, not deterministic — doesn't happen every turn, or even
  every conversation). Also produces smaller artifacts sometimes (quotation marks around its
  whole reply). `qwen3:8b`/local models generally are meaningfully less reliable at strict
  instruction-following than OpenAI's realtime model. Parsing always degrades gracefully; a
  malformed reply never crashes a session, at worst it falls back to speaking raw text.
- Audio is not persisted or logged anywhere, per the project's privacy requirements. Local STT
  audio is only ever held in memory for the duration of one utterance.
- Runs over plain HTTP on `localhost` rather than HTTPS. Browsers treat `localhost` as a secure
  context, so `getUserMedia()` works without a trusted dev certificate — intentional, to keep
  local setup friction-free. Do not deploy this outside of local development as-is.
- `local-ai-service` has no authentication — by convention it's expected to only ever be reached
  from `localhost`; don't expose port 8100 beyond the local machine.

## Next step

The remaining gap to the original latency target is LLM inference time, not STT/TTS (now
optimized) — and this phase's testing showed the faster local model candidates trade away
reliability that matters for a sales conversation. Two directions worth trying before touching
telephony: (1) reduce the verbatim-copying failure mode directly (few-shot examples of correctly
*paraphrased* responses in the prompt, rather than just an instruction not to copy), which could
make `qwen3:1.7b` viable as the default; (2) if a supported GPU becomes available, re-run this
same benchmark — this RX 580 getting `qwen3:8b` to "100% GPU" despite being unsupported suggests
real headroom exists on properly-supported hardware. Telephony (SIP/Asterisk) remains explicitly
out of scope, per every phase's instruction so far.
