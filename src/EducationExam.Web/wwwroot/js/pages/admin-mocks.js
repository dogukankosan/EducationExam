(() => {
    'use strict';
    const { api, ui } = App;
    const esc = ui.escapeHtml;
    const $ = (id) => document.getElementById(id);
    const MAX_SECTIONS = 20;

    let templates = [];
    let categoryOptions = ''; // <option> list with full paths
    let editing = null; // null = create
    const modal = () => bootstrap.Modal.getOrCreateInstance($('templateModal'));

    function flatten(nodes, out = []) {
        for (const n of nodes) {
            out.push(n);
            flatten(n.children, out);
        }
        return out;
    }

    function card(t) {
        const sections = t.sections.map((s) => {
            const short = s.availableCount < s.questionCount;
            return `<li class="d-flex justify-content-between gap-2 ${short ? 'text-danger' : ''}">
                <span>${esc(s.name)} <span class="text-body-secondary">(${esc(s.categoryPath)})</span></span>
                <span class="text-nowrap">${s.questionCount} soru${short ? ` <i class="bi bi-exclamation-triangle" title="Yayında ${s.availableCount} soru var"></i>` : ''}</span></li>`;
        }).join('');
        const badges = (t.isActive ? '<span class="badge text-bg-success">Aktif</span>' : '<span class="badge text-bg-secondary">Pasif</span>') +
            (t.isReady ? '' : ' <span class="badge text-bg-danger" title="Bazı bölümlerde yeterli yayında soru yok">Soru yetersiz</span>');
        return `<div class="col-md-6 col-xl-4"><div class="card h-100 ${t.isActive ? '' : 'opacity-75'}">
            <div class="card-header d-flex justify-content-between align-items-center gap-2">
                <span class="fw-semibold">${esc(t.name)}</span><span>${badges}</span></div>
            <div class="card-body">
                ${t.description ? `<p class="small text-body-secondary">${esc(t.description)}</p>` : ''}
                <div class="small mb-2"><i class="bi bi-list-ol me-1"></i>${t.totalQuestions} soru · <i class="bi bi-stopwatch ms-1 me-1"></i>${t.durationMinutes} dk</div>
                <ul class="list-unstyled small mb-0 d-grid gap-1">${sections}</ul>
            </div>
            <div class="card-footer text-end">
                <button type="button" class="btn btn-sm btn-outline-danger" data-action="delete" data-id="${t.id}"><i class="bi bi-trash me-1"></i>Sil</button>
                <button type="button" class="btn btn-sm btn-outline-primary" data-action="edit" data-id="${t.id}"><i class="bi bi-pencil me-1"></i>Düzenle</button>
            </div></div></div>`;
    }

    async function load() {
        const list = $('templateList');
        try {
            templates = await api.get('/api/admin/mock-templates');
            list.innerHTML = templates.length
                ? templates.map(card).join('')
                : `<div class="col-12">${ui.emptyState('journal-text', 'Henüz deneme şablonu yok. "Yeni şablon" ile ekleyin.')}</div>`;
        } catch (e) {
            list.innerHTML = `<div class="col-12 alert alert-danger">${esc(e.message)}</div>`;
        }
    }

    function sectionRow(s) {
        // Mobile: boxed, name + remove on top, category + count below. md+: one line.
        return `<div class="row g-2 align-items-center section-row" data-section>
            <div class="col-10 col-md-4 order-1"><input class="form-control form-control-sm" data-field="name" maxlength="100" placeholder="Bölüm adı" aria-label="Bölüm adı" value="${esc(s?.name ?? '')}"></div>
            <div class="col-2 col-md-1 order-2 order-md-4 text-end"><button type="button" class="btn btn-sm btn-outline-danger" data-remove title="Bölümü kaldır" aria-label="Bölümü kaldır"><i class="bi bi-x-lg"></i></button></div>
            <div class="col-8 col-md-5 order-3 order-md-2"><select class="form-select form-select-sm" data-field="categoryId" aria-label="Kategori">${categoryOptions}</select></div>
            <div class="col-4 col-md-2 order-4 order-md-3"><div class="input-group input-group-sm"><input type="number" class="form-control" data-field="questionCount" min="1" max="200" aria-label="Soru sayısı" value="${s?.questionCount ?? 10}"><span class="input-group-text d-md-none">soru</span></div></div>
        </div>`;
    }

    function addSection(s) {
        const rows = $('sectionRows');
        if (rows.children.length >= MAX_SECTIONS) return;
        rows.insertAdjacentHTML('beforeend', sectionRow(s));
        const select = rows.lastElementChild.querySelector('[data-field=categoryId]');
        if (s?.categoryId) select.value = String(s.categoryId);
        updateTotal();
    }

    function updateTotal() {
        const total = [...document.querySelectorAll('#sectionRows [data-field=questionCount]')].reduce((sum, el) => sum + (Number(el.value) || 0), 0);
        $('tTotal').textContent = total;
        $('addSection').disabled = $('sectionRows').children.length >= MAX_SECTIONS;
        document.querySelectorAll('#sectionRows [data-remove]').forEach((b) => { b.disabled = $('sectionRows').children.length <= 1; });
    }

    function open(t) {
        editing = t || null;
        const form = $('templateForm');
        form.reset();
        ui.clearErrors(form);
        $('templateModalTitle').textContent = t ? 'Şablonu düzenle' : 'Yeni deneme şablonu';
        $('tName').value = t?.name ?? '';
        $('tDescription').value = t?.description ?? '';
        $('tDuration').value = t?.durationMinutes ?? 60;
        $('tActive').checked = t ? t.isActive : true;
        $('sectionRows').innerHTML = '';
        (t?.sections.length ? t.sections : [null]).forEach(addSection);
        modal().show();
    }

    async function save() {
        const sections = [...document.querySelectorAll('#sectionRows [data-section]')].map((row) => ({
            name: row.querySelector('[data-field=name]').value.trim(),
            categoryId: Number(row.querySelector('[data-field=categoryId]').value),
            questionCount: Number(row.querySelector('[data-field=questionCount]').value) || 0
        }));
        const body = {
            name: $('tName').value.trim(),
            description: $('tDescription').value.trim() || null,
            durationMinutes: Number($('tDuration').value) || 0,
            isActive: $('tActive').checked,
            sections
        };
        if (editing) await api.put(`/api/admin/mock-templates/${editing.id}`, body);
        else await api.post('/api/admin/mock-templates', body);
        modal().hide();
        ui.toast(editing ? 'Şablon güncellendi.' : 'Şablon oluşturuldu.');
        load();
    }

    async function remove(t, button) {
        const ok = await ui.confirmDialog(`"${t.name}" şablonu silinecek. Bu şablonla çözülmüş sınavlar varsa şablon silinmez, pasife alınır.`,
            { title: 'Şablonu sil', okText: 'Sil' });
        if (!ok) return;
        ui.setBusy(button, true);
        try {
            const r = await api.delete(`/api/admin/mock-templates/${t.id}`);
            ui.toast(r?.result === 'Deactivated' ? 'Şablon kullanıldığı için pasife alındı.' : 'Şablon silindi.');
            load();
        } catch (e) {
            ui.setBusy(button, false);
            ui.toast(e.message, 'danger');
        }
    }

    App.onReady(async () => {
        try {
            const tree = await api.get('/api/admin/categories');
            categoryOptions = flatten(tree).map((c) =>
                `<option value="${c.id}">${esc(c.path)}${c.isActive ? '' : ' (pasif)'} — ${c.publishedQuestionCount} soru</option>`).join('');
        } catch (e) {
            ui.toast(e.message, 'danger');
        }

        $('newTemplateButton').addEventListener('click', () => open(null));
        $('addSection').addEventListener('click', () => addSection(null));
        $('sectionRows').addEventListener('input', updateTotal);
        $('sectionRows').addEventListener('click', (e) => {
            const btn = e.target.closest('[data-remove]');
            if (!btn || $('sectionRows').children.length <= 1) return;
            btn.closest('[data-section]').remove();
            updateTotal();
        });
        ui.bindForm($('templateForm'), save);
        $('templateModal').addEventListener('shown.bs.modal', () => $('tName').focus());
        $('templateList').addEventListener('click', (e) => {
            const btn = e.target.closest('[data-action]');
            if (!btn) return;
            const t = templates.find((x) => x.id === Number(btn.dataset.id));
            if (!t) return;
            if (btn.dataset.action === 'edit') open(t);
            else remove(t, btn);
        });
        load();
    });
})();
