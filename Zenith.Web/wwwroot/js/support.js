// 🆕 (2026-09-12, đợt 10) HỘP THƯ HỖ TRỢ — thời gian thực qua SignalR (/hubs/support).
//
// Nạp trên MỌI trang đã đăng nhập (không chỉ trang hộp thư): Admin trả lời lúc sinh viên đang ở
// trang Quiz thì vẫn phải có toast + chuông sáng lên, không đợi lượt hỏi chuông định kỳ 2 phút.
//
// Tin do CHÍNH mình gửi về hai lần (một từ phản hồi POST, một từ hub phát cho nhóm của mình —
// hub không biết kết nối nào vừa gửi). Chống trùng bằng data-mid: tin đã có trên màn hình thì bỏ.
(function () {
    'use strict';
    const log = document.getElementById('support-thread');

    function veTin(m) {
        if (!log || String(m.threadId) !== log.dataset.thread) return false;
        if (log.querySelector('[data-mid="' + m.id + '"]')) return true;   // đã có — chống trùng
        const laToi = (log.dataset.meAdmin === '1') === !!m.fromAdmin;
        const div = document.createElement('div');
        div.className = 'td-smsg ' + (laToi ? 'is-me' : 'is-peer');
        div.dataset.mid = m.id;
        const bong = document.createElement('div');
        bong.className = 'td-smsg-bubble';
        bong.textContent = m.body;              // textContent: nội dung người dùng gõ, không bao giờ là HTML
        const nho = document.createElement('small');
        // Nhãn người gửi. Bên sinh viên chỉ có hai người nên tin của mình gọi là "Bạn". Bên Admin
        // thì hộp thư dùng CHUNG cả nhóm — tin của Admin KHÁC cũng mang fromAdmin = true, nên luôn
        // hiện tên máy chủ gửi kèm, không bao giờ gọi nhầm tin của đồng nghiệp là "Bạn".
        const laSinhVienXem = log.dataset.meAdmin !== '1';
        const nhan = laSinhVienXem
            ? (m.fromAdmin ? (m.senderName || 'Admin') : 'Bạn')
            : (m.senderName || (m.fromAdmin ? 'Admin' : 'Sinh viên'));
        nho.textContent = nhan + ' · ' + m.at;
        div.append(bong, nho);
        log.append(div);
        log.scrollTop = log.scrollHeight;
        const st = document.getElementById('support-status');
        if (st && m.status) st.textContent = m.status;
        return true;
    }

    if (log) log.scrollTop = log.scrollHeight;

    // Gửi bằng fetch để không tải lại trang (mất vị trí cuộn, nháy màn hình). Không có JS thì form
    // vẫn POST bình thường và máy chủ chuyển hướng về đúng trang — xem SupportController.Send.
    const form = document.getElementById('support-form');
    if (form && typeof zenithFetch === 'function') {
        const o = form.querySelector('textarea');
        let dangGui = false;
        form.addEventListener('submit', async e => {
            e.preventDefault();
            const noiDung = o.value.trim();
            if (!noiDung || dangGui) return;   // chặn bấm đúp gửi hai tin giống nhau
            dangGui = true;
            try {
                const fd = new FormData(form);
                fd.set('body', noiDung);
                const res = await zenithFetch(form.action, { method: 'POST', body: fd });
                if (!res.ok) {
                    const err = await res.json().catch(() => ({}));
                    if (typeof showToast === 'function') showToast(err.error || 'Không gửi được tin nhắn.', 'error');
                    return;
                }
                veTin(await res.json());
                o.value = '';
            } catch (_) {
                if (typeof showToast === 'function') showToast('Mất kết nối — tin chưa được gửi.', 'error');
            } finally { dangGui = false; o.focus(); }
        });
        o.addEventListener('keydown', e => {
            if (e.key === 'Enter' && !e.shiftKey && !e.isComposing) { e.preventDefault(); form.requestSubmit(); }
        });
    }

    if (typeof signalR === 'undefined') return;
    const conn = new signalR.HubConnectionBuilder()
        .withUrl('/hubs/support')
        .withAutomaticReconnect([0, 2000, 5000, 10000])
        .configureLogging(signalR.LogLevel.Warning)
        .build();

    conn.on('SupportMessage', m => {
        if (veTin(m)) return;   // đang mở đúng cuộc trò chuyện ⇒ đã hiện, không cần toast
        // Tin do phía MÌNH gửi (tab khác, hoặc Admin khác trả lời) không cần toast — chỉ báo tin của phía bên kia.
        if ((document.body.dataset.admin === '1') === !!m.fromAdmin) return;
        if (typeof showToast === 'function')
            showToast((m.fromAdmin ? 'Admin: ' : m.senderName + ': ') + String(m.body).slice(0, 80), 'info', 6000);   // 🔧 đợt 36: bỏ emoji, toast đã có icon
        window.zenithRefreshNotifications?.();
    });
    conn.on('SupportThreadNew', t => {
        if (typeof showToast === 'function') showToast(t.kind + ' mới: ' + t.subject, 'info', 6000);
        window.zenithRefreshNotifications?.();
    });
    conn.start().catch(err => console.warn('SignalR SupportHub không kết nối được:', err));
})();
