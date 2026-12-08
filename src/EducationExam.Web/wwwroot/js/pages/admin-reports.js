(() => {
    'use strict';
    const { api, ui } = App;
    const esc = ui.escapeHtml;
    const PAGE_SIZE = 20;

    const REASON = {
        WrongAnswer: 'Cevap anahtarı yanlış',
        TextError: 'Metinde hata',
        WrongExplanation: 'Çözüm hatalı',
        ImageProblem: 'Görsel sorunu',
        Other: 'Diğer'
    };
    const STATUS = {
        Open: ['Açık', 'warning'],
        Resolved: ['Çözüldü', 'success'],
        Rejected: ['Reddedildi', 'secondary']
    };

    const state = { status: 'Open', page: 1 };
    let items = [];
    let closing = null; // { report, status }

    function card(r) {
        const [label, color] = STATUS[r.status] || STATUS.Open;
        const others = r.status === 'Open' && r.openCountForQuestion > 1
            ? `<span class="badge text-bg-danger ms-2" title="Bu soru için açık bildirim sayısı">${r.openCountForQuestion} açık bildirim</span>` : '';
        const actions = r.status === 'Open'
            ? `<button type="button" class="btn btn-sm btn-success" data-close="Resolved" data-id="${r.id}"><i class="bi bi-check-lg me-1"></i>Çözüldü</button>
               <button type="button" class="btn btn-sm btn-outline-secondary" data-close="Rejected" data-id="${r.id}"><i class="bi bi-x-lg me-1"></i>Reddet</button>`
            : `<span class="small text-body-secondary">${esc(r.resolvedByUserName || '')} · ${ui.formatDateTime(r.resolvedAt)}</span>`;
        return `<div class="card border-${color}-subtle">
            <div class="card-header d-flex flex-wrap justify-content-between align-items-center gap-2">
                <span><span class="badge text-bg-${color}">${label}</span>
                    <span class="fw-semibold ms-2">${esc(REASON[r.reason] || r.reason)}</span>${others}</span>
                <span class="small text-body-secondary">${esc(r.fullName)} (${esc(r.userName)}) · ${ui.formatDateTime(r.createdAt)}</span>
            </div>
            <div class="card-body">
                <div class="small text-body-secondary mb-1">Soru #${r.questionId} · ${esc(r.categoryPath)}${r.questionStatus !== 'Published' ? ` · <span class="badge text-bg-light border">${esc(r.questionStatus)}</span>` : ''}</div>
                <div class="question-text mb-2">${esc(r.questionText)}</div>
                ${r.note ? `<div class="alert alert-warning py-2 mb-2"><i class="bi bi-chat-left-quote me-2"></i>${esc(r.note)}</div>` : ''}
                ${r.adminNote ? `<div class="alert alert-light border py-2 mb-2"><i class="bi bi-person-gear me-2"></i>${esc(r.adminNote)}</div>` : ''}
                <div class="d-flex flex-wrap justify-content-between align-items-center gap-2">
                    <div class="d-flex gap-2">
                        <a class="btn btn-sm btn-outline-primary" href="/admin/sorular/${r.questionId}"><i class="bi bi-pencil me-1"></i>Soruyu düzenle</a>
                        ${r.examId ? `<a class="btn btn-sm btn-outline-secondary" href="/sinav/${r.examId}/sonuc"><i class="bi bi-box-arrow-up-right me-1"></i>Sınav</a>` : ''}
                    </div>
                    <div class="d-flex gap-2 align-items-center">${actions}</div>
                </div>
            </div>
        </div>`;
    }

    async function load() {
        const list = document.getElementById('reportList');
        const qs = new URLSearchParams({ page: state.page, pageSize: PAGE_SIZE });
        if (state.status) qs.set('status', state.status);
        try {
            const result = await api.get(`/api/admin/question-reports?${qs}`);
            items = result.items;
            list.innerHTML = items.length ? items.map(card).join('') : ui.emptyState('inbox', 'Bu durumda bildirim yok.');
            document.getElementById('reportPager').innerHTML = ui.pagerHtml(result.page, Math.ceil(result.totalCount / result.pageSize));
        } catch (e) {
            list.innerHTML = `<div class="alert alert-danger">${esc(e.message)}</div>`;
        }
    }

    App.onReady(() => {
        const modalEl = document.getElementById('closeModal');
        const modal = bootstrap.Modal.getOrCreateInstance(modalEl);
        const form = document.getElementById('closeForm');

        document.getElementById('statusTabs').addEventListener('change', (e) => {
            state.status = e.target.value;
            state.page = 1;
            load();
        });
        ui.bindPager(document.getElementById('reportPager'), (page) => { state.page = page; load(); });

        document.getElementById('reportList').addEventListener('click', (e) => {
            const button = e.target.closest('[data-close]');
            if (!button) return;
            const report = items.find((x) => x.id === Number(button.dataset.id));
            closing = { report, status: button.dataset.close };
            const resolve = closing.status === 'Resolved';
            document.getElementById('closeModalTitle').textContent = resolve ? 'Çözüldü olarak kapat' : 'Bildirimi reddet';
            const submit = document.getElementById('closeSubmit');
            submit.className = `btn ${resolve ? 'btn-success' : 'btn-secondary'}`;
            submit.textContent = resolve ? 'Çözüldü' : 'Reddet';
            form.reset();
            ui.clearErrors(form);
            const multi = report.openCountForQuestion > 1;
            document.getElementById('closeAllWrap').classList.toggle('d-none', !multi);
            document.getElementById('closeAllCount').textContent = `${report.openCountForQuestion} bildirim`;
            modal.show();
        });

        form.addEventListener('submit', async (e) => {
            e.preventDefault();
            if (!closing) return;
            const { report, status } = closing;
            const body = { status, adminNote: document.getElementById('adminNote').value.trim() || null };
            const all = report.openCountForQuestion > 1 && document.getElementById('closeAll').checked;
            const submit = document.getElementById('closeSubmit');
            ui.setBusy(submit, true);
            try {
                if (all) {
                    const r = await api.put(`/api/admin/question-reports/questions/${report.questionId}`, body);
                    ui.toast(`${r.count} bildirim kapatıldı.`);
                } else {
                    await api.put(`/api/admin/question-reports/${report.id}`, body);
                    ui.toast('Bildirim kapatıldı.');
                }
                modal.hide();
                load();
                App.refreshReportCount();
            } catch (err) {
                ui.showErrors(form, err);
            } finally {
                ui.setBusy(submit, false);
            }
        });

        load();
    });
})();
