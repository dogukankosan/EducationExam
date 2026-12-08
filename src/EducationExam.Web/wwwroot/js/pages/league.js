(() => {
    'use strict';
    const { api, ui } = App;
    const esc = ui.escapeHtml;
    const MONTHS = ['Ocak', 'Şubat', 'Mart', 'Nisan', 'Mayıs', 'Haziran', 'Temmuz', 'Ağustos', 'Eylül', 'Ekim', 'Kasım', 'Aralık'];
    const MAX_OFFSET = 104;
    const PAGE_SIZE = 50;

    const state = { period: 'Weekly', offset: 0, page: 1 };
    let me;

    function readUrl() {
        const params = new URLSearchParams(location.search);
        const period = params.get('donem');
        state.period = ['Weekly', 'Monthly', 'AllTime'].includes(period) ? period : 'Weekly';
        const offset = Number(params.get('geri'));
        state.offset = Number.isInteger(offset) && offset > 0 ? Math.min(offset, MAX_OFFSET) : 0;
    }

    function writeUrl() {
        const params = new URLSearchParams();
        if (state.period !== 'Weekly') params.set('donem', state.period);
        if (state.offset) params.set('geri', state.offset);
        history.replaceState(null, '', params.toString() ? `?${params}` : location.pathname);
    }

    /** PeriodEnd is exclusive (next Monday / next month's 1st), so the last day is one day before. */
    function periodLabel(league) {
        if (league.period === 'AllTime') return 'Tüm zamanlar';
        const start = league.periodStart;
        if (league.period === 'Monthly') {
            const m = /^(\d{4})-(\d{2})/.exec(start);
            return `${MONTHS[Number(m[2]) - 1]} ${m[1]}`;
        }
        const s = /^(\d{4})-(\d{2})-(\d{2})/.exec(start);
        const end = new Date(Date.UTC(Number(s[1]), Number(s[2]) - 1, Number(s[3]) + 6));
        const pad = (n) => String(n).padStart(2, '0');
        return `${ui.formatDate(start)} – ${pad(end.getUTCDate())}.${pad(end.getUTCMonth() + 1)}.${end.getUTCFullYear()}`;
    }

    function row(e, highlight) {
        // Users without exams in the period are listed by the API but get no rank or medal.
        const idle = e.examCount === 0;
        const medal = idle ? '–' : e.rank <= 3 ? `<i class="bi bi-award-fill medal-${e.rank}" aria-label="${e.rank}."></i>` : e.rank;
        return `<tr class="${highlight ? 'table-primary' : ''} ${idle ? 'text-body-secondary opacity-75' : ''}">
            <td class="text-center fw-semibold">${medal}</td>
            <td><div class="d-flex align-items-center gap-2">${ui.avatarHtml(e, 'md')}<div>
                <a href="/lig/kullanici/${e.userId}" class="link-body-emphasis text-decoration-none fw-semibold">${esc(e.fullName)}</a>
                ${highlight ? '<span class="badge text-bg-primary ms-1">Sen</span>' : ''}<div class="small text-body-secondary">${esc(e.userName)}</div></div></div></td>
            <td class="text-center">${e.examCount}</td>
            <td class="text-center d-none d-md-table-cell small"><span class="text-success">${e.correctCount}</span> / <span class="text-danger">${e.wrongCount}</span> / ${e.blankCount}</td>
            <td class="text-end">${ui.formatNumber(e.net)}</td>
            <td class="text-end fw-semibold">${ui.formatNumber(e.score)}</td>
            <td class="text-end d-none d-sm-table-cell">%${ui.formatNumber(e.successRate)}</td>
        </tr>`;
    }

    async function load() {
        writeUrl();
        const rows = document.getElementById('leagueRows');
        const isAllTime = state.period === 'AllTime';
        document.getElementById('periodNav').classList.toggle('d-none', isAllTime);
        try {
            const league = await api.get(`/api/league?period=${state.period}&offset=${isAllTime ? 0 : state.offset}&page=${state.page}&pageSize=${PAGE_SIZE}`);
            state.page = league.page;
            const totalPages = Math.max(1, Math.ceil(league.totalCount / league.pageSize));
            document.getElementById('leagueFooter').classList.toggle('d-none', totalPages <= 1);
            document.getElementById('leagueCount').textContent = `Toplam ${league.totalCount} kullanıcı`;
            document.getElementById('leaguePager').innerHTML = ui.pagerHtml(league.page, totalPages);
            document.getElementById('periodLabel').textContent = periodLabel(league);
            document.getElementById('newerButton').disabled = league.isCurrent;
            document.getElementById('olderButton').disabled = state.offset >= MAX_OFFSET;
            document.getElementById('periodInfo').textContent = league.isCurrent && league.nextResetAt
                ? `Bu dönem ${ui.formatDateTime(league.nextResetAt)}'da sona eriyor.`
                : isAllTime ? 'Başından beri tüm sınavlar.' : 'Geçmiş dönem sonuçları.';

            if (!league.entries.length) {
                rows.innerHTML = `<tr><td colspan="7">${ui.emptyState('trophy', 'Bu dönemde henüz sınav çözülmedi.')}</td></tr>`;
                return;
            }
            let html = league.entries.map((e) => row(e, e.userId === me.id)).join('');
            if (league.me && !league.entries.some((e) => e.userId === me.id)) {
                html += `<tr><td colspan="7" class="text-center text-body-secondary small">…</td></tr>${row(league.me, true)}`;
            }
            rows.innerHTML = html;
        } catch (e) {
            rows.innerHTML = `<tr><td colspan="7" class="text-danger text-center py-4">${esc(e.message)}</td></tr>`;
        }
    }

    App.onReady((user) => {
        me = user;
        readUrl();
        document.querySelector(`#periodTabs input[value="${state.period}"]`).checked = true;
        document.getElementById('periodTabs').addEventListener('change', (e) => {
            state.period = e.target.value;
            state.offset = 0;
            state.page = 1;
            load();
        });
        document.getElementById('olderButton').addEventListener('click', () => { state.offset++; state.page = 1; load(); });
        document.getElementById('newerButton').addEventListener('click', () => { state.offset = Math.max(0, state.offset - 1); state.page = 1; load(); });
        ui.bindPager(document.getElementById('leaguePager'), (p) => { state.page = p; load(); });
        load();
    });
})();
