(() => {
    'use strict';
    const root = document.querySelector('[data-staff-dashboard]');
    if (!root) return;
    const status = root.querySelector('[data-staff-live-status]');
    let timer, active = null, sequence = 0, stopped = false;
    const label = value => { if (status) status.textContent = value; };
    async function refresh() {
        if (stopped || document.hidden) return;
        const current = ++sequence;
        active?.abort();
        active = new AbortController();
        label('Đang cập nhật…');
        try {
            const response = await fetch(location.href, {
                credentials: 'same-origin', cache: 'no-store', signal: active.signal,
                headers: { 'X-Requested-With': 'XMLHttpRequest' }
            });
            if (!response.ok || response.redirected) throw new Error('Dashboard unavailable');
            const page = new DOMParser().parseFromString(await response.text(), 'text/html');
            const nextRoot = page.querySelector('[data-staff-dashboard]');
            const next = nextRoot?.querySelector('[data-dashboard-live="content"]');
            const currentContent = root.querySelector('[data-dashboard-live="content"]');
            if (!next || !currentContent || nextRoot.dataset.staffDashboard !== root.dataset.staffDashboard ||
                nextRoot.dataset.dashboardDate !== root.dataset.dashboardDate || current !== sequence || stopped) return;
            const scroll = window.scrollY;
            const listScroll = currentContent.querySelector('.dashboard-appointments')?.scrollTop ?? 0;
            currentContent.replaceWith(next);
            const newList = next.querySelector('.dashboard-appointments');
            if (newList) newList.scrollTop = listScroll;
            window.scrollTo(0, scroll);
            label('Dữ liệu đã cập nhật');
        } catch (error) {
            if (error.name !== 'AbortError') label('Chưa cập nhật được dữ liệu mới');
        }
    }
    function schedule() {
        if (stopped || document.hidden) return;
        clearTimeout(timer);
        timer = setTimeout(refresh, 300);
    }
    document.addEventListener('mediqueue:staff-invalidated', schedule);
    document.addEventListener('mediqueue:staff-status', event => label(event.detail));
    document.addEventListener('visibilitychange', () => { if (!document.hidden) schedule(); });
    window.addEventListener('focus', schedule);
    window.addEventListener('pagehide', () => {
        stopped = true; clearTimeout(timer); active?.abort();
    }, { once: true });
})();
