(() => {
    'use strict';
    const { api, ui } = App;
    const esc = ui.escapeHtml;
    const $ = (id) => document.getElementById(id);

    let tree = [];
    let byId = new Map();
    let editing = null; // null = create
    const modal = () => bootstrap.Modal.getOrCreateInstance($('categoryModal'));

    function index(nodes) {
        for (const n of nodes) {
            byId.set(n.id, n);
            index(n.children);
        }
    }

    function nodeHtml(c, depth) {
        const indent = depth ? `<span class="tree-indent" data-depth="${depth}"></span>` : '';
        return `<li class="list-group-item d-flex align-items-center gap-2 ${c.isActive ? '' : 'text-body-secondary'}">
                ${indent}<i class="bi ${c.children.length ? 'bi-folder2-open' : 'bi-folder2'} ${depth ? '' : 'text-primary'}"></i>
                <span class="flex-grow-1 ${depth ? '' : 'fw-semibold'}">${esc(c.name)}
                    ${c.isActive ? '' : '<span class="badge text-bg-secondary ms-1">Pasif</span>'}
                    <span class="small text-body-secondary ms-1">#${c.sortOrder}</span></span>
                <span class="badge rounded-pill text-bg-light" title="Yayında / toplam soru">${c.publishedQuestionCount} / ${c.totalQuestionCount}</span>
                <span class="text-nowrap">
                    <a class="btn btn-sm btn-outline-secondary" href="/admin/sorular?kategori=${c.id}" title="Sorular" aria-label="${esc(c.name)} soruları"><i class="bi bi-list-ul"></i></a>
                    <button type="button" class="btn btn-sm btn-outline-success" data-action="add" data-id="${c.id}" title="Alt kategori ekle" aria-label="${esc(c.name)} altına ekle"><i class="bi bi-plus-lg"></i></button>
                    <button type="button" class="btn btn-sm btn-outline-primary" data-action="edit" data-id="${c.id}" title="Düzenle" aria-label="${esc(c.name)} düzenle"><i class="bi bi-pencil"></i></button>
                    <button type="button" class="btn btn-sm btn-outline-danger" data-action="delete" data-id="${c.id}" title="Sil" aria-label="${esc(c.name)} sil"><i class="bi bi-trash"></i></button>
                </span>
            </li>${c.children.map((x) => nodeHtml(x, depth + 1)).join('')}`;
    }

    async function loadTree() {
        const list = $('categoryTree');
        try {
            tree = await api.get('/api/admin/categories');
            byId = new Map();
            index(tree);
            list.innerHTML = tree.length
                ? tree.map((c) => nodeHtml(c, 0)).join('')
                : `<li class="list-group-item">${ui.emptyState('folder-x', 'Henüz kategori yok. “Ana kategori” ile başlayın.')}</li>`;
            list.querySelectorAll('.tree-indent').forEach((el) => { el.style.width = `${Number(el.dataset.depth) * 1.5}rem`; });
        } catch (e) {
            list.innerHTML = `<li class="list-group-item text-danger text-center py-4">${esc(e.message)}</li>`;
        }
    }

    /** Parent options; when editing, the category itself and its descendants are excluded (no cycles). */
    function fillParents(excludeId) {
        const options = ['<option value="">— Yok (ana kategori) —</option>'];
        const walk = (nodes, depth) => {
            for (const n of nodes) {
                if (n.id === excludeId) continue;
                options.push(`<option value="${n.id}">${'  '.repeat(depth * 2)}${esc(n.name)}${n.isActive ? '' : ' (pasif)'}</option>`);
                walk(n.children, depth + 1);
            }
        };
        walk(tree, 0);
        $('cParent').innerHTML = options.join('');
    }

    function nextSortOrder(parentId) {
        const siblings = parentId ? byId.get(parentId)?.children || [] : tree;
        return siblings.length ? Math.min(10000, Math.max(...siblings.map((s) => s.sortOrder)) + 10) : 0;
    }

    function openModal(category, parentId) {
        editing = category;
        const form = $('categoryForm');
        form.reset();
        ui.clearErrors(form);
        fillParents(category?.id);
        $('categoryModalTitle').textContent = category ? 'Kategoriyi düzenle' : 'Yeni kategori';
        $('cParent').value = String((category ? category.parentId : parentId) ?? '');
        $('cName').value = category?.name ?? '';
        $('cSort').value = category ? category.sortOrder : nextSortOrder(parentId);
        $('cActive').checked = category ? category.isActive : true;
        modal().show();
    }

    async function save(v) {
        const body = {
            parentId: v.parentId ? Number(v.parentId) : null,
            name: v.name.trim(),
            sortOrder: v.sortOrder === '' ? 0 : Number(v.sortOrder),
            isActive: v.isActive
        };
        if (editing) await api.put(`/api/admin/categories/${editing.id}`, body);
        else await api.post('/api/admin/categories', body);
        modal().hide();
        ui.toast(editing ? 'Kategori güncellendi.' : 'Kategori eklendi.');
        loadTree();
    }

    async function remove(c) {
        const ok = await ui.confirmDialog(`“${c.name}” kategorisi kalıcı olarak silinecek. Bu işlem geri alınamaz.`, { title: 'Kategoriyi sil', okText: 'Sil' });
        if (!ok) return;
        try {
            await api.delete(`/api/admin/categories/${c.id}`);
            ui.toast('Kategori silindi.');
            loadTree();
        } catch (e) {
            ui.toast(e.message, 'danger');
        }
    }

    async function loadDifficulties() {
        const box = $('difficultyList');
        try {
            const levels = await api.get('/api/difficulty-levels');
            box.innerHTML = levels.map((d) => `
                <form class="row g-2 align-items-start mb-2" data-difficulty="${d.id}" novalidate>
                    <div class="col-6"><label class="visually-hidden" for="dName${d.id}">Ad</label>
                        <input class="form-control form-control-sm" id="dName${d.id}" name="name" value="${esc(d.name)}" maxlength="50" />
                        <div class="invalid-feedback"></div></div>
                    <div class="col-3"><label class="visually-hidden" for="dPoints${d.id}">Puan</label>
                        <input type="number" class="form-control form-control-sm" id="dPoints${d.id}" name="points" value="${d.points}" min="0.01" max="100" step="0.01" />
                        <div class="invalid-feedback"></div></div>
                    <div class="col-3 d-grid"><button type="submit" class="btn btn-sm btn-outline-primary">Kaydet</button></div>
                </form>`).join('') + '<div class="alert d-none mt-2" data-form-alert></div>';
            box.querySelectorAll('[data-difficulty]').forEach((form) => {
                ui.bindForm(form, async (v) => {
                    await api.put(`/api/admin/difficulty-levels/${form.dataset.difficulty}`, { name: v.name.trim(), points: Number(v.points) });
                    ui.toast('Zorluk seviyesi güncellendi.');
                });
            });
        } catch (e) {
            box.innerHTML = `<p class="text-danger small mb-0">${esc(e.message)}</p>`;
        }
    }

    App.onReady(() => {
        $('newRootButton').addEventListener('click', () => openModal(null, null));
        ui.bindForm($('categoryForm'), save);
        $('categoryModal').addEventListener('shown.bs.modal', () => $('cName').focus());
        $('categoryTree').addEventListener('click', (e) => {
            const btn = e.target.closest('[data-action]');
            if (!btn) return;
            const c = byId.get(Number(btn.dataset.id));
            if (!c) return;
            if (btn.dataset.action === 'add') openModal(null, c.id);
            else if (btn.dataset.action === 'edit') openModal(c, null);
            else if (btn.dataset.action === 'delete') remove(c);
        });
        loadTree();
        loadDifficulties();
    });
})();
