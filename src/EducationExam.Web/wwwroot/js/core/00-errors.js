// Reports uncaught JS errors to the API (dbo.Logs). First in the bundle so later code is covered.
// Capped per page, de-duplicated and batched; reporting failures are ignored (never loops).
(() => {
    'use strict';
    const MAX_PER_PAGE = 10;
    const seen = new Set();
    let queue = [];
    let sent = 0;
    let timer = 0;

    const ignored = (msg, stack) =>
        /^Script error\.?$/i.test(msg) ||
        /ResizeObserver loop/i.test(msg) ||
        /(chrome|moz|safari)-extension:\/\//i.test(stack || '');

    function flush() {
        timer = 0;
        if (!queue.length) return;
        const body = JSON.stringify({ entries: queue });
        queue = [];
        try {
            fetch('/api/client-logs', {
                method: 'POST',
                keepalive: true,
                credentials: 'same-origin',
                headers: { 'Content-Type': 'application/json' },
                body
            }).catch(() => { });
        } catch { /* ignore */ }
    }

    function report(message, stack) {
        const msg = String(message || '').slice(0, 1000);
        if (!msg || ignored(msg, stack) || sent >= MAX_PER_PAGE) return;
        const key = msg + '|' + (stack || '').slice(0, 200);
        if (seen.has(key)) return;
        seen.add(key);
        sent++;
        queue.push({
            source: 'browser',
            level: 'error',
            message: msg,
            url: location.pathname + location.search,
            stack: stack ? String(stack).slice(0, 4000) : null,
            userAgent: navigator.userAgent
        });
        if (!timer) timer = setTimeout(flush, 1000);
    }

    window.addEventListener('error', (e) => {
        if (!e.error && e.target && e.target !== window) return; // resource load errors (img/script 404) are in the server logs
        report(e.message, e.error?.stack || (e.filename ? `${e.filename}:${e.lineno}:${e.colno}` : null));
    });
    window.addEventListener('unhandledrejection', (e) => {
        const r = e.reason;
        // API errors were already logged by the API itself.
        if (r && r.name === 'ApiError') return;
        report(r?.message || String(r), r?.stack);
    });
    window.addEventListener('pagehide', flush);
})();
