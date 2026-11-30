// Lettering (M34): draws a picture's lettering layer on a canvas, in the picture's own pixels, so a tile, a passage, a
// large view and the editor all break the words into the same lines. The layer comes from C# (LetteringEdit.PageJson):
// places are fractions of the picture, the box the words go in is worked out there. Words are drawn as canvas text,
// never as markup. Nothing here is sent anywhere or written to a file.

const FACES = {
    ComicNeue: '"Comic Neue"',
    Bangers: '"Bangers"',
    PatrickHand: '"Patrick Hand"',
};
// Letters the bundled fonts lack (Japanese, Korean, Chinese and so on) come from Windows' own fonts.
const FALLBACK = ', "Segoe UI", "Yu Gothic UI", "Malgun Gothic", "Microsoft YaHei UI", sans-serif';
const INK = '#111';

let fontsReady = null;
function fonts() {
    if (!fontsReady) {
        const wanted = ['16px "Comic Neue"', 'bold 16px "Comic Neue"', 'italic 16px "Comic Neue"', 'italic bold 16px "Comic Neue"',
            '16px "Bangers"', '16px "Patrick Hand"'];
        fontsReady = Promise.all(wanted.map(f => document.fonts.load(f).catch(() => null))).then(() => true);
    }
    return fontsReady;
}

function fontOf(font, px) {
    const face = FACES[font.face] || FACES.ComicNeue;
    const styles = font.face === 'ComicNeue' ? `${font.italic ? 'italic ' : ''}${font.bold ? 'bold ' : ''}` : '';
    return `${styles}${px}px ${face}${FALLBACK}`;
}

function lineHeight(font, px) { return px * (font.face === 'Bangers' ? 1.08 : 1.18); }

// The words broken into lines no wider than maxW: at spaces, at the owner's own line breaks, and inside a word only when
// it is wider than the line by itself (writing without spaces between words breaks anywhere).
function wrap(ctx, words, maxW) {
    const lines = [];
    for (const para of String(words).split('\n')) {
        if (para.trim() === '') { lines.push(''); continue; }
        let line = '';
        for (const token of para.split(' ').filter(t => t.length > 0)) {
            const tryLine = line ? line + ' ' + token : token;
            if (ctx.measureText(tryLine).width <= maxW) { line = tryLine; continue; }
            if (line) lines.push(line);
            if (ctx.measureText(token).width <= maxW) { line = token; continue; }
            // A word wider than the line: broken by letters.
            let part = '';
            for (const ch of Array.from(token)) {
                if (part && ctx.measureText(part + ch).width > maxW) { lines.push(part); part = ch; }
                else part += ch;
            }
            line = part;
        }
        if (line) lines.push(line);
    }
    return lines;
}

function measure(ctx, piece, px, box) {
    ctx.font = fontOf(piece.font, px);
    const lines = wrap(ctx, piece.words, box.w);
    const lh = lineHeight(piece.font, px);
    const width = Math.max(0, ...lines.map(l => ctx.measureText(l).width));
    return { lines, px, lh, fits: lines.length * lh <= box.h + 0.5 && width <= box.w + 0.5 };
}

// The words of a piece set at its own size, or the largest size between the layer's smallest and largest fitting sizes
// that fits its box. overflow: the words don't fit even at the smallest size.
function fit(ctx, layer, piece, box) {
    if (piece.font.size) {
        const m = measure(ctx, piece, piece.font.size * layer.h, box);
        return { ...m, overflow: !m.fits };
    }
    let lo = layer.smallest * layer.h, hi = Math.max(lo, Math.min(layer.largest * layer.h, box.h));
    if (piece.kind === 'Sound') hi = Math.max(lo, box.h);
    let best = measure(ctx, piece, lo, box);
    if (!best.fits) return { ...best, overflow: true };
    for (let i = 0; i < 14 && hi - lo > 0.5; i++) {
        const mid = (lo + hi) / 2;
        const m = measure(ctx, piece, mid, box);
        if (m.fits) { best = m; lo = mid; } else hi = mid;
    }
    return { ...best, overflow: false };
}

// ---- Outlines (deterministic: the same layer is the same picture everywhere) ----

function ellipsePath(cx, cy, rx, ry) {
    const p = new Path2D();
    p.ellipse(cx, cy, Math.max(1, rx), Math.max(1, ry), 0, 0, Math.PI * 2);
    return p;
}

function cloudPath(cx, cy, rx, ry) {
    rx *= 0.86; ry *= 0.86;
    const n = Math.max(8, Math.min(16, Math.round((rx + ry) / Math.max(8, Math.min(rx, ry) * 0.42))));
    const pt = (a, s) => [cx + Math.cos(a) * rx * s, cy + Math.sin(a) * ry * s];
    const p = new Path2D();
    const start = pt(0, 1);
    p.moveTo(start[0], start[1]);
    for (let k = 0; k < n; k++) {
        const a1 = (2 * Math.PI * (k + 1)) / n, am = (2 * Math.PI * (k + 0.5)) / n;
        const c = pt(am, 1.32), e = pt(a1, 1);
        p.quadraticCurveTo(c[0], c[1], e[0], e[1]);
    }
    p.closePath();
    return p;
}

function spikyPath(cx, cy, rx, ry) {
    const n = Math.max(12, Math.min(22, Math.round((rx + ry) / 14)));
    const p = new Path2D();
    for (let k = 0; k < n * 2; k++) {
        const a = (Math.PI * k) / n - Math.PI / 2;
        const s = k % 2 === 0 ? 1 : 0.74 + 0.06 * ((k * 7) % 3) / 2;
        const x = cx + Math.cos(a) * rx * s, y = cy + Math.sin(a) * ry * s;
        if (k === 0) p.moveTo(x, y); else p.lineTo(x, y);
    }
    p.closePath();
    return p;
}

// A tail from inside the outline to the speaker: a narrow triangle whose base sits on the ellipse round the bubble.
function tailPath(cx, cy, rx, ry, tx, ty) {
    const dx = (tx - cx) / rx, dy = (ty - cy) / ry;
    if (dx * dx + dy * dy <= 1) return null; // the point is inside the bubble: no tail to draw
    const a = Math.atan2(ty - cy, tx - cx);
    const spread = 0.2;
    const p = new Path2D();
    p.moveTo(cx + Math.cos(a - spread) * rx * 0.8, cy + Math.sin(a - spread) * ry * 0.8);
    p.lineTo(tx, ty);
    p.lineTo(cx + Math.cos(a + spread) * rx * 0.8, cy + Math.sin(a + spread) * ry * 0.8);
    p.closePath();
    return p;
}

function drawOutline(ctx, layer, piece) {
    const W = layer.w, H = layer.h;
    const b = piece.box;
    const x = b.x * W, y = b.y * H, w = b.w * W, h = b.h * H;
    const cx = x + w / 2, cy = y + h / 2, rx = w / 2, ry = h / 2;
    const lw = Math.max(1.5, 0.0038 * Math.min(W, H));
    ctx.save();
    ctx.lineJoin = 'round';
    ctx.strokeStyle = INK;
    ctx.fillStyle = '#fff';
    switch (piece.shape) {
        case 'Found': {
            if (!piece.outline || piece.outline.length < 3) break;
            const p = new Path2D();
            piece.outline.forEach((q, i) => (i === 0 ? p.moveTo(q[0] * W, q[1] * H) : p.lineTo(q[0] * W, q[1] * H)));
            p.closePath();
            ctx.fill(p);
            break;
        }
        case 'Box': {
            const p = new Path2D();
            p.rect(x, y, w, h);
            ctx.fillStyle = '#fff8dc';
            ctx.fill(p);
            ctx.lineWidth = lw;
            ctx.stroke(p);
            break;
        }
        case 'None':
            break;
        case 'Cloud': {
            const bubble = cloudPath(cx, cy, rx, ry);
            ctx.lineWidth = lw;
            if (piece.tail) {
                // A thought's tail is a trail of small circles toward the thinker.
                const tx = piece.tail.x * W, ty = piece.tail.y * H;
                const ex = cx + (tx - cx) * 0.0, ey = cy + (ty - cy) * 0.0;
                const d = Math.hypot(tx - cx, ty - cy), edge = Math.hypot(rx * (tx - cx) / d, ry * (ty - cy) / d);
                if (d > edge) {
                    const r0 = Math.max(lw * 2.2, Math.min(rx, ry) * 0.16);
                    for (let i = 0; i < 3; i++) {
                        const t = (edge + (d - edge) * (0.2 + 0.36 * i)) / d;
                        const r = r0 * (1 - 0.28 * i);
                        const c = new Path2D();
                        c.arc(ex + (tx - cx) * t, ey + (ty - cy) * t, r, 0, Math.PI * 2);
                        ctx.fill(c); ctx.stroke(c);
                    }
                }
            }
            ctx.fill(bubble); ctx.stroke(bubble);
            break;
        }
        default: {
            // Oval (speech, whisper) and Spiky (shout), with a tail: both outlined twice as thick, then filled, so only
            // the outline round the two together shows.
            const bubble = piece.shape === 'Spiky' ? spikyPath(cx, cy, rx, ry) : ellipsePath(cx, cy, rx, ry);
            const tail = piece.tail ? tailPath(cx, cy, rx, ry, piece.tail.x * W, piece.tail.y * H) : null;
            if (piece.kind === 'Whisper') ctx.setLineDash([lw * 3, lw * 2.2]);
            ctx.lineWidth = lw * 2;
            ctx.stroke(bubble);
            if (tail) ctx.stroke(tail);
            ctx.setLineDash([]);
            ctx.fill(bubble);
            if (tail) ctx.fill(tail);
            break;
        }
    }
    ctx.restore();
}

function drawWords(ctx, layer, piece) {
    if (!piece.words) return '';
    const W = layer.w, H = layer.h;
    const box = { x: piece.text.x * W, y: piece.text.y * H, w: piece.text.w * W, h: piece.text.h * H };
    if (box.w < 2 || box.h < 2) return 'over';
    const m = fit(ctx, layer, piece, box);
    ctx.save();
    ctx.font = fontOf(piece.font, m.px);
    ctx.textAlign = 'center';
    ctx.textBaseline = 'middle';
    const top = box.y + (box.h - m.lines.length * m.lh) / 2 + m.lh / 2;
    const cx = box.x + box.w / 2;
    if (piece.kind === 'Sound') {
        ctx.lineJoin = 'round';
        ctx.lineWidth = Math.max(2, m.px * 0.14);
        ctx.strokeStyle = '#1b1b1b';
        ctx.fillStyle = '#ffd84a';
        m.lines.forEach((l, i) => { ctx.strokeText(l, cx, top + i * m.lh); ctx.fillText(l, cx, top + i * m.lh); });
    } else {
        ctx.fillStyle = INK;
        m.lines.forEach((l, i) => ctx.fillText(l, cx, top + i * m.lh));
    }
    ctx.restore();
    // 'over': the words don't fit even at the smallest size; 'small': they fit only below the size words are read at.
    if (m.overflow) return 'over';
    return !piece.font.size && layer.readable && m.px < layer.readable * layer.h - 0.5 ? 'small' : '';
}

// Draws the whole layer on a context whose transform maps the picture's own pixels; returns, per piece, how its words fit
// ('', 'small' or 'over').
function drawLayer(ctx, layer) {
    for (const piece of layer.pieces) drawOutline(ctx, layer, piece);
    return layer.pieces.map(piece => drawWords(ctx, layer, piece));
}

// How many words of an ordinary sentence fit a piece's word box at a size (a share of the picture's height), with the
// piece's own font: Write the lines takes the smallest for its word limit.
export async function wordsThatFit(json, indices, size) {
    await fonts();
    const layer = JSON.parse(json);
    const ctx = document.createElement('canvas').getContext('2d');
    const sample = 'We have to cross the river before the wolves find our trail tonight, so nobody stays behind and nobody makes a sound until we reach the far bank and the old mill where my brother waits with the horses and the lanterns';
    const words = sample.split(' ');
    return indices.map(i => {
        const piece = layer.pieces[i];
        if (!piece) return 0;
        const box = { w: piece.text.w * layer.w, h: piece.text.h * layer.h };
        const font = { ...piece.font, size: null };
        const px = size * layer.h;
        ctx.font = fontOf(font, px);
        const lh = lineHeight(font, px);
        let n = 0;
        for (let k = 1; k <= words.length; k++) {
            const lines = wrap(ctx, words.slice(0, k).join(' '), box.w);
            if (lines.length * lh > box.h || lines.some(l => ctx.measureText(l).width > box.w + 0.5)) break;
            n = k;
        }
        return n;
    });
}

// ---- Baked in, for Save as a file… and the story exports ----

// The picture with its lettering drawn into it, at the picture's own size, as new picture bytes ('image/png' or
// 'image/jpeg' with a quality): the same drawLayer the page uses, so a saved file breaks the words into the same lines as
// the screen. In memory only; the kept picture is never changed. The canvas writes no metadata.
export async function bake(src, json, type, quality) {
    await fonts();
    const layer = JSON.parse(json);
    const img = new Image();
    img.src = src;
    await img.decode();
    const canvas = document.createElement('canvas');
    canvas.width = img.naturalWidth;
    canvas.height = img.naturalHeight;
    const ctx = canvas.getContext('2d', { alpha: false });
    ctx.drawImage(img, 0, 0);
    ctx.setTransform(canvas.width / layer.w, 0, 0, canvas.height / layer.h, 0, 0);
    drawLayer(ctx, layer);
    const blob = await new Promise((resolve, reject) =>
        canvas.toBlob(b => (b ? resolve(b) : reject(new Error('The lettering couldn’t be added to the picture.'))), type, quality));
    canvas.width = canvas.height = 0;
    return new Uint8Array(await blob.arrayBuffer());
}

// ---- Over a picture shown on the page ----

const overlays = new WeakMap();

function contentRect(img) {
    const cs = getComputedStyle(img);
    const bl = parseFloat(cs.borderLeftWidth) + parseFloat(cs.paddingLeft);
    const bt = parseFloat(cs.borderTopWidth) + parseFloat(cs.paddingTop);
    const cw = img.clientWidth - parseFloat(cs.paddingLeft) - parseFloat(cs.paddingRight);
    const ch = img.clientHeight - parseFloat(cs.paddingTop) - parseFloat(cs.paddingBottom);
    const nw = img.naturalWidth, nh = img.naturalHeight;
    let w = cw, h = ch, dx = 0, dy = 0;
    const fitMode = cs.objectFit;
    if (nw && nh && (fitMode === 'contain' || fitMode === 'cover' || fitMode === 'scale-down')) {
        const s = fitMode === 'cover' ? Math.max(cw / nw, ch / nh) : Math.min(cw / nw, ch / nh, fitMode === 'scale-down' ? 1 : Infinity);
        w = nw * s; h = nh * s; dx = (cw - w) / 2; dy = (ch - h) / 2;
    }
    return { left: img.offsetLeft + bl + dx, top: img.offsetTop + bt + dy, w, h, cw, ch, dx, dy };
}

function paintOver(canvas) {
    const o = overlays.get(canvas);
    if (!o) return;
    // A canvas Blazor took off the page (its layer went) stops watching its picture.
    if (!canvas.isConnected) { forget(canvas); return; }
    if (!o.layer) return;
    const img = canvas.previousElementSibling;
    if (!(img instanceof HTMLImageElement) || !img.complete || !img.naturalWidth || img.clientWidth === 0) { canvas.style.display = 'none'; return; }
    const parent = canvas.parentElement;
    if (parent && getComputedStyle(parent).position === 'static') parent.style.position = 'relative';
    const r = contentRect(img);
    const dpr = window.devicePixelRatio || 1;
    canvas.style.display = 'block';
    canvas.style.left = r.left + 'px';
    canvas.style.top = r.top + 'px';
    canvas.style.width = r.w + 'px';
    canvas.style.height = r.h + 'px';
    // A picture cut by object-fit: cover shows only the element's part of the layer.
    const cut = [Math.max(0, -r.dy), Math.max(0, -r.dx), Math.max(0, -r.dy), Math.max(0, -r.dx)];
    canvas.style.clipPath = cut.some(v => v > 0) ? `inset(${cut[0]}px ${cut[1]}px ${cut[2]}px ${cut[3]}px)` : '';
    const pw = Math.max(1, Math.round(r.w * dpr)), ph = Math.max(1, Math.round(r.h * dpr));
    if (canvas.width !== pw) canvas.width = pw;
    if (canvas.height !== ph) canvas.height = ph;
    const ctx = canvas.getContext('2d');
    ctx.setTransform(1, 0, 0, 1, 0, 0);
    ctx.clearRect(0, 0, pw, ph);
    ctx.setTransform(pw / o.layer.w, 0, 0, ph / o.layer.h, 0, 0);
    drawLayer(ctx, o.layer);
}

// The overlay canvas sits right after the picture's <img>; it follows the picture's size and its src changing.
export async function over(canvas, json) {
    if (!canvas) return;
    await fonts();
    let o = overlays.get(canvas);
    if (!o) {
        o = { layer: null, img: null, ro: null, onLoad: () => paintOver(canvas) };
        overlays.set(canvas, o);
        o.ro = new ResizeObserver(() => paintOver(canvas));
    }
    o.layer = json ? JSON.parse(json) : null;
    const img = canvas.previousElementSibling;
    if (img !== o.img) {
        if (o.img) { o.ro.unobserve(o.img); o.img.removeEventListener('load', o.onLoad); }
        o.img = img instanceof HTMLImageElement ? img : null;
        if (o.img) { o.ro.observe(o.img); o.img.addEventListener('load', o.onLoad); }
    }
    if (!o.layer) { canvas.style.display = 'none'; return; }
    paintOver(canvas);
}

export function forget(canvas) {
    const o = canvas && overlays.get(canvas);
    if (!o) return;
    o.ro.disconnect();
    if (o.img) o.img.removeEventListener('load', o.onLoad);
    overlays.delete(canvas);
}

// ---- Find bubbles: the picture's pixels at the size the finder judges it ----

export async function pixels(src, width, height) {
    const img = new Image();
    img.src = src;
    await img.decode();
    const canvas = document.createElement('canvas');
    canvas.width = width;
    canvas.height = height;
    const g = canvas.getContext('2d', { willReadFrequently: true });
    g.imageSmoothingQuality = 'high';
    g.drawImage(img, 0, 0, width, height);
    const data = g.getImageData(0, 0, width, height).data;
    return new Uint8Array(data.buffer, data.byteOffset, data.byteLength);
}

// ---- The editor ----

const editors = new WeakMap();

function editorLayout(canvas, e) {
    const box = canvas.parentElement;
    const maxW = Math.max(120, box.clientWidth);
    const maxH = Math.max(160, Math.min(window.innerHeight * 0.62, 900));
    const s = Math.min(maxW / e.layer.w, maxH / e.layer.h);
    const w = Math.round(e.layer.w * s), h = Math.round(e.layer.h * s);
    const dpr = window.devicePixelRatio || 1;
    canvas.style.width = w + 'px';
    canvas.style.height = h + 'px';
    if (canvas.width !== Math.round(w * dpr)) canvas.width = Math.round(w * dpr);
    if (canvas.height !== Math.round(h * dpr)) canvas.height = Math.round(h * dpr);
    e.scale = s; // CSS pixels per picture pixel
}

function cssStyle(canvas, name, fallback) {
    const v = getComputedStyle(canvas).getPropertyValue(name).trim();
    return v || fallback;
}

function paintEditor(canvas) {
    const e = editors.get(canvas);
    if (!e || !e.img) return;
    editorLayout(canvas, e);
    const ctx = canvas.getContext('2d');
    const W = e.layer.w, H = e.layer.h;
    ctx.setTransform(1, 0, 0, 1, 0, 0);
    ctx.clearRect(0, 0, canvas.width, canvas.height);
    ctx.setTransform(canvas.width / W, 0, 0, canvas.height / H, 0, 0);
    ctx.drawImage(e.img, 0, 0, W, H);
    e.overflow = drawLayer(ctx, e.layer);
    // Marks the editor alone shows: the pieces whose words the model wrote (dotted), and the one chosen with its handles.
    const px = W / (canvas.width / (window.devicePixelRatio || 1)); // picture pixels per CSS pixel
    const accent = cssStyle(canvas, '--accent', '#f2a93b');
    e.layer.pieces.forEach((p, i) => {
        const b = p.box;
        if (p.from !== 'Owner' && p.words) {
            ctx.save();
            ctx.setLineDash([4 * px, 3 * px]);
            ctx.lineWidth = 2 * px;
            ctx.strokeStyle = accent;
            ctx.strokeRect(b.x * W - 3 * px, b.y * H - 3 * px, b.w * W + 6 * px, b.h * H + 6 * px);
            ctx.restore();
        }
        if (i !== e.selected) return;
        ctx.save();
        ctx.lineWidth = 2 * px;
        ctx.strokeStyle = accent;
        ctx.strokeRect(b.x * W, b.y * H, b.w * W, b.h * H);
        if (p.shape !== 'Found') {
            ctx.fillStyle = accent;
            for (const [hx, hy] of corners(b)) ctx.fillRect(hx * W - 5 * px, hy * H - 5 * px, 10 * px, 10 * px);
            if (p.tail) {
                ctx.beginPath();
                ctx.arc(p.tail.x * W, p.tail.y * H, 6 * px, 0, Math.PI * 2);
                ctx.fill();
                ctx.lineWidth = 1.5 * px;
                ctx.strokeStyle = '#fff';
                ctx.stroke();
            }
        }
        ctx.restore();
    });
}

function corners(b) { return [[b.x, b.y], [b.x + b.w, b.y], [b.x, b.y + b.h], [b.x + b.w, b.y + b.h]]; }

function at(canvas, ev) {
    const r = canvas.getBoundingClientRect();
    return { x: (ev.clientX - r.left) / r.width, y: (ev.clientY - r.top) / r.height, r };
}

function hit(e, pt) {
    const near = (ax, ay, r) => Math.abs((ax - pt.x) * pt.r.width) <= r && Math.abs((ay - pt.y) * pt.r.height) <= r;
    const sel = e.layer.pieces[e.selected];
    if (sel && sel.shape !== 'Found') {
        if (sel.tail && near(sel.tail.x, sel.tail.y, 10)) return { index: e.selected, part: 'tail' };
        const cs = corners(sel.box);
        for (let k = 0; k < 4; k++) if (near(cs[k][0], cs[k][1], 9)) return { index: e.selected, part: 'corner', corner: k };
    }
    for (let i = e.layer.pieces.length - 1; i >= 0; i--) {
        const b = e.layer.pieces[i].box;
        if (pt.x >= b.x && pt.x <= b.x + b.w && pt.y >= b.y && pt.y <= b.y + b.h) return { index: i, part: 'body' };
    }
    return null;
}

const MIN = 0.01;
const clamp01 = v => Math.max(0, Math.min(1, v));

function dragTo(e, d, pt) {
    const p = e.layer.pieces[d.index];
    const o = d.start;
    if (d.part === 'tail') { p.tail = { x: clamp01(pt.x), y: clamp01(pt.y) }; return; }
    if (d.part === 'body') {
        const dx = pt.x - d.from.x, dy = pt.y - d.from.y;
        const x = Math.max(0, Math.min(1 - o.w, o.x + dx)), y = Math.max(0, Math.min(1 - o.h, o.y + dy));
        if (p.tail && d.tail) p.tail = { x: clamp01(d.tail.x + (x - o.x)), y: clamp01(d.tail.y + (y - o.y)) };
        p.box = { x, y, w: o.w, h: o.h };
    } else {
        let left = o.x, top = o.y, right = o.x + o.w, bottom = o.y + o.h;
        const px = clamp01(pt.x), py = clamp01(pt.y);
        if (d.corner === 0 || d.corner === 2) left = Math.min(px, right - MIN); else right = Math.max(px, left + MIN);
        if (d.corner === 0 || d.corner === 1) top = Math.min(py, bottom - MIN); else bottom = Math.max(py, top + MIN);
        p.box = { x: left, y: top, w: right - left, h: bottom - top };
        // The words' box follows the outline's (the same share of it), until C# works it out again.
        if (p.shape !== 'Found' && d.text) {
            const t = d.text;
            p.text = {
                x: left + (t.x - o.x) / o.w * p.box.w, y: top + (t.y - o.y) / o.h * p.box.h,
                w: t.w / o.w * p.box.w, h: t.h / o.h * p.box.h,
            };
        }
    }
    if (d.part === 'body' && p.shape !== 'Found' && d.text) {
        p.text = { x: d.text.x + (p.box.x - o.x), y: d.text.y + (p.box.y - o.y), w: d.text.w, h: d.text.h };
    }
}

function report(e, index) {
    const p = e.layer.pieces[index];
    const t = p.tail || { x: -1, y: -1 };
    return e.dotnet.invokeMethodAsync('Placed', index, p.box.x, p.box.y, p.box.w, p.box.h, t.x, t.y);
}

export async function edit(canvas, src, json, selected, dotnet) {
    await fonts();
    let e = editors.get(canvas);
    if (!e) {
        e = { img: null, src: null, layer: null, selected: -1, dotnet, drag: null, overflow: [] };
        editors.set(canvas, e);
        e.ro = new ResizeObserver(() => paintEditor(canvas));
        e.ro.observe(canvas.parentElement);
        canvas.addEventListener('pointerdown', ev => {
            if (ev.button !== 0) return;
            const pt = at(canvas, ev);
            const h = hit(e, pt);
            canvas.focus({ preventScroll: true });
            if (!h) {
                if (e.selected !== -1) { e.selected = -1; paintEditor(canvas); e.dotnet.invokeMethodAsync('Picked', -1); }
                return;
            }
            const p = e.layer.pieces[h.index];
            if (h.index !== e.selected) { e.selected = h.index; paintEditor(canvas); e.dotnet.invokeMethodAsync('Picked', h.index); }
            if (p.shape === 'Found') return; // the picture's own bubble stays where the picture has it
            e.drag = { ...h, from: pt, start: { ...p.box }, tail: p.tail ? { ...p.tail } : null, text: p.text ? { ...p.text } : null, moved: false };
            canvas.setPointerCapture(ev.pointerId);
            ev.preventDefault();
        });
        canvas.addEventListener('pointermove', ev => {
            const d = e.drag;
            if (!d) {
                const h = hit(e, at(canvas, ev));
                canvas.style.cursor = !h ? 'default' : h.part === 'corner' ? (h.corner === 0 || h.corner === 3 ? 'nwse-resize' : 'nesw-resize')
                    : h.part === 'tail' ? 'crosshair' : e.layer.pieces[h.index].shape === 'Found' ? 'pointer' : 'move';
                return;
            }
            const pt = at(canvas, ev);
            if (!d.moved && Math.hypot((pt.x - d.from.x) * pt.r.width, (pt.y - d.from.y) * pt.r.height) < 3) return;
            d.moved = true;
            dragTo(e, d, pt);
            paintEditor(canvas);
        });
        const end = ev => {
            const d = e.drag;
            e.drag = null;
            if (canvas.hasPointerCapture(ev.pointerId)) canvas.releasePointerCapture(ev.pointerId);
            if (d && d.moved) report(e, d.index);
        };
        canvas.addEventListener('pointerup', end);
        canvas.addEventListener('pointercancel', end);
        canvas.addEventListener('keydown', ev => {
            const p = e.layer.pieces[e.selected];
            if (!p || p.shape === 'Found') return;
            const step = ev.shiftKey ? 0.05 : 0.01;
            const moves = { ArrowLeft: [-step, 0], ArrowRight: [step, 0], ArrowUp: [0, -step], ArrowDown: [0, step] };
            const m = moves[ev.key];
            if (!m) return;
            ev.preventDefault();
            const x = Math.max(0, Math.min(1 - p.box.w, p.box.x + m[0])), y = Math.max(0, Math.min(1 - p.box.h, p.box.y + m[1]));
            if (p.tail) p.tail = { x: clamp01(p.tail.x + (x - p.box.x)), y: clamp01(p.tail.y + (y - p.box.y)) };
            p.box = { ...p.box, x, y };
            paintEditor(canvas);
            report(e, e.selected);
        });
    }
    e.dotnet = dotnet;
    // The newest layer and choice are kept before the picture is awaited, so a call that arrives meanwhile is never
    // painted over by an older one. The picture comes once (src is null afterwards).
    if (!e.drag) e.layer = JSON.parse(json);
    const moved = e.selected !== selected;
    e.selected = selected;
    if (src && src !== e.src) {
        e.src = src;
        const img = new Image();
        img.src = src;
        await img.decode();
        if (e.src === src) e.img = img;
    }
    paintEditor(canvas);
    if (moved) canvas.closest('.modal')?.querySelector('.lettering-piece.on')?.scrollIntoView({ block: 'nearest' });
    return e.overflow;
}

export function endEdit(canvas) {
    const e = canvas && editors.get(canvas);
    if (!e) return;
    e.ro.disconnect();
    editors.delete(canvas);
}
