(() => {
    'use strict';
    const { api, ui } = App;
    const esc = ui.escapeHtml;
    const $ = (id) => document.getElementById(id);

    let settings = [];

    function field(s) {
        const step = s.type === 'Integer' ? '1' : '0.01';
        const range = `${ui.formatNumber(s.min)} – ${ui.formatNumber(s.max)}${s.unit ? ' ' + esc(s.unit) : ''}`;
        return `<div class="col-md-6 col-xl-4">
            <label class="form-label" for="set_${esc(s.key)}">${esc(s.label)}</label>
            <div class="input-group has-validation">
                <input type="number" class="form-control" id="set_${esc(s.key)}" name="${esc(s.key)}" value="${esc(s.value)}"
                       min="${s.min}" max="${s.max}" step="${step}" required />
                ${s.unit ? `<span class="input-group-text">${esc(s.unit)}</span>` : ''}
                <div class="invalid-feedback"></div>
            </div>
            <div class="form-text">${s.description ? esc(s.description) + (/[.!?]$/.test(s.description) ? ' ' : '. ') : ''}Aralık: ${range}.${s.updatedAt ? ` Son değişiklik: ${ui.formatDateTime(s.updatedAt)}.` : ''}</div>
        </div>`;
    }

    function render() {
        const groups = new Map();
        settings.forEach((s) => {
            if (!groups.has(s.group)) groups.set(s.group, []);
            groups.get(s.group).push(s);
        });
        $('settingGroups').innerHTML = [...groups].map(([group, items]) => `
            <div class="card mb-3">
                <div class="card-header fw-semibold">${esc(group)}</div>
                <div class="card-body"><div class="row g-3">${items.map(field).join('')}</div></div>
            </div>`).join('') || ui.emptyState('gear', 'Ayar bulunamadı.');
        updateDirty();
    }

    /** Settings whose value differs from what the server sent. */
    function changes() {
        const values = {};
        settings.forEach((s) => {
            const input = document.getElementById(`set_${s.key}`);
            if (input && input.value.trim() !== '' && Number(input.value) !== Number(s.value)) values[s.key] = input.value.trim();
            else if (input && input.value.trim() === '') values[s.key] = '';
        });
        return values;
    }

    function updateDirty() {
        const n = Object.keys(changes()).length;
        $('saveSettings').disabled = n === 0;
        $('dirtyInfo').textContent = n ? `${n} ayar değişti` : '';
    }

    async function load() {
        settings = await api.get('/api/admin/settings');
        render();
    }

    App.onReady(async () => {
        try {
            await load();
        } catch (e) {
            $('settingGroups').innerHTML = `<div class="alert alert-danger">${esc(e.message)}</div>`;
            return;
        }
        $('settingsForm').addEventListener('input', updateDirty);
        ui.bindForm($('settingsForm'), async () => {
            const values = changes();
            if (!Object.keys(values).length) return;
            await api.put('/api/admin/settings', { values });
            ui.toast('Ayarlar kaydedildi.');
            await load();
            setTimeout(updateDirty); // bindForm re-enables the button after the handler
        });
        window.addEventListener('beforeunload', (e) => {
            if (Object.keys(changes()).length) e.preventDefault();
        });
    });
})();
