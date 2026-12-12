// Video clips in the page (M20 step 4). A clip is held in C# memory as WebM bytes; to play it the page makes a blob:
// address from those bytes and lets it go again as soon as another clip is shown or the page closes (the page's
// content rules refuse data: addresses for video). Nothing is written to a file.

// Every address made, by its element. A Map (not a WeakMap) so that releaseGone can find addresses whose element left
// the page before it was told to let go (a dialog closed by leaving the page).
const addresses = new Map();

function forget(el) {
  const url = addresses.get(el);
  if (!url) return;
  addresses.delete(el);
  try {
    el.pause();
    el.removeAttribute('src');
    el.load();
  } catch { }
  URL.revokeObjectURL(url);
}

// Shows a clip in a <video> element and starts it (muted: a clip has no sound, and only a muted video may start by itself).
export function play(el, bytes) {
  if (!el) return;
  forget(el);
  const url = URL.createObjectURL(new Blob([bytes], { type: 'video/webm' }));
  addresses.set(el, url);
  el.muted = true;
  el.src = url;
  el.play().catch(() => { });
}

export function pause(el) {
  if (el && !el.paused) el.pause();
}

// Starts a paused clip again (after a clip that was to take its place was cancelled or refused).
export function resume(el) {
  if (el && el.paused && addresses.has(el)) el.play().catch(() => { });
}

// Lets the clip shown in the element go.
export function release(el) {
  if (el) forget(el);
}

// Lets go of every clip whose element is no longer on the page. Called as a component goes; the page may take the
// element away a moment after, so it looks again a second later.
export function releaseGone() {
  const sweep = () => { for (const el of [...addresses.keys()]) if (!el.isConnected) forget(el); };
  sweep();
  setTimeout(sweep, 1000);
}

// One frame of a clip, decoded from its own bytes (every frame of the engine's files is a whole picture, a VP8 key
// frame; C# cuts it out of the file) and drawn at the size asked for. No <video> element: a hidden page never loads one
// until it is shown again, so with DOG.ai in the tray a video in pieces stood still between two of them and a queue at
// its first keep (M41). The colours are the player's own: the files do not say theirs, and the browser then reads a
// clip under 720 pixels high as standard definition and any other as high definition, so the frame is told the same
// (compared pixel for pixel with the player's last frame in M41).
async function drawn(vp8, width, height, outWidth, outHeight, type, quality) {
  const sd = { primaries: 'smpte170m', transfer: 'smpte170m', matrix: 'smpte170m', fullRange: false };
  const hd = { primaries: 'bt709', transfer: 'bt709', matrix: 'bt709', fullRange: false };
  let frame = null;
  let failed = null;
  const decoder = new VideoDecoder({
    output: f => { if (frame) f.close(); else frame = f; },
    error: e => { failed = e; },
  });
  try {
    decoder.configure({ codec: 'vp8', codedWidth: width, codedHeight: height, colorSpace: height < 720 ? sd : hd });
    decoder.decode(new EncodedVideoChunk({ type: 'key', timestamp: 0, data: vp8 }));
    await decoder.flush();
    if (failed || !frame) throw failed ?? new Error('The frame couldn’t be read.');
    const canvas = document.createElement('canvas');
    canvas.width = outWidth;
    canvas.height = outHeight;
    // Drawn by the processor, so the same frame is the same picture whether the window shows or not: the next piece
    // is made from it, and the same seed must give the same video again.
    const g = canvas.getContext('2d', { alpha: false, willReadFrequently: true });
    g.imageSmoothingQuality = 'high';
    g.drawImage(frame, 0, 0, outWidth, outHeight);
    const blob = await new Promise((resolve, reject) =>
      canvas.toBlob(b => (b ? resolve(b) : reject(new Error('The picture couldn’t be made.'))), type, quality));
    return new Uint8Array(await blob.arrayBuffer());
  } finally {
    if (frame) frame.close();
    if (decoder.state !== 'closed') decoder.close();
  }
}

// The still a clip is listed with: its first frame as a small WebP of the clip's own shape (PicturePreview's rules).
// The canvas writes the picture alone, with no metadata; C# checks that before keeping it.
export function still(vp8, width, height, outWidth, outHeight) {
  return drawn(vp8, width, height, outWidth, outHeight, 'image/webp', 0.82);
}

// Continue the clip (M21) and a video made in pieces (M41): the clip's last frame as a JPEG at the clip's own size
// (width and height come from C#), for the next clip's first frame. Nothing is written to a file.
export function lastFrame(vp8, width, height, quality) {
  return drawn(vp8, width, height, width, height, 'image/jpeg', quality / 100);
}
