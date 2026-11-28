/* Eski sözdizimi ile yazılmıştır (ES5): uygulama betiği çalışmazsa nedeni ekranda gösterir. */
(function () {
  var errors = [];
  window.addEventListener('error', function (e) {
    errors.push((e.message || 'error') + (e.lineno ? ' (' + e.lineno + ':' + e.colno + ')' : ''));
  });
  window.__dpStarted = false;
  // Eski hizmet çalışanı ve önbellek kayıtlarını siler (sertifika/sürüm değişiminden kalan bozuk durum için).
  window.__dpResetStale = function (done) {
    var left = 2, finish = function () { if (--left <= 0) done(); };
    try {
      if (navigator.serviceWorker && navigator.serviceWorker.getRegistrations) {
        navigator.serviceWorker.getRegistrations().then(function (regs) {
          return Promise.all(regs.map(function (r) { return r.unregister(); }));
        }).then(finish, finish);
      } else finish();
    } catch (e) { finish(); }
    try {
      if (window.caches && caches.keys) {
        caches.keys().then(function (keys) { return Promise.all(keys.map(function (k) { return caches.delete(k); })); }).then(finish, finish);
      } else finish();
    } catch (e) { finish(); }
  };
  setTimeout(function () {
    var app = document.getElementById('app');
    if (!app || window.__dpStarted) return;
    // İlk denemede bozuk durumu temizleyip bir kez yeniden yükler; yine olmazsa tanı bilgisini gösterir.
    var tried = false;
    try { tried = sessionStorage.getItem('dp.reset') === '1'; sessionStorage.setItem('dp.reset', '1'); } catch (e) { tried = true; }
    if (!tried) { window.__dpResetStale(function () { location.reload(); }); return; }
    var box = document.createElement('div');
    box.style.cssText = 'padding:24px;color:#F3F7FC;font:15px/1.5 sans-serif;word-break:break-word';
    box.appendChild(document.createTextNode('DisplayPilot: page script did not start.'));
    var pre = document.createElement('pre');
    pre.style.cssText = 'white-space:pre-wrap;color:#BDCADD;font-size:12px';
    pre.appendChild(document.createTextNode((errors.join('\n') || 'no script error reported') + '\n\n' + navigator.userAgent));
    box.appendChild(pre);
    app.innerHTML = '';
    app.appendChild(box);
  }, 4000);
})();
