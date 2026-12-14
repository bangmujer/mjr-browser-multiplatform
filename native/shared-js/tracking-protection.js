/* Perlindungan pelacakan Ketat (ronde 2, item F6b).
 * Diinjeksikan SELALU (seperti devtools-bridge.js, bukan saklar
 * userscript) tapi TIDAK AKTIF kecuali flag
 * window.__mjrTrackingStrict === true, yang hanya disetel native
 * bila saklar "Perlindungan pelacakan Ketat" nyala di Tools.
 * Dipasang SEBELUM intercept.js supaya request yang diblokir tidak
 * sampai ke aturan intercept/perekam forensik; request yang lolos
 * diteruskan apa adanya ke wrapper berikutnya.
 * Yang diblokir: fetch/XHR/sendBeacon ke host pelacak kurasi
 * (daftar inti yang sama dengan TrackingProtection.kt/.cs).
 * Yang TIDAK diblokir (batas jujur): <script>/<img>/<link> dan
 * navigasi — itu urusan shouldInterceptRequest di Android /
 * handler request CEF (belum ada) di desktop. Tracker first-party
 * dan CNAME cloaking tidak terdeteksi. Tidak ada penghitung blokir. */
(function () {
  if (window.__mjrTrackingProtection) return;
  window.__mjrTrackingProtection = true;
  var TRACKERS = [
    'doubleclick.net', 'googlesyndication.com', 'google-analytics.com',
    'googletagmanager.com', 'googleadservices.com', 'connect.facebook.net',
    'facebook.net', 'analytics.twitter.com', 'hotjar.com', 'segment.io',
    'mixpanel.com', 'matomo.cloud', 'scorecardresearch.com',
    'quantserve.com', 'criteo.com', 'adsrvr.org'
  ];
  function isTracker(url) {
    if (!window.__mjrTrackingStrict) return false;
    try {
      var host = new URL(String(url), location.href).hostname.toLowerCase();
      for (var i = 0; i < TRACKERS.length; i++) {
        if (host === TRACKERS[i] || host.slice(-(TRACKERS[i].length + 1)) === '.' + TRACKERS[i]) return true;
      }
    } catch (e) {}
    return false;
  }
  function reportBlocked(url) {
    try {
      var tracker = new URL(String(url), location.href).hostname;
      if (window.MjrLog && MjrLog.postMessage) {
        MjrLog.postMessage('MJR_BLOCKSTAT|' + tracker + '|' + location.hostname);
      }
    } catch (e) {}
  }
  function blocked(url) {
    reportBlocked(url);
    var err = new Error('Blocked by MJR Browser tracking protection: ' + url);
    err.name = 'AbortError';
    return Promise.reject(err);
  }
  try {
    var _fetch = window.fetch;
    if (_fetch) {
      window.fetch = function (input, init) {
        var url = typeof input === 'string' ? input : (input && input.url) || '';
        if (isTracker(url)) return blocked(url);
        return _fetch.apply(this, arguments);
      };
    }
  } catch (e) {}
  try {
    var _open = XMLHttpRequest.prototype.open;
    XMLHttpRequest.prototype.open = function (method, url) {
      this.__mjrTrackerBlocked = isTracker(url);
      if (this.__mjrTrackerBlocked) {
        this.__mjrTrackerUrl = String(url);
        return _open.apply(this, arguments);
      }
      return _open.apply(this, arguments);
    };
    var _send = XMLHttpRequest.prototype.send;
    XMLHttpRequest.prototype.send = function (body) {
      if (this.__mjrTrackerBlocked) {
        reportBlocked(this.__mjrTrackerUrl);
        var x = this;
        try {
          setTimeout(function () {
            try {
              var ev = new ProgressEvent('error');
              x.dispatchEvent(ev);
            } catch (e2) {}
          }, 0);
        } catch (e3) {}
        return;
      }
      return _send.apply(this, arguments);
    };
  } catch (e) {}
  try {
    if (navigator.sendBeacon) {
      var _beacon = navigator.sendBeacon.bind(navigator);
      navigator.sendBeacon = function (url, data) {
        if (isTracker(url)) { reportBlocked(url); return false; }
        return _beacon(url, data);
      };
    }
  } catch (e) {}
})();
