(() => {
    'use strict';
    const { api, ui } = App;
    const esc = ui.escapeHtml;

    async function loadRules() {
        try {
            const s = await api.get('/api/settings/exam');
            const ratio = Number(s.wrongPenaltyRatio);
            const penalty = ratio > 0
                ? (Number.isInteger(1 / ratio) ? `${1 / ratio} yanlış 1 doğruyu götürür` : `her yanlış sorunun puanının %${ui.formatNumber(ratio * 100)}'ini götürür`)
                : 'yanlışlar puan götürmez';
            document.getElementById('examRules').textContent = `Sınavlar ${s.questionCount} soru, ${s.durationMinutes} dakika; ${penalty}.`;
        } catch { /* rules are informational */ }
    }

    async function loadActive() {
        const session = await api.get('/api/exams/active');
        if (!session) return false;
        document.getElementById('activeExam').classList.remove('d-none');
        document.getElementById('activeAnswered').textContent = `${session.answeredCount}/${session.questionCount} soru cevaplandı`;
        document.getElementById('activeRemaining').textContent = ui.formatDuration(session.remainingSeconds);
        document.getElementById('activeContinue').href = `/sinav/${session.id}`;
        document.querySelector('#startForm [type=submit]').disabled = true;
        return true;
    }

    function renderCategories(tree) {
        const container = document.getElementById('categoryTree');
        if (!tree.length) {
            container.innerHTML = ui.emptyState('folder-x', 'Henüz kategori yok.');
            return;
        }
        const node = (c, depth) => {
            const children = c.children.map((x) => node(x, depth + 1)).join('');
            const count = c.publishedQuestionCount;
            return `<div class="form-check ${depth ? 'ms-2' : ''}">
                    <input class="form-check-input" type="checkbox" value="${c.id}" id="cat${c.id}" data-category>
                    <label class="form-check-label d-flex justify-content-between gap-2 ${depth ? '' : 'fw-semibold'} ${count ? '' : 'text-body-secondary'}" for="cat${c.id}">
                        <span>${esc(c.name)}</span><span class="badge rounded-pill ${count ? 'text-bg-primary' : 'text-bg-light'}" title="Yayındaki soru sayısı">${count}</span></label>
                    ${children ? `<div class="category-children">${children}</div>` : ''}
                </div>`;
        };
        container.innerHTML = tree.map((root) => `<div class="col-sm-6 col-xl-4"><div class="border rounded p-2 h-100">${node(root, 0)}</div></div>`).join('');

        // A checked parent implies its children: show them checked and locked.
        container.addEventListener('change', (e) => {
            if (!e.target.matches('[data-category]')) return;
            const childBoxes = e.target.closest('.form-check').querySelectorAll('.category-children [data-category]');
            childBoxes.forEach((box) => {
                box.checked = e.target.checked;
                box.disabled = e.target.checked;
            });
        });
        document.getElementById('clearCategories').addEventListener('click', () => {
            container.querySelectorAll('[data-category]').forEach((box) => { box.checked = false; box.disabled = false; });
        });
    }

    function selectedCategoryIds() {
        // Only top-most checked boxes; the API includes sub-categories itself.
        return [...document.querySelectorAll('[data-category]:checked:not(:disabled)')].map((b) => Number(b.value));
    }

    function renderDifficulties(levels) {
        document.getElementById('difficultyList').innerHTML = levels.map((d) => `
            <input type="checkbox" class="btn-check" id="diff${d.id}" value="${d.id}" data-difficulty autocomplete="off">
            <label class="btn btn-outline-primary" for="diff${d.id}">${esc(d.name)} <span class="badge text-bg-light ms-1">${ui.formatNumber(d.points)} puan</span></label>`).join('');
    }

    function renderWeekly(league) {
        const box = document.getElementById('weeklySummary');
        const me = league.me;
        if (!me || me.examCount === 0) {
            box.innerHTML = '<p class="text-body-secondary small mb-0">Bu hafta henüz sınav çözmedin. İlk sınavınla lige katıl!</p>';
            return;
        }
        box.innerHTML = `
            <div class="d-flex align-items-center gap-3 mb-3">
                <div class="display-6 fw-semibold">${me.rank}.</div>
                <div class="small text-body-secondary">sıradasın<br>${league.entries.filter((e) => e.examCount > 0).length} kişi arasında</div>
            </div>
            <div class="row text-center g-2 small">
                <div class="col-4"><div class="fw-semibold fs-5">${ui.formatNumber(me.score)}</div>Puan</div>
                <div class="col-4"><div class="fw-semibold fs-5">${ui.formatNumber(me.net)}</div>Net</div>
                <div class="col-4"><div class="fw-semibold fs-5">${me.examCount}</div>Sınav</div>
            </div>`;
    }

    function renderRecent(page) {
        const list = document.getElementById('recentExams');
        if (!page.items.length) {
            list.innerHTML = '<li class="list-group-item text-body-secondary small">Henüz sınav yok.</li>';
            return;
        }
        list.innerHTML = page.items.map((e) => {
            const running = e.status === 'InProgress';
            const href = running ? `/sinav/${e.id}` : `/sinav/${e.id}/sonuc`;
            const detail = running
                ? 'Devam etmek için tıkla'
                : `${e.correctCount} D · ${e.wrongCount} Y · ${e.blankCount} B — Net ${ui.formatNumber(e.net)} · ${ui.formatNumber(e.score)}/${ui.formatNumber(e.maxScore)} puan`;
            return `<a class="list-group-item list-group-item-action" href="${href}">
                <div class="d-flex justify-content-between"><span class="small">${ui.formatDateTime(e.startedAt)}</span>${ui.examStatusBadge(e.status)}</div>
                <div class="small text-body-secondary">${detail}</div>
            </a>`;
        }).join('');
    }

    App.onReady(async () => {
        loadRules();
        api.get('/api/league').then(renderWeekly).catch(() => {
            document.getElementById('weeklySummary').innerHTML = '<p class="text-danger small mb-0">Lig bilgisi alınamadı.</p>';
        });
        api.get('/api/exams?pageSize=5').then(renderRecent).catch(() => {
            document.getElementById('recentExams').innerHTML = '<li class="list-group-item text-danger small">Sınavlar alınamadı.</li>';
        });

        try {
            const [tree, levels] = await Promise.all([api.get('/api/categories'), api.get('/api/difficulty-levels'), loadActive()]);
            renderCategories(tree);
            renderDifficulties(levels);
        } catch (e) {
            ui.showAlert(document.getElementById('startForm'), e.message);
        }

        ui.bindForm(document.getElementById('startForm'), async () => {
            const difficultyIds = [...document.querySelectorAll('[data-difficulty]:checked')].map((b) => Number(b.value));
            const exam = await api.post('/api/exams', { categoryIds: selectedCategoryIds(), difficultyIds });
            location.href = `/sinav/${exam.id}`;
        });
    });
})();
