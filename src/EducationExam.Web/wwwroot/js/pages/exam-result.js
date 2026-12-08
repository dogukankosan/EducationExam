(() => {
    'use strict';
    const { api, ui } = App;
    const esc = ui.escapeHtml;
    const LETTERS = ['A', 'B', 'C', 'D', 'E'];
    const OUTCOME = {
        Correct: ['Doğru', 'success', 'check-circle-fill'],
        Wrong: ['Yanlış', 'danger', 'x-circle-fill'],
        Blank: ['Boş', 'secondary', 'dash-circle']
    };

    const examId = Number(location.pathname.split('/')[2]);

    function stat(label, value, color, icon) {
        return `<div class="col-4 col-xl-2"><div class="card h-100 text-center border-${color}-subtle">
            <div class="card-body py-2 py-md-3 px-1"><i class="bi bi-${icon} text-${color} fs-4"></i>
            <div class="fs-5 fw-semibold">${value}</div><div class="small text-body-secondary">${label}</div></div></div></div>`;
    }

    function signed(n) {
        const v = Number(n);
        return (v > 0 ? '+' : '') + ui.formatNumber(v);
    }

    function reportButton(q, reported) {
        return reported
            ? '<button type="button" class="btn btn-sm btn-outline-secondary py-0" disabled><i class="bi bi-flag-fill me-1"></i>Bildirildi</button>'
            : `<button type="button" class="btn btn-sm btn-outline-warning py-0" data-report="${q.orderNo}" title="Bu soruda hata mı var?"><i class="bi bi-flag me-1"></i>Bildir</button>`;
    }

    function questionCard(q, reported) {
        const [label, color, icon] = OUTCOME[q.outcome] || OUTCOME.Blank;
        const options = LETTERS.map((L) => {
            const isCorrect = q.correctOption === L;
            const isMine = q.selectedOption === L;
            const cls = isCorrect ? 'list-group-item-success' : isMine ? 'list-group-item-danger' : '';
            const mark = isCorrect ? '<i class="bi bi-check-lg ms-auto"></i>' : isMine ? '<i class="bi bi-x-lg ms-auto"></i>' : '';
            const mine = isMine ? '<span class="badge text-bg-dark ms-2">Senin cevabın</span>' : '';
            return `<li class="list-group-item d-flex align-items-center gap-2 ${cls}">
                <span class="option-letter">${L}</span><span class="option-text">${esc(q['option' + L])}</span>${mine}${mark}</li>`;
        }).join('');

        return `<div class="card border-${color}-subtle" data-outcome="${q.outcome}">
            <div class="card-header d-flex flex-wrap justify-content-between gap-2">
                <span class="fw-semibold">Soru ${q.orderNo}
                    <span class="badge text-bg-${color} ms-2"><i class="bi bi-${icon} me-1"></i>${label}</span></span>
                <span class="small text-body-secondary">${esc(q.categoryPath)} · ${esc(q.difficultyName)} ·
                    <span class="fw-semibold text-${color}">${signed(q.earnedPoints)}</span> / ${ui.formatNumber(q.points)} puan
                    ${reportButton(q, reported)}</span>
            </div>
            <div class="card-body">
                <div class="question-text mb-3">${esc(q.text)}</div>
                ${q.imageUrl ? `<img src="${esc(q.imageUrl)}" class="img-fluid rounded border mb-3" alt="Soru görseli" loading="lazy">` : ''}
                <ul class="list-group mb-3">${options}</ul>
                <div class="alert alert-info mb-0"><i class="bi bi-lightbulb me-2"></i><strong>Çözüm:</strong>
                    <span class="question-text">${esc(q.explanation)}</span></div>
            </div>
        </div>`;
    }

    App.onReady(async (user) => {
        let view;
        let reported = new Set();
        try {
            const [v, r] = await Promise.all([api.get(`/api/exams/${examId}`), api.get(`/api/exams/${examId}/reports`).catch(() => [])]);
            view = v;
            reported = new Set(r);
        } catch (e) {
            document.getElementById('resultLoading').innerHTML = `<div class="alert alert-danger">${esc(e.message)}</div>`;
            return;
        }
        if (!view.isFinished) {
            location.replace(`/sinav/${examId}`);
            return;
        }

        const r = view.result;
        const owner = r.userId !== user.id ? ` · Kullanıcı: <strong>${esc(r.userName)}</strong>` : '';
        document.getElementById('resultMeta').innerHTML =
            `${ui.examModeBadge(r.mode)} ${ui.formatDateTime(r.startedAt)} · Süre: ${ui.formatDuration(r.usedSeconds)} · ${ui.examStatusBadge(r.status)}${owner}` +
            (r.mode === 'Practice' || r.mode === 'Review' ? ' · <span class="small">Lige sayılmaz</span>' : '');

        const penalty = Number(r.wrongPenaltyRatio) > 0 ? `Her yanlış, sorunun puanının %${ui.formatNumber(r.wrongPenaltyRatio * 100)}'i kadar düşürür` : 'Yanlışlar puan düşürmez';
        document.getElementById('resultStats').innerHTML =
            stat('Doğru', r.correctCount, 'success', 'check-circle') +
            stat('Yanlış', r.wrongCount, 'danger', 'x-circle') +
            stat('Boş', r.blankCount, 'secondary', 'dash-circle') +
            stat('Net', ui.formatNumber(r.net), 'primary', 'bullseye') +
            stat('Puan', `${ui.formatNumber(r.score)}<span class="fs-6 text-body-secondary"> / ${ui.formatNumber(r.maxScore)}</span>`, 'warning', 'star') +
            stat('Soru', r.questionCount, 'info', 'list-ol') +
            `<div class="col-12 small text-body-secondary"><i class="bi bi-info-circle me-1"></i>${penalty}. Net = doğru − yanlış × ${ui.formatNumber(r.wrongPenaltyRatio)}.</div>`;

        if (r.title) document.querySelector('#resultView h1').textContent = r.title;
        const badgeKey = `ee.newBadges.${examId}`;
        const fresh = JSON.parse(sessionStorage.getItem(badgeKey) || '[]');
        sessionStorage.removeItem(badgeKey);
        if (fresh.length) {
            const box = document.getElementById('newBadges');
            box.innerHTML = `<div class="fw-semibold mb-2"><i class="bi bi-stars me-1"></i>Tebrikler! Yeni rozet${fresh.length > 1 ? 'ler' : ''} kazandın</div>
                <div class="d-flex flex-wrap gap-3">${fresh.map((b) => `<span class="d-inline-flex align-items-center gap-2">
                    <span class="badge-medal sm bm-${esc(b.color)}"><i class="bi bi-${esc(b.icon)}"></i></span>
                    <span><span class="fw-semibold">${esc(b.name)}</span><br><span class="small">${esc(b.description)}</span></span></span>`).join('')}</div>
                <a href="/profil#rozetler" class="small d-inline-block mt-2">Tüm rozetler</a>`;
            box.classList.remove('d-none');
        }
        if (r.sections?.length) {
            document.getElementById('resultSectionsCard').classList.remove('d-none');
            document.getElementById('resultSections').innerHTML = r.sections.map((s) => `<tr>
                <td>${esc(s.name)}</td><td class="text-center">${s.questionCount}</td>
                <td class="text-center"><span class="text-success">${s.correctCount}</span> / <span class="text-danger">${s.wrongCount}</span> / ${s.blankCount}</td>
                <td class="text-end">${ui.formatNumber(s.net)}</td><td class="text-end fw-semibold">${ui.formatNumber(s.score)}</td></tr>`).join('');
        }

        const list = document.getElementById('resultQuestions');
        const mine = r.userId === user.id;
        list.innerHTML = r.questions.map((q) => questionCard(q, reported.has(q.orderNo))).join('');
        if (!mine) list.querySelectorAll('[data-report]').forEach((b) => b.remove());
        list.addEventListener('click', async (e) => {
            const button = e.target.closest('[data-report]');
            if (!button) return;
            const orderNo = Number(button.dataset.report);
            if (await App.reportQuestion(examId, orderNo)) {
                button.outerHTML = reportButton({ orderNo }, true);
            }
        });

        document.getElementById('resultFilter').addEventListener('change', (e) => {
            const value = e.target.value;
            let visible = 0;
            list.querySelectorAll('[data-outcome]').forEach((card) => {
                const show = value === 'all' || card.dataset.outcome === value;
                card.classList.toggle('d-none', !show);
                if (show) visible++;
            });
            list.querySelector('.filter-empty')?.remove();
            if (!visible) list.insertAdjacentHTML('beforeend', `<div class="filter-empty">${ui.emptyState('inbox', 'Bu filtrede soru yok.')}</div>`);
        });

        document.getElementById('resultLoading').classList.add('d-none');
        document.getElementById('resultView').classList.remove('d-none');
    });
})();
