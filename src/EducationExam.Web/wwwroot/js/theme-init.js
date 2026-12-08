/* Loaded in <head> before CSS so the saved theme is applied before the first paint (no flash). */
(function () {
    try {
        if (localStorage.getItem('ee.theme') === 'dark') document.documentElement.setAttribute('data-bs-theme', 'dark');
    } catch (e) { /* storage disabled */ }
})();