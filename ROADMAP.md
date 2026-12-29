# Ada — Product Roadmap (MBFTech)

> **Status:** Draft v1 · **Date:** 2026-12-29 · **Owner:** MBFTech
> **Decision baseline:** commercialize Ada as a real product; **inbound + outbound**, with
> **time-to-market** as the overriding priority for the first release.

This document turns the v0.2.2 technical preview into a plan for a sellable product. It records
the strategic decisions already made, an honest inventory of the gap, and a phased path with exit
criteria. It extends the `ada.md` / `ada2.md` / `ada3.md` phase-brief lineage referenced in the
[README](./README.md); think of it as the `ada4.md`+ productization brief.

---

## 1. Goal

Make Ada a product MBFTech can **sell and operate** for business customers: an AI voice sales
assistant that handles real phone calls in Turkish, qualifies leads, and feeds results into the
customer's workflow — not a browser-only demo.

Two call directions are in scope long-term:
- **Inbound** — a prospect/customer calls a number, Ada answers, qualifies, books.
- **Outbound** — Ada calls prospects from a campaign list.

Because **time-to-market is the priority**, these are explicitly *sequenced*, not built together
(see Decision 3.2).

---

## 2. Where Ada is today (v0.2.2)

A genuinely solid technical foundation — roughly the first ~20% of a product, and the *right* 20%:

- **Clean provider-agnostic core.** `IVoiceAgent` / `IConversationSession` abstractions let the
  voice backend swap without touching the rest of the system. (This is what made the telephony
  work in Phase 1 cheap — see §6.)
- **Two working voice backends:** OpenAI Realtime, and a fully local pipeline (Ollama/Qwen3 +
  faster-whisper + Piper + in-process Silero VAD).
- **A provider-independent "Sales Brain"**: a sales state machine, lead context, and lead scoring,
  driven identically by both backends.
- **High code quality & test culture:** ~3.6k LOC source, ~1.6k LOC tests, modern idiomatic C#,
  structured latency logging, honest documentation.

What it is **not** yet: no telephony until Phase 1, no multi-tenancy, no CRM/calendar, no auth,
no billing, no KVKK/İYS compliance machinery, no outbound engine. It runs on `localhost` HTTP
only.

---

## 3. Strategic decisions

### 3.1 Provider: ship on **OpenAI Realtime** first
Live phone conversations are latency-critical. The local pipeline's ~6–8s/turn is not viable for
a real-time call; OpenAI Realtime's streaming latency is. The local backend is **not dropped** —
it becomes a later premium/privacy differentiator (Decision 3.3). Launch is **not** blocked on
local-pipeline latency.

### 3.2 Direction: **inbound beachhead, outbound as the second wave**
Even though both are wanted, chasing both at once would delay launch by months, because:
- **Outbound carries the heavy legal load.** In Turkey, outbound commercial calling is subject to
  **İYS (İleti Yönetim Sistemi)** and KVKK — consent management, call lists, do-not-call sync.
  You cannot legally go live outbound until that machinery exists.
- **Inbound carries almost none of it.** The customer calls *you*; consent is implicit, İYS is not
  engaged, there is no call-list management.
- **Inbound proves Ada's value with nearly today's code** (qualification + lead scoring +
  appointment intent are already modeled).

→ Build **inbound as the first sellable product**; build the İYS/consent machine in parallel; open
outbound as a second release. The architecture already supports both — this is sequencing, not
rework.

### 3.3 Data residency: **local pipeline = "your data stays in Turkey" premium tier**
"Veriniz Türkiye'de kalır" is a real B2B sales argument under KVKK. The local backend is the
natural premium/privacy SKU — deferred until after the OpenAI-based launch, and gated on a capable
GPU + a move to streaming (see Phase 6), but kept on the roadmap, not buried.

---

## 4. The gap to a sellable product (honest inventory)

| Area | Today | Needed for a product |
|---|---|---|
| Telephony | none (browser mic only) | real inbound + (later) outbound calls |
| Tenancy | single config via env vars | per-customer isolation: script, company info, leads |
| Business layer | lead data in memory only | CRM + calendar + customer dashboard |
| Compliance | none | KVKK, İYS (outbound), call recording + consent |
| Auth / billing | none | customer accounts, metering/billing |
| Reliability | no reconnect, no call resilience | dropped-call handling, retries, observability |
| Deployment | localhost HTTP | hosted, HTTPS/WSS, secrets management |

None of this is blocked by the foundation; it is the remaining — mostly unglamorous — 80%.

---

## 5. Phased roadmap

Each phase lists its **goal**, **scope**, and **exit criteria** (how we know it's done).

### Phase 1 — Inbound MVP: telephony bridge · *in progress (see §6)*
- **Goal:** a real phone call reaches Ada end-to-end via OpenAI Realtime.
- **Scope:** Twilio Media Streams ↔ Ada voice-pipeline bridge; `POST /twilio/incoming` TwiML;
  `/twilio/media` stream WebSocket; μ-law⇄PCM resampling; barge-in.
- **Exit:** dial a Twilio number, Ada greets and holds a Turkish qualification conversation,
  lead score updates, call tears down cleanly. Deployed behind HTTPS/WSS with a real number.

### Phase 2 — Multi-tenancy
- **Goal:** serve more than one MBFTech customer from one deployment.
- **Scope:** tenant model; per-tenant agent config (identity/sales prompt/company facts/greeting);
  per-tenant isolation of sessions, leads, and recordings; number→tenant routing.
- **Exit:** two distinct customers run with different scripts and fully isolated data on the same
  instance.

### Phase 3 — Business layer (CRM · calendar · dashboard)
- **Goal:** call outcomes become usable business data.
- **Scope:** persist leads/outcomes; CRM export/integration; calendar booking wired to the
  already-modeled appointment intent; a customer-facing dashboard built on Sales-Brain data
  (leads, scores, transcripts, recordings).
- **Exit:** a customer logs in, sees their calls/leads/scores, and a booked appointment lands on a
  real calendar.

### Phase 4 — Compliance (KVKK · İYS · recording/consent)
- **Goal:** legally operable, including the groundwork outbound will require.
- **Scope:** KVKK data-handling (retention, residency, deletion); call-recording consent flow;
  İYS integration + consent/opt-out and do-not-call management (Ada already models a `DoNotCall`
  signal — wire it to a real suppression list); audit logging.
- **Exit:** legal sign-off for inbound; İYS/consent machinery ready so outbound can open in Phase 5.

### Phase 5 — Outbound campaign engine
- **Goal:** Ada initiates calls from a campaign list.
- **Scope:** outbound dialing via Twilio; campaign/list management; scheduling + pacing; retry
  rules; do-not-call enforcement (from Phase 4); outcome reporting.
- **Exit:** a compliant outbound campaign runs end-to-end against a consented list with full
  reporting.

### Phase 6 — Local pipeline as a premium privacy tier
- **Goal:** realize the "data stays in Turkey" SKU at viable latency.
- **Scope:** move the local pipeline from turn-based to streaming (STT/LLM/TTS); run on supported
  GPU hardware; re-benchmark; expose as a per-tenant backend choice (abstraction already supports
  it).
- **Exit:** local backend sustains acceptable live-call latency and is selectable per tenant.

---

## 6. Progress so far (this increment)

Phase 1's riskiest piece is already built and verified at the unit level, on branch
`feat/twilio-inbound-telephony`:

- `src/Ada.Api/Telephony/TelephonyAudio.cs` — G.711 μ-law ⇄ PCM16 and 8kHz⇄24kHz resampling;
  the only component aware of the telephony wire format.
- `src/Ada.Api/Telephony/TwilioMediaStreamHandler.cs` — bridges one Twilio Media Streams
  WebSocket to an `IConversationSession` (connected/start/media/stop), with barge-in via Twilio
  `clear`.
- `src/Ada.Api/Telephony/TwilioEndpoints.cs` — `POST /twilio/incoming` returns
  `<Connect><Stream>` TwiML; `/twilio/media` is the stream WebSocket.
- `tests/Ada.Tests/Telephony/TelephonyAudioTests.cs` — μ-law round-trip (signal-correlation),
  resample-ratio, and silence-mapping tests.

The existing voice pipeline, Sales Brain, and browser client were **not changed** — the provider
abstraction absorbed telephony as just another transport. Build clean; **153/153 tests pass**.

**Still required for a live end-to-end call** (external, not in the repo): a Twilio account +
number, an `OPENAI_API_KEY` with Realtime access, and a public tunnel (e.g. ngrok) or a hosted
deployment so Twilio can reach the webhook and stream.

---

## 7. Risks & open questions

- **Latency on real PSTN audio.** Unit tests prove the math; real jitter/packet-loss behavior and
  perceived conversational latency need a live call to validate. *(De-risk first in Phase 1.)*
- **İYS integration effort is unknown** and gates outbound entirely — scope it early in parallel.
- **Call-recording consent** rules may constrain product flows (both directions); confirm with
  legal before Phase 3's recording work.
- **Per-minute cost** of OpenAI Realtime at scale — model the unit economics against target
  pricing before committing to OpenAI-only long-term (feeds the Phase 6 local-tier business case).
- **Naive resampler quality** on real speech — acceptable for a prototype; revisit if call audio
  quality suffers.

---

## 8. Immediate next steps

1. Validate Phase 1 **live**: Twilio number + OpenAI key + tunnel → one real inbound Turkish call.
2. Add an **integration test** for the bridge (fake Twilio WS client → real endpoint) so it is
   covered without external services.
3. Stand up a **hosted deployment** (HTTPS/WSS, secrets) so a stable number can be pointed at it.
4. Start **Phase 4 İYS scoping in parallel** — it is the long pole for outbound.

---

*This roadmap is a living document; revise it as phases complete and assumptions are tested.*
