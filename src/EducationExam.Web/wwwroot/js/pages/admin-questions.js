(() => {
    'use strict';
    const { api, ui } = App;
    const esc = ui.escapeHtml;
    const PAGE_SIZE = 25;
    const $ = (id) => document.getElementById(id);

    const STATUS = { Draft: ['Taslak', 'secondary'], Published: ['Yayında', 'success'], Archived: ['Arşiv', 'warning'] };
    const SOURCE = { Manual: ['Elle', 'pencil'], Import: ['İçe aktarım', 'filetype-json'], Ai: ['Yapay zeka', 'robot'] };

    const state = { status: 'Draft', categoryId: '', sub: true, difficultyId: '', source: '', search: '', page: 1 };
    const selected = new Set();

    function readUrl() {
        const p = new URLSearchParams(location.search);
        const status = p.get('durum');
        state.status = status === 'tumu' ? '' : STATUS[status] ? status : 'Draft';
        state.categoryId = p.get('kategori') || '';
        state.sub = p.get('alt') !== '0';
        state.difficultyId = p.get('zorluk') || '';
        state.source = SOURCE[p.get('kaynak')] ? p.get('kaynak') : '';
        state.search = p.get('ara') || '';
        const page = Number(p.get('sayfa'));
        state.page = Number.isInteger(page) && page > 0 ? page : 1;
    }

    function writeUrl() {
        const p = new URLSearchParams();
        if (state.status !== 'Draft') p.set('durum', state.status || 'tumu');
        if (state.categoryId) p.set('kategori', state.categoryId);
        if (!state.sub) p.set('alt', '0');
        if (state.difficultyId) p.set('zorluk', state.difficultyId);
        if (state.source) p.set('kaynak', state.source);
        if (state.search) p.set('ara', state.search);
        if (state.page > 1) p.set('sayfa', state.page);
        history.replaceState(null, '', p.toString() ? `?${p}` : location.pathname);
    }

    function syncControls() {
        const tab = document.querySelector(`#statusTabs input[value="${state.status}"]`);
        if (tab) tab.checked = true;
        $('fCategory').value = state.categoryId;
        $('fSub').checked = state.sub;
        $('fDifficulty').value = state.difficultyId;
        $('fSource').value = state.source;
        $('fSearch').value = state.search;
    }

    function statusBadge(s) {
        const [text, color] = STATUS[s] || [s, 'secondary'];
        return `<span class="badge text-bg-${color}">${text}</span>`;
    }

    function row(q) {
        const [srcText, srcIcon] = SOURCE[q.source] || [q.source, 'question'];
        return `<tr>
            <td><input class="form-check-input" type="checkbox" data-select="${q.id}" ${selected.has(q.id) ? 'checked' : ''} aria-label="Soru ${q.id} seç" /></td>
            <td><a href="/admin/sorular/${q.id}" class="link-body-emphasis text-decoration-none text-break-anywhere">${esc(q.textPreview)}</a>
                <div class="small text-body-secondary">#${q.id} · <i class="bi bi-${srcIcon}" title="${srcText}"></i> ${srcText}${q.hasImage ? ' · <i class="bi bi-image" title="Görselli"></i>' : ''}
                <span class="d-md-none">· ${esc(q.categoryPath)}</span></div></td>
            <td class="d-none d-md-table-cell small">${esc(q.categoryPath)}</td>
            <td class="d-none d-sm-table-cell small">${esc(q.difficultyName)}</td>
            <td>${statusBadge(q.status)}</td>
            <td class="d-none d-lg-table-cell small">${ui.formatDateTime(q.createdAt)}</td>
            <td class="text-end text-nowrap">
                <a class="btn btn-sm btn-outline-primary" href="/admin/sorular/${q.id}" title="Düzenle" aria-label="Düzenle"><i class="bi bi-pencil"></i></a>
                <button type="button" class="btn btn-sm btn-outline-danger" data-delete="${q.id}" title="Sil" aria-label="Sil"><i class="bi bi-trash"></i></button>
            </td>
        </tr>`;
    }

    function updateSelection() {
        const n = selected.size;
        $('selectionInfo').textContent = n ? `${n} soru seçili` : 'Seçili soru yok';
        document.querySelectorAll('[data-bulk]').forEach((b) => { b.disabled = n === 0; });
        const boxes = [...document.querySelectorAll('[data-select]')];
        const checked = boxes.filter((b) => b.checked).length;
        $('selectAll').checked = boxes.length > 0 && checked === boxes.length;
        $('selectAll').indeterminate = checked > 0 && checked < boxes.length;
    }

    async function load() {
        writeUrl();
        const rows = $('questionRows');
        const p = new URLSearchParams({ page: state.page, pageSize: PAGE_SIZE, includeSubcategories: state.sub });
        if (state.status) p.set('status', state.status);
        if (state.categoryId) p.set('categoryId', state.categoryId);
        if (state.difficultyId) p.set('difficultyId', state.difficultyId);
        if (state.source) p.set('source', state.source);
        if (state.search) p.set('search', state.search);
        try {
            const result = await api.get(`/api/admin/questions?${p}`);
            rows.innerHTML = result.items.length
                ? result.items.map(row).join('')
                : `<tr><td colspan="7">${ui.emptyState('inbox', 'Bu filtreye uyan soru yok.')}</td></tr>`;
            $('pageInfo').textContent = result.totalCount ? `Toplam ${result.totalCount} soru` : '';
            $('pager').innerHTML = ui.pagerHtml(result.page, Math.max(1, Math.ceil(result.totalCount / result.pageSize)));
        } catch (e) {
            rows.innerHTML = `<tr><td colspan="7" class="text-danger text-center py-4">${esc(e.message)}</td></tr>`;
        }
        updateSelection();
    }

    function reload(resetPage = true) {
        if (resetPage) state.page = 1;
        selected.clear();
        load();
    }

    async function bulk(status, button) {
        const ids = [...selected];
        ui.setBusy(button, true);
        try {
            const r = await api.post('/api/admin/questions/status', { ids, status });
            ui.toast(`${r.updated} soru güncellendi.`);
            selected.clear();
            await load();
        } catch (e) {
            ui.toast(e.message, 'danger');
        } finally {
            ui.setBusy(button, false);
            updateSelection();
        }
    }

    async function remove(id) {
        const ok = await ui.confirmDialog(`#${id} numaralı soru kalıcı olarak silinecek. Bu işlem geri alınamaz.`, { title: 'Soruyu sil', okText: 'Sil' });
        if (!ok) return;
        try {
            await api.delete(`/api/admin/questions/${id}`);
            selected.delete(id);
            ui.toast('Soru silindi.');
            load();
        } catch (e) {
            ui.toast(e.message, 'danger');
        }
    }

    async function fillLookups() {
        const [tree, levels] = await Promise.all([api.get('/api/admin/categories'), api.get('/api/difficulty-levels')]);
        const options = [];
        const walk = (nodes, depth) => nodes.forEach((n) => {
            options.push(`<option value="${n.id}">${'  '.repeat(depth * 2)}${esc(n.name)}${n.isActive ? '' : ' (pasif)'}</option>`);
            walk(n.children, depth + 1);
        });
        walk(tree, 0);
        $('fCategory').insertAdjacentHTML('beforeend', options.join(''));
        $('fDifficulty').insertAdjacentHTML('beforeend', levels.map((d) => `<option value="${d.id}">${esc(d.name)}</option>`).join(''));
    }

    /* ---------- JSON import ---------- */

    function downloadJson(data, fileName) {
        const blob = new Blob([JSON.stringify(data, null, 2)], { type: 'application/json' });
        const a = document.createElement('a');
        a.href = URL.createObjectURL(blob);
        a.download = fileName;
        document.body.appendChild(a);
        a.click();
        a.remove();
        setTimeout(() => URL.revokeObjectURL(a.href), 1000);
    }

    function renderImportResult(r) {
        const issues = r.issues.length
            ? `<ul class="small mb-0 mt-2">${r.issues.slice(0, 50).map((i) =>
                `<li class="${i.isDuplicate ? 'text-body-secondary' : 'text-danger'}">${i.index + 1}. soru: ${esc(i.message)}</li>`).join('')}
               ${r.issues.length > 50 ? `<li>… ve ${r.issues.length - 50} sorun daha</li>` : ''}</ul>`
            : '';
        $('importResult').innerHTML = `<div class="alert ${r.imported ? 'alert-success' : 'alert-warning'} mb-0">
            <strong>${r.imported}</strong> soru taslak olarak eklendi, <strong>${r.skipped}</strong> soru atlandı (toplam ${r.received}).${issues}</div>`;
    }

    async function doImport() {
        const textarea = $('importText');
        $('importResult').innerHTML = '';
        let data;
        try {
            data = JSON.parse(textarea.value);
        } catch {
            throw new App.ApiError(400, { title: 'Geçersiz JSON', errors: { questions: ['JSON okunamadı. Biçimi kontrol edin.'] } });
        }
        const questions = Array.isArray(data) ? data : data?.questions;
        if (!Array.isArray(questions)) {
            throw new App.ApiError(400, { title: 'Geçersiz JSON', errors: { questions: ['"questions" dizisi bulunamadı.'] } });
        }
        const result = await api.post('/api/admin/questions/import', { questions });
        renderImportResult(result);
        if (result.imported) {
            state.status = 'Draft';
            syncControls();
            reload();
        }
    }

    App.onReady(async () => {
        readUrl();
        try {
            await fillLookups();
        } catch (e) {
            ui.toast(e.message, 'danger');
        }
        syncControls();

        $('statusTabs').addEventListener('change', (e) => { state.status = e.target.value; reload(); });
        $('filterForm').addEventListener('submit', (e) => {
            e.preventDefault();
            state.categoryId = $('fCategory').value;
            state.sub = $('fSub').checked;
            state.difficultyId = $('fDifficulty').value;
            state.source = $('fSource').value;
            state.search = $('fSearch').value.trim();
            reload();
        });
        ['fCategory', 'fSub', 'fDifficulty', 'fSource'].forEach((id) => $(id).addEventListener('change', () => $('filterForm').requestSubmit()));

        $('questionRows').addEventListener('change', (e) => {
            const box = e.target.closest('[data-select]');
            if (!box) return;
            const id = Number(box.dataset.select);
            if (box.checked) selected.add(id); else selected.delete(id);
            updateSelection();
        });
        $('questionRows').addEventListener('click', (e) => {
            const btn = e.target.closest('[data-delete]');
            if (btn) remove(Number(btn.dataset.delete));
        });
        $('selectAll').addEventListener('change', (e) => {
            document.querySelectorAll('[data-select]').forEach((b) => {
                b.checked = e.target.checked;
                const id = Number(b.dataset.select);
                if (b.checked) selected.add(id); else selected.delete(id);
            });
            updateSelection();
        });
        document.querySelectorAll('[data-bulk]').forEach((b) => b.addEventListener('click', () => bulk(b.dataset.bulk, b)));
        ui.bindPager($('pager'), (p) => { state.page = p; selected.clear(); load(); });

        $('importButton').addEventListener('click', () => {
            ui.clearErrors($('importForm'));
            $('importResult').innerHTML = '';
            bootstrap.Modal.getOrCreateInstance($('importModal')).show();
        });
        $('templateButton').addEventListener('click', async (e) => {
            const button = e.currentTarget;
            ui.setBusy(button, true);
            try {
                downloadJson(await api.get('/api/admin/questions/import-template'), 'soru-sablonu.json');
            } catch (err) {
                ui.toast(err.message, 'danger');
            } finally {
                ui.setBusy(button, false);
            }
        });
        $('importFile').addEventListener('change', async (e) => {
            const file = e.target.files[0];
            if (!file) return;
            if (file.size > 5 * 1024 * 1024) ui.toast('Dosya 5 MB’dan büyük olamaz.', 'danger');
            else $('importText').value = await file.text();
            e.target.value = '';
        });
        ui.bindForm($('importForm'), doImport);

        load();
    });
})();
