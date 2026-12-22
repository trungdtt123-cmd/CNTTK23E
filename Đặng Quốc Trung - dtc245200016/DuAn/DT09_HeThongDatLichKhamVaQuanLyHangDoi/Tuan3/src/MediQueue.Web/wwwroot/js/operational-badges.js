(() => {
    'use strict';
    const badges = { appointments: document.querySelector('[data-badge="appointments"]'), queues: document.querySelector('[data-badge="queues"]') };
    if (!badges.appointments) return;
    let timer, sequence = 0, stopped = false, active = null;
    let socket = null, reconnectTimer = null, retry = 0, buffer = '', scope = null;
    const separator = '\x1e';
    const staffStatus = value => document.dispatchEvent(new CustomEvent('mediqueue:staff-status', { detail: value }));
    const invalidate = () => {
        document.dispatchEvent(new Event('mediqueue:staff-invalidated'));
        refresh();
    };
    function send(frame) { if (socket?.readyState === WebSocket.OPEN) socket.send(JSON.stringify(frame) + separator); }
    function connectRealtime(data) {
        const nextScope = data.role === 'Doctor' && data.doctorId
            ? `Doctor:${data.doctorId}:${data.serviceDate}`
            : ['Admin', 'Receptionist'].includes(data.role) ? data.role : null;
        if (!nextScope || scope === nextScope) return;
        socket?.close();
        scope = nextScope;
        const connect = () => {
            if (stopped) return;
            staffStatus('Đang kết nối…');
            const scheme = location.protocol === 'https:' ? 'wss:' : 'ws:';
            socket = new WebSocket(`${scheme}//${location.host}/realtime/hubs/queues`);
            buffer = '';
            socket.onopen = () => send({ protocol: 'json', version: 1 });
            socket.onmessage = event => {
                if (typeof event.data !== 'string') return;
                buffer += event.data;
                if (buffer.length > 65536) { socket.close(); return; }
                const frames = buffer.split(separator); buffer = frames.pop();
                for (const part of frames) {
                    let message; try { message = JSON.parse(part); } catch { socket.close(); return; }
                    if (!Object.keys(message).length) {
                        const target = data.role === 'Doctor' ? 'SubscribeQueue' : 'SubscribeStaffOperations';
                        const args = data.role === 'Doctor' ? [data.doctorId, data.serviceDate] : [];
                        send({ type: 1, invocationId: 'operations', target, arguments: args });
                    } else if (message.type === 1 && message.target === 'SessionExpired') {
                        scope = null; staffStatus('Phiên đã hết hạn'); socket?.close(); return;
                    } else if (message.type === 3 && message.invocationId === 'operations') {
                        if (message.error) { staffStatus('Không thể theo dõi trực tiếp'); scope = null; socket?.close(); return; }
                        const wasReconnect = retry > 0;
                        retry = 0;
                        staffStatus('Cập nhật trực tiếp');
                        if (wasReconnect) invalidate();
                    } else if (message.type === 1 && ['QueueChanged', 'OperationsChanged'].includes(message.target)) {
                        if (data.role === 'Doctor' && message.target === 'QueueChanged' &&
                            message.arguments?.[0]?.doctorId?.toLowerCase() !== data.doctorId.toLowerCase()) continue;
                        invalidate();
                    }
                }
            };
            socket.onclose = () => {
                if (stopped || scope !== nextScope) return;
                staffStatus('Tạm mất kết nối');
                reconnectTimer = setTimeout(connect, Math.min(30000, 1000 * 2 ** Math.min(retry++, 5)));
            };
        };
        connect();
    }
    const show = (node, count, label) => {
        if (!node || !Number.isInteger(count) || count < 0) return;
        node.hidden = count === 0;
        node.textContent = count > 99 ? '99+' : String(count);
        node.setAttribute('aria-label', `${count} ${label}`);
        node.parentElement?.setAttribute('aria-label', `${label}: ${count}`);
    };
    async function refresh() {
        if (stopped || document.hidden) return;
        const current = ++sequence;
        active?.abort();
        active = new AbortController();
        try {
            const response = await fetch('/dashboard/operational-summary', {
                credentials: 'same-origin', cache: 'no-store', signal: active.signal,
                headers: { 'Accept': 'application/json' }
            });
            if (!response.ok || response.redirected) throw new Error('summary unavailable');
            const data = await response.json();
            if (stopped || current !== sequence) return;
            show(badges.appointments, data.appointmentBadge, 'lịch cần theo dõi');
            show(badges.queues, data.queueBadge, 'lượt hàng đợi cần theo dõi');
            connectRealtime(data);
            clearTimeout(timer);
            if (data.nextExpiryAtUtc && data.serverTimeUtc) {
                const delay = Date.parse(data.nextExpiryAtUtc) - Date.parse(data.serverTimeUtc);
                timer = setTimeout(refresh, Math.max(250, Math.min(delay + 250, 2147483647)));
            }
        } catch (error) {
            if (error.name === 'AbortError') return;
            // Keep the last confirmed counts; a failed request is not evidence of zero.
            for (const node of Object.values(badges)) if (node) node.title = 'Chưa cập nhật được số lượng mới';
        }
    }
    window.addEventListener('focus', refresh);
    document.addEventListener('visibilitychange', () => { if (!document.hidden) refresh(); });
    document.addEventListener('mediqueue:queue-changed', refresh);
    window.addEventListener('pagehide', () => {
        stopped = true; clearTimeout(timer); clearTimeout(reconnectTimer); active?.abort(); socket?.close();
    }, { once: true });
    refresh();
})();
