// Giriş ekranı arka planı: etkileşimsiz koyu harita. Leaflet yüklenemezse düz koyu zemin kalır.
(function () {
  'use strict';
  const el = document.getElementById('auth-map');
  if (!el || !window.L) return;
  const map = L.map(el, {
    center: [41.02, 29.01], zoom: 12, zoomControl: false,
    dragging: false, scrollWheelZoom: false, doubleClickZoom: false, boxZoom: false, keyboard: false, touchZoom: false
  });
  window.KuryeOpsTiles(map);
})();
