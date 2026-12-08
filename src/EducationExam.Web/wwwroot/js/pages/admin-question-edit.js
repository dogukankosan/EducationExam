(() => {
    'use strict';
    const { api, ui } = App;
    const esc = ui.escapeHtml;
    const LETTERS = ['A', 'B', 'C', 'D', 'E'];
    const STATUS = { Draft: ['Taslak', 'secondary'], Published: ['Yayında', 'success'], Archived: ['Arşiv', 'warning'] };
    const SOURCE = { Manual: 'Elle', Import: 'İçe aktarım', Ai: 'Yapay zeka' };
    const $ = (id) => document.getElementById(id);

    const idSegment = location.pathname.split('/')[3];
    const isNew = idSegment === 'yeni';
    let question = null;
    let publishOnSave = false;

    function renderOptions() {
        $('optionInputs').innerHTML = LETTERS.map((L) => `
            <div class="input-group has-validation mb-2">
                <div class="input-group-text"><input class="form-check-input mt-0" type="radio" name="correctOption" value="${L}" id="correct${L}" aria-label="Doğru cevap ${L}" /></div>
                <label class="input-group-text fw-semibold" for="option${L}">${L}</label>
                <input class="form-control" id="option${L}" name="option${L}" maxlength="500" autocomplete="off" />
                <div class="invalid-feedback"></div>
            </div>`).join('');
    }

    async function fillLookups() {
        const [tree, levels] = await Promise.all([api.get('/api/admin/categories'), api.get('/api/difficulty-levels')]);
        const options = [];
        const walk = (nodes, depth) => nodes.forEach((n) => {
            options.push(`<option value="${n.id}">${'  '.repeat(depth * 2)}${esc(n.name)}${n.isActive ? '' : ' (pasif)'}</option>`);
            walk(n.children, depth + 1);
        });
        walk(tree, 0);
        $('qCategory').insertAdjacentHTML('beforeend', options.join(''));
        $('qDifficulty').insertAdjacentHTML('beforeend', levels.map((d) => `<option value="${d.id}">${esc(d.name)} (${ui.formatNumber(d.points)} puan)</option>`).join(''));
    }

    function fillForm(q) {
        $('qCategory').value = q.categoryId;
        $('qDifficulty').value = q.difficultyId;
        $('qText').value = q.text;
        LETTERS.forEach((L) => { $('option' + L).value = q['option' + L]; });
        const correct = $('correct' + q.correctOption);
        if (correct) correct.checked = true;
        $('qExplanation').value = q.explanation;
    }

    function renderMeta(q) {
        const [text, color] = STATUS[q.status] || [q.status, 'secondary'];
        $('statusBadge').innerHTML = `<span class="badge text-bg-${color}">${text}</span>`;
        document.querySelectorAll('[data-status]').forEach((b) => b.classList.toggle('d-none', b.dataset.status === q.status));
        const rows = [
            ['Kaynak', SOURCE[q.source] || q.source],
            ['Puan', ui.formatNumber(q.points)],
            ['Ekleyen', q.createdBy],
            ['Eklenme', ui.formatDateTime(q.createdAt)],
            ['Onaylayan', q.approvedBy || '–'],
            ['Onay', q.approvedAt ? ui.formatDateTime(q.approvedAt) : '–'],
            ['Güncelleme', q.updatedAt ? ui.formatDateTime(q.updatedAt) : '–']
        ];
        $('metaList').innerHTML = rows.map(([k, v]) => `<dt class="col-5 fw-normal text-body-secondary">${k}</dt><dd class="col-7 mb-1">${esc(v)}</dd>`).join('');
        $('metaCard').classList.remove('d-none');
        $('statusActions').classList.remove('d-none');
    }

    function renderImage(url) {
        const img = $('imagePreview');
        $('imageHint').classList.add('d-none');
        $('imageArea').classList.remove('d-none');
        if (url) {
            img.src = url;
            img.classList.remove('d-none');
        } else {
            img.removeAttribute('src');
            img.classList.add('d-none');
        }
        $('imageEmpty').classList.toggle('d-none', !!url);
        $('imageRemove').classList.toggle('d-none', !url);
        $('imagePick').lastChild.textContent = url ? 'Değiştir' : 'Görsel yükle';
    }

    function showQuestion(q) {
        question = q;
        document.title = `Soru #${q.id} · Sınav Hazırlık`;
        $('pageTitle').textContent = `Soru #${q.id}`;
        $('crumb').textContent = `#${q.id}`;
        fillForm(q);
        renderMeta(q);
        renderImage(q.imageUrl);
    }

    function payload(v) {
        const body = {
            categoryId: Number(v.categoryId) || 0,
            difficultyId: Number(v.difficultyId) || 0,
            text: v.text,
            optionA: v.optionA, optionB: v.optionB, optionC: v.optionC, optionD: v.optionD, optionE: v.optionE,
            correctOption: v.correctOption || '',
            explanation: v.explanation
        };
        return body;
    }

    /** "Options" (distinct check) has no input of its own: show it under the option list. */
    function showOptionsError(err) {
        const messages = err?.errors && Object.entries(err.errors).find(([k]) => k.toLowerCase() === 'options')?.[1];
        $('optionsFeedback').textContent = messages ? messages.join(' ') : '';
        $('optionsFeedback').classList.toggle('d-block', !!messages);
    }

    async function save(v) {
        showOptionsError(null);
        try {
            if (isNew && !question) {
                const created = await api.post('/api/admin/questions', { ...payload(v), publish: publishOnSave });
                ui.toast(publishOnSave ? 'Soru eklendi ve yayınlandı.' : 'Soru taslak olarak eklendi.');
                location.replace(`/admin/sorular/${created.id}`);
                return;
            }
            const updated = await api.put(`/api/admin/questions/${question.id}`, payload(v));
            showQuestion(updated || (await api.get(`/api/admin/questions/${question.id}`)));
            ui.toast('Soru kaydedildi.');
        } catch (err) {
            showOptionsError(err);
            throw err;
        }
    }

    async function setStatus(status, button) {
        ui.setBusy(button, true);
        try {
            await api.post('/api/admin/questions/status', { ids: [question.id], status });
            showQuestion(await api.get(`/api/admin/questions/${question.id}`));
            ui.toast('Durum güncellendi.');
        } catch (e) {
            ui.toast(e.message, 'danger');
        } finally {
            ui.setBusy(button, false);
        }
    }

    async function remove() {
        const ok = await ui.confirmDialog(`#${question.id} numaralı soru kalıcı olarak silinecek. Bu işlem geri alınamaz.`, { title: 'Soruyu sil', okText: 'Sil' });
        if (!ok) return;
        try {
            await api.delete(`/api/admin/questions/${question.id}`);
            ui.toast('Soru silindi.');
            location.replace('/admin/sorular');
        } catch (e) {
            ui.toast(e.message, 'danger');
        }
    }

    async function uploadImage(file) {
        const pick = $('imagePick');
        pick.classList.add('disabled');
        try {
            const data = new FormData();
            data.append('file', file);
            const result = await api.upload(`/api/admin/questions/${question.id}/image`, data);
            renderImage(`${result.imageUrl}?t=${Date.now()}`);
            ui.toast(`Görsel yüklendi (${result.width}×${result.height}, ${result.sizeKb} KB).`);
        } catch (e) {
            const msg = e.errors ? Object.values(e.errors).flat().join(' ') : e.message;
            ui.toast(msg, 'danger');
        } finally {
            pick.classList.remove('disabled');
        }
    }

    async function removeImage(button) {
        const ok = await ui.confirmDialog('Soru görseli kaldırılacak.', { title: 'Görseli kaldır', okText: 'Kaldır' });
        if (!ok) return;
        ui.setBusy(button, true);
        try {
            await api.delete(`/api/admin/questions/${question.id}/image`);
            renderImage(null);
            ui.toast('Görsel kaldırıldı.');
        } catch (e) {
            ui.toast(e.message, 'danger');
        } finally {
            ui.setBusy(button, false);
        }
    }

    const REPORT_REASON = {
        WrongAnswer: 'Cevap anahtarı yanlış', TextError: 'Metinde hata', WrongExplanation: 'Çözüm hatalı', ImageProblem: 'Görsel sorunu', Other: 'Diğer'
    };

    /** Open user reports of this question (fix the question, then close them in one go). */
    async function loadReports() {
        try {
            const result = await api.get(`/api/admin/question-reports?status=Open&questionId=${idSegment}&pageSize=50`);
            $('reportsCard').classList.toggle('d-none', !result.totalCount);
            $('reportsCount').textContent = result.totalCount;
            $('reportsList').innerHTML = result.items.map((r) => `<li class="list-group-item">
                <div class="d-flex justify-content-between gap-2"><strong>${esc(REPORT_REASON[r.reason] || r.reason)}</strong>
                    <span class="text-body-secondary text-nowrap">${ui.formatDateTime(r.createdAt)}</span></div>
                <div class="text-body-secondary">${esc(r.fullName)}</div>
                ${r.note ? `<div class="mt-1">${esc(r.note)}</div>` : ''}</li>`).join('');
        } catch { /* optional panel */ }
    }

    /** Correct rate and option distribution from finished exams (Review mode excluded). */
    async function loadStats() {
        try {
            const s = await api.get(`/api/admin/questions/${idSegment}/stats`);
            const m = s.summary;
            const body = $('statsBody');
            if (!m.attempts) {
                body.innerHTML = '<span class="text-body-secondary">Bu soru henüz bir sınavda cevaplanmadı.</span>';
            } else {
                body.innerHTML = `<div class="d-flex justify-content-between mb-2">
                        <span><strong class="fs-5">%${ui.formatNumber(m.correctRate)}</strong> doğru</span>
                        <span class="text-body-secondary">${ui.formatNumber(m.attempts)} kez soruldu</span></div>
                    <div class="text-body-secondary mb-3">${m.correct} doğru · ${m.wrong} yanlış · ${m.blank} boş (%${ui.formatNumber(m.blankRate)})</div>
                    <div class="d-grid gap-1">${s.options.map((o) => `
                        <div class="d-flex align-items-center gap-2" title="${o.option}: ${o.count} kişi (%${ui.formatNumber(o.rate)} cevaplayan)">
                            <span class="fw-semibold ${o.isCorrect ? 'text-success' : ''}">${o.option}${o.isCorrect ? ' <i class="bi bi-check-lg"></i>' : ''}</span>
                            <div class="progress progress-thin flex-grow-1" role="progressbar" aria-label="${o.option} şıkkı" aria-valuenow="${o.rate}" aria-valuemin="0" aria-valuemax="100">
                                <div class="progress-bar ${o.isCorrect ? 'bg-success' : 'bg-secondary'}" data-width="${o.rate}"></div></div>
                            <span class="text-end dash-count">%${ui.formatNumber(o.rate)}</span></div>`).join('')}</div>
                    ${m.attempts < 10 ? '<div class="text-body-secondary mt-2">Az veri: oranlar henüz güvenilir değil.</div>' : ''}`;
                ui.applyWidths(body);
            }
            $('statsCard').classList.remove('d-none');
        } catch { /* optional panel */ }
    }

    async function resolveReports(button) {
        ui.setBusy(button, true);
        try {
            const r = await api.put(`/api/admin/question-reports/questions/${idSegment}`, { status: 'Resolved', adminNote: 'Soru düzeltildi.' });
            ui.toast(`${r.count} bildirim çözüldü olarak kapatıldı.`);
            await loadReports();
            App.refreshReportCount();
        } catch (e) {
            ui.toast(e.message, 'danger');
        } finally {
            ui.setBusy(button, false);
        }
    }

    App.onReady(async () => {
        if (!isNew && !/^\d+$/.test(idSegment || '')) {
            $('editorLoading').innerHTML = '<div class="alert alert-danger">Geçersiz soru adresi.</div>';
            return;
        }
        renderOptions();
        try {
            await fillLookups();
            if (!isNew) showQuestion(await api.get(`/api/admin/questions/${idSegment}`));
        } catch (e) {
            $('editorLoading').innerHTML = `<div class="alert alert-danger">${esc(e.message)}</div><a href="/admin/sorular" class="btn btn-primary">Listeye dön</a>`;
            return;
        }

        if (isNew) {
            document.title = 'Yeni soru · Sınav Hazırlık';
            $('pageTitle').textContent = 'Yeni soru';
            $('crumb').textContent = 'Yeni';
            $('saveDraftButton').classList.remove('d-none');
            $('saveButton').textContent = 'Kaydet ve yayınla';
            const preset = new URLSearchParams(location.search).get('kategori');
            if (preset) $('qCategory').value = preset;
        } else {
            $('saveDraftButton').remove();
            $('deleteButton').addEventListener('click', remove);
            document.querySelectorAll('[data-status]').forEach((b) => b.addEventListener('click', () => setStatus(b.dataset.status, b)));
            $('imageFile').addEventListener('change', (e) => {
                const file = e.target.files[0];
                e.target.value = '';
                if (file) uploadImage(file);
            });
            $('imageRemove').addEventListener('click', (e) => removeImage(e.currentTarget));
            $('resolveAllButton').addEventListener('click', (e) => resolveReports(e.currentTarget));
            loadReports();
            loadStats();
        }

        // Two submit buttons on create: remember which one was used.
        document.querySelectorAll('#questionForm [type=submit]').forEach((b) =>
            b.addEventListener('click', () => { publishOnSave = b.dataset.publish === 'true'; }));
        ui.bindForm($('questionForm'), save);

        $('editorLoading').classList.add('d-none');
        $('editorView').classList.remove('d-none');
    });
})();
