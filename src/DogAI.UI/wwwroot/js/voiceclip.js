// A cloned voice's clip from a file (M30 step 4). The file is opened only here, in the page: decoded by the browser
// control's own audio decoder, mixed to one channel at the rate C# asks for (24 kHz), and handed to C# as 16-bit
// samples, at most the first maxSeconds. Two calls, as the video frame's: pickClip decodes and holds the sound here, in
// memory, and answers its length; takeClip hands the samples over and lets them go. Nothing is kept or written.
let held = null;

function drop() {
  held = null;
}

// Resolves with the file's length in seconds, -1 for a file that is not sound the page can read, -2 for a file larger
// than maxBytes (not read), and null when nothing was chosen.
export function pickClip(input, maxBytes, rate, maxSeconds) {
  drop();
  return new Promise(resolve => {
    if (!input) { resolve(null); return; }
    const done = async () => {
      input.removeEventListener('change', done);
      input.removeEventListener('cancel', cancelled);
      const file = input.files && input.files[0];
      input.value = '';
      if (!file) { resolve(null); return; }
      if (file.size > maxBytes) { resolve(-2); return; }
      try {
        const data = await file.arrayBuffer();
        const context = new OfflineAudioContext(1, 1, rate);
        const sound = await context.decodeAudioData(data);
        const length = Math.min(sound.length, Math.round(maxSeconds * rate));
        const mono = new Float32Array(length);
        for (let ch = 0; ch < sound.numberOfChannels; ch++) {
          const samples = sound.getChannelData(ch);
          for (let i = 0; i < length; i++) mono[i] += samples[i] / sound.numberOfChannels;
        }
        const pcm = new Uint8Array(length * 2);
        const view = new DataView(pcm.buffer);
        for (let i = 0; i < length; i++) view.setInt16(i * 2, Math.round(Math.max(-1, Math.min(1, mono[i])) * 32767), true);
        held = pcm;
        resolve(sound.duration);
      } catch {
        drop();
        resolve(-1);
      }
    };
    const cancelled = () => {
      input.removeEventListener('change', done);
      input.removeEventListener('cancel', cancelled);
      resolve(null);
    };
    input.addEventListener('change', done);
    input.addEventListener('cancel', cancelled);
    input.click();
  });
}

export function takeClip() {
  const pcm = held;
  drop();
  return pcm;
}

export function dropClip() {
  drop();
}
