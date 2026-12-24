/* ═══════════════════════════════════════════════════════════════════════════
   🆕 (2026-09-11, đợt 9) THIÊN ĐỈNH — hành vi của khung giao diện.
   🔧 (2026-10-26, đợt 30) Giao diện Zenith UI: CHỈ GIỮ chuyển động có mục đích.
   Nạp SAU zenith.js (dùng lại docPhien/luuPhien, READER_PENDING_KEY, openSearch).

   Ba phần, mỗi phần tự kiểm phần tử mình cần rồi mới chạy — trang nào không có phần tử
   đó (Take, Review, Auth đặt Layout = null) thì phần đó lặng lẽ bỏ qua thay vì ném lỗi.
     1. (đợt 32: nền trời chuyển hẳn sang CSS — xem mục 1 bên dưới.)
     2. Chuông thông báo.
     3. Bong bóng chat kiểu Messenger: kéo thả, tự hít vào mép, khung làm nhanh.
   ĐÃ BỎ ở đợt 30 (August: "animation làm nghiêng tài liệu", rối mắt): nghiêng 3D theo chuột,
   nút "nam châm", quầng sáng theo con trỏ, gạch sáng trượt trên thanh điều hướng, nền lệch
   theo chuột (parallax), sao băng. Những thứ đó chuyển động mà không nói gì với người học.
   Tôn trọng "giảm chuyển động" của hệ điều hành: nền đứng yên.
   ═══════════════════════════════════════════════════════════════════════════ */
(function () {
    'use strict';


    // ─────────────────────────────────────────────────────────────────────────
    // 1. NỀN TRỜI — 🔧 (2026-10-27, đợt 32) ĐÃ CHUYỂN SANG CSS (zenith-ui.css mục 4, #td-sky).
    // ─────────────────────────────────────────────────────────────────────────
    // Bản canvas đợt 30–31 vẽ lại CẢ MÀN HÌNH ở mọi khung hình (gradient nền + 3 tinh vân + 160 sao) bằng CPU.
    // Đo bằng Playwright, CPU chậm 4×: trang Tổng quan còn ~6 khung/giây. Nay nền quầng là CSS tĩnh (vẽ một lần) và
    // sao là ba lớp ô lặp trôi bằng transform — card đồ hoạ tự làm, không còn vòng requestAnimationFrame nào ở đây.

    // ─────────────────────────────────────────────────────────────────────────
    // 2. CHUÔNG THÔNG BÁO
    // ─────────────────────────────────────────────────────────────────────────
    // Máy chủ tính danh sách tại chỗ (NotificationRules); trình duyệt chỉ nhớ Id nào ĐÃ ĐỌC.
    // Lưu ở localStorage chứ không ở máy chủ: "đã đọc" là chuyện của từng thiết bị, và làm vậy
    // thì không cần bảng mới hay migration cho một tính năng thuần giao diện.
    const bell = document.getElementById('td-bell');
    const noti = document.getElementById('td-noti');
    if (bell && noti) {
        const list = document.getElementById('td-noti-list');
        const dot = document.getElementById('td-bell-dot');
        const KHOA_DA_DOC = 'zenith_td_read';
        const KHOA_DA_BAO = 'zenith_td_toasted';   // sessionStorage: mỗi phiên chỉ bật toast một lần cho mỗi Id
        let items = [];

        const docSet = (fn, k) => { try { return new Set(JSON.parse(fn(k) || '[]')); } catch { return new Set(); } };
        const daDoc = () => docSet(docTuyChon, KHOA_DA_DOC);
        const ghiDaDoc = s => luuTuyChon(KHOA_DA_DOC, JSON.stringify([...s].slice(-200)));   // cắt 200: Id cũ không bao giờ quay lại, giữ mãi chỉ phình bộ nhớ

        const thoiGian = iso => {
            const phut = Math.round((Date.now() - new Date(iso).getTime()) / 60000);
            if (!isFinite(phut) || phut < 1) return 'vừa xong';
            if (phut < 60) return phut + ' phút trước';
            if (phut < 1440) return Math.round(phut / 60) + ' giờ trước';
            return Math.round(phut / 1440) + ' ngày trước';
        };

        // Dựng bằng DOM + textContent: tiêu đề chứa TÊN TÀI LIỆU do người dùng đặt — nối
        // chuỗi vào innerHTML là mở cửa cho XSS qua tên tệp.
        const ve = () => {
            const doc = daDoc();
            const chuaDoc = items.filter(i => !doc.has(i.id)).length;
            dot.hidden = chuaDoc === 0;
            dot.textContent = chuaDoc > 9 ? '9+' : String(chuaDoc);
            list.replaceChildren();
            if (items.length === 0) {
                const p = document.createElement('p'); p.className = 'td-noti-empty';
                p.textContent = 'Không có gì cần làm lúc này. Bầu trời đang sáng.';
                list.appendChild(p); return;
            }
            items.forEach(i => {
                const a = document.createElement('a');
                a.href = i.url; a.className = 'td-noti-item' + (doc.has(i.id) ? '' : ' is-new');
                const ic = document.createElement('span'); ic.className = 'td-noti-ic';
                // 🔧 (2026-11-04, đợt 36) emoji của thông báo (NotificationRules) → icon SVG cùng bộ (zIconOf ở zenith.js).
                if (typeof zIcon === 'function') ic.appendChild(zIcon(zIconOf(i.icon))); else ic.textContent = i.icon;
                const bd = document.createElement('span'); bd.className = 'td-noti-bd';
                const b = document.createElement('b'); b.textContent = i.title;
                const s = document.createElement('small'); s.textContent = i.body;
                const tm = document.createElement('time'); tm.textContent = thoiGian(i.at);
                bd.append(b, s, tm); a.append(ic, bd);
                a.addEventListener('click', async ev => {
                    const d = daDoc(); d.add(i.id); ghiDaDoc(d);
                    // Lịch học ĐẾN GIỜ: bấm vào nghĩa là "đang vào học" ⇒ báo máy chủ đánh dấu
                    // xong (lịch lặp tự dời sang lần sau) RỒI mới chuyển trang. Không làm vậy thì
                    // thông báo "Đến giờ học" treo mãi trên chuông dù đã học xong.
                    // Id có dạng "remind:{guid}:{ticks}" — xem ReminderRules.ToNotifications.
                    if (i.kind === 'Reminder') {
                        ev.preventDefault();
                        const guid = String(i.id).split(':')[1];
                        try { await zenithFetch('/reminder/done/' + encodeURIComponent(guid), { method: 'POST', headers: { 'Accept': 'application/json' } }); }
                        catch { /* không đánh dấu được vẫn cho vào học — học quan trọng hơn sổ sách */ }
                        window.location.href = i.url;
                    }
                });
                list.appendChild(a);
            });
        };

        const tai = async () => {
            try {
                const r = await zenithFetch('/notification/list', { headers: { 'Accept': 'application/json' } });
                if (!r.ok) return;
                items = await r.json();
                ve();
                // Toast chỉ dành cho việc MỚI XẢY RA trong lúc đang dùng; mỗi Id một lần mỗi phiên.
                // 🔧 (2026-12-24, đợt 61) Trước đây lần tải trang đầu tiên của phiên cũng bật toast cho thông báo tồn từ trước, nên vừa đăng nhập
                // đã có một hộp chữ đè lên trang (ở trang Học nó che luôn ô nhập câu hỏi). Số đỏ trên chuông đã nói đúng điều đó ⇒ lần
                // đầu chỉ ghi nhận là đã báo. Tài liệu xử lý xong thì zenith.js đã có toast riêng, đứng sẵn ở khu đó thì trang đã nói.
                const phienMoi = docPhien(KHOA_DA_BAO) === null;   // bị chặn lưu trữ cũng ra null ⇒ không toast, chuông vẫn đủ
                const khu = u => (String(u || '').split(/[?#]/)[0].split('/')[1] || '').toLowerCase();
                const oDay = khu(location.pathname);
                const boQua = i => khu(i.url) === 'document' || khu(i.url) === oDay || (oDay === 'dashboard' && khu(i.url) === 'flashcard');
                const doc = daDoc(), daBao = docSet(docPhien, KHOA_DA_BAO);
                const moi = phienMoi ? null : items.find(i => !doc.has(i.id) && !daBao.has(i.id) && !boQua(i));
                if (phienMoi) luuPhien(KHOA_DA_BAO, JSON.stringify(items.map(i => i.id)));
                if (moi && typeof showToast === 'function') {
                    daBao.add(moi.id); luuPhien(KHOA_DA_BAO, JSON.stringify([...daBao]));
                    // 🔧 (2026-09-28, đợt 18) BỎ escapeHtml — showToast đã dựng bằng textContent
                    // từ bản 18/09, nên escape thêm ở đây là escape HAI LẦN. Triệu chứng: khoá học
                    // tên "Toán & Lý" hiện trên toast thành "Toán &amp; Lý"; dấu nháy thành &#39;.
                    // 🔧 (2026-12-02, đợt 47) Bỏ moi.icon khỏi chữ toast: icon từ máy chủ là EMOJI (🗂, 🎯…) — danh sách chuông
                    // đã đổi nó sang icon nét mảnh qua zIconOf, còn toast in thẳng nên hiện "🗂 7 thẻ đến hạn ôn" mỗi lần
                    // đăng nhập. Toast đã có icon riêng theo loại ('info'), thêm emoji vừa lệch bộ icon vừa thừa.
                    showToast(moi.title, 'info', 4500);
                }
            } catch { /* mất mạng: giữ danh sách cũ, lần sau thử lại */ }
        };
        window.zenithRefreshNotifications = tai;   // zenith.js gọi khi SignalR báo tài liệu xử lý xong

        const dong = () => { noti.hidden = true; bell.setAttribute('aria-expanded', 'false'); };
        bell.addEventListener('click', e => {
            e.stopPropagation();
            noti.hidden = !noti.hidden; bell.setAttribute('aria-expanded', String(!noti.hidden));
            if (!noti.hidden) tai();
        });
        document.addEventListener('click', e => { if (!noti.hidden && !e.target.closest('.td-bell-wrap')) dong(); });
        addEventListener('keydown', e => { if (e.key === 'Escape' && !noti.hidden) { dong(); bell.focus(); } });
        document.getElementById('td-noti-read')?.addEventListener('click', () => {
            const d = daDoc(); items.forEach(i => d.add(i.id)); ghiDaDoc(d); ve();
        });

        tai();
        // 2 phút: đủ nhanh để thấy tài liệu xử lý xong, đủ thưa để không dội máy chủ. Tab ẩn
        // thì bỏ lượt — không ai nhìn chuông.
        setInterval(() => { if (!document.hidden) tai(); }, 120000);
        document.addEventListener('visibilitychange', () => { if (!document.hidden) tai(); });
    }

    // ─────────────────────────────────────────────────────────────────────────
    // 3. BONG BÓNG CHAT
    // ─────────────────────────────────────────────────────────────────────────
    const bub = document.getElementById('td-bub');
    const mini = document.getElementById('td-mini');
    if (!bub || !mini) return;

    const log = document.getElementById('td-log');
    const KHOA_VI_TRI = 'zenith_td_bubble';

    // Nhớ vị trí bong bóng giữa các trang (localStorage qua hàm bọc của zenith.js). Không
    // nhớ thì mỗi lần chuyển trang bong bóng nhảy về góc, người dùng phải kéo lại từ đầu.
    const datViTri = (x, y) => {
        const w = bub.offsetWidth || 60, h = bub.offsetHeight || 60;
        x = Math.min(Math.max(x, 12), innerWidth - w - 12);
        y = Math.min(Math.max(y, 76), innerHeight - h - 12);   // 76: không chui xuống dưới thanh điều hướng
        bub.style.left = x + 'px'; bub.style.top = y + 'px'; bub.style.right = 'auto'; bub.style.bottom = 'auto';
        return { x, y };
    };
    try {
        const v = JSON.parse(docTuyChon(KHOA_VI_TRI) || 'null');
        if (v && typeof v.x === 'number') datViTri(v.phai ? innerWidth - 72 : v.x, v.y);
    } catch { /* vị trí lưu hỏng thì dùng mặc định */ }

    let keo = null, daKeo = false;
    bub.addEventListener('pointerdown', e => {
        const r = bub.getBoundingClientRect();
        keo = { dx: e.clientX - r.left, dy: e.clientY - r.top, x0: e.clientX, y0: e.clientY };
        daKeo = false; bub.setPointerCapture(e.pointerId);
    });
    bub.addEventListener('pointermove', e => {
        if (!keo) return;
        // Ngưỡng 5px: tay run khi bấm không được tính là kéo, nếu không cú bấm để MỞ khung
        // chat sẽ thành cú kéo nhích 1px và khung không bao giờ mở.
        if (!daKeo && Math.hypot(e.clientX - keo.x0, e.clientY - keo.y0) < 5) return;
        if (!daKeo) { daKeo = true; bub.classList.add('is-drag'); dongMini(); }
        datViTri(e.clientX - keo.dx, e.clientY - keo.dy);
    });
    bub.addEventListener('pointerup', () => {
        if (!keo) return;
        keo = null; bub.classList.remove('is-drag');
        if (!daKeo) { mini.hidden ? moMini() : dongMini(); return; }
        // Hít vào mép gần nhất, đúng kiểu chat head của Messenger: bong bóng không bao giờ
        // nằm lơ lửng giữa màn hình che nội dung.
        const r = bub.getBoundingClientRect(), phai = r.left + r.width / 2 > innerWidth / 2;
        const p = datViTri(phai ? innerWidth - r.width - 12 : 12, r.top);
        luuTuyChon(KHOA_VI_TRI, JSON.stringify({ x: p.x, y: p.y, phai }));
    });
    bub.addEventListener('keydown', e => {
        if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); mini.hidden ? moMini() : dongMini(); }
    });

    function moMini() {
        const r = bub.getBoundingClientRect();
        const w = Math.min(360, innerWidth - 32), h = Math.min(500, innerHeight - 120);
        const trai = r.left + r.width / 2 < innerWidth / 2;
        mini.style.left = (trai ? Math.max(16, r.left) : Math.min(innerWidth - w - 16, r.right - w)) + 'px';
        let top = r.top - h - 12;
        if (top < 76) top = Math.min(r.bottom + 12, innerHeight - h - 16);   // không đủ chỗ phía trên thì bung xuống
        mini.style.top = Math.max(76, top) + 'px';
        mini.style.setProperty('--td-ox', trai ? '0%' : '100%');
        mini.hidden = false; bub.setAttribute('aria-expanded', 'true');
        const badge = bub.querySelector('.td-bub-badge'); if (badge) badge.remove();
        const o = document.getElementById('td-input'); if (o) o.focus();
    }
    function dongMini() { mini.hidden = true; bub.setAttribute('aria-expanded', 'false'); }
    const nutDong = document.getElementById('td-mini-x'); if (nutDong) nutDong.addEventListener('click', () => { dongMini(); bub.focus(); });
    addEventListener('keydown', e => { if (e.key === 'Escape' && !mini.hidden) { dongMini(); bub.focus(); } });

    const noi = (laAi, text) => {
        const d = document.createElement('div');
        d.className = 'td-msg ' + (laAi ? 'ai' : 'me');
        d.textContent = text;            // textContent, KHÔNG innerHTML: đây là chữ người dùng gõ
        log.appendChild(d); log.scrollTop = log.scrollHeight;
        return d;
    };

    // Gõ câu hỏi ở bong bóng ⇒ chuyển sang trang Chat với câu hỏi ĐỔ SẴN vào ô nhập.
    // Dùng lại đúng cơ chế READER_PENDING_KEY của trình đọc tài liệu (applyPendingQuestion
    // trong zenith.js) thay vì gọi AI ngay trong bong bóng: câu trả lời RAG cần khung đủ
    // rộng để hiện nguồn trích dẫn, và cố ý KHÔNG tự gửi — người học được xem lại câu hỏi
    // trước khi tốn một lượt gọi mô hình (lý do đã ghi ở applyPendingQuestion).
    const form = document.getElementById('td-form');
    if (form) form.addEventListener('submit', e => {
        e.preventDefault();
        const o = document.getElementById('td-input'), v = (o.value || '').trim();
        if (!v) return;
        noi(false, v); o.value = '';
        const tl = noi(true, 'Đang mở trang Hỏi tài liệu với câu hỏi của bạn…');
        try { luuPhien(READER_PENDING_KEY, v); } catch { tl.textContent = 'Không lưu được câu hỏi — hãy mở trang Hỏi tài liệu và gõ lại.'; return; }
        setTimeout(() => { window.location.href = '/chat'; }, 500);
    });
})();
