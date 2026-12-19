/* Foodify lightweight interactive motion & UI helpers — zero layout thrashing */
(function () {
    'use strict';

    // 1. Sticky header subtle elevation on scroll (passive + rAF guarded)
    var header = document.getElementById('siteHeader');
    if (header) {
        var ticking = false;
        var updateHeader = function () {
            header.classList.toggle('is-scrolled', window.scrollY > 10);
            ticking = false;
        };
        window.addEventListener('scroll', function () {
            if (!ticking) {
                window.requestAnimationFrame(updateHeader);
                ticking = true;
            }
        }, { passive: true });
        updateHeader();
    }

    // 2. One-shot IntersectionObserver scroll reveals (GPU opacity + transform only)
    var prefersReduced = window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches;
    var revealEls = document.querySelectorAll('[data-reveal]');

    if (!prefersReduced && revealEls.length > 0 && 'IntersectionObserver' in window) {
        document.documentElement.classList.add('reveal-ready');
        var observer = new IntersectionObserver(function (entries) {
            entries.forEach(function (entry) {
                if (entry.isIntersecting) {
                    var delay = entry.target.getAttribute('data-reveal-delay');
                    if (delay) {
                        entry.target.style.transitionDelay = delay + 'ms';
                    }
                    entry.target.classList.add('is-visible');
                    observer.unobserve(entry.target);
                }
            });
        }, { threshold: 0.08, rootMargin: '0px 0px -24px 0px' });

        revealEls.forEach(function (el) {
            observer.observe(el);
        });
    }

    // 3. Interactive cooking ingredient checklist on recipe detail pages
    document.addEventListener('click', function (e) {
        var item = e.target.closest('.ingredient-check-item');
        if (!item) return;
        item.classList.toggle('is-checked');
        var checked = item.classList.contains('is-checked');
        item.setAttribute('aria-checked', checked ? 'true' : 'false');
    });
})();
