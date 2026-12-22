(() => {
    'use strict';
    const selector = '#realtime-region';
    let region = document.querySelector(selector);
    if (!region || !['appointment', 'queue'].includes(region.dataset.realtimeKind) ||
        !region.dataset.doctorId || !region.dataset.serviceDate) return;

    const appointmentId = region.dataset.appointmentId;
    const isAppointment = region.dataset.realtimeKind === 'appointment';
    if (isAppointment && !appointmentId) return;
    const doctorId = region.dataset.doctorId;
    const serviceDate = region.dataset.serviceDate;
    const separator = '\x1e';
    let socket = null;
    let buffer = '';
    let connected = false;
    let stopped = false;
    let reconnectAttempt = 0;
    let reconnectTimer = null;
    let refreshTimer = null;
    let refreshInFlight = false;
    let pendingRefresh = false;
    let desiredVersion = Number(region.dataset.queueVersion || '0');
    let requestNumber = 0;
    let staleRetries = 0;
    let pendingHelpTimer = null;
    let issuanceSignalSeen = false;

    function pendingHelp() {
        clearTimeout(pendingHelpTimer);
        if (!isAppointment || region.dataset.appointmentStatus !== 'PendingNumber') return;
        pendingHelpTimer = setTimeout(() => {
            const help = region.querySelector('[data-pending-help]');
            if (help && region.dataset.appointmentStatus === 'PendingNumber')
                help.textContent = 'Quá trình cấp số đang mất nhiều thời gian hơn dự kiến. Lịch khám của bạn đã được ghi nhận.';
        }, 12000);
    }
    function issuedToast(number) {
        const host = document.createElement('div');
        host.className = 'toast-region';
        host.setAttribute('aria-live', 'polite');
        const toast = document.createElement('div');
        toast.className = 'app-toast app-toast--success';
        toast.setAttribute('role', 'status');
        const message = document.createElement('p');
        message.textContent = `Bạn đã được cấp số thứ tự ${number}.`;
        toast.appendChild(message);
        host.appendChild(toast);
        document.body.appendChild(host);
        setTimeout(() => host.remove(), 6500);
    }

    function status(message) {
        const label = document.querySelector('[data-realtime-status]');
        if (label) label.textContent = message;
    }
    function send(message) {
        if (socket?.readyState === WebSocket.OPEN) socket.send(JSON.stringify(message) + separator);
    }
    function subscribe() {
        const method = isAppointment ? 'SubscribeAppointment' : 'SubscribeQueue';
        const args = isAppointment ? [appointmentId] : [doctorId, serviceDate];
        send({ type: 1, invocationId: 'subscribe', target: method, arguments: args });
    }
    function scheduleRefresh(delay = 160) {
        pendingRefresh = true;
        clearTimeout(refreshTimer);
        refreshTimer = setTimeout(refresh, delay);
    }
    function busy() {
        return document.querySelector('.modal.show, [data-queue-command] button[type="submit"]:disabled');
    }
    async function refresh() {
        if (stopped || refreshInFlight || busy()) return;
        pendingRefresh = false;
        refreshInFlight = true;
        const number = ++requestNumber;
        try {
            const response = await fetch(location.href, {
                credentials: 'same-origin', cache: 'no-store', headers: { 'X-Requested-With': 'XMLHttpRequest' }
            });
            if (!response.ok || response.redirected) throw new Error('Snapshot unavailable');
            const documentNext = new DOMParser().parseFromString(await response.text(), 'text/html');
            const next = documentNext.querySelector(selector);
            if (!next || next.dataset.doctorId !== doctorId || next.dataset.serviceDate !== serviceDate)
                throw new Error('Snapshot scope changed');
            const version = Number(next.dataset.queueVersion || '0');
            const current = Number(region.dataset.queueVersion || '0');
            if (number !== requestNumber || version < current) return;
            if (version < desiredVersion) {
                staleRetries++;
                if (staleRetries <= 3) scheduleRefresh(500 * 2 ** (staleRetries - 1));
                else status('Chưa tải được dữ liệu mới. Vui lòng làm mới.');
                return;
            }
            const wasPending = region.dataset.appointmentStatus === 'PendingNumber';
            const issuedNumber = next.dataset.queueNumber;
            region.replaceWith(next);
            region = next;
            if (issuanceSignalSeen && wasPending && next.dataset.appointmentStatus === 'Waiting' && issuedNumber) {
                issuedToast(issuedNumber.padStart(3, '0'));
                region.querySelector('.patient-queue-card')?.classList.add('patient-queue-arrival');
            }
            issuanceSignalSeen = false;
            pendingHelp();
            staleRetries = 0;
            desiredVersion = Math.max(desiredVersion, version);
            status(connected ? 'Cập nhật trực tiếp' : 'Tạm mất kết nối');
        } catch {
            status(connected ? 'Chưa tải được dữ liệu mới' : 'Tạm mất kết nối');
        } finally {
            refreshInFlight = false;
            if (pendingRefresh && !busy()) scheduleRefresh(250);
        }
    }
    function handle(message) {
        if (Object.keys(message).length === 0) { subscribe(); return; }
        if (message.type === 3 && message.invocationId === 'subscribe') {
            if (message.error) { status('Không thể theo dõi trực tiếp'); stopped = true; socket?.close(); return; }
            connected = true;
            reconnectAttempt = 0;
            status('Cập nhật trực tiếp');
            scheduleRefresh(0);
            return;
        }
        if (message.type === 1 && message.target === 'SessionExpired') {
            stopped = true;
            status('Phiên đã hết hạn. Vui lòng đăng nhập lại.');
            socket?.close();
            return;
        }
        if (message.type === 1 && message.target === 'QueueChanged') {
            const signal = message.arguments?.[0];
            if (!signal || signal.doctorId?.toLowerCase() !== doctorId.toLowerCase() ||
                signal.serviceDate !== serviceDate ||
                (isAppointment && signal.appointmentId?.toLowerCase() !== appointmentId.toLowerCase())) return;
            document.dispatchEvent(new Event('mediqueue:queue-changed'));
            const version = Number(signal.queueVersion || 0);
            if (version <= Number(region.dataset.queueVersion || '0')) return;
            if (isAppointment && region.dataset.appointmentStatus === 'PendingNumber') issuanceSignalSeen = true;
            desiredVersion = Math.max(desiredVersion, version);
            staleRetries = 0;
            scheduleRefresh();
        }
        if (message.type === 1 && message.target === 'AppointmentCancelled' && isAppointment &&
            message.arguments?.[0]?.appointmentId?.toLowerCase() === appointmentId.toLowerCase())
        {
            document.dispatchEvent(new Event('mediqueue:queue-changed'));
            scheduleRefresh();
        }
    }
    function connect() {
        if (stopped) return;
        status(reconnectAttempt ? 'Đang kết nối lại…' : 'Đang kết nối…');
        const scheme = location.protocol === 'https:' ? 'wss:' : 'ws:';
        socket = new WebSocket(`${scheme}//${location.host}/realtime/hubs/queues`);
        buffer = '';
        socket.onopen = () => send({ protocol: 'json', version: 1 });
        socket.onmessage = event => {
            if (typeof event.data !== 'string') return;
            buffer += event.data;
            if (buffer.length > 65536) { socket.close(); return; }
            const frames = buffer.split(separator);
            buffer = frames.pop();
            for (const frame of frames) {
                try { handle(JSON.parse(frame)); } catch { socket.close(); break; }
            }
        };
        socket.onclose = () => {
            connected = false;
            if (stopped) return;
            status('Tạm mất kết nối');
            const delay = Math.min(30000, 1000 * 2 ** Math.min(reconnectAttempt++, 5));
            reconnectTimer = setTimeout(connect, delay);
        };
    }
    document.addEventListener('hidden.bs.modal', () => { if (pendingRefresh) scheduleRefresh(0); });
    window.addEventListener('pagehide', () => {
        stopped = true;
        clearTimeout(reconnectTimer);
        clearTimeout(refreshTimer);
        clearTimeout(pendingHelpTimer);
        socket?.close();
    }, { once: true });
    pendingHelp();
    connect();
})();
