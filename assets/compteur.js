/* Pages par appareil (xbox/, pc/, android/, iphone/) : comptent la visite et les téléchargements
   exactement comme l'accueil (assets/site.js), pour que la page de statistiques reste juste.
   Une visite par onglet ; un téléchargement par navigateur et par plateforme. */
(() => {
  if (window.fluxAilleurs) return; // la page part vers l'autre langue : rien à compter ici
  const API = 'https://abacus.jasoncameron.dev/hit/fluxtv-mkzrt22/';
  const PLATEFORMES = ['android', 'iphone', 'appletv', 'xbox', 'windows']; // celles du total
  const go = (k, garder) => fetch(API + k, garder ? { keepalive: true } : undefined).catch(() => {});

  document.querySelectorAll('[data-compte]').forEach((a) => a.addEventListener('click', () => {
    const k = a.dataset.compte, mark = 'fluxtv-compte-' + k;
    try { if (localStorage.getItem(mark)) return; localStorage.setItem(mark, '1'); } catch (e) { /* navigation privée : compté quand même */ }
    go(k, true);
    if (PLATEFORMES.includes(k)) go('total', true);
  }));

  // Visite : +1 une fois par onglet, et +1 pour le réseau d'où vient le lien (?s=tiktok…)
  const q = new URLSearchParams(location.search), src = (q.get('s') || '').toLowerCase();
  if (q.has('s')) { q.delete('s'); const reste = q.toString(); history.replaceState(null, '', location.pathname + (reste ? '?' + reste : '') + location.hash); }
  if (navigator.webdriver) return; // robots et tests automatiques
  try { if (sessionStorage.getItem('fluxtv-visite')) return; sessionStorage.setItem('fluxtv-visite', '1'); } catch (e) { /* compté quand même */ }
  go('visites');
  go('lang-' + (document.documentElement.lang === 'en' ? 'en' : 'fr'));
  if (/^[a-z0-9-]{2,20}$/.test(src)) go('src-' + src);
})();
