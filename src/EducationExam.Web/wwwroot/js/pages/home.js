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
        document.getElementById('activeMode').innerHTML = ui.examModeBadge(session.mode);
        document.getElementById('activeAnswered').textContent = `${session.answeredCount}/${session.questionCount} soru cevaplandı`;
        document.getElementById('activeRemainingBox').classList.toggle('d-none', !session.isTimed);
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
                <div class="small text-body-secondary">sıradasın<br>${league.activeCount} kişi arasında</div>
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
                <div class="d-flex justify-content-between gap-1"><span class="small">${ui.formatDateTime(e.startedAt)}</span><span>${ui.examModeBadge(e.mode)} ${ui.examStatusBadge(e.status)}</span></div>
                <div class="small text-body-secondary">${detail}</div>
            </a>`;
        }).join('');
    }

    async function loadMocks(hasActive) {
        let list;
        try {
            list = await api.get('/api/mock-templates');
        } catch {
            return; // optional card
        }
        if (!list.length) return;
        document.getElementById('mockCard').classList.remove('d-none');
        const box = document.getElementById('mockList');
        box.innerHTML = list.map((t) => `<div class="list-group-item">
            <div class="d-flex flex-wrap justify-content-between align-items-center gap-2">
                <div>
                    <div class="fw-semibold">${esc(t.name)}</div>
                    <div class="small text-body-secondary"><i class="bi bi-list-ol me-1"></i>${t.totalQuestions} soru · <i class="bi bi-stopwatch ms-1 me-1"></i>${t.durationMinutes} dk · ${t.sections.map((s) => `${esc(s.name)} ${s.questionCount}`).join(', ')}</div>
                    ${t.description ? `<div class="small mt-1">${esc(t.description)}</div>` : ''}
                </div>
                ${t.isReady
                    ? `<button type="button" class="btn btn-outline-dark" data-mock="${t.id}" ${hasActive ? 'disabled' : ''}><i class="bi bi-play-fill me-1"></i>Başla</button>`
                    : '<span class="badge text-bg-light" title="Bazı bölümlerde yeterli soru yok">Hazırlanıyor</span>'}
            </div></div>`).join('');

        box.addEventListener('click', async (e) => {
            const btn = e.target.closest('[data-mock]');
            if (!btn) return;
            const t = list.find((x) => x.id === Number(btn.dataset.mock));
            const ok = await ui.confirmDialog(
                `${t.totalQuestions} soru, ${t.durationMinutes} dakika. Süre başladıktan sonra durmaz; sonuç lige sayılır.`,
                { title: t.name, okText: 'Denemeyi başlat' });
            if (!ok) return;
            ui.setBusy(btn, true);
            try {
                const exam = await api.post('/api/exams/mock', { templateId: t.id });
                location.href = `/sinav/${exam.id}`;
            } catch (err) {
                ui.setBusy(btn, false);
                ui.toast(err.message, 'danger');
            }
        });
    }

    function renderStreak(b) {
        const box = document.getElementById('streakBox');
        const earned = b.badges.filter((x) => x.earned).length;
        const hint = b.activeToday ? 'Bugün tamam, yarın devam!'
            : b.currentStreak ? 'Serini korumak için bugün bir sınav çöz.' : 'Bugün bir sınav çözerek seriye başla.';
        box.innerHTML = `<div class="d-flex align-items-center gap-2 border rounded px-3 py-2">
            <i class="bi bi-fire fs-3 streak-flame ${b.activeToday ? '' : 'inactive'}"></i>
            <div><div class="fw-semibold">${b.currentStreak} gün seri <span class="badge text-bg-light border ms-1"><i class="bi bi-award me-1"></i>${earned} rozet</span></div>
            <div class="small text-body-secondary">${esc(hint)}</div></div></div>`;
        box.classList.remove('d-none');
    }

    App.onReady(async () => {
        loadRules();
        api.get('/api/badges/me').then(renderStreak).catch(() => { /* optional */ });
        api.get('/api/league?pageSize=1').then(renderWeekly).catch(() => {
            document.getElementById('weeklySummary').innerHTML = '<p class="text-danger small mb-0">Lig bilgisi alınamadı.</p>';
        });
        api.get('/api/exams?pageSize=5').then(renderRecent).catch(() => {
            document.getElementById('recentExams').innerHTML = '<li class="list-group-item text-danger small">Sınavlar alınamadı.</li>';
        });

        try {
            const [tree, levels, hasActive] = await Promise.all([api.get('/api/categories'), api.get('/api/difficulty-levels'), loadActive()]);
            renderCategories(tree);
            renderDifficulties(levels);
            loadMocks(hasActive);
        } catch (e) {
            ui.showAlert(document.getElementById('startForm'), e.message);
        }

        const selectedMode = () => document.querySelector('#modeGroup input:checked').value;
        const updateMode = () => {
            const practice = selectedMode() === 'Practice';
            document.getElementById('modeHint').textContent = practice
                ? 'Süre yok; her cevaptan sonra doğrusu ve çözümü gösterilir. Lige sayılmaz.'
                : 'Süreli; cevaplar sınav bitince gösterilir. Sonuç lige sayılır.';
            document.querySelector('#startButton span').textContent = practice ? 'Pratiğe başla' : 'Sınavı başlat';
        };
        document.getElementById('modeGroup').addEventListener('change', updateMode);
        updateMode();

        ui.bindForm(document.getElementById('startForm'), async () => {
            const difficultyIds = [...document.querySelectorAll('[data-difficulty]:checked')].map((b) => Number(b.value));
            const exam = await api.post('/api/exams', { categoryIds: selectedCategoryIds(), difficultyIds, mode: selectedMode() });
            location.href = `/sinav/${exam.id}`;
        });
    });
})();
