(() => {
    'use strict';
    const { api, ui } = App;
    const esc = ui.escapeHtml;
    const $ = (id) => document.getElementById(id);

    let presets = [];
    let providers = [];
    let editing = null; // null = create
    const modal = () => bootstrap.Modal.getOrCreateInstance($('providerModal'));
    const presetOf = (type) => presets.find((p) => p.type === type);

    function statusCell(p) {
        let html = p.isActive ? '<span class="badge text-bg-success">Aktif</span>' : '<span class="badge text-bg-secondary">Pasif</span>';
        if (p.lastError) {
            html += `<div class="small text-danger text-break-anywhere mt-1" title="${esc(p.lastError)}"><i class="bi bi-exclamation-triangle me-1"></i>${esc(p.lastError.length > 80 ? p.lastError.slice(0, 80) + '…' : p.lastError)}
                <span class="text-body-secondary">(${ui.formatDateTime(p.lastErrorAt)})</span></div>`;
        }
        return html;
    }

    function row(p) {
        const preset = presetOf(p.providerType);
        return `<tr class="${p.isActive ? '' : 'text-body-secondary'}">
            <td class="text-center fw-semibold">${p.priority}</td>
            <td><div class="fw-semibold">${esc(p.name)}</div>
                <div class="small text-body-secondary">${esc(preset?.displayName || p.providerType)} · <span class="font-monospace">${esc(p.model)}</span>${p.isCustomBaseUrl ? ' · <i class="bi bi-link-45deg" title="Özel adres"></i>' : ''}</div></td>
            <td class="d-none d-md-table-cell font-monospace small">${p.hasApiKey ? esc(p.apiKeyHint || '••••') : '<span class="text-danger">Yok</span>'}</td>
            <td>${statusCell(p)}</td>
            <td class="d-none d-lg-table-cell small">${p.lastUsedAt ? ui.formatDateTime(p.lastUsedAt) : '–'}</td>
            <td class="text-end text-nowrap">
                <button type="button" class="btn btn-sm btn-outline-success" data-action="test" data-id="${p.id}" title="Bağlantıyı test et"><i class="bi bi-lightning-charge"></i> Test</button>
                <button type="button" class="btn btn-sm btn-outline-primary" data-action="edit" data-id="${p.id}" title="Düzenle" aria-label="Düzenle"><i class="bi bi-pencil"></i></button>
                <button type="button" class="btn btn-sm btn-outline-danger" data-action="delete" data-id="${p.id}" title="Sil" aria-label="Sil"><i class="bi bi-trash"></i></button>
            </td>
        </tr>`;
    }

    async function loadProviders() {
        const rows = $('providerRows');
        try {
            providers = await api.get('/api/admin/ai-providers');
            rows.innerHTML = providers.length
                ? providers.map(row).join('')
                : `<tr><td colspan="6">${ui.emptyState('plug', 'Henüz sağlayıcı yok. Soru üretmek için en az bir sağlayıcı ekleyin.')}</td></tr>`;
        } catch (e) {
            rows.innerHTML = `<tr><td colspan="6" class="text-danger text-center py-4">${esc(e.message)}</td></tr>`;
        }
    }

    function showPresetHelp(type, applyDefaults) {
        const preset = presetOf(type);
        if (!preset) return;
        $('pKeyLink').innerHTML = `Anahtar almak için: <a href="${esc(preset.keyUrl)}" target="_blank" rel="noopener noreferrer">${esc(preset.keyUrl)}</a>`;
        $('pBaseUrl').placeholder = preset.baseUrl;
        $('pModel').placeholder = preset.suggestedModel;
        if (applyDefaults) {
            $('pModel').value = preset.suggestedModel;
            if (!editing) $('pName').value = preset.displayName;
        }
    }

    function openModal(p) {
        editing = p;
        const form = $('providerForm');
        form.reset();
        ui.clearErrors(form);
        $('providerModalTitle').textContent = p ? 'Sağlayıcıyı düzenle' : 'Sağlayıcı ekle';
        if (p) {
            $('pType').value = p.providerType;
            $('pName').value = p.name;
            $('pModel').value = p.model;
            $('pBaseUrl').value = p.isCustomBaseUrl ? p.baseUrl : '';
            $('pPriority').value = p.priority;
            $('pActive').checked = p.isActive;
            $('pKeyHint').textContent = p.hasApiKey ? `Kayıtlı anahtar: ${p.apiKeyHint || '••••'}. Değiştirmek istemiyorsanız boş bırakın.` : 'Kayıtlı anahtar yok.';
            showPresetHelp(p.providerType, false);
        } else {
            $('pType').value = presets[0]?.type || '';
            $('pPriority').value = providers.length ? Math.min(1000, Math.max(...providers.map((x) => x.priority)) + 10) : 10;
            $('pKeyHint').textContent = 'Anahtar şifrelenerek saklanır.';
            showPresetHelp($('pType').value, true);
        }
        modal().show();
    }

    async function save(v) {
        const body = {
            name: v.name.trim(),
            providerType: v.providerType,
            model: v.model.trim(),
            baseUrl: v.baseUrl.trim() || null,
            apiKey: v.apiKey.trim() || null,
            priority: v.priority === '' ? 0 : Number(v.priority),
            isActive: v.isActive
        };
        if (editing) await api.put(`/api/admin/ai-providers/${editing.id}`, body);
        else await api.post('/api/admin/ai-providers', body);
        modal().hide();
        ui.toast(editing ? 'Sağlayıcı güncellendi.' : 'Sağlayıcı eklendi.');
        loadProviders();
    }

    async function test(p, button) {
        ui.setBusy(button, true);
        try {
            const r = await api.post(`/api/admin/ai-providers/${p.id}/test`);
            ui.toast(`${p.name}: ${r.message} (${ui.formatNumber(r.elapsedMs / 1000)} sn)`, r.success ? 'success' : 'danger');
            loadProviders();
        } catch (e) {
            ui.toast(e.message, 'danger');
            ui.setBusy(button, false);
        }
    }

    async function remove(p) {
        const ok = await ui.confirmDialog(`“${p.name}” sağlayıcısı ve kayıtlı API anahtarı kalıcı olarak silinecek.`, { title: 'Sağlayıcıyı sil', okText: 'Sil' });
        if (!ok) return;
        try {
            await api.delete(`/api/admin/ai-providers/${p.id}`);
            ui.toast('Sağlayıcı silindi.');
            loadProviders();
        } catch (e) {
            ui.toast(e.message, 'danger');
        }
    }

    /* ---------- Generation ---------- */

    async function fillLookups() {
        const [tree, levels] = await Promise.all([api.get('/api/admin/categories'), api.get('/api/difficulty-levels')]);
        const options = [];
        const walk = (nodes, depth) => nodes.forEach((n) => {
            options.push(`<option value="${n.id}">${'  '.repeat(depth * 2)}${esc(n.name)}${n.isActive ? '' : ' (pasif)'}</option>`);
            walk(n.children, depth + 1);
        });
        walk(tree, 0);
        $('gCategory').insertAdjacentHTML('beforeend', options.join(''));
        $('gDifficulty').insertAdjacentHTML('beforeend', levels.map((d) => `<option value="${d.id}">${esc(d.name)}</option>`).join(''));
    }

    function renderResult(r) {
        const attempts = r.attempts.map((a) => `<li class="${a.success ? 'text-success' : 'text-danger'}">
                <i class="bi bi-${a.success ? 'check-circle' : 'x-circle'} me-1"></i>${esc(a.provider)} (<span class="font-monospace">${esc(a.model)}</span>)
                — ${a.success ? 'başarılı' : esc(a.error || 'hata')} · ${ui.formatNumber(a.elapsedMs / 1000)} sn</li>`).join('');
        const issues = r.issues.length
            ? `<div class="small fw-semibold mt-2">Atlanan sorular</div><ul class="small mb-0">${r.issues.map((i) =>
                `<li class="${i.isDuplicate ? 'text-body-secondary' : 'text-danger'}">${i.index + 1}. soru: ${esc(i.message)}</li>`).join('')}</ul>`
            : '';
        const ok = r.created > 0;
        $('generateResult').innerHTML = `<div class="alert ${ok ? 'alert-success' : 'alert-warning'} mb-0">
            ${ok ? `<strong>${r.created}</strong> soru taslak olarak eklendi${r.provider ? ` (${esc(r.provider)})` : ''}.` : 'Soru eklenemedi.'}
            İstenen ${r.requested}, gelen ${r.received}, atlanan ${r.skipped}.
            ${ok ? '<a class="alert-link ms-1" href="/admin/sorular?kaynak=Ai">Onay bekleyenlere git</a>' : ''}
            ${attempts ? `<ul class="list-unstyled small mb-0 mt-2">${attempts}</ul>` : ''}${issues}</div>`;
    }

    async function generate(v) {
        $('generateResult').innerHTML = '';
        const result = await api.post('/api/admin/questions/generate', {
            categoryId: Number(v.categoryId) || 0,
            difficultyId: Number(v.difficultyId) || 0,
            count: Number(v.count) || 0,
            topic: v.topic.trim() || null
        });
        renderResult(result);
        loadProviders();
    }

    App.onReady(async () => {
        try {
            [presets] = await Promise.all([api.get('/api/admin/ai-providers/presets'), fillLookups()]);
        } catch (e) {
            ui.toast(e.message, 'danger');
        }
        $('pType').innerHTML = presets.map((p) => `<option value="${esc(p.type)}">${esc(p.displayName)}</option>`).join('');
        $('pType').addEventListener('change', (e) => showPresetHelp(e.target.value, true));

        $('newProviderButton').addEventListener('click', () => openModal(null));
        ui.bindForm($('providerForm'), save);
        $('providerModal').addEventListener('shown.bs.modal', () => $('pName').focus());
        $('providerRows').addEventListener('click', (e) => {
            const btn = e.target.closest('[data-action]');
            if (!btn) return;
            const p = providers.find((x) => x.id === Number(btn.dataset.id));
            if (!p) return;
            if (btn.dataset.action === 'test') test(p, btn);
            else if (btn.dataset.action === 'edit') openModal(p);
            else if (btn.dataset.action === 'delete') remove(p);
        });
        ui.bindForm($('generateForm'), generate);
        loadProviders();
    });
})();
