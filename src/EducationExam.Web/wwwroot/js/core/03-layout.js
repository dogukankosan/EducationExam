/* Page bootstrap: checks the session for protected pages, fills the navbar, then runs page code.
 * Page scripts register with App.onReady(fn); fn receives the current user (null on anonymous pages). */
(() => {
    'use strict';

    const App = (window.App = window.App || {});
    const handlers = [];
    let readyUser;
    let isReady = false;

    /** Re-renders user info in the navbar/page after a profile change (e.g. new avatar). */
    App.refreshUser = (user) => {
        App.auth.saveUser(user);
        fillUser(user);
    };

    App.onReady = (fn) => {
        if (isReady) fn(readyUser);
        else handlers.push(fn);
    };

    function fillUser(user) {
        document.querySelectorAll('[data-user-name]').forEach((el) => (el.textContent = user.fullName));
        document.querySelectorAll('[data-user-avatar]').forEach((el) => (el.innerHTML = App.ui.avatarHtml(user, el.dataset.userAvatar || 'sm')));
        document.querySelectorAll('[data-user-username]').forEach((el) => (el.textContent = user.userName));
        document.querySelectorAll('[data-user-role]').forEach((el) => (el.textContent = user.role === 'Admin' ? 'Yönetici' : 'Kullanıcı'));
        document.querySelectorAll('[data-admin-only]').forEach((el) => el.classList.toggle('d-none', user.role !== 'Admin'));
    }

    function markActiveNav() {
        const path = location.pathname;
        document.querySelectorAll('.navbar .nav-link[href]').forEach((a) => {
            const href = a.getAttribute('href');
            const active = href === '/' ? path === '/' : path === href || path.startsWith(href + '/');
            a.classList.toggle('active', active);
            if (active) a.setAttribute('aria-current', 'page');
        });
        document.querySelectorAll('.navbar .dropdown-item[href]').forEach((a) => {
            const href = a.getAttribute('href');
            // "/admin" (dashboard) is the parent of every admin page: match it exactly.
            if (path !== href && (href === '/admin' || !path.startsWith(href + '/'))) return;
            a.classList.add('active');
            a.setAttribute('aria-current', 'page');
            a.closest('.dropdown')?.querySelector('[data-admin-menu]')?.classList.add('active');
        });
    }

    /** Admin navbar: number of open question reports (non-blocking). */
    async function showOpenReports() {
        try {
            const { count } = await App.api.get('/api/admin/question-reports/open-count');
            document.querySelectorAll('[data-report-count]').forEach((el) => {
                el.textContent = count;
                el.classList.toggle('d-none', !count);
            });
        } catch { /* badge is optional */ }
    }

    App.refreshReportCount = showOpenReports;

    function run(user) {
        readyUser = user;
        isReady = true;
        document.body.classList.remove('auth-pending');
        for (const fn of handlers.splice(0)) {
            try { fn(user); } catch (e) { console.error(e); App.ui.toast('Sayfa yüklenirken bir hata oluştu.', 'danger'); }
        }
    }

    document.addEventListener('DOMContentLoaded', async () => {
        App.ui.applyTheme(localStorage.getItem('ee.theme'));
        const mode = document.body.dataset.auth || 'user';
        if (mode === 'anon') return run(null);

        let user;
        try {
            user = await App.auth.ensureSession();
        } catch (e) {
            document.body.classList.remove('auth-pending');
            document.querySelector('main').innerHTML =
                `<div class="alert alert-danger"><i class="bi bi-wifi-off me-2"></i>${App.ui.escapeHtml(e.message)}</div>`;
            return;
        }
        if (!user) return; // redirected to login

        if (user.mustChangePassword && location.pathname !== '/sifre-degistir') {
            location.href = '/sifre-degistir';
            return;
        }
        if (mode === 'admin' && user.role !== 'Admin') {
            location.href = '/hata/403';
            return;
        }

        App.ui.applyTheme(user.theme);
        fillUser(user);
        markActiveNav();

        document.getElementById('themeToggle')?.addEventListener('click', async () => {
            const next = document.documentElement.dataset.bsTheme === 'dark' ? 'Light' : 'Dark';
            try { await App.ui.saveTheme(next); } catch (e) { App.ui.toast(e.message, 'danger'); }
        });
        document.getElementById('logoutButton')?.addEventListener('click', () => App.auth.logout());
        if (user.role === 'Admin') showOpenReports();

        run(user);
    });
})();
