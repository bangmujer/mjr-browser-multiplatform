
(function(){
if (window.__mjrGalleryUnlock) return;
window.__mjrGalleryUnlock = true;
var COMPRESS = __COMPRESS__;
function forceImageAccept(input){
  try {
    if(!input.getAttribute('accept')) input.setAttribute('accept', 'image/*');
  } catch(e){}
}
// (Batch A, port iOS Auto Normal v11): simpan file ASLI yang dipilih
// di __mjrOriginalFiles pada elemen input, supaya pembaca meter
// (Auto Normal v13, Batch E) bisa memakai piksel asli lewat properti
// yang sama seperti di iOS. Android tidak membajak klik / mengompres
// di JS: picker sistem WebView + jalur upload halaman tidak berubah,
// file yang dipilih memang file aslinya — yang disimpan di sini
// hanyalah referensi ke File yang sama. Pembersihan simpanan dilakukan
// Auto Normal (__mjrMeterFill/__mjrMeterDone) setelah alur baca selesai.
function stashOriginal(input){
  try {
    if (!input || !input.files || !input.files.length) return;
    var originals = [];
    for (var i = 0; i < input.files.length; i++) originals.push(input.files[i]);
    input.__mjrOriginalFiles = originals;
  } catch(e){}
}
try {
  document.addEventListener('change', function (ev) {
    var t = ev && ev.target;
    if (t && t.tagName === 'INPUT' && t.type === 'file') stashOriginal(t);
  }, true);
} catch(e){}
document.querySelectorAll('input[type="file"]').forEach(function(input){
  forceImageAccept(input);
  stashOriginal(input);
});
var observer = new MutationObserver(function(muts){
  muts.forEach(function(m){
    m.addedNodes.forEach(function(n){
      if(n instanceof HTMLInputElement && n.type === 'file') { forceImageAccept(n); stashOriginal(n); }
      else if(n instanceof HTMLElement){
        n.querySelectorAll('input[type="file"]').forEach(function(input){ forceImageAccept(input); stashOriginal(input); });
      }
    });
  });
});
observer.observe(document.documentElement, {childList:true, subtree:true});
var origClick = HTMLInputElement.prototype.click;
HTMLInputElement.prototype.click = function(){
  if(this.type === 'file'){
    forceImageAccept(this);
    window.__mjrGalleryUnlockCompress = COMPRESS;
  }
  return origClick.call(this);
};
})();
