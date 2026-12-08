(() => {
    'use strict';
    const { api, ui } = App;
    const $ = (id) => document.getElementById(id);
    let me;

    function renderAvatarControls() {
        $('avatarRemove').classList.toggle('d-none', !me.avatarUrl);
        $('avatarPick').querySelector('span').textContent = me.avatarUrl ? 'Değiştir' : 'Resim yükle';
    }

    function updateUser(changes) {
        me = { ...me, ...changes };
        App.refreshUser(me);
        renderAvatarControls();
    }

    async function upload(file) {
        const pick = $('avatarPick');
        pick.classList.add('disabled');
        try {
            const data = new FormData();
            data.append('file', file);
            const result = await api.upload('/api/me/avatar', data);
            updateUser({ avatarUrl: result.avatarUrl });
            ui.toast('Profil resmin güncellendi.');
        } catch (e) {
            ui.toast(e.errors ? Object.values(e.errors).flat().join(' ') : e.message, 'danger');
        } finally {
            pick.classList.remove('disabled');
        }
    }

    async function remove(button) {
        const ok = await ui.confirmDialog('Profil resmin kaldırılacak.', { title: 'Profil resmi', okText: 'Kaldır' });
        if (!ok) return;
        ui.setBusy(button, true);
        try {
            await api.delete('/api/me/avatar');
            updateUser({ avatarUrl: null });
            ui.toast('Profil resmin kaldırıldı.');
        } catch (e) {
            ui.toast(e.message, 'danger');
        } finally {
            ui.setBusy(button, false);
        }
    }

    function bindTheme(user) {
        const radios = document.querySelectorAll('input[name=theme]');
        radios.forEach((r) => {
            r.checked = r.value === user.theme;
            r.addEventListener('change', async () => {
                radios.forEach((x) => (x.disabled = true));
                try {
                    await ui.saveTheme(r.value);
                    ui.toast('Tema tercihiniz kaydedildi.');
                } catch (e) {
                    ui.toast(e.message, 'danger');
                } finally {
                    radios.forEach((x) => (x.disabled = false));
                }
            });
        });
    }

    App.onReady((user) => {
        me = user;
        renderAvatarControls();
        $('avatarFile').addEventListener('change', (e) => {
            const file = e.target.files[0];
            e.target.value = '';
            if (file) upload(file);
        });
        $('avatarRemove').addEventListener('click', (e) => remove(e.currentTarget));
        bindTheme(user);
        loadBadges();
    });

    async function loadBadges() {
        const grid = $('badgeGrid');
        try {
            const b = await api.get('/api/badges/me');
            $('badgeSummary').innerHTML =
                `<i class="bi bi-fire streak-flame me-1"></i>Seri: <strong>${b.currentStreak}</strong> gün · En uzun: <strong>${b.bestStreak}</strong> gün · Çözülen soru: <strong>${ui.formatNumber(b.solvedCount)}</strong>`;
            grid.innerHTML = b.badges.map(ui.badgeHtml).join('');
            ui.applyWidths(grid);
        } catch (e) {
            grid.innerHTML = `<span class="text-danger small">${ui.escapeHtml(e.message)}</span>`;
        }
    }
})();
