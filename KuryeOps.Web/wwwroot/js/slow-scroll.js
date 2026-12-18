// Ortak yavaş kaydırma (Transvia sitesi). Sayfa içi bağlantılar a[data-scroll] ile işaretlenir.
// Sabit üst bar payı bırakılır, varınca hedef başlığa odak verilir; hareket azaltma açıksa anında gidilir.
// a[data-tab] varsa kaydırmadan önce "transvia:tab" olayı yayılır (panel önizleme sekmesi seçimi).
// a[data-plan] varsa "transvia:plan" olayı yayılır (teklif formundaki paket seçici).
(function () {
    'use strict';
    var DURATION = 1100;
    var reduce = function () {
        return window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches;
    };
    var easeInOutCubic = function (t) { return t < 0.5 ? 4 * t * t * t : 1 - Math.pow(-2 * t + 2, 3) / 2; };

    function headerOffset() {
        var head = document.querySelector('.site-head');
        if (!head) return 0;
        var pos = getComputedStyle(head).position;
        return pos === 'fixed' || pos === 'sticky' ? head.getBoundingClientRect().height + 12 : 12;
    }

    function focusTarget(el) {
        var heading = el.matches('h1,h2,h3') ? el : el.querySelector('h1,h2,h3') || el;
        if (!heading.hasAttribute('tabindex')) heading.setAttribute('tabindex', '-1');
        heading.focus({ preventScroll: true });
    }

    function slowScrollTo(target, durationMs, easing) {
        var el = typeof target === 'string' ? document.getElementById(target.replace(/^#/, '')) : target;
        if (!el) return Promise.resolve();
        var duration = durationMs || DURATION;
        var ease = easing || easeInOutCubic;
        var start = window.pageYOffset;
        var end = Math.max(0, el.getBoundingClientRect().top + start - headerOffset());
        if (reduce() || Math.abs(end - start) < 2) {
            window.scrollTo(0, end);
            focusTarget(el);
            return Promise.resolve();
        }
        return new Promise(function (resolve) {
            var t0 = null;
            function step(now) {
                if (t0 === null) t0 = now;
                var p = Math.min(1, (now - t0) / duration);
                window.scrollTo(0, start + (end - start) * ease(p));
                if (p < 1) requestAnimationFrame(step);
                else { focusTarget(el); resolve(); }
            }
            requestAnimationFrame(step);
        });
    }

    window.TransviaScroll = { slowScrollTo: slowScrollTo, easeInOutCubic: easeInOutCubic };

    function hashOf(a) {
        var url = new URL(a.getAttribute('href'), location.href);
        if (url.pathname !== location.pathname || !url.hash) return null;
        return url.hash.slice(1);
    }

    function announce(a) {
        if (a.dataset.tab) document.dispatchEvent(new CustomEvent('transvia:tab', { detail: a.dataset.tab }));
        if (a.dataset.plan) document.dispatchEvent(new CustomEvent('transvia:plan', { detail: a.dataset.plan }));
    }

    document.addEventListener('click', function (e) {
        if (e.defaultPrevented || e.button !== 0 || e.metaKey || e.ctrlKey || e.shiftKey || e.altKey) return;
        var a = e.target.closest('a[data-scroll]');
        if (!a) return;
        var id = hashOf(a);
        if (!id || !document.getElementById(id)) return; // başka sayfaya gidiyor: tarayıcı açar, varınca aşağıda kayar
        e.preventDefault();
        announce(a);
        history.pushState(null, '', '#' + id);
        slowScrollTo(id);
    });

    // Başka sayfadan /#bolum ile gelindiyse: tarayıcının zıplamasını geri al, yavaşça kay.
    window.addEventListener('load', function () {
        var id = location.hash.slice(1);
        var el = id && document.getElementById(id);
        if (!el) return;
        var params = new URLSearchParams(location.search);
        if (params.get('tab')) document.dispatchEvent(new CustomEvent('transvia:tab', { detail: params.get('tab') }));
        if (params.get('plan')) document.dispatchEvent(new CustomEvent('transvia:plan', { detail: params.get('plan') }));
        window.scrollTo(0, 0);
        setTimeout(function () { slowScrollTo(el); }, 60);
    });
})();
