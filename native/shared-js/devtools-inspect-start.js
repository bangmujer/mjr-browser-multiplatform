/* Tap-to-inspect (port iOS DevToolsBridge.startInspect, Batch C).
 * Hover menggarisbawahi elemen, klik melaporkannya lewat MjrDevTools
 * lalu berhenti sendiri. Dipanggil on-demand via eval. */
(function () {
  if (window.__mjrInspectOn) return 'already';
  window.__mjrInspectOn = true;
  var current = null;
  function unoutline(el) {
    if (!el) return;
    try { el.style.outline = el.__mjrPrevOutline || ''; } catch (e) {}
  }
  function outline(el) {
    try {
      if (el.__mjrPrevOutline === undefined) el.__mjrPrevOutline = el.style.outline;
      el.style.outline = '2px solid #ff375f';
    } catch (e) {}
  }
  window.__mjrOver = function (e) {
    if (current && current !== e.target) unoutline(current);
    current = e.target;
    outline(current);
  };
  window.__mjrPick = function (e) {
    e.preventDefault();
    e.stopPropagation();
    var el = e.target;
    var cls = '';
    try { cls = (typeof el.className === 'string') ? el.className : (el.getAttribute('class') || ''); } catch (e2) {}
    var cs = getComputedStyle(el);
    var r = el.getBoundingClientRect();
    var txt = '';
    try { txt = (el.innerText || '').slice(0, 120); } catch (e3) {}
    var html = '';
    try { html = el.outerHTML.slice(0, 2000); } catch (e4) {}
    try {
      window.MjrDevTools.postMessage(JSON.stringify({
        kind: 'inspect',
        tag: String(el.tagName || '').toLowerCase(),
        id: el.id || '',
        classes: cls,
        text: txt,
        html: html,
        rect: 'x ' + Math.round(r.x) + ', y ' + Math.round(r.y) + ', ' + Math.round(r.width) + ' x ' + Math.round(r.height),
        style: { color: cs.color, background: cs.backgroundColor, fontSize: cs.fontSize, display: cs.display, position: cs.position }
      }));
    } catch (e5) {}
    window.__mjrStopInspect();
  };
  window.__mjrStopInspect = function () {
    window.__mjrInspectOn = false;
    try {
      document.removeEventListener('mouseover', window.__mjrOver, true);
      document.removeEventListener('click', window.__mjrPick, true);
    } catch (e) {}
    unoutline(current);
    current = null;
  };
  document.addEventListener('mouseover', window.__mjrOver, true);
  document.addEventListener('click', window.__mjrPick, true);
  return 'on';
})()
