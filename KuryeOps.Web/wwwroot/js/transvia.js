// Transvia açılış sitesi: hero videoları (8 sn'de bir yumuşak geçiş), panel sekmeleri, mobil menü.
(function () {
    'use strict';
    var reduce = window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches;
    var small = window.matchMedia && window.matchMedia('(max-width: 760px)').matches;

    // Hero: hareket azaltma açıksa ya da mobilde yalnızca ilk poster; aksi halde videolar sırayla.
    var media = document.querySelector('[data-hero]');
    if (media) {
        var vids = Array.prototype.slice.call(media.querySelectorAll('video'));
        if (vids.length) {
            if (reduce || small) {
                media.style.backgroundImage = 'url("' + vids[0].getAttribute('poster') + '")';
                media.style.backgroundSize = 'cover';
                media.style.backgroundPosition = 'center';
                vids.forEach(function (v) { v.remove(); });
            } else {
                var alive = vids.slice();
                vids.forEach(function (v) {
                    v.muted = true;
                    v.addEventListener('error', function () { // dosya yoksa o klip atlanır
                        alive = alive.filter(function (x) { return x !== v; });
                        v.remove();
                    }, true);
                    v.src = v.getAttribute('data-src');
                });
                var i = 0;
                var show = function (n) {
                    alive.forEach(function (v, k) {
                        if (k === n) { v.classList.add('on'); var p = v.play(); if (p && p.catch) p.catch(function () { }); }
                        else { v.classList.remove('on'); }
                    });
                };
                show(0);
                if (alive.length > 1) setInterval(function () {
                    if (document.hidden || !alive.length) return;
                    i = (i + 1) % alive.length;
                    show(i);
                    var prev = alive[(i - 1 + alive.length) % alive.length];
                    setTimeout(function () { if (prev && !prev.classList.contains('on')) prev.pause(); }, 1400);
                }, 8000);
            }
        }
    }

    // Ayrı sayfaların arka plan videosu: hareket azaltmada ya da dar ekranda yalnızca poster (CSS arka planı).
    Array.prototype.forEach.call(document.querySelectorAll('[data-backdrop] video'), function (v) {
        if (reduce || small) { v.remove(); return; }
        v.muted = true;
        v.addEventListener('error', function () { v.remove(); }, true);
        v.src = v.getAttribute('data-src');
        var p = v.play(); if (p && p.catch) p.catch(function () { });
    });

    // Panel ekran görüntüsü sekmeleri: sekme düğmeleri, çerçevedeki iç menü ve "transvia:tab" olayı (hızlı bulma kartları)
    // aynı selectTab'ı çağırır. Ok tuşlarıyla sekmeler arasında gezilir.
    var shots = document.querySelector('[data-shots]');
    if (shots) {
        var tabs = Array.prototype.slice.call(shots.querySelectorAll('[role="tab"]'));
        var inner = shots.querySelectorAll('.frame-menu [data-tab]');
        var name = shots.querySelector('[data-shot-name]');
        var selectTab = function (key, focus) {
            var tab = tabs.filter(function (t) { return t.getAttribute('data-tab') === key; })[0];
            if (!tab) return;
            tabs.forEach(function (t) {
                var on = t === tab;
                t.setAttribute('aria-selected', on ? 'true' : 'false');
                t.setAttribute('tabindex', on ? '0' : '-1');
                document.getElementById(t.getAttribute('aria-controls')).hidden = !on;
            });
            Array.prototype.forEach.call(inner, function (b) { b.setAttribute('aria-pressed', b.getAttribute('data-tab') === key ? 'true' : 'false'); });
            if (name) name.textContent = 'Transvia Panel · ' + tab.getAttribute('data-name');
            if (focus) tab.focus();
        };
        tabs.forEach(function (tab, i) {
            tab.addEventListener('click', function () { selectTab(tab.getAttribute('data-tab')); });
            tab.addEventListener('keydown', function (e) {
                var d = e.key === 'ArrowRight' ? 1 : e.key === 'ArrowLeft' ? -1 : 0;
                if (!d) return;
                e.preventDefault();
                selectTab(tabs[(i + d + tabs.length) % tabs.length].getAttribute('data-tab'), true);
            });
        });
        Array.prototype.forEach.call(inner, function (b) { b.addEventListener('click', function () { selectTab(b.getAttribute('data-tab')); }); });
        document.addEventListener('transvia:tab', function (e) { selectTab(e.detail); });
    }

    // SSS akordeonu: düğme aria-expanded'ı ve panelin .open sınıfını birlikte değiştirir (Enter/Space düğmede yerleşik).
    Array.prototype.forEach.call(document.querySelectorAll('.faq-btn'), function (btn) {
        btn.addEventListener('click', function () {
            var open = btn.getAttribute('aria-expanded') !== 'true';
            btn.setAttribute('aria-expanded', open ? 'true' : 'false');
            var panel = document.getElementById(btn.getAttribute('aria-controls'));
            if (panel) panel.classList.toggle('open', open);
        });
    });

    // Teklif formu: "Teklif alın" bağlantısındaki paket seçiciye yazılır; gönderimde düğme kilitlenir (çift tık).
    document.addEventListener('transvia:plan', function (e) {
        Array.prototype.forEach.call(document.querySelectorAll('[data-plan-select]'), function (sel) { sel.value = e.detail; });
    });
    Array.prototype.forEach.call(document.querySelectorAll('form.quote'), function (form) {
        form.addEventListener('submit', function () {
            var btn = form.querySelector('button[type="submit"]');
            if (!btn) return;
            if (btn.disabled) return;
            setTimeout(function () { btn.disabled = true; btn.textContent = form.getAttribute('data-sending') || btn.textContent; }, 0);
        });
    });

    // Mobil menü.
    var toggle = document.querySelector('.menu-toggle');
    if (toggle) toggle.addEventListener('click', function () {
        var head = toggle.closest('.site-head');
        var open = head.classList.toggle('open');
        toggle.setAttribute('aria-expanded', open ? 'true' : 'false');
    });
})();
