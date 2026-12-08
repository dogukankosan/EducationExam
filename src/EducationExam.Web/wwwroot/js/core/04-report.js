/* "Hatalı soru bildir" dialog shared by the exam and result pages. */
(() => {
    'use strict';

    const App = (window.App = window.App || {});

    const REASONS = [
        ['WrongAnswer', 'Cevap anahtarı yanlış'],
        ['TextError', 'Soru/şık metninde hata'],
        ['WrongExplanation', 'Çözüm açıklaması hatalı'],
        ['ImageProblem', 'Görsel eksik veya hatalı'],
        ['Other', 'Diğer']
    ];

    /**
     * Opens the report dialog for question <orderNo> of exam <examId>.
     * Resolves true once the report is stored (or the user already had an open one), false when cancelled.
     */
    App.reportQuestion = (examId, orderNo) => new Promise((resolve) => {
        const { api, ui } = App;
        const esc = ui.escapeHtml;
        const el = document.createElement('div');
        el.className = 'modal fade';
        el.tabIndex = -1;
        el.innerHTML = `<div class="modal-dialog modal-dialog-centered"><form class="modal-content" novalidate>
            <div class="modal-header"><h2 class="modal-title fs-5"><i class="bi bi-flag me-2"></i>Soru ${orderNo} için hata bildir</h2>
                <button type="button" class="btn-close" data-bs-dismiss="modal" aria-label="Kapat"></button></div>
            <div class="modal-body">
                <div class="alert d-none" data-form-alert></div>
                <fieldset class="mb-3"><legend class="form-label fs-6">Sorun ne?</legend>
                ${REASONS.map(([value, label], i) => `<div class="form-check">
                    <input class="form-check-input" type="radio" name="reason" id="rr${i}" value="${value}" ${i === 0 ? 'checked' : ''}>
                    <label class="form-check-label" for="rr${i}">${esc(label)}</label></div>`).join('')}
                </fieldset>
                <label class="form-label" for="reportNote">Açıklama <span class="text-body-secondary small">(isteğe bağlı, “Diğer” için zorunlu)</span></label>
                <textarea class="form-control" id="reportNote" name="note" rows="3" maxlength="500" placeholder="Örn. doğru cevap B olmalı, çünkü…"></textarea>
                <div class="invalid-feedback" data-error-for="note"></div>
            </div>
            <div class="modal-footer"><button type="button" class="btn btn-secondary" data-bs-dismiss="modal">Vazgeç</button>
                <button type="submit" class="btn btn-warning"><i class="bi bi-send me-1"></i>Gönder</button></div>
        </form></div>`;
        document.body.appendChild(el);

        let sent = false;
        const modal = bootstrap.Modal.getOrCreateInstance(el);
        const form = el.querySelector('form');
        const alertBox = el.querySelector('[data-form-alert]');
        const note = el.querySelector('#reportNote');
        const showError = (message) => {
            alertBox.className = 'alert alert-danger';
            alertBox.textContent = message;
        };

        form.addEventListener('submit', async (e) => {
            e.preventDefault();
            const reason = form.querySelector('input[name="reason"]:checked').value;
            const text = note.value.trim();
            note.classList.remove('is-invalid');
            if (reason === 'Other' && !text) {
                note.classList.add('is-invalid');
                el.querySelector('[data-error-for="note"]').textContent = '“Diğer” seçildiğinde kısa bir açıklama yazın.';
                note.focus();
                return;
            }
            const button = form.querySelector('[type="submit"]');
            ui.setBusy(button, true);
            try {
                await api.post(`/api/exams/${examId}/questions/${orderNo}/report`, { reason, note: text || null });
                sent = true;
                ui.toast('Bildirimin alındı, teşekkürler. Yönetici inceleyecek.');
                modal.hide();
            } catch (err) {
                if (err.status === 409) {
                    sent = true;
                    ui.toast(err.message, 'info');
                    modal.hide();
                } else {
                    showError(err.errors ? Object.values(err.errors).flat().join(' ') : err.message);
                }
            } finally {
                ui.setBusy(button, false);
            }
        });
        el.addEventListener('shown.bs.modal', () => note.focus());
        el.addEventListener('hidden.bs.modal', () => { el.remove(); resolve(sent); });
        modal.show();
    });
})();
