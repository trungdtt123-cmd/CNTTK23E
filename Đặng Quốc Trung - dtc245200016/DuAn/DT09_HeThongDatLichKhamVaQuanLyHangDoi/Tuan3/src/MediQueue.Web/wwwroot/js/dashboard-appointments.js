(() => {
    'use strict';
    const cards = [...document.querySelectorAll('[data-dashboard-appointment]')];
    if (!cards.length) return;
    const ids = new Set(cards.map(card => card.dataset.dashboardAppointment.toLowerCase()));
    const separator = '\x1e';
    let socket, buffer = '', retry = 0, timer, stopped = false, nextInvocation = 0;
    const inFlight = new Map();
    const dirty = new Set();
    function send(frame) { if (socket?.readyState === WebSocket.OPEN) socket.send(JSON.stringify(frame) + separator); }
    function subscribe() {
        for (const id of ids) send({ type: 1, invocationId: `appointment-${++nextInvocation}`, target: 'SubscribeAppointment', arguments: [id] });
    }
    async function refreshCard(id) {
        const current = document.querySelector(`[data-dashboard-appointment="${id}"]`);
        if (!current) return;
        if (inFlight.has(id)) { dirty.add(id); return; }
        const controller = new AbortController();
        inFlight.set(id, controller);
        try {
            const response = await fetch(location.href, { credentials: 'same-origin', cache: 'no-store', signal: controller.signal });
            if (!response.ok || response.redirected) return;
            const page = new DOMParser().parseFromString(await response.text(), 'text/html');
            const updated = page.querySelector(`[data-dashboard-appointment="${id}"]`);
            if (stopped || !current.isConnected) return;
            if (updated) current.replaceWith(updated);
            else {
                current.remove(); ids.delete(id);
                send({ type: 1, target: 'UnsubscribeAppointment', arguments: [id] });
            }
            document.dispatchEvent(new Event('mediqueue:queue-changed'));
        } catch { /* Keep the last confirmed card until navigation or reconnection. */ }
        finally {
            inFlight.delete(id);
            if (dirty.delete(id) && ids.has(id) && !stopped) refreshCard(id);
        }
    }
    function handle(frame) {
        if (!Object.keys(frame).length) { subscribe(); return; }
        if (frame.type === 1 && frame.target === 'SessionExpired') { stopped = true; socket?.close(); return; }
        if (frame.type !== 1 || !['QueueChanged', 'AppointmentCancelled'].includes(frame.target)) return;
        const id = frame.arguments?.[0]?.appointmentId?.toLowerCase();
        if (id && ids.has(id)) refreshCard(id);
    }
    function connect() {
        if (stopped) return;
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
            for (const part of frames) { try { handle(JSON.parse(part)); } catch { socket.close(); break; } }
        };
        socket.onclose = () => {
            if (stopped) return;
            timer = setTimeout(connect, Math.min(30000, 1000 * 2 ** Math.min(retry++, 5)));
        };
    }
    window.addEventListener('pagehide', () => {
        stopped = true; clearTimeout(timer); for (const request of inFlight.values()) request.abort(); socket?.close();
    }, { once: true });
    connect();
})();
