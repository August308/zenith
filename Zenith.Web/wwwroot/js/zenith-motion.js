/* ══════════════════════════════════════════════════════════════════════════════════════════════════════════
   🆕 (2026-10-27, đợt 31) ZENITH MOTION — phần JavaScript của hệ chuyển động (CSS ở zenith-ui.css mục 7.30).

   VÌ SAO CẦN JS (CSS không tự làm được):
     • Hiện dần KHI CUỘN TỚI và so le theo thứ tự xuất hiện — CSS chỉ biết "lúc tải trang".
     • Đếm số từ 0 lên, cho thanh số liệu chạy từ 0 — phải đọc giá trị thật rồi phát lại.
     • Viên nền trượt theo mục điều hướng / lựa chọn — phải đo vị trí từng mục.
     • Toạ độ vòng lan khi đổi sáng/tối — phải biết nút nằm đâu.
   NGUYÊN TẮC AN TOÀN:
     • Không có tệp này (hoặc trình duyệt cũ) ⇒ trang vẫn ĐỦ nội dung, chỉ không có hiệu ứng: mọi trạng thái "ẩn
       chờ hiện" đều treo trên lớp do chính tệp này gắn; riêng lớp html.z-motion gắn sớm ở _HeadCommon thì có lưới
       an toàn 1,2 giây trong CSS.
     • Người dùng bật "giảm chuyển động" ⇒ tệp này không gắn lớp nào (trừ toạ độ vòng lan, vô hại).
     • Không đụng dữ liệu, không gọi mạng, không thêm thuộc tính sự kiện nội tuyến (CSP).
     • Mọi lớp tạm (.z-rv/.z-st/.z-bar) tự gỡ khi chạy xong — hoạt ảnh thắng mọi khai báo thường, để lại thì
       nó đè độ mờ của nút đang khoá, rung khi gõ sai, thanh tiến độ cập nhật trực tiếp…
   ══════════════════════════════════════════════════════════════════════════════════════════════════════════ */
(function () {
    'use strict';
    var goc = document.documentElement;

    // ① Vòng lan đổi sáng/tối: ghi toạ độ tâm nút + bán kính phủ hết màn hình. Bắt ở pha CAPTURE để chạy TRƯỚC
    //    bộ định tuyến data-act của zenith.js (nó gọi toggleTheme → startViewTransition đọc ngay các biến này).
    document.addEventListener('click', function (e) {
        var nut = e.target && e.target.closest ? e.target.closest('[data-act="toggleTheme"]') : null;
        if (!nut) return;
        var r = nut.getBoundingClientRect();
        var x = r.left + r.width / 2, y = r.top + r.height / 2;
        var xa = Math.max(x, window.innerWidth - x), ya = Math.max(y, window.innerHeight - y);
        goc.style.setProperty('--z-vt-x', x + 'px');
        goc.style.setProperty('--z-vt-y', y + 'px');
        goc.style.setProperty('--z-vt-r', Math.ceil(Math.hypot(xa, ya)) + 'px');
    }, true);

    var giam = window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches;
    if (giam || !('IntersectionObserver' in window)) { goc.classList.remove('z-motion'); return; }
    goc.classList.add('z-motion');
    // 🆕 (2026-11-11, đợt 40) Trang đã mở trong phiên này (html.z-calm, gắn ở _HeadCommon) ⇒ BỎ các hiệu ứng VÀO TRANG (②③④⑤: khối
    // trồi lên, hoạt cảnh, thanh mọc, số đếm) — nội dung hiện ngay. Các hiệu ứng TƯƠNG TÁC (⑥–⑩) vẫn chạy như cũ.
    var emDiu = goc.classList.contains('z-calm');

    // ── tiện ích ──────────────────────────────────────────────────────────────────────────────────────────
    function kieu(el) { return window.getComputedStyle(el); }
    function hienDuoc(el) {
        if (!(el instanceof HTMLElement) && !(el instanceof SVGElement)) return false;
        if (/^(SCRIPT|STYLE|TEMPLATE|INPUT|LINK|META|NOSCRIPT)$/.test(el.tagName)) return false;
        if (el.hidden) return false;
        var k = kieu(el);
        return k.display !== 'none' && k.position !== 'fixed' && k.position !== 'absolute' && k.visibility !== 'hidden';
    }
    function coHoatAnhRieng(el) {
        var ten = kieu(el).animationName;
        return ten && ten !== 'none' && ten !== 'zShow';
    }

    // ── ② Hiện dần + so le ────────────────────────────────────────────────────────────────────────────────
    // Khối KHÔNG dò danh sách con bên trong: nội dung tài liệu, bảng, biểu đồ, trình đơn, khung chat.
    var KHONG_DO = '.td-nav, .td-more-menu, .user-menu, .td-noti, .cmdk-backdrop, .modal-backdrop, svg, table, select,' +
        ' .reader, .td-study-body, .chat-messages, .reader-chunk, .td-seg, .heatmap, .td-sky, .md, .markdown, pre, .td-tip-pop, .td-menu-pop';
    var TEN_DANH_SACH = /(^|-)(list|grid|cards|cands|kpis|tasks|cases|buttons|stats|row|cols|chips|items|tiles)$|^grid-\d/;
    var NAY = '.td-kpis, .wp-kpis, .td-mini-stats, .rating-buttons, .td-ach-row, .td-ach-grid, .follow-ups';

    function laDanhSach(el) {
        if (!(el instanceof HTMLElement) || el.closest(KHONG_DO)) return false;
        var tenHop = el.tagName === 'UL' || el.tagName === 'OL';
        if (!tenHop) {
            for (var i = 0; i < el.classList.length; i++) { if (TEN_DANH_SACH.test(el.classList[i])) { tenHop = true; break; } }
        }
        if (!tenHop) return false;
        var con = Array.prototype.filter.call(el.children, hienDuoc);
        if (con.length < 2) return false;
        // Các con phải "cùng loại" (≥ 60% chung lớp đầu tiên hoặc chung thẻ) — loại hàng như .leaderboard-row
        // (hạng · ảnh · tên · điểm là bốn thứ khác nhau, xếp so le trông như trang bị vỡ).
        var dem = {}, max = 0;
        con.forEach(function (c) { var k = c.classList[0] || c.tagName; dem[k] = (dem[k] || 0) + 1; if (dem[k] > max) max = dem[k]; });
        return max / con.length >= 0.6;
    }

    var khoi = [];
    // 🔧 (2026-11-11, đợt 40) Bỏ '.auth-card': thẻ đăng nhập phải hiện NGAY — đó là việc duy nhất người mở trang muốn làm.
    var CHON_KHOI = '.page-container > *, .focus-main > *';
    if (!emDiu) document.querySelectorAll(CHON_KHOI).forEach(function (s) {
        if (!hienDuoc(s)) return;
        s.classList.add('z-rv');
        // Màn ứng dụng chiếm trọn khung (đọc + hỏi, hỏi tài liệu): chỉ mờ dần, trượt cả màn trông như giật.
        if (s.matches('.td-study, .chat-layout, .focus-shell')) { s.classList.add('z-fade'); khoi.push(s); return; }

        var dsDanhSach = [];
        if (laDanhSach(s)) { s.classList.add('z-fade'); dsDanhSach.push(s); }
        s.querySelectorAll('ul, ol, [class]').forEach(function (el) {
            if (dsDanhSach.some(function (d) { return d.contains(el); })) return;   // không lồng so le trong so le
            if (laDanhSach(el)) dsDanhSach.push(el);
        });
        dsDanhSach.forEach(function (ds) {
            var nay = ds.matches(NAY);
            var dem = 0;
            Array.prototype.forEach.call(ds.children, function (c) {
                if (dem >= 8 || !hienDuoc(c) || coHoatAnhRieng(c)) return;   // 8 mục đầu là đủ "cảm giác"; mỗi mục so le = một lớp ghép tạm
                c.classList.add('z-st');
                if (nay) c.classList.add('z-pop');
                c.style.setProperty('--z-i', dem++);
            });
        });
        khoi.push(s);
    });

    function xong(el) {
        el.classList.remove('z-rv', 'z-st', 'z-pop', 'z-fade', 'is-in');
        el.style.removeProperty('--z-i');
    }
    function khiHetHoatAnh(e) {
        var el = e.target;
        if (!el.classList) return;
        if (e.animationName === 'zGrowX' && el.classList.contains('z-bar')) { el.classList.remove('z-bar', 'is-in'); el.style.removeProperty('--z-i'); return; }
        if (e.animationName === 'zGrowFrom') { el.classList.remove('z-grow'); el.style.removeProperty('--z-from'); return; }
        if (!el.classList.contains('is-in')) return;
        if (!el.classList.contains('z-rv') && !el.classList.contains('z-st')) return;
        if (!/^z(Rise|Fade|PopUp)$/.test(e.animationName)) return;
        xong(el);
    }
    document.addEventListener('animationend', khiHetHoatAnh, true);
    document.addEventListener('animationcancel', khiHetHoatAnh, true);

    var ioKhoi = new IntersectionObserver(function (entries) {
        // Những khối cùng hiện trong MỘT lượt (vào trang, cuộn nhanh) được so le theo thứ tự từ trên xuống.
        var vao = entries.filter(function (en) { return en.isIntersecting; })
                         .sort(function (a, b) { return a.boundingClientRect.top - b.boundingClientRect.top; });
        vao.forEach(function (en, i) {
            var s = en.target;
            ioKhoi.unobserve(s);
            s.style.setProperty('--z-i', Math.min(i, 6));
            s.classList.add('is-in');
            s.querySelectorAll('.z-st').forEach(function (c) { c.classList.add('is-in'); });
        });
    }, { rootMargin: '0px 0px -6% 0px', threshold: 0.04 });
    khoi.forEach(function (s) { ioKhoi.observe(s); });

    // ── ③ Khối có hoạt cảnh bên trong (vẽ đường, ô nở…) — đánh số thứ tự rồi chờ cuộn tới ─────────────────
    function danhSo(nodes, ham) { Array.prototype.forEach.call(nodes, function (n, i) { n.style.setProperty('--z-i', ham ? ham(n, i) : i); }); }
    var choi = [];
    // Bản đồ sao: cả khối SVG nổi lên một lần (đợt 32 — không còn hoạt cảnh từng sao, xem zenith-ui.css 7.30.6).
    document.querySelectorAll('.td-sky-svg').forEach(function (svg) { choi.push(svg); });
    // Nhiệt đồ: quét một lần cả khối (clip-path, CSS) — không đánh số 112 ô như đợt 31.
    document.querySelectorAll('.heatmap').forEach(function (h) { choi.push(h); });
    document.querySelectorAll('.wp-heat').forEach(function (t) {
        // Bảng yếu tố: lan chéo từ góc trên-trái (số = hàng + cột).
        Array.prototype.forEach.call(t.tBodies.length ? t.tBodies[0].rows : [], function (tr, h) {
            Array.prototype.forEach.call(tr.querySelectorAll('.wp-cell'), function (td, c) { td.style.setProperty('--z-i', h + c); });
        });
        choi.push(t);
    });
    document.querySelectorAll('.mm-svg').forEach(function (svg) {
        svg.querySelectorAll('.mm-edge').forEach(function (p, i) { p.setAttribute('pathLength', '1'); p.style.setProperty('--z-i', i); });
        danhSo(svg.querySelectorAll('.mm-d1'));
        danhSo(svg.querySelectorAll('.mm-d2'));
        choi.push(svg);
    });
    document.querySelectorAll('.rp-chart').forEach(function (svg) {
        svg.querySelectorAll('.rp-col').forEach(function (col, i) {
            col.querySelectorAll('.rp-bar').forEach(function (b) { b.style.setProperty('--z-i', i); });
        });
        choi.push(svg);
    });
    document.querySelectorAll('.wp-cases, .rc-steps').forEach(function (el) { choi.push(el); });

    // 🔧 (2026-11-11, đợt 40) LỖI THẬT: nhiệt đồ "Nhịp học" ở Tổng quan KHÔNG BAO GIỜ hiện. Nó được giấu bằng clip-path: inset(0 100% 0 0)
    // đặt TRÊN CHÍNH NÓ, mà Chrome tính phần giao của IntersectionObserver SAU khi cắt clip-path của đích ⇒ tỉ lệ giao luôn 0, ngưỡng 0.2
    // không bao giờ tới, .is-play không bao giờ được gắn (đo trên bản Render 11/11: intersectionRect rộng 0 dù khối nằm giữa màn hình).
    // Nay với nhiệt đồ, quan sát KHUNG BAO .heatmap-wrap (không bị cắt, cùng cỡ) rồi gắn .is-play cho chính nhiệt đồ. Các khối khác giấu
    // bằng opacity/scale nên quan sát chính chúng như cũ — đổi sang phần tử cha cho tất cả là sai: cha cao gấp nhiều lần màn hình thì tỉ lệ
    // giao không bao giờ chạm 0.2. Khối nào sau này giấu bằng clip-path thì thêm bộ chọn của nó vào GIAU_BANG_CAT.
    var dichCua = new Map();
    var ioChoi = new IntersectionObserver(function (entries) {
        entries.forEach(function (en) {
            if (!en.isIntersecting) return;
            ioChoi.unobserve(en.target);
            (dichCua.get(en.target) || [en.target]).forEach(function (el) { el.classList.add('is-play'); });
        });
    }, { threshold: 0.2 });
    var GIAU_BANG_CAT = '.heatmap';
    if (!emDiu) choi.forEach(function (el) {
        var quanSat = el.matches(GIAU_BANG_CAT) && el.parentElement ? el.parentElement : el;
        el.classList.add('z-play');
        if (!dichCua.has(quanSat)) { dichCua.set(quanSat, []); ioChoi.observe(quanSat); }
        dichCua.get(quanSat).push(el);
    });

    // ── ④ Thanh số liệu mọc từ 0 ──────────────────────────────────────────────────────────────────────────
    // 🔧 (2026-10-27, đợt 32) Không còn đổi WIDTH (mỗi khung hình phải tính lại bố cục): độ rộng thật giữ nguyên, CSS cho
    // thanh mọc từ trái bằng scale (zenith-ui.css mục 7.30, .z-bar). Bỏ qua thanh cập nhật TRỰC TIẾP (tiến độ xử lý tài
    // liệu, thanh chạy đánh giá RAG) — chúng tự đổi liên tục, cho "mọc lại từ 0" sẽ trông như tiến độ bị lùi.
    var THANH = '.td-meter > i:not(.td-doc-progress-bar):not(#eval-bar), .td-bar > i, .u-bar-fill, .row-score-bar > i, .td-xpline em, .td-xp > i';
    var ioThanh = new IntersectionObserver(function (entries) {
        entries.forEach(function (en) {
            if (!en.isIntersecting) return;
            ioThanh.unobserve(en.target);
            en.target.classList.add('is-in');
        });
    }, { threshold: 0.1 });
    if (!emDiu) document.querySelectorAll(THANH).forEach(function (el, i) {
        if (!(parseFloat(el.style.width) > 0)) return;
        el.style.setProperty('--z-i', i % 6);
        el.classList.add('z-bar');
        ioThanh.observe(el);
    });

    // Thanh tiến độ của chế độ tập trung (làm quiz, ôn thẻ): bật từ vị trí câu/thẻ TRƯỚC tới hiện tại — mỗi câu là một
    // lần tải trang nên không có gì để chuyển tiếp, phải tự dựng lại điểm xuất phát (một bước = 100 / tổng). Dùng
    // tỉ lệ scale (--z-from = trước ÷ nay), không đụng width.
    document.querySelectorAll('.quiz-progress-fill').forEach(function (el) {
        var dich = parseFloat(el.style.width);
        var nhan = document.querySelector('.quiz-counter');
        var m = nhan && /\/\s*(\d+)/.exec(nhan.textContent);
        var tong = m ? parseInt(m[1], 10) : 0;
        if (!(dich > 0) || !(tong > 0)) return;
        el.style.setProperty('--z-from', (Math.max(0, dich - 100 / tong) / dich).toFixed(4));
        el.classList.add('z-grow');
    });

    // ── ⑤ Đếm số ──────────────────────────────────────────────────────────────────────────────────────────
    // Chỉ đếm khi chữ là MỘT con số trần (có thể kèm tiền tố ngắn "#", "Lv." và hậu tố "%", "/10", " ngày").
    // Giờ "08:30", ngày "26/10", chữ lẫn số đều bỏ qua. Xong luôn trả lại ĐÚNG chuỗi gốc.
    var SO = '.td-kpi > b, .td-kpi > strong, .wp-kpi-v, .rp-kpi-value, .stat-value, .qr-score, .td-mini-stats b, .td-progress-num, .td-thi-scorebig, .rank-hero-number, .leaderboard-score';
    var MAU_SO = /^(\D{0,4}?)(\d{1,3}(?:[.,]\d{3})+|\d+(?:[.,]\d+)?)(\s?%|\s?\/\s?\d+|\s?[A-Za-zÀ-ỹ.]{1,6})?$/;
    function demSo(el) {
        var goc0 = el.textContent, chu = goc0.trim();
        if (el.children.length || chu.indexOf(':') >= 0) return;
        var m = MAU_SO.exec(chu);
        if (!m || (m[2].length > 1 && m[2][0] === '0' && !/[.,]/.test(m[2]))) return;
        var loi = m[2], nghin = /^\d{1,3}(?:[.,]\d{3})+$/.test(loi), dau = '', le = 0, giaTri;
        if (nghin) { dau = loi.replace(/\d/g, '')[0]; giaTri = parseInt(loi.replace(/[.,]/g, ''), 10); }
        else { var p = /^(\d+)(?:([.,])(\d+))?$/.exec(loi); dau = p[2] || ''; le = p[3] ? p[3].length : 0; giaTri = parseFloat(p[1] + (p[3] ? '.' + p[3] : '')); }
        if (!(giaTri > 0)) return;
        var dauVao = m[1] || '', duoi = m[3] || '';
        // "a/b" mà a > b thì gần như chắc là NGÀY (26/10), không phải phân số "đúng 3/5" ⇒ để yên.
        var mau = /\/\s?(\d+)/.exec(duoi);
        if (mau && giaTri > parseInt(mau[1], 10)) return;
        function viet(v) {
            var s;
            if (nghin) s = Math.round(v).toString().replace(/\B(?=(\d{3})+(?!\d))/g, dau);
            else s = le ? v.toFixed(le).replace('.', dau) : String(Math.round(v));
            return dauVao + s + duoi;
        }
        var dai = Math.min(1300, 700 + giaTri * 4);
        el.textContent = viet(0);
        demDangChay.push({ el: el, goc: goc0, viet: viet, giaTri: giaTri, dai: dai, bd: null, cuoi: viet(0) });
        if (!demHen) demHen = requestAnimationFrame(nhipDem);
    }
    // 🔧 (đợt 32) MỘT nhịp requestAnimationFrame cho MỌI con số đang đếm (đợt 31: mỗi số một vòng riêng ⇒ 6 số = 6 lần
    // tính kiểu/bố cục mỗi khung hình). Chỉ ghi textContent khi chữ hiển thị THẬT SỰ đổi.
    var demDangChay = [], demHen = 0;
    function nhipDem(t) {
        demHen = 0;
        demDangChay = demDangChay.filter(function (d) {
            if (d.bd === null) d.bd = t + 160;                // trễ 160 ms cho khối chứa kịp hiện
            var k = Math.max(0, Math.min(1, (t - d.bd) / d.dai)), e = 1 - Math.pow(1 - k, 3);
            var chu = k < 1 ? d.viet(d.giaTri * e) : d.goc;
            if (chu !== d.cuoi) { d.el.textContent = chu; d.cuoi = chu; }
            return k < 1;
        });
        if (demDangChay.length) demHen = requestAnimationFrame(nhipDem);
    }
    var ioSo = new IntersectionObserver(function (entries) {
        entries.forEach(function (en) { if (en.isIntersecting) { ioSo.unobserve(en.target); demSo(en.target); } });
    }, { threshold: 0.5 });
    if (!emDiu) document.querySelectorAll(SO).forEach(function (el) { ioSo.observe(el); });

    // ── ⑥ Viên nền trượt theo mục điều hướng đang rê ──────────────────────────────────────────────────────
    document.querySelectorAll('.td-nav').forEach(function (nav) {
        var vien = document.createElement('span');
        vien.className = 'z-nav-ind';
        vien.setAttribute('aria-hidden', 'true');
        nav.insertBefore(vien, nav.firstChild);
        nav.classList.add('has-ind');
        function toi(a) {
            var dangHien = vien.classList.contains('is-on');
            if (!dangHien) vien.style.transition = 'none';      // xuất hiện NGAY tại mục, không bay từ mục cũ sang
            vien.style.width = a.offsetWidth + 'px';
            vien.style.transform = 'translateX(' + a.offsetLeft + 'px)';
            if (!dangHien) { void vien.offsetWidth; vien.style.transition = ''; }
            vien.classList.add('is-on');
        }
        nav.addEventListener('pointerover', function (e) {
            var a = e.target.closest('a');
            if (a && a.parentElement === nav) toi(a);
        });
        nav.addEventListener('pointerleave', function () { vien.classList.remove('is-on'); });
        nav.addEventListener('focusin', function (e) { if (e.target.parentElement === nav && e.target.matches('a:focus-visible')) toi(e.target); });
        nav.addEventListener('focusout', function () { vien.classList.remove('is-on'); });
    });

    // ── ⑦ Viên chọn trượt trong nhóm .td-seg ──────────────────────────────────────────────────────────────
    var MUC_SEG = ':scope > label > input + span, :scope > a, :scope > .filter-btn, :scope > button';
    var MUC_DANG_CHON = ':scope > label > input:checked + span, :scope > a[aria-current], :scope > .filter-btn.active, :scope > button[aria-pressed="true"]';
    document.querySelectorAll('.td-seg').forEach(function (seg) {
        if (!seg.querySelector(MUC_SEG)) return;
        var vien = document.createElement('span');
        vien.className = 'z-seg-thumb is-instant';
        vien.setAttribute('aria-hidden', 'true');
        seg.insertBefore(vien, seg.firstChild);
        seg.classList.add('has-thumb');
        function datLai() {
            var chon = seg.querySelector(MUC_DANG_CHON);
            if (!chon) { vien.style.opacity = '0'; return; }
            vien.style.opacity = '';
            vien.style.width = chon.offsetWidth + 'px';
            vien.style.height = chon.offsetHeight + 'px';
            // offsetLeft/Top tính từ .td-seg (đã position: relative) — đúng cả khi nhóm xuống hai dòng.
            var x = chon.offsetLeft, y = chon.offsetTop;
            if (chon.offsetParent !== seg) { var r1 = chon.getBoundingClientRect(), r2 = seg.getBoundingClientRect(); x = r1.left - r2.left; y = r1.top - r2.top; }
            vien.style.transform = 'translate(' + x + 'px,' + y + 'px)';
        }
        datLai();
        requestAnimationFrame(function () { vien.classList.remove('is-instant'); });
        seg.addEventListener('change', function () { requestAnimationFrame(datLai); });
        seg.addEventListener('click', function () { requestAnimationFrame(datLai); });
        if ('ResizeObserver' in window) new ResizeObserver(function () { vien.classList.add('is-instant'); datLai(); requestAnimationFrame(function () { vien.classList.remove('is-instant'); }); }).observe(seg);
    });

    // ── ⑧ Quầng sáng theo con trỏ trên thẻ nổi bật ────────────────────────────────────────────────────────
    // Chỉ khi có chuột thật (máy cảm ứng không có "rê"). Một trình nghe pointermove cho cả trang, gộp mọi lần di chuột
    // trong một khung hình thành MỘT lần ghi --mx/--my ⇒ tối đa 60 lần ghi/giây, chỉ thẻ đang rê được vẽ lại.
    if (window.matchMedia('(hover: hover) and (pointer: fine)').matches) {
        var THE_SANG = '.dash-next, .wp-hero, .qr-hero, .rank-hero, .auth-card, .td-feature';
        document.querySelectorAll(THE_SANG).forEach(function (el) { el.classList.add('z-spot'); });
        var choVe = null, viTri = null;
        document.addEventListener('pointermove', function (e) {
            var el = e.target.closest ? e.target.closest('.z-spot') : null;
            if (!el) return;
            viTri = { el: el, x: e.clientX, y: e.clientY };
            if (choVe) return;
            choVe = requestAnimationFrame(function () {
                choVe = null;
                var r = viTri.el.getBoundingClientRect();
                viTri.el.style.setProperty('--mx', (viTri.x - r.left) + 'px');
                viTri.el.style.setProperty('--my', (viTri.y - r.top) + 'px');
            });
        }, { passive: true });
    }

    // ── ⑨ Gợn sóng khi bấm ───────────────────────────────────────────────────────────────────────────────
    // Một trình nghe pointerdown cho cả trang. Bán kính = đường chéo nút ⇒ gợn phủ kín nút từ bất kỳ điểm chạm nào.
    document.addEventListener('pointerdown', function (e) {
        if (e.button !== 0) return;
        var nut = e.target.closest ? e.target.closest('.btn, .option-btn, .rating-btn') : null;
        if (!nut || nut.disabled || nut.classList.contains('pe-none')) return;
        var r = nut.getBoundingClientRect();
        var g = document.createElement('span');
        g.className = 'z-ripple';
        g.setAttribute('aria-hidden', 'true');
        g.style.left = (e.clientX - r.left) + 'px';
        g.style.top = (e.clientY - r.top) + 'px';
        g.style.setProperty('--z-r', Math.ceil(Math.hypot(r.width, r.height) * 2) + 'px');
        nut.appendChild(g);
        g.addEventListener('animationend', function () { g.remove(); });
        setTimeout(function () { if (g.isConnected) g.remove(); }, 900);   // phòng khi hoạt ảnh không chạy (tab ẩn)
    }, { passive: true });

    // ── ⑩ Thanh trên đổ bóng khi đã cuộn ────────────────────────────────────────────────────────────────────
    // Theo dõi một mốc 1px ở đầu trang: mốc ra khỏi khung nhìn ⇔ đã cuộn. Không nghe sự kiện scroll (chạy hàng trăm
    // lần mỗi giây khi cuộn).
    if (document.querySelector('.td-top')) {
        var moc = document.createElement('div');
        moc.setAttribute('aria-hidden', 'true');
        moc.style.cssText = 'position:absolute;top:0;left:0;width:1px;height:8px;pointer-events:none';
        document.body.prepend(moc);
        new IntersectionObserver(function (en) { goc.classList.toggle('z-scrolled', !en[0].isIntersecting); }).observe(moc);
    }

    // Xong phần đánh dấu ⇒ gỡ lớp "giấu chờ" ở mục 7.30.2. Cùng một lượt chạy với các dòng trên nên trình duyệt
    // không có khung hình nào ở giữa để chớp.
    goc.classList.add('z-ready');
})();
