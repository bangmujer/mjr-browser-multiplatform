/* Sponsored-feed hiding (v0.8.8, port userscript iOS).
 * Menyembunyikan kiriman bersponsor/iklan di feed Facebook,
 * Instagram, X, dan YouTube dengan mencocokkan label
 * "Sponsored/Bersponsor/Ad/Iklan/Promoted" di kartu kiriman.
 * Kosmetik saja (display:none) — request iklan tetap dimuat,
 * sama seperti adblock.js. Saklar di Tools > Userscripts. */
(function () {
  if (window.__mjrSponsoredFeed) return;
  window.__mjrSponsoredFeed = true;
  var LABELS = [
    'sponsored', 'bersponsor', 'promoted', 'dipromosikan',
    'ad', 'iklan', 'paid partnership', 'kemitraan berbayar'
  ];
  var CARD_SELECTORS = [
    // Facebook
    'div[role="article"]',
    // Instagram
    'article',
    // X / Twitter
    'article[data-testid="tweet"]',
    // YouTube
    'ytd-ad-slot-renderer', 'ytd-promoted-sparkles-web-renderer',
    'ytd-display-ad-renderer', 'ytd-in-feed-ad-layout-renderer'
  ];
  function isSponsored(card) {
    var nodes = card.querySelectorAll('a, span, div');
    for (var i = 0; i < nodes.length && i < 120; i++) {
      var t = (nodes[i].textContent || '').trim().toLowerCase();
      if (t.length === 0 || t.length > 24) continue;
      for (var j = 0; j < LABELS.length; j++) {
        if (t === LABELS[j]) return true;
      }
    }
    return false;
  }
  function sweep() {
    try {
      var cards = document.querySelectorAll(CARD_SELECTORS.join(','));
      for (var i = 0; i < cards.length; i++) {
        var card = cards[i];
        if (card.__mjrSponsoredChecked) continue;
        card.__mjrSponsoredChecked = true;
        if (isSponsored(card)) card.style.display = 'none';
      }
    } catch (e) {}
  }
  sweep();
  try {
    var timer = null;
    var observer = new MutationObserver(function () {
      if (timer) return;
      timer = setTimeout(function () { timer = null; sweep(); }, 800);
    });
    observer.observe(document.documentElement,
      { childList: true, subtree: true });
  } catch (e) {}
})();
