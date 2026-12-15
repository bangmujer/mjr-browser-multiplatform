
(function(){
if (window.__mjrMediaDetector) return;
window.__mjrMediaDetector = true;
function post(type, url){
  if(!url) return;
  try {
    MjrMedia.postMessage(JSON.stringify({type:type, url:url}));
  } catch(e){}
}
function scan(){
  document.querySelectorAll('video[src], audio[src]').forEach(function(n){
    post(n.tagName.toLowerCase(), n.currentSrc || n.src);
  });
  document.querySelectorAll('video source[src], audio source[src]').forEach(function(n){
    post('source', n.src);
  });
  document.querySelectorAll('a[href]').forEach(function(a){
    var h = a.href || '';
    if(/\.(mp4|webm|mov|mkv|mp3|m4a|wav|flac)($|\?)/i.test(h)) post('link', h);
  });
}
function panel(){
  if (document.getElementById('mjr-media-panel')) return;
  var v = document.querySelector('video');
  if (!v) return;
  var b = document.createElement('button');
  b.id = 'mjr-media-panel';
  b.textContent = 'Unduh media';
  b.style.cssText = 'position:fixed;top:12px;right:12px;z-index:2147483647;'
    + 'background:rgba(15,118,110,.92);color:#fff;border:0;border-radius:999px;'
    + 'padding:8px 16px;font:600 13px system-ui;cursor:pointer;'
    + 'box-shadow:0 4px 16px rgba(0,0,0,.25)';
  b.onclick = function(){ post('panel', location.href); };
  document.documentElement.appendChild(b);
}
var observer = new MutationObserver(function(){ scan(); panel(); });
observer.observe(document.documentElement, {childList:true, subtree:true});
scan(); panel();
})();
