// Ada v0.1 browser test client. Plain JS, no build step: capture the microphone as PCM16
// mono @ 24kHz, stream it to /ws/voice as binary WebSocket frames, and render the JSON
// lifecycle/transcript events Ada.Api forwards from the internal VoiceSessionEvent model.
// Assistant audio comes back as binary frames (also PCM16 @ 24kHz) and is played immediately.

const SAMPLE_RATE = 24000;

const startButton = document.getElementById("startButton");
const stopButton = document.getElementById("stopButton");
const statusEl = document.getElementById("connectionStatus");
const statusLabel = statusEl.querySelector(".status__label");
const micStatusEl = document.getElementById("micStatus");
const transcriptEl = document.getElementById("transcript");
const errorPanel = document.getElementById("errorPanel");
const errorList = document.getElementById("errorList");
const latencyDisplay = document.getElementById("latencyDisplay");

const stageElements = {
  mic: document.getElementById("stageMic"),
  ws: document.getElementById("stageWs"),
  vad: document.getElementById("stageVad"),
  stt: document.getElementById("stageStt"),
  llm: document.getElementById("stageLlm"),
  tts: document.getElementById("stageTts"),
};

/** @type {WebSocket | null} */
let socket = null;
/** @type {AudioContext | null} */
let audioContext = null;
/** @type {MediaStream | null} */
let micStream = null;
/** @type {AudioWorkletNode | null} */
let captureNode = null;
/** @type {MediaStreamAudioSourceNode | null} */
let sourceNode = null;

let nextPlaybackTime = 0;
let currentAdaBubble = null;

startButton.addEventListener("click", () => {
  startSession().catch((err) => {
    console.error(err);
    showError(`Başlatılamadı: ${err.message ?? err}`);
    resetToDisconnected();
  });
});

stopButton.addEventListener("click", () => {
  stopSession("Kullanıcı durdurdu");
});

async function startSession() {
  setStatus("connecting", "Bağlanıyor…");
  startButton.disabled = true;
  clearErrors();

  micStream = await navigator.mediaDevices.getUserMedia({
    audio: {
      channelCount: 1,
      echoCancellation: true,
      noiseSuppression: true,
      autoGainControl: true,
    },
  });
  micStatusEl.textContent = "Mikrofon aktif";
  setStage("mic", true);

  audioContext = new (window.AudioContext || window.webkitAudioContext)({ sampleRate: SAMPLE_RATE });
  await audioContext.audioWorklet.addModule("/pcm-worklet.js");

  const wsProtocol = window.location.protocol === "https:" ? "wss:" : "ws:";
  socket = new WebSocket(`${wsProtocol}//${window.location.host}/ws/voice`);
  socket.binaryType = "arraybuffer";

  socket.addEventListener("open", () => {
    setStatus("connected", "Bağlandı");
    stopButton.disabled = false;
    setStage("ws", true);
    beginCapture();
  });

  socket.addEventListener("message", handleServerMessage);

  socket.addEventListener("close", (event) => {
    if (event.code !== 1000) {
      showError(`Bağlantı kapandı (kod ${event.code}).`);
    }
    stopSession("WebSocket kapandı");
  });

  socket.addEventListener("error", () => {
    showError("WebSocket bağlantı hatası oluştu.");
  });
}

function beginCapture() {
  if (!audioContext || !micStream) {
    return;
  }

  sourceNode = audioContext.createMediaStreamSource(micStream);
  captureNode = new AudioWorkletNode(audioContext, "pcm-capture-processor");

  captureNode.port.onmessage = (event) => {
    /** @type {Int16Array} */
    const pcm16 = event.data;
    if (socket && socket.readyState === WebSocket.OPEN) {
      socket.send(pcm16.buffer);
    }
  };

  // Route through a silent gain node so the worklet stays in the active render graph
  // without feeding the raw microphone signal back out to the speakers.
  const silentGain = audioContext.createGain();
  silentGain.gain.value = 0;

  sourceNode.connect(captureNode);
  captureNode.connect(silentGain);
  silentGain.connect(audioContext.destination);
}

function handleServerMessage(event) {
  if (event.data instanceof ArrayBuffer) {
    playAssistantAudio(event.data);
    return;
  }

  let payload;
  try {
    payload = JSON.parse(event.data);
  } catch {
    console.warn("Could not parse server message", event.data);
    return;
  }

  switch (payload.type) {
    case "VoiceSessionStarted":
      setStatus("listening", "Dinleniyor");
      break;

    case "VoiceSessionEnded":
      setStatus("disconnected", "Bağlı değil");
      break;

    case "UserSpeechStarted":
      micStatusEl.textContent = "Konuşuyorsunuz…";
      setStatus("listening", "Dinleniyor");
      setStage("vad", true);
      break;

    case "UserSpeechEnded":
      micStatusEl.textContent = "Mikrofon aktif";
      setStage("vad", false);
      setStage("stt", true);
      break;

    case "UserTranscriptReceived":
      addBubble("user", payload.transcript);
      setStage("stt", false);
      setStage("llm", true);
      break;

    case "AssistantResponseStarted":
      setStatus("speaking", "Ada konuşuyor");
      setStage("llm", false);
      setStage("tts", true);
      currentAdaBubble = addBubble("ada", "");
      break;

    case "AssistantTranscriptDelta":
      if (!currentAdaBubble) {
        currentAdaBubble = addBubble("ada", "");
      }
      currentAdaBubble.textContent += payload.delta;
      scrollTranscriptToBottom();
      break;

    case "AssistantResponseCompleted":
      if (payload.transcript && currentAdaBubble) {
        currentAdaBubble.textContent = payload.transcript;
      }
      currentAdaBubble = null;
      setStatus("listening", "Dinleniyor");
      setStage("tts", false);
      break;

    case "VoiceTurnLatencyReported":
      showLatency(payload);
      break;

    case "VoiceErrorOccurred":
      showError(payload.message);
      setStage("vad", false);
      setStage("stt", false);
      setStage("llm", false);
      setStage("tts", false);
      if (payload.isFatal) {
        stopSession("Kritik hata");
      }
      break;

    default:
      console.debug("Unhandled event", payload);
  }
}

function playAssistantAudio(arrayBuffer) {
  if (!audioContext) {
    return;
  }

  const int16 = new Int16Array(arrayBuffer);
  const float32 = new Float32Array(int16.length);
  for (let i = 0; i < int16.length; i++) {
    float32[i] = int16[i] / (int16[i] < 0 ? 0x8000 : 0x7fff);
  }

  const buffer = audioContext.createBuffer(1, float32.length, SAMPLE_RATE);
  buffer.copyToChannel(float32, 0);

  const source = audioContext.createBufferSource();
  source.buffer = buffer;
  source.connect(audioContext.destination);

  const now = audioContext.currentTime;
  const startAt = Math.max(now, nextPlaybackTime);
  source.start(startAt);
  nextPlaybackTime = startAt + buffer.duration;
}

function stopSession(reason) {
  if (socket) {
    try {
      if (socket.readyState === WebSocket.OPEN || socket.readyState === WebSocket.CONNECTING) {
        socket.close(1000, reason);
      }
    } catch {
      // ignore
    }
    socket = null;
  }

  if (captureNode) {
    captureNode.port.onmessage = null;
    captureNode.disconnect();
    captureNode = null;
  }

  if (sourceNode) {
    sourceNode.disconnect();
    sourceNode = null;
  }

  if (micStream) {
    micStream.getTracks().forEach((track) => track.stop());
    micStream = null;
  }

  if (audioContext) {
    audioContext.close().catch(() => {});
    audioContext = null;
  }

  nextPlaybackTime = 0;
  currentAdaBubble = null;
  resetToDisconnected();
}

function resetToDisconnected() {
  setStatus("disconnected", "Bağlı değil");
  startButton.disabled = false;
  stopButton.disabled = true;
  micStatusEl.textContent = "";
  for (const key of Object.keys(stageElements)) {
    setStage(key, false);
  }
}

function setStatus(state, label) {
  statusEl.dataset.state = state;
  statusLabel.textContent = label;
}

function setStage(key, active) {
  const el = stageElements[key];
  if (el) {
    el.dataset.active = active ? "true" : "false";
  }
}

function showLatency(payload) {
  const pad = (label, ms) => `${label.padEnd(6)}${String(ms).padStart(6)} ms`;
  latencyDisplay.hidden = false;
  latencyDisplay.textContent =
    `Son tur (#${payload.turnNumber}):\n` +
    `${pad("STT", payload.sttMs)}\n` +
    `${pad("LLM", payload.llmMs)}\n` +
    `${pad("TTS", payload.ttsMs)}\n` +
    `${pad("Toplam", payload.totalMs)}`;
}

function addBubble(role, text) {
  const hint = transcriptEl.querySelector(".transcript__hint");
  if (hint) {
    hint.remove();
  }

  const bubble = document.createElement("div");
  bubble.className = `bubble bubble--${role}`;

  const label = document.createElement("span");
  label.className = "bubble__label";
  label.textContent = role === "user" ? "Siz" : "Ada";
  bubble.appendChild(label);

  const content = document.createElement("span");
  content.textContent = text;
  bubble.appendChild(content);

  transcriptEl.appendChild(bubble);
  scrollTranscriptToBottom();
  return content;
}

function scrollTranscriptToBottom() {
  transcriptEl.scrollTop = transcriptEl.scrollHeight;
}

function showError(message) {
  errorPanel.hidden = false;
  const item = document.createElement("p");
  item.textContent = message;
  errorList.appendChild(item);
  setStatus("error", "Hata");
}

function clearErrors() {
  errorPanel.hidden = true;
  errorList.innerHTML = "";
}
