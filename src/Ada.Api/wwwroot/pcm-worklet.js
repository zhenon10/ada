// AudioWorkletProcessor that buffers captured microphone audio and emits fixed-size PCM16
// mono chunks to the main thread. Runs on the audio rendering thread, so it must stay
// allocation-light and dependency-free.
class PcmCaptureProcessor extends AudioWorkletProcessor {
  constructor() {
    super();
    this._pending = [];
    this._pendingLength = 0;
    // 100ms of audio at the context's sample rate (24000 Hz => 2400 samples).
    this._chunkSamples = Math.round(sampleRate * 0.1);
  }

  process(inputs) {
    const input = inputs[0];
    const channel = input && input[0];

    if (channel && channel.length > 0) {
      this._pending.push(channel.slice());
      this._pendingLength += channel.length;

      while (this._pendingLength >= this._chunkSamples) {
        const merged = this._mergePending();
        const chunk = merged.subarray(0, this._chunkSamples);
        const remainder = merged.subarray(this._chunkSamples);

        this._pending = remainder.length > 0 ? [remainder] : [];
        this._pendingLength = remainder.length;

        const pcm16 = floatTo16BitPcm(chunk);
        this.port.postMessage(pcm16, [pcm16.buffer]);
      }
    }

    return true;
  }

  _mergePending() {
    const merged = new Float32Array(this._pendingLength);
    let offset = 0;
    for (const part of this._pending) {
      merged.set(part, offset);
      offset += part.length;
    }
    return merged;
  }
}

function floatTo16BitPcm(float32Array) {
  const buffer = new ArrayBuffer(float32Array.length * 2);
  const view = new DataView(buffer);
  for (let i = 0; i < float32Array.length; i++) {
    const sample = Math.max(-1, Math.min(1, float32Array[i]));
    view.setInt16(i * 2, sample < 0 ? sample * 0x8000 : sample * 0x7fff, true);
  }
  return new Int16Array(buffer);
}

registerProcessor("pcm-capture-processor", PcmCaptureProcessor);
