/* Exam screen. The server owns the clock and the answers:
 * - remaining time comes from the API and is re-synced periodically and when the tab becomes visible,
 * - every answer is saved immediately (requests are serialized so the last click wins),
 * - a refresh simply reloads the running exam. */
(() => {
    'use strict';
    const { api, ui } = App;
    const esc = ui.escapeHtml;
    const LETTERS = ['A', 'B', 'C', 'D', 'E'];
    const RESYNC_MS = 60_000;

    const examId = Number(location.pathname.split('/')[2]);
    const $ = (id) => document.getElementById(id);

    let session;
    let current = 0;
    let deadline = 0; // performance.now() based, immune to device clock changes
    let timerHandle = 0;
    let resyncHandle = 0;
    let pendingSaves = 0;
    let saveChain = Promise.resolve();
    let leaving = false;

    const goToResult = () => {
        leaving = true;
        location.replace(`/sinav/${examId}/sonuc`);
    };

    function setRemaining(seconds) {
        deadline = performance.now() + seconds * 1000;
    }

    function remainingSeconds() {
        return Math.max(0, (deadline - performance.now()) / 1000);
    }

    function tick() {
        const left = remainingSeconds();
        const timer = $('timer');
        timer.querySelector('span').textContent = ui.formatClock(Math.ceil(left));
        timer.classList.toggle('text-warning', left <= 300 && left > 60);
        timer.classList.toggle('text-danger', left <= 60);
        if (left <= 0) timeUp();
    }

    async function timeUp() {
        if (leaving) return;
        leaving = true;
        clearInterval(timerHandle);
        ui.toast('Süre doldu. Sınavın tamamlanıyor…', 'warning');
        await saveChain.catch(() => {});
        // The server closes expired exams as "TimedOut" when they are read; the local clock may be a moment early,
        // so wait for the server instead of finishing ourselves (which would record "Completed").
        for (let attempt = 0; attempt < 8; attempt++) {
            await new Promise((resolve) => setTimeout(resolve, 1000));
            try {
                if ((await api.get(`/api/exams/${examId}`)).isFinished) break;
            } catch { /* retry */ }
        }
        location.replace(`/sinav/${examId}/sonuc`);
    }

    /** Re-reads time (and answers, when nothing is being saved) from the server. */
    async function resync() {
        if (leaving) return;
        try {
            const view = await api.get(`/api/exams/${examId}`);
            if (view.isFinished) return goToResult();
            setRemaining(view.session.remainingSeconds);
            if (pendingSaves === 0) {
                view.session.questions.forEach((q, i) => { session.questions[i].selectedOption = q.selectedOption; });
                updateProgress();
                renderQuestion();
            }
        } catch { /* temporary network issue: keep the local clock */ }
    }

    function answeredCount() {
        return session.questions.filter((q) => q.selectedOption).length;
    }

    function updateProgress() {
        const answered = answeredCount();
        $('answeredCount').textContent = answered;
        $('progressBar').style.width = (answered * 100) / session.questionCount + '%';
        $('questionGrid').querySelectorAll('button').forEach((b, i) => {
            const q = session.questions[i];
            b.className = `btn btn-sm ${q.selectedOption ? 'btn-primary' : 'btn-outline-secondary'} ${i === current ? 'current' : ''}`;
            b.setAttribute('aria-label', `Soru ${q.orderNo}${q.selectedOption ? ', cevap ' + q.selectedOption : ', boş'}`);
            if (i === current) b.setAttribute('aria-current', 'step');
            else b.removeAttribute('aria-current');
        });
    }

    function renderGrid() {
        $('questionGrid').innerHTML = session.questions.map((q, i) => `<button type="button" data-index="${i}">${q.orderNo}</button>`).join('');
        $('questionGrid').addEventListener('click', (e) => {
            const btn = e.target.closest('button[data-index]');
            if (btn) go(Number(btn.dataset.index));
        });
    }

    function renderQuestion() {
        const q = session.questions[current];
        $('qNo').textContent = `${q.orderNo} / ${session.questionCount}`;
        $('qCategory').textContent = q.categoryPath;
        $('qDifficulty').textContent = `${q.difficultyName} · ${ui.formatNumber(q.points)} puan`;
        $('qText').textContent = q.text;

        const img = $('qImage');
        if (q.imageUrl) {
            img.src = q.imageUrl;
            img.classList.remove('d-none');
        } else {
            img.removeAttribute('src');
            img.classList.add('d-none');
        }

        $('qOptions').innerHTML = LETTERS.map((L) => {
            const selected = q.selectedOption === L;
            return `<button type="button" class="btn option-btn text-start ${selected ? 'btn-primary' : 'btn-outline-secondary'}"
                        role="radio" aria-checked="${selected}" data-option="${L}">
                    <span class="option-letter">${L}</span><span class="option-text">${esc(q['option' + L])}</span>
                </button>`;
        }).join('');

        $('prevButton').disabled = current === 0;
        $('nextButton').disabled = current === session.questions.length - 1;
        $('clearButton').disabled = !q.selectedOption;
        updateProgress();
    }

    function go(index) {
        if (index < 0 || index >= session.questions.length) return;
        current = index;
        renderQuestion();
        $('qText').closest('.card').scrollIntoView({ block: 'nearest' });
    }

    function showSaveState() {
        $('saveState').innerHTML = pendingSaves > 0
            ? '<span class="spinner-border spinner-border-sm me-1"></span>Kaydediliyor…'
            : '<i class="bi bi-check2-circle me-1 text-success"></i>Kaydedildi';
    }

    function choose(letter) {
        if (leaving) return;
        const q = session.questions[current];
        const value = q.selectedOption === letter ? null : letter; // clicking the chosen option again clears it
        const previous = q.selectedOption;
        q.selectedOption = value;
        renderQuestion();

        pendingSaves++;
        showSaveState();
        saveChain = saveChain
            .then(() => api.put(`/api/exams/${examId}/answers/${q.orderNo}`, { selectedOption: value }))
            .catch((e) => {
                if (e.status === 409) {
                    ui.toast(e.message, 'warning');
                    goToResult();
                    return;
                }
                if (q.selectedOption === value) {
                    q.selectedOption = previous;
                    if (session.questions[current] === q) renderQuestion();
                    else updateProgress();
                }
                ui.toast('Cevap kaydedilemedi: ' + e.message, 'danger');
            })
            .finally(() => {
                pendingSaves--;
                showSaveState();
            });
    }

    function openFinish() {
        const blank = session.questionCount - answeredCount();
        $('finishModalBody').innerHTML = blank > 0
            ? `<p class="mb-1"><strong>${blank}</strong> soruyu boş bıraktın.</p><p class="mb-0 text-body-secondary">Bitirdikten sonra cevaplar değiştirilemez. Sınavı bitirmek istiyor musun?</p>`
            : '<p class="mb-0">Tüm soruları cevapladın. Bitirdikten sonra cevaplar değiştirilemez. Sınavı bitirmek istiyor musun?</p>';
        bootstrap.Modal.getOrCreateInstance($('finishModal')).show();
    }

    async function finish() {
        const button = $('confirmFinish');
        ui.setBusy(button, true);
        try {
            await saveChain;
            await api.post(`/api/exams/${examId}/finish`);
            goToResult();
        } catch (e) {
            if (e.status === 409) return goToResult();
            ui.setBusy(button, false);
            ui.toast(e.message, 'danger');
        }
    }

    function bindEvents() {
        $('qOptions').addEventListener('click', (e) => {
            const btn = e.target.closest('[data-option]');
            if (btn) choose(btn.dataset.option);
        });
        $('prevButton').addEventListener('click', () => go(current - 1));
        $('nextButton').addEventListener('click', () => go(current + 1));
        $('clearButton').addEventListener('click', () => {
            const selected = session.questions[current].selectedOption;
            if (selected) choose(selected);
        });
        $('finishButton').addEventListener('click', openFinish);
        $('confirmFinish').addEventListener('click', finish);

        document.addEventListener('keydown', (e) => {
            if (e.ctrlKey || e.metaKey || e.altKey || document.querySelector('.modal.show')) return;
            if (e.target.closest('input, textarea, select')) return;
            const key = e.key.toUpperCase();
            if (LETTERS.includes(key)) { e.preventDefault(); choose(key); }
            else if (e.key === 'ArrowLeft') go(current - 1);
            else if (e.key === 'ArrowRight') go(current + 1);
        });

        document.addEventListener('visibilitychange', () => {
            if (document.visibilityState === 'visible') resync();
        });
        window.addEventListener('beforeunload', (e) => {
            if (pendingSaves > 0 && !leaving) e.preventDefault();
        });
    }

    App.onReady(async () => {
        let view;
        try {
            view = await api.get(`/api/exams/${examId}`);
        } catch (e) {
            $('examLoading').innerHTML = `<div class="alert alert-danger">${esc(e.message)}</div><a href="/" class="btn btn-primary">Ana sayfa</a>`;
            return;
        }
        if (view.isFinished) return goToResult();

        session = view.session;
        setRemaining(session.remainingSeconds);
        $('questionCount').textContent = session.questionCount;
        const firstBlank = session.questions.findIndex((q) => !q.selectedOption);
        current = firstBlank >= 0 ? firstBlank : 0;

        renderGrid();
        renderQuestion();
        bindEvents();
        $('examLoading').classList.add('d-none');
        $('examView').classList.remove('d-none');

        tick();
        timerHandle = setInterval(tick, 500);
        resyncHandle = setInterval(resync, RESYNC_MS);
    });
})();
