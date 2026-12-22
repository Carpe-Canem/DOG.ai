// While a reply or passage is read aloud, a click in its text moves the voice to the sentence clicked. The text is drawn
// from markdown, where Blazor cannot say which word was hit, so one listener on the page works out the character and
// passes it on with the text as shown; what is said there is worked out in C# (ReadingPlace).

let target = null;
let timer = 0;

// Not text to jump to: things with a click of their own, and the bar over a code block.
const NOT_TEXT = 'a, button, input, textarea, select, summary, label, .code-head';
const BLOCK = 'p, li, h1, h2, h3, h4, h5, h6, td, th, pre, blockquote';

function caretAt(x, y) {
  if (document.caretPositionFromPoint) {
    const p = document.caretPositionFromPoint(x, y);
    return p && { node: p.offsetNode, offset: p.offset };
  }
  const r = document.caretRangeFromPoint?.(x, y);
  return r && { node: r.startContainer, offset: r.startOffset };
}

/** The text shown in a body, and the character right after the caret. Null when the caret is not in it. */
export function placeIn(body, caret) {
  if (!caret || !body.contains(caret.node)) return null;
  const range = document.createRange();
  range.setStart(caret.node, caret.offset);
  const walker = document.createTreeWalker(body, NodeFilter.SHOW_TEXT);
  let shown = '';
  let at = -1;
  let block = null;
  for (let node = walker.nextNode(); node; node = walker.nextNode()) {
    const inBlock = node.parentElement.closest(BLOCK);
    if (inBlock !== block && shown) shown += '\n';
    block = inBlock;
    if (at < 0 && node === caret.node) at = shown.length + caret.offset;
    else if (at < 0 && range.comparePoint(node, 0) > 0) at = shown.length;
    if (!node.parentElement.closest(NOT_TEXT)) shown += node.data;
    else if (node === caret.node) at = shown.length;
  }
  return { shown, at: at < 0 ? shown.length : at };
}

export function watchReading(dotnet) {
  target = dotnet;
  if (document._dogReading) return;
  document._dogReading = true;
  document.addEventListener('click', e => {
    clearTimeout(timer);
    // The second click of a double-click selects a word; so does dragging. Neither moves the voice.
    if (!target || e.button !== 0 || e.detail > 1 || !(e.target instanceof Element)) return;
    const body = e.target.closest('.msg-body[data-reading]');
    if (!body || e.target.closest(NOT_TEXT) || !document.getSelection().isCollapsed) return;
    const place = placeIn(body, caretAt(e.clientX, e.clientY));
    if (!place) return;
    const key = body.dataset.reading;
    timer = setTimeout(() => target?.invokeMethodAsync('JumpTo', key, place.shown, place.at).catch(() => { }), 250);
  });
}

export function unwatchReading(dotnet) {
  if (target !== dotnet) return;
  clearTimeout(timer);
  target = null;
}
