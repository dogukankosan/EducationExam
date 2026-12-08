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
    let feedbackMode = false; // Practice / Review: answers are locked and checked immediately
    let reported = new Set(); // order numbers the user reported as faulty (feedback modes)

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
                view.session.questions.forEach((q, i) => {
                    session.questions[i].selectedOption = q.selectedOption;
                    session.questions[i].feedback = q.feedback;
                });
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
            const answered = feedbackMode && q.feedback ? (q.feedback.isCorrect ? 'btn-success' : 'btn-danger') : 'btn-primary';
            b.className = `btn btn-sm ${q.selectedOption ? answered : 'btn-outline-secondary'} ${i === current ? 'current' : ''}`;
            b.setAttribute('aria-label', `Soru ${q.orderNo}${q.selectedOption ? ', cevap ' + q.selectedOption : ', boş'}`);
            if (i === current) b.setAttribute('aria-current', 'step');
            else b.removeAttribute('aria-current');
        });
    }

    function renderGrid() {
        $('questionGrid').innerHTML = session.questions.map((q, i) => {
            const section = session.sections?.find((s) => s.fromOrderNo === q.orderNo);
            const heading = section ? `<div class="grid-heading text-body-secondary">${esc(section.name)}</div>` : '';
            return `${heading}<button type="button" data-index="${i}">${q.orderNo}</button>`;
        }).join('');
        $('questionGrid').addEventListener('click', (e) => {
            const btn = e.target.closest('button[data-index]');
            if (btn) go(Number(btn.dataset.index));
        });
    }

    function renderQuestion() {
        const q = session.questions[current];
        $('qNo').textContent = `${q.orderNo} / ${session.questionCount}`;
        const section = session.sections?.find((s) => q.orderNo >= s.fromOrderNo && q.orderNo <= s.toOrderNo);
        $('qCategory').textContent = section ? `${section.name} · ${q.categoryPath}` : q.categoryPath;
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

        const fb = feedbackMode ? q.feedback : null;
        $('qOptions').innerHTML = LETTERS.map((L) => {
            const selected = q.selectedOption === L;
            let cls = selected ? 'btn-primary' : 'btn-outline-secondary';
            let mark = '';
            if (fb) {
                if (L === fb.correctOption) { cls = 'btn-success'; mark = '<i class="bi bi-check-lg ms-auto"></i>'; }
                else if (selected) { cls = 'btn-danger'; mark = '<i class="bi bi-x-lg ms-auto"></i>'; }
                else cls = 'btn-outline-secondary opacity-75';
            }
            return `<button type="button" class="btn option-btn text-start d-flex align-items-center ${cls}" ${fb ? 'disabled' : ''}
                        role="radio" aria-checked="${selected}" data-option="${L}">
                    <span class="option-letter">${L}</span><span class="option-text">${esc(q['option' + L])}</span>${mark}
                </button>`;
        }).join('');

        const box = $('qFeedback');
        box.classList.toggle('d-none', !fb);
        box.innerHTML = fb
            ? `<div class="alert ${fb.isCorrect ? 'alert-success' : 'alert-danger'} mb-2"><i class="bi bi-${fb.isCorrect ? 'check-circle-fill' : 'x-circle-fill'} me-2"></i>
                   <strong>${fb.isCorrect ? 'Doğru!' : `Yanlış. Doğru cevap: ${fb.correctOption}`}</strong></div>
               <div class="alert alert-info mb-0"><i class="bi bi-lightbulb me-2"></i><strong>Çözüm:</strong> <span class="question-text">${esc(fb.explanation)}</span></div>
               <div class="text-end mt-2">${reported.has(q.orderNo)
                   ? '<span class="small text-body-secondary"><i class="bi bi-flag-fill me-1"></i>Bildirildi</span>'
                   : `<button type="button" class="btn btn-sm btn-link link-warning p-0" data-report="${q.orderNo}"><i class="bi bi-flag me-1"></i>Bu soruda hata mı var? Bildir</button>`}</div>`
            : '';

        $('prevButton').disabled = current === 0;
        $('nextButton').disabled = current === session.questions.length - 1;
        $('clearButton').disabled = !q.selectedOption;
        $('clearButton').classList.toggle('invisible', feedbackMode);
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

    function answerOnce(letter) {
        const q = session.questions[current];
        if (q.selectedOption || q.saving) return;
        q.selectedOption = letter;
        q.saving = true;
        renderQuestion();

        pendingSaves++;
        showSaveState();
        saveChain = saveChain
            .then(() => api.put(`/api/exams/${examId}/answers/${q.orderNo}`, { selectedOption: letter }))
            .then((feedback) => {
                q.feedback = feedback;
                if (session.questions[current] === q) renderQuestion();
                else updateProgress();
            })
            .catch((e) => {
                if (e.status === 409) {
                    resync(); // answered in another tab, or the session is closed
                    return;
                }
                q.selectedOption = null;
                if (session.questions[current] === q) renderQuestion();
                ui.toast('Cevap kaydedilemedi: ' + e.message, 'danger');
            })
            .finally(() => {
                q.saving = false;
                pendingSaves--;
                showSaveState();
            });
    }

    function choose(letter) {
        if (leaving) return;
        if (feedbackMode) return answerOnce(letter);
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
        if (feedbackMode) {
            $('finishModalBody').innerHTML = blank > 0
                ? `<p class="mb-0"><strong>${blank}</strong> soruyu cevaplamadın; boş sayılacaklar. Bitirmek istiyor musun?</p>`
                : '<p class="mb-0">Tüm soruları cevapladın. Özet sayfasına geçmek istiyor musun?</p>';
            bootstrap.Modal.getOrCreateInstance($('finishModal')).show();
            return;
        }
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
            const result = await api.post(`/api/exams/${examId}/finish`);
            // Shown once on the result page.
            if (result?.newBadges?.length) sessionStorage.setItem(`ee.newBadges.${examId}`, JSON.stringify(result.newBadges));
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
        $('qFeedback').addEventListener('click', async (e) => {
            const button = e.target.closest('[data-report]');
            if (!button) return;
            const orderNo = Number(button.dataset.report);
            if (await App.reportQuestion(examId, orderNo)) {
                reported.add(orderNo);
                if (session.questions[current].orderNo === orderNo) renderQuestion();
            }
        });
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
        feedbackMode = !session.isTimed;
        if (feedbackMode) reported = new Set(await api.get(`/api/exams/${examId}/reports`).catch(() => []));
        setRemaining(session.remainingSeconds);
        $('examMode').innerHTML = ui.examModeBadge(session.mode) + (session.title ? ` <span class="small fw-semibold">${esc(session.title)}</span>` : '');
        if (feedbackMode) {
            $('timer').classList.add('d-none');
            $('finishButton').querySelector('span').textContent = 'Bitir';
            $('finishModalTitle').textContent = 'Bitir';
            $('examHelp').innerHTML = '<i class="bi bi-lightbulb me-1"></i>Süre yok. Her cevaptan sonra doğrusu ve çözümü gösterilir; verilen cevap değiştirilemez. Kısayollar: A–E şık seçer, ← → sorular arasında geçer.';
        }
        $('questionCount').textContent = session.questionCount;
        const firstBlank = session.questions.findIndex((q) => !q.selectedOption);
        current = firstBlank >= 0 ? firstBlank : 0;

        renderGrid();
        renderQuestion();
        bindEvents();
        $('examLoading').classList.add('d-none');
        $('examView').classList.remove('d-none');

        if (!feedbackMode) {
            tick();
            timerHandle = setInterval(tick, 500);
        }
        resyncHandle = setInterval(resync, RESYNC_MS);
    });
})();
