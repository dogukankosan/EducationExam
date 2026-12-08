/* Small UI helpers: escaping, dates (server sends Turkey local time without offset), toasts, forms, theme. */
(() => {
    'use strict';

    const App = (window.App = window.App || {});

    // Note: avoid `x => ({...})` object-literal arrow bodies; the minifier (NUglify) drops the parentheses.
    const HTML_ESCAPES = { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' };
    const escapeHtml = (value) => String(value ?? '').replace(/[&<>"']/g, (c) => HTML_ESCAPES[c]);

    /** "2026-12-08T11:48:53.123" -> "08.12.2026 11:48". No time zone conversion: values are already Turkey time. */
    function formatDateTime(value, withSeconds = false) {
        const m = /^(\d{4})-(\d{2})-(\d{2})T(\d{2}):(\d{2}):(\d{2})/.exec(value || '');
        if (!m) return '';
        return `${m[3]}.${m[2]}.${m[1]} ${m[4]}:${m[5]}${withSeconds ? ':' + m[6] : ''}`;
    }

    function formatDate(value) {
        const m = /^(\d{4})-(\d{2})-(\d{2})/.exec(value || '');
        return m ? `${m[3]}.${m[2]}.${m[1]}` : '';
    }

    const numberFormat = new Intl.NumberFormat('tr-TR', { maximumFractionDigits: 2 });
    const formatNumber = (n) => (n == null ? '' : numberFormat.format(n));

    const TOAST_ICONS = { success: 'check-circle', danger: 'x-circle', warning: 'exclamation-triangle', info: 'info-circle' };

    function toast(message, type = 'success') {
        const container = document.getElementById('toastContainer');
        if (!container) return;
        const icon = TOAST_ICONS[type] || 'info-circle';
        const el = document.createElement('div');
        el.className = `toast align-items-center text-bg-${type} border-0`;
        el.setAttribute('role', type === 'danger' ? 'alert' : 'status');
        el.setAttribute('aria-live', 'polite');
        el.innerHTML = `<div class="d-flex"><div class="toast-body"><i class="bi bi-${icon} me-2"></i>${escapeHtml(message)}</div>
            <button type="button" class="btn-close btn-close-white me-2 m-auto" data-bs-dismiss="toast" aria-label="Kapat"></button></div>`;
        container.appendChild(el);
        el.addEventListener('hidden.bs.toast', () => el.remove());
        bootstrap.Toast.getOrCreateInstance(el, { delay: type === 'danger' ? 6000 : 3500 }).show();
    }

    function setBusy(button, busy) {
        if (!button) return;
        if (busy) {
            button.dataset.label = button.innerHTML;
            button.disabled = true;
            button.innerHTML = `<span class="spinner-border spinner-border-sm me-2" aria-hidden="true"></span>${button.textContent.trim()}`;
        } else {
            button.disabled = false;
            if (button.dataset.label) button.innerHTML = button.dataset.label;
        }
    }

    function showAlert(form, message, type = 'danger') {
        const alert = form.closest('.card, form')?.querySelector('[data-form-alert]') || document.querySelector('[data-form-alert]');
        if (!alert) return toast(message, type);
        alert.className = `alert alert-${type}`;
        alert.textContent = message;
    }

    function clearErrors(form) {
        form.querySelectorAll('.is-invalid').forEach((el) => el.classList.remove('is-invalid'));
        const alert = form.closest('.card, form')?.querySelector('[data-form-alert]');
        if (alert) alert.className = 'alert d-none';
    }

    /** Maps API validation errors (keys like "NewPassword") to inputs by name; the rest go to the form alert. */
    function showErrors(form, error) {
        clearErrors(form);
        const leftovers = [];
        if (error?.errors) {
            for (const [key, messages] of Object.entries(error.errors)) {
                const input = [...form.elements].find((el) => el.name && el.name.toLowerCase() === key.toLowerCase());
                if (input) {
                    input.classList.add('is-invalid');
                    const feedback = input.parentElement.querySelector('.invalid-feedback');
                    if (feedback) feedback.textContent = messages.join(' ');
                } else leftovers.push(...messages);
            }
        }
        const firstInvalid = form.querySelector('.is-invalid');
        if (leftovers.length) showAlert(form, leftovers.join(' '));
        else if (!firstInvalid) showAlert(form, error?.message || 'Beklenmeyen bir hata oluştu.');
        firstInvalid?.focus();
    }

    function formValues(form) {
        const data = {};
        for (const el of form.elements) {
            if (!el.name || el.disabled || el.classList.contains('d-none')) continue;
            if (el.type === 'checkbox') data[el.name] = el.checked;
            else if (el.type === 'radio') { if (el.checked) data[el.name] = el.value; }
            else data[el.name] = el.value;
        }
        return data;
    }

    /** Wires a form: prevents double submit, shows a spinner and maps errors. handler(values) does the work. */
    function bindForm(form, handler) {
        form.addEventListener('submit', async (e) => {
            e.preventDefault();
            const button = form.querySelector('[type=submit]');
            if (button?.disabled) return;
            clearErrors(form);
            setBusy(button, true);
            try {
                await handler(formValues(form), form);
            } catch (err) {
                showErrors(form, err);
            } finally {
                setBusy(button, false);
            }
        });
    }

    function applyTheme(theme) {
        const value = String(theme || 'light').toLowerCase() === 'dark' ? 'dark' : 'light';
        document.documentElement.dataset.bsTheme = value;
        localStorage.setItem('ee.theme', value);
        const icon = document.querySelector('#themeToggle i');
        if (icon) icon.className = value === 'dark' ? 'bi bi-sun' : 'bi bi-moon-stars';
        return value;
    }

    async function saveTheme(theme) {
        const applied = applyTheme(theme);
        const apiValue = applied === 'dark' ? 'Dark' : 'Light';
        await App.api.put('/api/me/theme', { theme: apiValue });
        const user = App.auth.user;
        if (user) App.auth.saveUser({ ...user, theme: apiValue });
        return apiValue;
    }

    // Show/hide password buttons: <button data-toggle-password="inputId">
    document.addEventListener('click', (e) => {
        const btn = e.target.closest('[data-toggle-password]');
        if (!btn) return;
        const input = document.getElementById(btn.dataset.togglePassword);
        const show = input.type === 'password';
        input.type = show ? 'text' : 'password';
        btn.querySelector('i').className = show ? 'bi bi-eye-slash' : 'bi bi-eye';
        btn.setAttribute('aria-label', show ? 'Şifreyi gizle' : 'Şifreyi göster');
    });

    /** 754 -> "12 dk 34 sn" */
    function formatDuration(seconds) {
        const s = Math.max(0, Math.round(seconds || 0));
        const h = Math.floor(s / 3600);
        const m = Math.floor((s % 3600) / 60);
        const sec = s % 60;
        return (h ? `${h} sa ` : '') + (h || m ? `${m} dk ` : '') + `${sec} sn`;
    }

    /** 754 -> "12:34" (or "1:02:34") */
    function formatClock(seconds) {
        const s = Math.max(0, Math.floor(seconds));
        const h = Math.floor(s / 3600);
        const mm = String(Math.floor((s % 3600) / 60)).padStart(2, '0');
        const ss = String(s % 60).padStart(2, '0');
        return h ? `${h}:${mm}:${ss}` : `${mm}:${ss}`;
    }

    const EXAM_STATUS = {
        InProgress: ['Devam ediyor', 'warning'],
        Completed: ['Tamamlandı', 'success'],
        TimedOut: ['Süre doldu', 'secondary']
    };

    function examStatusBadge(status) {
        const [text, color] = EXAM_STATUS[status] || [status, 'secondary'];
        return `<span class="badge text-bg-${color}">${escapeHtml(text)}</span>`;
    }

    const EXAM_MODE = {
        Standard: ['Sınav', 'primary', 'stopwatch'],
        Practice: ['Pratik', 'info', 'lightbulb'],
        Review: ['Yanlışlarım', 'warning', 'arrow-repeat'],
        Mock: ['Deneme', 'dark', 'journal-text']
    };

    function examModeLabel(mode) {
        return (EXAM_MODE[mode] || [mode])[0];
    }

    function examModeBadge(mode) {
        const [text, color, icon] = EXAM_MODE[mode] || [mode, 'secondary', 'question'];
        return `<span class="badge text-bg-${color}-subtle border border-${color}-subtle text-${color}-emphasis"><i class="bi bi-${icon} me-1"></i>${escapeHtml(text)}</span>`;
    }
    /** CSP forbids style attributes in markup; widths are set from data-width after rendering. */
    function applyWidths(root) {
        (root || document).querySelectorAll('[data-width]').forEach((el) => {
            el.style.width = Math.max(0, Math.min(100, Number(el.dataset.width) || 0)) + '%';
        });
    }

    /** One badge tile (earned: colored with date; locked: grey with progress). */
    function badgeHtml(b) {
        const pct = b.target ? Math.round((b.progress * 100) / b.target) : 0;
        const foot = b.earned
            ? `<div class="badge-foot">${formatDate(b.earnedAt)}</div>`
            : b.target > 1
                ? `<div class="progress progress-thin mt-1" role="progressbar" aria-label="İlerleme" aria-valuenow="${pct}" aria-valuemin="0" aria-valuemax="100">
                       <div class="progress-bar" data-width="${pct}"></div></div>
                   <div class="badge-foot">${formatNumber(b.progress)} / ${formatNumber(b.target)}</div>`
                : '<div class="badge-foot">Henüz kazanılmadı</div>';
        return `<div class="badge-tile ${b.earned ? 'earned' : 'locked'}" title="${escapeHtml(b.description)}">
            <span class="badge-medal bm-${escapeHtml(b.color)}"><i class="bi bi-${escapeHtml(b.icon)}"></i></span>
            <div class="fw-semibold small mt-2">${escapeHtml(b.name)}</div>
            <div class="badge-desc">${escapeHtml(b.description)}</div>${foot}</div>`;
    }

    function emptyState(icon, text) {
        return `<div class="text-center text-body-secondary py-4"><i class="bi bi-${icon} fs-2 d-block mb-2"></i>${escapeHtml(text)}</div>`;
    }

    /** Pagination markup for a <ul class="pagination">; links carry data-page. */
    function pagerHtml(page, totalPages) {
        if (totalPages <= 1) return '';
        const item = (p, label, disabled, active) =>
            `<li class="page-item ${disabled ? 'disabled' : ''} ${active ? 'active' : ''}">
                <a class="page-link" href="#" data-page="${p}" ${active ? 'aria-current="page"' : ''}>${label}</a></li>`;
        const from = Math.max(1, page - 2);
        const to = Math.min(totalPages, page + 2);
        let html = item(page - 1, '‹', page === 1, false);
        for (let p = from; p <= to; p++) html += item(p, p, false, p === page);
        html += item(page + 1, '›', page === totalPages, false);
        return html;
    }

    /** Calls onPage(n) when an enabled pager link inside container is clicked. */
    function bindPager(container, onPage) {
        container.addEventListener('click', (e) => {
            const link = e.target.closest('[data-page]');
            if (!link) return;
            e.preventDefault();
            if (link.closest('.disabled, .active')) return;
            onPage(Number(link.dataset.page));
        });
    }

    /** Bootstrap confirm dialog. Resolves true when confirmed. */
    function confirmDialog(message, options = {}) {
        const { title = 'Onay', okText = 'Evet', okClass = 'btn-danger' } = options;
        return new Promise((resolve) => {
            const el = document.createElement('div');
            el.className = 'modal fade';
            el.tabIndex = -1;
            el.innerHTML = `<div class="modal-dialog modal-dialog-centered"><div class="modal-content">
                <div class="modal-header"><h2 class="modal-title fs-5">${escapeHtml(title)}</h2>
                    <button type="button" class="btn-close" data-bs-dismiss="modal" aria-label="Kapat"></button></div>
                <div class="modal-body">${escapeHtml(message)}</div>
                <div class="modal-footer"><button type="button" class="btn btn-secondary" data-bs-dismiss="modal">Vazgeç</button>
                    <button type="button" class="btn ${okClass}" data-ok>${escapeHtml(okText)}</button></div>
            </div></div>`;
            document.body.appendChild(el);
            let result = false;
            const modal = bootstrap.Modal.getOrCreateInstance(el);
            // Bootstrap ignores hide() while the show animation runs: remember the click and close once shown.
            let shown = false;
            el.addEventListener('shown.bs.modal', () => { shown = true; if (result) modal.hide(); });
            el.querySelector('[data-ok]').addEventListener('click', () => { result = true; if (shown) modal.hide(); });
            // Opened over another modal: lift this one and its backdrop above it.
            if (document.querySelector('.modal.show')) {
                el.style.zIndex = '1065';
                el.addEventListener('show.bs.modal', () => setTimeout(() => {
                    const backdrops = document.querySelectorAll('.modal-backdrop');
                    if (backdrops.length > 1) backdrops[backdrops.length - 1].style.zIndex = '1060';
                }));
            }
            el.addEventListener('hidden.bs.modal', () => { el.remove(); resolve(result); });
            modal.show();
        });
    }

    /** Profile picture, or initials on a color picked from the name. size: 'sm' | 'md' | 'lg' | 'xl'. */
    function avatarHtml(person, size = 'md') {
        const name = String(person?.fullName || person?.userName || '?').trim();
        if (person?.avatarUrl) {
            return `<img src="${escapeHtml(person.avatarUrl)}" class="avatar avatar-${size}" alt="" loading="lazy" />`;
        }
        const initials = name.split(/\s+/).filter(Boolean).slice(0, 2).map((w) => w[0].toLocaleUpperCase('tr-TR')).join('') || '?';
        let hash = 0;
        for (const ch of name) hash = (hash * 31 + ch.charCodeAt(0)) >>> 0;
        return `<span class="avatar avatar-${size} avatar-c${hash % 8}" aria-hidden="true">${escapeHtml(initials)}</span>`;
    }

    App.ui = {
        escapeHtml, formatDateTime, formatDate, formatNumber, formatDuration, formatClock, examStatusBadge, applyWidths, emptyState,
        toast, setBusy, showAlert, showErrors, clearErrors, bindForm, applyTheme, saveTheme, pagerHtml, bindPager, confirmDialog, avatarHtml, examModeBadge, examModeLabel, badgeHtml
    };
})();
