// Canlı güncelleme (SignalR). Sunucu yalnızca "değişti" dürtüsü gönderir; sayfa veriyi her zamanki uç noktasından çeker.
// Kütüphane yüklenemezse ya da bağlantı kurulamazsa hiçbir şey bozulmaz: sayfalar 5 sn yoklamaya devam eder.
// Kullanım: const live = KuryeOpsLive.connect('/hubs/ops', { orderChanged: fn, courierMoved: fn });
//           live.connected  -> şu an bağlı mı (yoklama aralığını uzatmak için)
(function () {
  'use strict';
  const RETRY_MS = 15000;

  function connect(url, handlers, onState) {
    const live = { connected: false };
    if (!window.signalR) return live;
    const set = v => { live.connected = v; document.documentElement.dataset.live = v ? 'on' : 'off'; if (onState) onState(v); };

    const connection = new signalR.HubConnectionBuilder()
      .withUrl(url)
      .withAutomaticReconnect([0, 2000, 5000, 10000])
      .configureLogging(signalR.LogLevel.None)
      .build();
    Object.entries(handlers || {}).forEach(([name, fn]) => connection.on(name, fn));
    connection.onreconnecting(() => set(false));
    connection.onreconnected(() => set(true));
    connection.onclose(() => { set(false); setTimeout(start, RETRY_MS); });

    async function start() {
      if (document.hidden) { setTimeout(start, RETRY_MS); return; }
      try { await connection.start(); set(true); }
      catch { set(false); setTimeout(start, RETRY_MS); }
    }
    start();
    return live;
  }

  // Art arda gelen olayları tek yenilemede topla.
  function debounce(fn, ms) {
    let t;
    return () => { clearTimeout(t); t = setTimeout(fn, ms); };
  }

  window.KuryeOpsLive = { connect, debounce };
})();
