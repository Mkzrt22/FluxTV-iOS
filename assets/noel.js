// FluxTV — mode Noël du site : neige légère sur l'intro, seulement pendant les fêtes (classe « noel » posée sur
// <html> par l'en-tête, du 1er décembre au 6 janvier). Rien si l'appareil demande moins d'animations ; arrêtée
// quand l'intro n'est plus à l'écran ou que l'onglet est caché.
(function () {
  'use strict';
  if (!document.documentElement.classList.contains('noel')) return;
  if (matchMedia('(prefers-reduced-motion: reduce)').matches) return;
  var cv = document.getElementById('neige');
  if (!cv || !cv.getContext) return;
  var ctx = cv.getContext('2d');
  var flocons = [], w = 0, h = 0, dpr = 1, raf = 0, visible = true, avant = 0;

  function taille() {
    dpr = Math.min(window.devicePixelRatio || 1, 2);
    w = cv.clientWidth; h = cv.clientHeight;
    cv.width = Math.round(w * dpr); cv.height = Math.round(h * dpr);
    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
    var n = Math.round(Math.min(140, Math.max(40, w * h / 14000)));
    while (flocons.length < n) flocons.push(nouveau(true));
    flocons.length = n;
  }
  function nouveau(partout) {
    var r = Math.random() * 2.2 + 0.6;
    return { x: Math.random() * w, y: partout ? Math.random() * h : -10, r: r,
             v: 18 + r * 16 + Math.random() * 14,       // chute, en pixels par seconde
             a: Math.random() * Math.PI * 2, o: 0.35 + Math.random() * 0.55 };
  }
  function image(t) {
    var dt = Math.min(0.05, (t - (avant || t)) / 1000); avant = t;
    ctx.clearRect(0, 0, w, h);
    ctx.fillStyle = '#fff';
    for (var i = 0; i < flocons.length; i++) {
      var f = flocons[i];
      f.a += dt * 0.8; f.y += f.v * dt; f.x += Math.sin(f.a) * 12 * dt;
      if (f.y > h + 6) { flocons[i] = nouveau(false); continue; }
      ctx.globalAlpha = f.o;
      ctx.beginPath(); ctx.arc(f.x, f.y, f.r, 0, Math.PI * 2); ctx.fill();
    }
    ctx.globalAlpha = 1;
    raf = requestAnimationFrame(image);
  }
  function lancer() { if (!raf && visible && !document.hidden) { avant = 0; raf = requestAnimationFrame(image); } }
  function arreter() { if (raf) { cancelAnimationFrame(raf); raf = 0; } }

  taille();
  window.addEventListener('resize', function () { taille(); });
  document.addEventListener('visibilitychange', function () { document.hidden ? arreter() : lancer(); });
  if ('IntersectionObserver' in window) {
    new IntersectionObserver(function (e) { visible = e[0].isIntersecting; visible ? lancer() : arreter(); }).observe(cv);
  }
  lancer();
})();
