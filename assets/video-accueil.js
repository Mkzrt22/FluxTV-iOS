// FluxTV — vidéo d'entrée de l'accueil (voir video-accueil.css). Choisit la version qui va à l'écran :
// paysage ou portrait, français ou anglais, normale ou Noël (classe « noel » sur <html>). Chargée une fois la page
// prête, en pause quand l'intro n'est plus à l'écran ou que l'onglet est caché.
(function () {
  'use strict';
  var box = document.getElementById('heroVideo');
  if (!box || window.fluxAilleurs) return;
  var cn = navigator.connection || {};
  if (matchMedia('(prefers-reduced-motion: reduce)').matches || cn.saveData || /2g/.test(cn.effectiveType || '')) return;
  var d = document.documentElement;
  var lang = d.lang === 'en' ? 'en' : 'fr';
  var noel = d.classList.contains('noel') ? 'noel-' : '';
  // Dossier des vidéos à côté de ce script : marche aussi bien depuis / que depuis /en/
  var me = document.currentScript;
  var base = me && me.src ? new URL('video/accueil/', me.src).href : 'assets/video/accueil/';
  var v = document.createElement('video');
  v.muted = true; v.defaultMuted = true; v.loop = true; v.playsInline = true; v.preload = 'auto';
  v.setAttribute('muted', ''); v.setAttribute('playsinline', ''); v.setAttribute('aria-hidden', 'true');
  v.setAttribute('disablepictureinpicture', ''); v.setAttribute('disableremoteplayback', ''); v.tabIndex = -1;
  var fmt = '', visible = true, t0 = Date.now();

  function nom() { return base + 'accueil-' + noel + fmt + '-' + lang; }
  function format() { return innerHeight > innerWidth * 1.05 ? '9x16' : '16x9'; }
  function charge() {
    var f = format();
    if (f === fmt) return;
    fmt = f;
    var n = nom();
    v.innerHTML = '<source src="' + n + '.webm" type="video/webm"><source src="' + n + '.mp4" type="video/mp4">';
    v.load();
    joue();
  }
  // Lecture automatique refusée (mode économie d'énergie…) : une image fixe à la place
  function image() {
    if (box.querySelector('img')) return;
    var i = new Image(); i.alt = ''; i.decoding = 'async'; i.src = nom() + '.webp';
    i.onload = function () { box.textContent = ''; box.appendChild(i); box.classList.add('on'); };
  }
  function joue() {
    if (!visible || document.hidden) return;
    var p = v.play();
    if (p && p.catch) p.catch(function (e) { if (e && e.name === 'NotAllowedError') image(); });
  }
  v.addEventListener('playing', function () {
    // Laisse d'abord l'intro (logo, titre) se jouer seule
    setTimeout(function () { box.classList.add('on'); }, Math.max(0, 2200 - (Date.now() - t0)));
  });
  function lance() {
    box.appendChild(v);
    charge();
    if ('IntersectionObserver' in window) {
      new IntersectionObserver(function (e) { visible = e[0].isIntersecting; if (visible) joue(); else v.pause(); }).observe(box);
    }
    document.addEventListener('visibilitychange', function () { if (document.hidden) v.pause(); else joue(); });
    var tm = 0;
    addEventListener('resize', function () { clearTimeout(tm); tm = setTimeout(charge, 400); });
  }
  if (document.readyState === 'complete') lance(); else addEventListener('load', lance);
})();
