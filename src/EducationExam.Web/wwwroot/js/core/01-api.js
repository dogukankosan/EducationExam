/* API client + session. All requests go to the same origin; the Web server proxies /api to the API.
 * Access token: localStorage (shared by tabs). Refresh token: HttpOnly cookie set by the API (not readable here).
 * Refresh calls are serialized across tabs with the Web Locks API, because the API rotates refresh tokens
 * and treats reuse of an old one as theft. */
(() => {
    'use strict';

    const App = (window.App = window.App || {});
    const KEYS = { token: 'ee.token', exp: 'ee.tokenExp', user: 'ee.user', theme: 'ee.theme' };
    const REFRESH_MARGIN_MS = 30_000;

    class ApiError extends Error {
        constructor(status, problem) {
            super(problem?.title || (status === 0 ? 'Sunucuya ulaşılamadı. İnternet bağlantınızı kontrol edin.' : 'Beklenmeyen bir hata oluştu.'));
            this.name = 'ApiError';
            this.status = status;
            this.code = problem?.code || null;
            this.errors = problem?.errors || null;
        }
    }

    const store = {
        get token() { return localStorage.getItem(KEYS.token); },
        get expiresAt() { return Number(localStorage.getItem(KEYS.exp) || 0); },
        get user() {
            try { return JSON.parse(localStorage.getItem(KEYS.user)); } catch { return null; }
        },
        saveAuth(auth) {
            localStorage.setItem(KEYS.token, auth.accessToken);
            localStorage.setItem(KEYS.exp, String(Date.parse(auth.accessTokenExpiresAt)));
            this.saveUser(auth.user);
        },
        saveUser(user) {
            localStorage.setItem(KEYS.user, JSON.stringify(user));
            if (user?.theme) localStorage.setItem(KEYS.theme, user.theme.toLowerCase());
        },
        clear() {
            localStorage.removeItem(KEYS.token);
            localStorage.removeItem(KEYS.exp);
            localStorage.removeItem(KEYS.user);
        }
    };

    async function parseBody(res) {
        const text = await res.text();
        if (!text) return null;
        try { return JSON.parse(text); } catch { return null; }
    }

    function withLock(fn) {
        return navigator.locks?.request ? navigator.locks.request('ee-refresh', fn) : fn();
    }

    let pendingRefresh = null;

    /** Gets a new access token using the refresh cookie. Returns false when the session is over. */
    function refresh() {
        if (pendingRefresh) return pendingRefresh;
        const tokenBefore = store.token;
        pendingRefresh = withLock(async () => {
            // Another tab may have refreshed while we waited for the lock.
            if (store.token && store.token !== tokenBefore && store.expiresAt - Date.now() > REFRESH_MARGIN_MS) return true;
            try {
                const res = await fetch('/api/auth/refresh', {
                    method: 'POST',
                    credentials: 'same-origin',
                    headers: { 'Content-Type': 'application/json', Accept: 'application/json' },
                    body: '{}'
                });
                if (!res.ok) {
                    store.clear();
                    return false;
                }
                store.saveAuth(await res.json());
                return true;
            } catch {
                return false;
            }
        }).finally(() => { pendingRefresh = null; });
        return pendingRefresh;
    }

    function safeReturnUrl(url) {
        return typeof url === 'string' && url.startsWith('/') && !url.startsWith('//') && !url.startsWith('/\\') ? url : '/';
    }

    function redirectToLogin() {
        if (location.pathname === '/giris') return;
        location.href = '/giris?r=' + encodeURIComponent(location.pathname + location.search);
    }

    /** Sends a request; retries once after refreshing on 401. Throws ApiError on failure. */
    async function request(method, url, body, options = {}) {
        const anonymous = !!options.anonymous;
        if (!anonymous && store.token && store.expiresAt - Date.now() < REFRESH_MARGIN_MS) await refresh();

        const send = () => {
            const headers = { Accept: 'application/json' };
            if (!anonymous && store.token) headers.Authorization = 'Bearer ' + store.token;
            let payload;
            if (body instanceof FormData) payload = body;
            else if (body !== undefined) {
                headers['Content-Type'] = 'application/json';
                payload = JSON.stringify(body);
            }
            return fetch(url, { method, headers, body: payload, credentials: 'same-origin', signal: options.signal });
        };

        let res;
        try {
            res = await send();
            if (res.status === 401 && !anonymous) {
                if (await refresh()) res = await send();
                else {
                    redirectToLogin();
                    throw new ApiError(401, { title: 'Oturumunuz sona erdi. Lütfen tekrar giriş yapın.' });
                }
            }
        } catch (e) {
            if (e instanceof ApiError || e.name === 'AbortError') throw e;
            throw new ApiError(0, null);
        }

        if (res.ok) return res.status === 204 ? null : parseBody(res);

        const problem = await parseBody(res);
        if (res.status === 403 && problem?.code === 'password_change_required' && location.pathname !== '/sifre-degistir') {
            location.href = '/sifre-degistir';
        }
        throw new ApiError(res.status, problem);
    }

    const api = {
        get: (url, options) => request('GET', url, undefined, options),
        post: (url, body, options) => request('POST', url, body ?? {}, options),
        put: (url, body, options) => request('PUT', url, body ?? {}, options),
        delete: (url, options) => request('DELETE', url, undefined, options),
        upload: (url, formData, options) => request('POST', url, formData, options)
    };

    const auth = {
        get user() { return store.user; },

        async login(userName, password) {
            const result = await request('POST', '/api/auth/login', { userName, password }, { anonymous: true });
            store.saveAuth(result);
            return result.user;
        },

        async logout() {
            try {
                await fetch('/api/auth/logout', {
                    method: 'POST', credentials: 'same-origin', headers: { 'Content-Type': 'application/json' }, body: '{}'
                });
            } catch { /* offline: local sign-out still happens */ }
            store.clear();
            location.href = '/giris';
        },

        /** Makes sure there is a valid session (refreshing from the cookie if needed) and returns the current user. */
        async ensureSession() {
            if (!store.token && !(await refresh())) {
                redirectToLogin();
                return null;
            }
            try {
                const user = await api.get('/api/auth/me');
                store.saveUser(user);
                return user;
            } catch (e) {
                if (e.status === 401) redirectToLogin();
                throw e;
            }
        },

        /** Local sign-out after the server has already ended the session (e.g. password change). */
        clearLocal: () => store.clear(),
        saveUser: (user) => store.saveUser(user),
        safeReturnUrl
    };

    // Signing out in one tab signs out the others.
    window.addEventListener('storage', (e) => {
        if (e.key === KEYS.token && !e.newValue && document.body?.dataset.auth !== 'anon') redirectToLogin();
    });

    App.ApiError = ApiError;
    App.api = api;
    App.auth = auth;
})();
