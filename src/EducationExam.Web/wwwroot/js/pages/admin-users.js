(() => {
    'use strict';
    const { api, ui } = App;
    const esc = ui.escapeHtml;
    const PAGE_SIZE = 20;
    const $ = (id) => document.getElementById(id);

    const state = { search: '', role: '', isActive: '', page: 1 };
    let me;
    let editing = null; // null = create, otherwise the user detail being edited
    let resetTarget = null;
    const userModal = () => bootstrap.Modal.getOrCreateInstance($('userModal'));
    const resetModal = () => bootstrap.Modal.getOrCreateInstance($('resetModal'));

    function statusBadges(u) {
        let html = u.isActive ? '<span class="badge text-bg-success">Aktif</span>' : '<span class="badge text-bg-secondary">Pasif</span>';
        if (u.isLockedOut) html += ' <span class="badge text-bg-danger"><i class="bi bi-lock-fill me-1"></i>Kilitli</span>';
        return html;
    }

    function roleBadge(role) {
        return role === 'Admin' ? '<span class="badge text-bg-primary">Yönetici</span>' : '<span class="badge text-bg-light">Kullanıcı</span>';
    }

    function row(u) {
        const self = u.id === me.id;
        return `<tr class="${u.isActive ? '' : 'text-body-secondary'}">
            <td><div class="d-flex align-items-center gap-2">${ui.avatarHtml(u, 'md')}<div>
                <div class="fw-semibold">${esc(u.fullName)}${self ? ' <span class="badge text-bg-info">Sen</span>' : ''}</div><div class="small text-body-secondary">${esc(u.userName)}</div></div></div></td>
            <td>${roleBadge(u.role)}</td>
            <td>${statusBadges(u)}</td>
            <td class="d-none d-md-table-cell small">${u.lastLoginAt ? ui.formatDateTime(u.lastLoginAt) : '–'}</td>
            <td class="d-none d-lg-table-cell small">${ui.formatDateTime(u.createdAt)}</td>
            <td class="text-end text-nowrap">
                ${u.isLockedOut ? `<button type="button" class="btn btn-sm btn-outline-danger" data-action="unlock" data-id="${u.id}" title="Kilidi aç" aria-label="Kilidi aç"><i class="bi bi-unlock"></i></button>` : ''}
                <button type="button" class="btn btn-sm btn-outline-warning" data-action="reset" data-id="${u.id}" title="Şifre sıfırla" aria-label="Şifre sıfırla"><i class="bi bi-key"></i></button>
                <button type="button" class="btn btn-sm btn-outline-primary" data-action="edit" data-id="${u.id}" title="Düzenle" aria-label="Düzenle"><i class="bi bi-pencil"></i></button>
            </td>
        </tr>`;
    }

    let rowsById = new Map();

    async function load() {
        const rows = $('userRows');
        const params = new URLSearchParams({ page: state.page, pageSize: PAGE_SIZE });
        if (state.search) params.set('search', state.search);
        if (state.role) params.set('role', state.role);
        if (state.isActive) params.set('isActive', state.isActive);
        try {
            const result = await api.get(`/api/admin/users?${params}`);
            rowsById = new Map(result.items.map((u) => [u.id, u]));
            rows.innerHTML = result.items.length
                ? result.items.map(row).join('')
                : `<tr><td colspan="6">${ui.emptyState('people', 'Kullanıcı bulunamadı.')}</td></tr>`;
            $('pageInfo').textContent = result.totalCount ? `Toplam ${result.totalCount} kullanıcı` : '';
            $('pager').innerHTML = ui.pagerHtml(result.page, Math.max(1, Math.ceil(result.totalCount / result.pageSize)));
        } catch (e) {
            rows.innerHTML = `<tr><td colspan="6" class="text-danger text-center py-4">${esc(e.message)}</td></tr>`;
        }
    }

    function setMode(isCreate) {
        document.querySelectorAll('#userForm [data-create-only]').forEach((el) => el.classList.toggle('d-none', !isCreate));
        document.querySelectorAll('#userForm [data-edit-only]').forEach((el) => el.classList.toggle('d-none', isCreate));
        $('uUserName').readOnly = !isCreate;
        $('userModalTitle').textContent = isCreate ? 'Yeni kullanıcı' : 'Kullanıcıyı düzenle';
    }

    function openCreate() {
        editing = null;
        const form = $('userForm');
        form.reset();
        ui.clearErrors(form);
        setMode(true);
        userModal().show();
    }

    async function openEdit(id) {
        let u;
        try {
            u = await api.get(`/api/admin/users/${id}`);
        } catch (e) {
            return ui.toast(e.message, 'danger');
        }
        editing = u;
        const form = $('userForm');
        form.reset();
        ui.clearErrors(form);
        setMode(false);
        $('uUserName').value = u.userName;
        $('uFullName').value = u.fullName;
        $('uRole').value = u.role;
        $('uActive').checked = u.isActive;
        $('userAvatarBox').classList.toggle('d-none', !u.avatarUrl);
        $('userAvatar').innerHTML = ui.avatarHtml(u, 'lg');
        const info = [
            ['Oluşturma', ui.formatDateTime(u.createdAt)],
            ['Güncelleme', u.updatedAt ? ui.formatDateTime(u.updatedAt) : '–'],
            ['Son giriş', u.lastLoginAt ? ui.formatDateTime(u.lastLoginAt) : '–'],
            ['Hatalı giriş', u.failedLoginCount],
            ['Kilit bitişi', u.isLockedOut && u.lockoutEnd ? ui.formatDateTime(u.lockoutEnd) : '–'],
            ['Şifre değişimi', u.mustChangePassword ? 'Bekleniyor' : '–']
        ];
        $('userInfo').innerHTML = info.map(([k, v]) => `<dt class="col-5 fw-normal">${k}</dt><dd class="col-7 mb-1">${esc(v)}</dd>`).join('');
        userModal().show();
    }

    async function saveUser(v) {
        if (editing) {
            await api.put(`/api/admin/users/${editing.id}`, { fullName: v.fullName, role: v.role, isActive: v.isActive });
            ui.toast('Kullanıcı güncellendi.');
        } else {
            await api.post('/api/admin/users', {
                userName: v.userName, fullName: v.fullName, password: v.password, confirmPassword: v.confirmPassword,
                role: v.role, mustChangePassword: v.mustChangePassword
            });
            ui.toast('Kullanıcı oluşturuldu.');
        }
        userModal().hide();
        load();
    }

    function openReset(id) {
        const u = rowsById.get(id);
        if (!u) return;
        resetTarget = u;
        const form = $('resetForm');
        form.reset();
        ui.clearErrors(form);
        $('resetUser').textContent = `${u.fullName} (${u.userName})`;
        resetModal().show();
    }

    async function resetPassword(v) {
        await api.post(`/api/admin/users/${resetTarget.id}/reset-password`, {
            newPassword: v.newPassword, confirmNewPassword: v.confirmNewPassword, mustChangePassword: v.mustChangePassword
        });
        resetModal().hide();
        ui.toast('Şifre sıfırlandı.');
        load();
    }

    async function removeAvatar(button) {
        const u = editing;
        const ok = await ui.confirmDialog(`${u.fullName} kullanıcısının profil resmi kaldırılacak.`, { title: 'Profil resmi', okText: 'Kaldır' });
        if (!ok) return;
        ui.setBusy(button, true);
        try {
            await api.delete(`/api/admin/users/${u.id}/avatar`);
            u.avatarUrl = null;
            $('userAvatarBox').classList.add('d-none');
            ui.toast('Profil resmi kaldırıldı.');
            load();
        } catch (e) {
            ui.toast(e.message, 'danger');
        } finally {
            ui.setBusy(button, false);
        }
    }

    async function unlock(id, button) {
        ui.setBusy(button, true);
        try {
            await api.post(`/api/admin/users/${id}/unlock`);
            ui.toast('Hesap kilidi açıldı.');
            load();
        } catch (e) {
            ui.setBusy(button, false);
            ui.toast(e.message, 'danger');
        }
    }

    App.onReady((user) => {
        me = user;
        $('newUserButton').addEventListener('click', openCreate);
        ui.bindForm($('userForm'), saveUser);
        ui.bindForm($('resetForm'), resetPassword);
        $('userAvatarRemove').addEventListener('click', (e) => removeAvatar(e.currentTarget));
        $('userModal').addEventListener('shown.bs.modal', () => (editing ? $('uFullName') : $('uUserName')).focus());
        $('resetModal').addEventListener('shown.bs.modal', () => $('rPassword').focus());

        $('filterForm').addEventListener('submit', (e) => {
            e.preventDefault();
            state.search = $('fSearch').value.trim();
            state.role = $('fRole').value;
            state.isActive = $('fActive').value;
            state.page = 1;
            load();
        });
        ['fRole', 'fActive'].forEach((id) => $(id).addEventListener('change', () => $('filterForm').requestSubmit()));

        $('userRows').addEventListener('click', (e) => {
            const btn = e.target.closest('[data-action]');
            if (!btn) return;
            const id = Number(btn.dataset.id);
            if (btn.dataset.action === 'edit') openEdit(id);
            else if (btn.dataset.action === 'reset') openReset(id);
            else if (btn.dataset.action === 'unlock') unlock(id, btn);
        });
        ui.bindPager($('pager'), (p) => { state.page = p; load(); });
        load();
    });
})();
