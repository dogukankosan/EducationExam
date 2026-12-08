(() => {
    'use strict';
    const { api, ui } = App;
    const esc = ui.escapeHtml;
    const userId = Number(location.pathname.split('/')[3]);

    function periodCard(title, entry) {
        const body = entry
            ? `<div class="d-flex align-items-baseline gap-2"><span class="display-6 fw-semibold">${entry.rank}.</span><span class="text-body-secondary small">sıra</span></div>
               <div class="row text-center g-2 small mt-1">
                 <div class="col-4"><div class="fw-semibold">${ui.formatNumber(entry.score)}</div>Puan</div>
                 <div class="col-4"><div class="fw-semibold">${ui.formatNumber(entry.net)}</div>Net</div>
                 <div class="col-4"><div class="fw-semibold">%${ui.formatNumber(entry.successRate)}</div>Başarı</div>
               </div>
               <div class="small text-body-secondary mt-2">${entry.examCount} sınav · ${entry.solvedCount} soru</div>`
            : '<p class="text-body-secondary small mb-0">Bu dönemde sınav yok.</p>';
        return `<div class="col-md-4"><div class="card h-100"><div class="card-header fw-semibold small">${title}</div><div class="card-body">${body}</div></div></div>`;
    }

    function barColor(rate) {
        return rate >= 70 ? 'bg-success' : rate >= 40 ? 'bg-warning' : 'bg-danger';
    }

    App.onReady(async () => {
        let s;
        try {
            s = await api.get(`/api/league/users/${userId}`);
        } catch (e) {
            document.getElementById('statsLoading').innerHTML = `<div class="alert alert-danger">${esc(e.message)}</div>`;
            return;
        }
        document.title = `${s.fullName} · Sınav Hazırlık`;
        document.getElementById('statsName').textContent = s.fullName;
        document.getElementById('statsAvatar').innerHTML = ui.avatarHtml(s, 'lg');
        document.getElementById('statsUserName').textContent = s.userName;
        api.get(`/api/badges/users/${userId}`).then((b) => {
            const earned = b.badges.filter((x) => x.earned);
            document.getElementById('badgeSummary').innerHTML =
                `<i class="bi bi-fire streak-flame me-1"></i>${b.currentStreak} gün seri · en uzun ${b.bestStreak} gün`;
            document.getElementById('badgeList').innerHTML = earned.length
                ? earned.map((x) => `<span class="d-inline-flex align-items-center gap-2" title="${esc(x.description)}">
                    <span class="badge-medal sm bm-${esc(x.color)}"><i class="bi bi-${esc(x.icon)}"></i></span><span class="small fw-semibold">${esc(x.name)}</span></span>`).join('')
                : '<span class="small text-body-secondary">Henüz rozet yok.</span>';
            document.getElementById('badgeCard').classList.remove('d-none');
        }).catch(() => { /* optional */ });
        document.getElementById('periodCards').innerHTML =
            periodCard('Bu hafta', s.weekly) + periodCard('Bu ay', s.monthly) + periodCard('Tüm zamanlar', s.allTime);

        const cats = document.getElementById('categoryStats');
        cats.innerHTML = s.categories.length
            ? s.categories.map((c) => `
                <div class="mb-3">
                    <div class="d-flex justify-content-between small mb-1">
                        <span class="fw-semibold">${esc(c.categoryPath)}</span>
                        <span class="text-body-secondary">${c.correctCount} D · ${c.wrongCount} Y · ${c.blankCount} B — %${ui.formatNumber(c.successRate)}</span>
                    </div>
                    <div class="progress progress-thin" role="progressbar" aria-label="${esc(c.categoryPath)} başarı" aria-valuenow="${c.successRate}" aria-valuemin="0" aria-valuemax="100">
                        <div class="progress-bar ${barColor(c.successRate)}" data-width="${c.successRate}"></div>
                    </div>
                </div>`).join('')
            : ui.emptyState('bar-chart', 'Henüz istatistik yok.');
        ui.applyWidths(cats);

        document.getElementById('recentList').innerHTML = s.recentExams.length
            ? s.recentExams.map((e) => `<li class="list-group-item">
                <div class="d-flex justify-content-between"><span class="small">${ui.formatDateTime(e.startedAt)}</span>${ui.examStatusBadge(e.status)}</div>
                <div class="small text-body-secondary">${e.correctCount} D · ${e.wrongCount} Y · ${e.blankCount} B — Net ${ui.formatNumber(e.net)} · ${ui.formatNumber(e.score)} puan</div>
              </li>`).join('')
            : `<li class="list-group-item">${ui.emptyState('journal', 'Henüz sınav yok.')}</li>`;

        document.getElementById('statsLoading').classList.add('d-none');
        document.getElementById('statsView').classList.remove('d-none');
    });
})();
