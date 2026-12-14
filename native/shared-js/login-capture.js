// login-capture.js — deteksi submit form login (tawaran simpan
// kata sandi ala Chrome). Mengirim SATU pesan MjrLog JSON
// {mjrLogin:true, host, username, password} saat form berisi kolom
// password terisi disubmit, atau tombol submit di dalam form itu
// diklik (SPA yang tidak memakai submit klasik).
//
// Keamanan:
// - Hanya HTTPS atau loopback (sama seperti AutofillPolicy native);
//   halaman HTTP biasa tidak pernah mengirim apa pun.
// - Native WAJIB mencegat pesan ini di BrowserBridge sebelum
//   LogMessage/status bar (lihat INTEGRASI.md) dan tidak pernah
//   menuliskannya ke log. Nilai hanya hidup di memori sampai user
//   memilih Simpan/Perbarui/Tidak.
// - Tab incognito: JS tidak tahu; native membuang pesan dari tab
//   incognito.
// - Dedupe per halaman: pasangan username+host yang sama tidak
//   dikirim dua kali dalam 10 detik.
(function () {
  if (window.__mjrLoginCapture) return;
  window.__mjrLoginCapture = true;

  var host = location.hostname || '';
  var loopback = host === 'localhost' || host === '127.0.0.1' ||
    host === '::1' || host === '[::1]';
  if (location.protocol !== 'https:' && !loopback) return;

  var lastSent = '';
  var lastAt = 0;

  function usernameOf(form, pw) {
    var scope = form || document;
    var user = scope.querySelector(
      'input[autocomplete="username"], input[type="email"], ' +
      'input[name*="user" i], input[name*="email" i], ' +
      'input[type="text"], input[type="tel"]');
    return user ? (user.value || '').trim() : '';
  }

  function capture(form) {
    try {
      var scope = form || document;
      var pw = scope.querySelector('input[type="password"]');
      if (!pw || !pw.value) return;
      // Form ganti-kata-sandi (2+ kolom password) bukan login:
      // lewati supaya tidak menawarkan password baru yang belum
      // tentu diterima server.
      if (scope.querySelectorAll('input[type="password"]').length > 1) return;
      var username = usernameOf(form, pw);
      var key = host + '|' + username;
      var now = Date.now();
      if (key === lastSent && now - lastAt < 10000) return;
      lastSent = key;
      lastAt = now;
      if (window.MjrLog && window.MjrLog.postMessage) {
        window.MjrLog.postMessage(JSON.stringify({
          mjrLogin: true,
          host: host,
          username: username,
          password: pw.value
        }));
      }
    } catch (e) { /* jangan ganggu halaman */ }
  }

  document.addEventListener('submit', function (ev) {
    capture(ev.target && ev.target.tagName === 'FORM' ? ev.target : null);
  }, true);

  document.addEventListener('click', function (ev) {
    var el = ev.target;
    if (!el || !el.closest) return;
    var btn = el.closest(
      'button[type="submit"], input[type="submit"], button:not([type])');
    if (!btn) return;
    var form = btn.closest('form');
    if (form && form.querySelector('input[type="password"]')) capture(form);
  }, true);
})();
