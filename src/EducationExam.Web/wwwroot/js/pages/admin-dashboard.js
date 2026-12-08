(() => {
    'use strict';
    const { api, ui } = App;
    const esc = ui.escapeHtml;
    const n = ui.formatNumber;

    function card(label, value, sub, icon, href) {
        const body = `<div class="card h-100"><div class="card-body py-3">
            <div class="small text-body-secondary"><i class="bi bi-${icon} me-1"></i>${label}</div>
            <div class="fs-3 fw-semibold">${value}</div>
            <div class="small text-body-secondary">${sub}</div></div></div>`;
        return `<div class="col-6 col-md-4 col-xl-2">${href ? `<a href="${href}" class="text-decoration-none text-reset">${body}</a>` : body}</div>`;
    }

    function rateClass(rate) {
        return rate < 40 ? 'bg-danger' : rate < 70 ? 'bg-warning' : 'bg-success';
    }

    function questionRows(list) {
        if (!list.length) return `<tr><td class="text-body-secondary small p-3">Yeterli veri yok (soru başına en az ${n(state.minAttempts)} cevap gerekir).</td></tr>`;
        return list.map((q) => `<tr>
            <td class="small">
                <a href="/admin/sorular/${q.questionId}" class="text-decoration-none">#${q.questionId}</a>
                <span class="text-body-secondary">· ${esc(q.categoryPath)}</span>
                <div class="text-truncate dash-qtext" title="${esc(q.text)}">${esc(q.text)}</div>
            </td>
            <td class="small text-nowrap w-1">
                <div class="d-flex align-items-center gap-2">
                    <div class="progress progress-thin flex-grow-1 dash-rate" role="progressbar" aria-label="Doğru oranı" aria-valuenow="${q.correctRate}" aria-valuemin="0" aria-valuemax="100">
                        <div class="progress-bar ${rateClass(q.correctRate)}" data-width="${q.correctRate}"></div></div>
                    <span class="fw-semibold">%${n(q.correctRate)}</span>
                </div>
                <div class="text-body-secondary">${n(q.attempts)} cevap · %${n(q.blankRate)} boş</div>
            </td></tr>`).join('');
    }

    const state = { minAttempts: 10 };

    function render(d) {
        const t = d.totals;
        state.minAttempts = d.minAttempts;
        document.getElementById('dashMeta').textContent = `Son güncelleme: ${ui.formatDateTime(d.generatedAt, true)} (60 sn önbellek)`;
        document.getElementById('dashCards').innerHTML =
            card('Aktif kullanıcı', n(t.activeUsers), `Son 7 gün +${n(t.newUsers7d)} yeni`, 'people', '/admin/kullanicilar') +
            card('Bugün giriş', n(t.loggedInToday), 'farklı kullanıcı', 'box-arrow-in-right') +
            card('Bugün sınav çözen', n(t.examUsersToday), `Son 7 gün: ${n(t.examUsers7d)}`, 'person-check') +
            card('Biten sınav (bugün)', n(t.examsFinishedToday), `Son 7 gün: ${n(t.examsFinished7d)} · şu an ${n(t.examsInProgress)} sürüyor`, 'journal-check') +
            card('Yayındaki soru', n(t.questionsPublished), `${n(t.questionsDraft)} onay bekliyor · ${n(t.questionsArchived)} arşiv`, 'question-square', '/admin/sorular') +
            card('Açık bildirim', n(t.openReports), t.openReports ? 'incelenmeyi bekliyor' : 'hepsi incelendi', 'flag', '/admin/bildirimler');

        const max = Math.max(1, ...d.daily.map((x) => x.exams));
        const daily = document.getElementById('dashDaily');
        daily.innerHTML = `<div class="d-grid gap-1">${d.daily.slice().reverse().map((x) => `
            <div class="d-flex align-items-center gap-2 small" title="${ui.formatDate(x.day)}: ${x.exams} sınav, ${x.users} kullanıcı">
                <span class="text-body-secondary dash-day">${ui.formatDate(x.day).slice(0, 5)}</span>
                <div class="flex-grow-1"><div class="dash-bar" data-width="${x.exams ? Math.max(1, Math.round((x.exams * 100) / max)) : 0}"></div></div>
                <span class="text-end dash-count">${n(x.exams)}</span>
                <span class="text-body-secondary text-end dash-users">${n(x.users)} kişi</span>
            </div>`).join('')}</div>`;

        document.getElementById('dashModes').innerHTML = Object.entries(d.modesLast7Days).map(([mode, count]) =>
            `<li class="list-group-item d-flex justify-content-between align-items-center">${ui.examModeBadge(mode)}<span class="fw-semibold">${n(count)}</span></li>`).join('');

        document.querySelectorAll('[data-min-attempts]').forEach((el) => (el.textContent = `(en az ${d.minAttempts} cevap)`));
        document.getElementById('dashHardest').innerHTML = questionRows(d.hardest);
        document.getElementById('dashEasiest').innerHTML = questionRows(d.easiest);
        ui.applyWidths(document.getElementById('dashView'));
    }

    async function load() {
        try {
            render(await api.get('/api/admin/dashboard'));
            document.getElementById('dashLoading').classList.add('d-none');
            document.getElementById('dashView').classList.remove('d-none');
        } catch (e) {
            document.getElementById('dashLoading').innerHTML = `<div class="alert alert-danger">${esc(e.message)}</div>`;
        }
    }

    App.onReady(() => {
        document.getElementById('dashRefresh').addEventListener('click', load);
        load();
    });
})();
