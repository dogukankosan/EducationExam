(() => {
    'use strict';
    const { api, ui } = App;
    const esc = ui.escapeHtml;
    const $ = (id) => document.getElementById(id);

    async function start(button, categoryIds) {
        ui.setBusy(button, true);
        try {
            const exam = await api.post('/api/exams', { mode: 'Review', categoryIds });
            location.href = `/sinav/${exam.id}`;
        } catch (e) {
            ui.setBusy(button, false);
            ui.toast(e.message, 'danger');
        }
    }

    App.onReady(async () => {
        let summary;
        let active;
        try {
            [summary, active] = await Promise.all([api.get('/api/exams/review-summary'), api.get('/api/exams/active')]);
        } catch (e) {
            $('reviewLoading').innerHTML = `<div class="alert alert-danger">${esc(e.message)}</div>`;
            return;
        }

        if (active) {
            $('activeExam').classList.remove('d-none');
            $('activeContinue').href = `/sinav/${active.id}`;
        }

        $('reviewTotal').textContent = summary.total;
        $('reviewAll').disabled = !summary.total || !!active;
        $('reviewCategories').innerHTML = summary.categories.length
            ? summary.categories.map((c) => `<li class="list-group-item d-flex justify-content-between align-items-center gap-2">
                <span>${esc(c.categoryPath)}</span>
                <span class="d-flex align-items-center gap-2"><span class="badge text-bg-warning rounded-pill">${c.count}</span>
                <button type="button" class="btn btn-sm btn-outline-warning" data-category="${c.categoryId}" ${active ? 'disabled' : ''}>Tekrar et</button></span>
              </li>`).join('')
            : `<li class="list-group-item">${ui.emptyState('emoji-smile', 'Tekrar edilecek yanlış soru yok. Harika!')}</li>`;

        $('reviewAll').addEventListener('click', (e) => start(e.currentTarget, []));
        $('reviewCategories').addEventListener('click', (e) => {
            const btn = e.target.closest('[data-category]');
            if (btn) start(btn, [Number(btn.dataset.category)]);
        });

        $('reviewLoading').classList.add('d-none');
        $('reviewView').classList.remove('d-none');
    });
})();
