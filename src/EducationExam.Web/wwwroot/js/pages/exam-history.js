(() => {
    'use strict';
    const { api, ui } = App;
    const PAGE_SIZE = 20;

    function pageFromUrl() {
        const p = Number(new URLSearchParams(location.search).get('sayfa'));
        return Number.isInteger(p) && p > 0 ? p : 1;
    }

    function renderPager(page, totalPages) {
        const pager = document.getElementById('pager');
        if (totalPages <= 1) {
            pager.innerHTML = '';
            return;
        }
        const item = (p, label, disabled, active) =>
            `<li class="page-item ${disabled ? 'disabled' : ''} ${active ? 'active' : ''}">
                <a class="page-link" href="?sayfa=${p}" data-page="${p}" ${active ? 'aria-current="page"' : ''}>${label}</a></li>`;
        const from = Math.max(1, page - 2);
        const to = Math.min(totalPages, page + 2);
        let html = item(page - 1, '‹', page === 1, false);
        for (let p = from; p <= to; p++) html += item(p, p, false, p === page);
        html += item(page + 1, '›', page === totalPages, false);
        pager.innerHTML = html;
    }

    async function load(page) {
        const rows = document.getElementById('examRows');
        try {
            const result = await api.get(`/api/exams?page=${page}&pageSize=${PAGE_SIZE}`);
            const totalPages = Math.max(1, Math.ceil(result.totalCount / result.pageSize));
            if (!result.items.length) {
                rows.innerHTML = `<tr><td colspan="8">${ui.emptyState('journal', 'Henüz sınav çözmedin.')}</td></tr>`;
            } else {
                rows.innerHTML = result.items.map((e) => {
                    const running = e.status === 'InProgress';
                    const href = running ? `/sinav/${e.id}` : `/sinav/${e.id}/sonuc`;
                    return `<tr class="position-relative">
                        <td><a href="${href}" class="stretched-link text-reset text-decoration-none">${ui.formatDateTime(e.startedAt)}</a></td>
                        <td><div class="d-flex flex-wrap gap-1">${ui.examModeBadge(e.mode)} ${ui.examStatusBadge(e.status)}</div></td>
                        <td class="text-center text-success d-none d-sm-table-cell">${running ? '–' : e.correctCount}</td>
                        <td class="text-center text-danger d-none d-sm-table-cell">${running ? '–' : e.wrongCount}</td>
                        <td class="text-center d-none d-sm-table-cell">${running ? '–' : e.blankCount}</td>
                        <td class="text-end fw-semibold">${running ? '–' : ui.formatNumber(e.net)}${running ? '' : `<div class="small fw-normal text-body-secondary text-nowrap d-sm-none">${e.correctCount}D ${e.wrongCount}Y ${e.blankCount}B</div>`}</td>
                        <td class="text-end">${running ? '–' : `${ui.formatNumber(e.score)} <span class="text-body-secondary small d-none d-sm-inline">/ ${ui.formatNumber(e.maxScore)}</span>`}</td>
                        <td class="text-end d-none d-sm-table-cell"><a class="btn btn-sm ${running ? 'btn-warning' : 'btn-outline-primary'}" href="${href}" aria-label="${running ? 'Devam et' : 'İncele'}"><span class="d-none d-sm-inline">${running ? 'Devam et' : 'İncele'}</span><i class="bi bi-chevron-right d-sm-none"></i></a></td>
                    </tr>`;
                }).join('');
            }
            document.getElementById('pageInfo').textContent = result.totalCount ? `Toplam ${result.totalCount} sınav` : '';
            renderPager(result.page, totalPages);
        } catch (e) {
            rows.innerHTML = `<tr><td colspan="8" class="text-danger text-center py-4">${ui.escapeHtml(e.message)}</td></tr>`;
        }
    }

    App.onReady(() => {
        load(pageFromUrl());
        document.getElementById('pager').addEventListener('click', (e) => {
            const link = e.target.closest('[data-page]');
            if (!link) return;
            e.preventDefault();
            if (link.closest('.disabled, .active')) return;
            history.pushState(null, '', `?sayfa=${link.dataset.page}`);
            load(Number(link.dataset.page));
        });
        window.addEventListener('popstate', () => load(pageFromUrl()));
    });
})();
