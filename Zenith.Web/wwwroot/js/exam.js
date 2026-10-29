/* ═══════════════════════════════════════════════════════════════════════════════════════════════
 * 🆕 (2026-10-08, đợt 24) exam.js — phần JavaScript của hệ thống ra đề.
 *
 * Bốn hàm khởi tạo, mỗi hàm cho một màn và tự thoát nếu màn đó không có mặt:
 *   initExamTake()        trang làm bài của sinh viên: đồng hồ, lưu tự động, nộp khi hết giờ
 *   initBankForm()        biểu mẫu soạn câu hỏi: ẩn/hiện khối đáp án theo loại câu
 *   initBlueprintForm()   bảng ma trận đề: cộng tổng theo hàng / cột
 *   initSessionMonitor()  màn theo dõi ca thi: hỏi lại trạng thái mỗi 5 giây
 * và hai hàm cho data-act-change: deDoiLoaiCau, deChonTatCa.
 *
 * Nạp SAU zenith.js (dùng zenithFetch và layTokenChongCsrf của nó). Không có innerHTML ở đâu trong tệp này.
 *
 * ━━ NGUYÊN TẮC CỦA TRANG LÀM BÀI ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
 * Mọi thứ ở đây chỉ để TIỆN cho người thi; không có gì là hàng rào. Máy chủ tự tính hạn nộp, tự chốt
 * bài khi hết giờ, và gộp bài gửi lên vào bản đã lưu (ExamController, ExamSessionRules,
 * ExamGrading.Merge). Tắt hẳn tệp này thì người thi vẫn nộp được bài bằng nút Nộp — chỉ mất đồng hồ
 * và lưu tự động: khi trường ẩn answersJson rỗng, ExamController.Submit đọc thẳng các ô q-{mã câu}.
 *
 * Giá trị của mỗi ô chọn là VỊ TRÍ HIỂN THỊ của phương án (0 = ô A), không phải chỉ số trong đề gốc —
 * mã nguồn trang vì thế không chứa gì giúp đoán đáp án; máy chủ tự đổi lại (ExamGrading.FromDisplayed).
 * ═══════════════════════════════════════════════════════════════════════════════════════════════ */

/* ── TRANG LÀM BÀI ─────────────────────────────────────────────────────────────────────────────── */

function initExamTake() {
    const goc = document.getElementById('exam-root');
    const form = document.getElementById('exam-form');
    if (!goc || !form) return;

    const maBai = goc.dataset.submission;
    const oDongHo = document.getElementById('exam-clock');
    const oDaLam = document.getElementById('exam-done');
    const oDaLuu = document.getElementById('exam-saved');
    const oAn = document.getElementById('exam-answers');

    // Hạn nộp tính theo đồng hồ CỦA MÁY NÀY nhưng từ "số giây còn lại" máy chủ gửi — không nhận thẳng
    // một thời điểm, vì đồng hồ hai máy hiếm khi trùng (cùng cách với Quiz/Take.cshtml).
    let hanNop = Date.now() + (parseInt(goc.dataset.remaining, 10) || 0) * 1000;
    let daNop = false;
    let dangLuu = false;
    let canLuuLai = false;
    let henLuu = null;
    let ngatLuu = null;      // AbortController của lượt lưu đang bay

    // 🔧 (đợt 24 — soát lỗi) CHỈ GỬI CÂU ĐÃ ĐỔI. Bản đầu gửi TOÀN BỘ câu trả lời trên trang ở mỗi
    // lượt lưu; mở bài ở hai tab thì tab cũ cứ 20 giây lại gửi trạng thái cũ của nó lên và máy chủ
    // (gộp theo kiểu "bản gửi lên thắng") lật ngược những câu vừa sửa ở tab kia. Nay mỗi tab chỉ
    // gửi những câu CHÍNH NÓ vừa đổi; nhịp 20 giây không có gì đổi thì gửi rỗng, chỉ để chỉnh đồng hồ.
    const chuaLuu = new Set();

    /** Giá trị hiện tại của một câu: vị trí phương án đang chọn ("0" = ô A), chữ đã gõ, hoặc undefined nếu chưa chọn. */
    function giaTriCua(li) {
        const oChu = li.querySelector('input[data-answer="text"]');
        if (oChu) return oChu.value.trim();   // rỗng = xoá câu trả lời
        const chon = li.querySelector('input[data-answer="choice"]:checked');
        return chon ? chon.value : undefined;
    }

    /** Gom câu trả lời trên trang. chiNhung: Set mã câu cần lấy; bỏ trống thì lấy tất cả. */
    function gomCauTraLoi(chiNhung) {
        const kq = {};
        goc.querySelectorAll('.td-thi-q').forEach(function (li) {
            const ma = li.dataset.item;
            if (!ma || (chiNhung && !chiNhung.has(ma))) return;
            const v = giaTriCua(li);
            if (v !== undefined) kq[ma] = v;
        });
        return kq;
    }

    function capNhatDem() {
        const tl = gomCauTraLoi();
        let dem = 0;
        Object.keys(tl).forEach(function (ma) {
            const co = tl[ma] !== '';
            if (co) dem++;
            const o = goc.querySelector('.td-thi-nav a[data-nav="' + ma + '"]');
            if (o) o.classList.toggle('is-done', co);
        });
        // Câu trắc nghiệm chưa chọn không có mặt trong tl ⇒ ô nhảy câu của nó giữ nguyên trạng thái
        // máy chủ vẽ (chưa làm); radio không bỏ chọn được nên không có đường quay về "chưa làm".
        if (oDaLam) oDaLam.textContent = String(dem);
    }

    // Dòng trạng thái có aria-live: chỉ ghi khi CHỮ ĐỔI, để trình đọc màn hình không đọc "đã lưu"
    // hai mươi giây một lần suốt buổi thi.
    function ghiTrangThai(chu) { if (oDaLuu && oDaLuu.textContent !== chu) oDaLuu.textContent = chu; }

    async function luu() {
        if (daNop) return;
        if (dangLuu) { canLuuLai = true; return; }
        dangLuu = true;

        const dangGui = new Set(chuaLuu);
        chuaLuu.clear();
        if (dangGui.size > 0) ghiTrangThai('đang lưu…');

        let xong = false;
        try {
            ngatLuu = new AbortController();
            // fetch thường, KHÔNG dùng zenithFetch: gặp 401 nó chuyển thẳng sang trang đăng nhập, tức là
            // đá người thi ra khỏi bài đang làm. Ở đây chỉ báo một dòng và giữ nguyên trang.
            const res = await fetch('/exam/save/' + encodeURIComponent(maBai), {
                method: 'POST',
                headers: { 'Content-Type': 'application/json', 'X-Requested-With': 'fetch', 'RequestVerificationToken': layTokenChongCsrf() },
                body: JSON.stringify({ answers: gomCauTraLoi(dangGui) }),
                signal: ngatLuu.signal
            });
            if (res.status === 401) {
                ghiTrangThai('phiên đăng nhập hết hạn — mở tab mới để đăng nhập lại, rồi quay về đây');
            } else {
                const data = await res.json().catch(function () { return null; });
                if (data && typeof data.remaining === 'number' && !data.closed) {
                    // Chỉnh đồng hồ theo máy chủ ở mỗi lần lưu: bộ đếm JavaScript trôi khi tab bị ẩn.
                    hanNop = Date.now() + data.remaining * 1000;
                }
                if (data && data.success) {
                    xong = true;
                    ghiTrangThai('đã lưu');
                } else if (data && data.closed) {
                    xong = true;
                    ghiTrangThai(data.message || 'đã hết giờ');
                    nopNgay();
                } else {
                    ghiTrangThai(data && data.message ? data.message : 'chưa lưu được — sẽ thử lại');
                }
            }
        } catch (e) {
            // Mất mạng (hoặc lượt lưu bị ngắt vì người thi bấm Nộp): không báo đỏ giữa lúc đang thi.
            // Câu trả lời vẫn nằm trên trang và đi kèm khi nộp.
            if (!daNop) ghiTrangThai('mất kết nối — sẽ thử lại');
        } finally {
            // Lưu hỏng thì trả các câu đó về danh sách chờ, lượt sau gửi lại.
            if (!xong) dangGui.forEach(function (ma) { chuaLuu.add(ma); });
            ngatLuu = null;
            dangLuu = false;
            if (canLuuLai && !daNop) { canLuuLai = false; luu(); }
        }
    }

    /** Lưu sau một nhịp ngắn, để gõ liên tục vào ô điền khuyết không bắn một request mỗi phím. */
    function henLuuSau(ms) {
        if (henLuu) clearTimeout(henLuu);
        henLuu = setTimeout(luu, ms);
    }

    // Lượt lưu đang bay mà đến sau lượt nộp thì máy chủ từ chối (dấu phiên bản dòng) — nhưng ngắt nó
    // luôn từ đây cho gọn: bài nộp đã mang theo toàn bộ câu trả lời.
    function ngatLuuDangBay() {
        if (henLuu) { clearTimeout(henLuu); henLuu = null; }
        if (ngatLuu) { try { ngatLuu.abort(); } catch (e) { /* trình duyệt cũ */ } }
    }

    function nopNgay() {
        if (daNop) return;
        daNop = true;
        ngatLuuDangBay();
        if (oAn) oAn.value = JSON.stringify(gomCauTraLoi());
        // form.submit() KHÔNG phát sự kiện submit ⇒ không bật hộp xác nhận data-confirm: hết giờ thì
        // không hỏi "bạn có chắc không".
        form.submit();
    }

    function veDongHo() {
        if (daNop) return;
        const conLai = Math.max(0, Math.round((hanNop - Date.now()) / 1000));
        if (oDongHo) {
            const gio = Math.floor(conLai / 3600);
            const phut = Math.floor((conLai % 3600) / 60);
            const giay = conLai % 60;
            const hai = function (n) { return (n < 10 ? '0' : '') + n; };
            oDongHo.textContent = (gio > 0 ? gio + ':' + hai(phut) : hai(phut)) + ':' + hai(giay);
            oDongHo.classList.toggle('is-low', conLai <= 60);
        }
        if (conLai <= 0) nopNgay();
    }

    function danhDauDoi(o) {
        const li = o.closest('.td-thi-q');
        if (li && li.dataset.item) chuaLuu.add(li.dataset.item);
    }

    goc.addEventListener('change', function (e) {
        if (!e.target.matches('input[data-answer]')) return;
        danhDauDoi(e.target);
        capNhatDem();
        luu();
    });
    goc.addEventListener('input', function (e) {
        if (!e.target.matches('input[data-answer="text"]')) return;
        danhDauDoi(e.target);
        capNhatDem();
        henLuuSau(1200);
    });

    // Enter trong ô điền khuyết không được nộp cả bài.
    form.addEventListener('keydown', function (e) {
        if (e.key === 'Enter' && e.target.matches('input[data-answer="text"]')) e.preventDefault();
    });

    // Nộp tay: điền trường ẩn TRƯỚC khi trình duyệt gửi. Người nghe này chạy ở giai đoạn capture nên
    // đứng trước người nghe data-confirm của zenith.js; nếu người thi bấm "Huỷ" ở hộp xác nhận thì
    // chỉ là một trường ẩn đã được điền, không hại gì.
    form.addEventListener('submit', function () {
        if (oAn) oAn.value = JSON.stringify(gomCauTraLoi());
    }, true);
    document.addEventListener('submit', function (e) {
        // Sau người nghe data-confirm: nếu không bị huỷ thì coi như đã nộp ⇒ gỡ cảnh báo rời trang.
        if (e.target === form && !e.defaultPrevented) {
            daNop = true;
            ngatLuuDangBay();
            // Nộp mà trang KHÔNG chuyển đi (rớt mạng đúng lúc bấm): sau 15 giây bật lại đồng hồ và lưu tự
            // động, nếu không trang nằm chết — hết giờ cũng không tự nộp.
            setTimeout(function () { daNop = false; }, 15000);
        }
    });

    window.addEventListener('beforeunload', function (e) {
        if (daNop) return;
        e.preventDefault();
        e.returnValue = '';
    });

    // Trang được khôi phục từ bộ đệm "lùi/tiến" của trình duyệt mang theo đồng hồ và cờ daNop cũ ⇒ tải lại.
    window.addEventListener('pageshow', function (e) { if (e.persisted) location.reload(); });

    capNhatDem();
    veDongHo();
    setInterval(veDongHo, 500);
    setInterval(luu, 20000);
    luu();   // một lượt rỗng ngay lúc mở: lấy "số giây còn lại" mới nhất từ máy chủ
}

/* ── BIỂU MẪU SOẠN CÂU HỎI ─────────────────────────────────────────────────────────────────────── */

/** Hiện đúng khối đáp án của loại câu đang chọn (data-bank-type), ẩn hai khối kia. */
function deDoiLoaiCau(oChon) {
    const loai = (oChon || document.getElementById('bank-type'))?.value;
    document.querySelectorAll('[data-bank-type]').forEach(function (khoi) {
        khoi.hidden = khoi.dataset.bankType !== loai;
    });
}

function initBankForm() {
    if (!document.getElementById('bank-form')) return;
    deDoiLoaiCau(null);
}

/** Ô "Chọn cả trang" của danh sách ngân hàng. */
function deChonTatCa(oTatCa) {
    const form = oTatCa.closest('form');
    if (!form) return;
    form.querySelectorAll('input[type="checkbox"][name="ids"]').forEach(function (o) { o.checked = oTatCa.checked; });
}

/* ── BẢNG MA TRẬN ĐỀ ───────────────────────────────────────────────────────────────────────────── */

function initBlueprintForm() {
    const form = document.getElementById('blueprint-form');
    if (!form) return;

    const oTong = document.getElementById('bp-total');
    const oTongCuoi = document.getElementById('bp-grand');
    const nutGui = document.getElementById('bp-submit');

    function soCua(o) {
        // Kẹp theo min/max của chính ô đó: gõ tay vẫn vượt được thuộc tính max của trình duyệt.
        const toiDa = parseInt(o.max, 10);
        let n = parseInt(o.value, 10);
        if (!Number.isFinite(n) || n < 0) n = 0;
        if (Number.isFinite(toiDa) && n > toiDa) n = toiDa;
        return n;
    }

    function tinh() {
        const theoMuc = {};
        let tong = 0;

        form.querySelectorAll('.td-de-matrix tbody tr').forEach(function (hang) {
            let tongHang = 0;
            hang.querySelectorAll('input.td-de-cell[data-level]').forEach(function (o) {
                const n = o.disabled ? 0 : soCua(o);
                tongHang += n;
                theoMuc[o.dataset.level] = (theoMuc[o.dataset.level] || 0) + n;
            });
            const oHang = hang.querySelector('.td-de-rowsum');
            if (oHang) oHang.textContent = String(tongHang);
            tong += tongHang;
        });

        form.querySelectorAll('.td-de-colsum').forEach(function (o) {
            o.textContent = String(theoMuc[o.dataset.level] || 0);
        });
        form.querySelectorAll('.td-de-share').forEach(function (o) {
            const n = theoMuc[o.dataset.level] || 0;
            o.textContent = tong > 0 ? '(' + Math.round(100 * n / tong) + '%)' : '';
        });

        if (oTong) oTong.textContent = tong + ' câu';
        if (oTongCuoi) oTongCuoi.textContent = String(tong);
        if (nutGui) nutGui.disabled = tong === 0;
    }

    form.addEventListener('input', function (e) {
        if (e.target.matches('input.td-de-cell')) tinh();
    });
    // Rời ô thì ghi lại giá trị đã kẹp, để con số trên màn hình đúng là con số sẽ gửi đi.
    form.addEventListener('change', function (e) {
        if (e.target.matches('input.td-de-cell[data-level]')) { e.target.value = String(soCua(e.target)); tinh(); }
    });
    tinh();
}

/* ── MÀN THEO DÕI CA THI ───────────────────────────────────────────────────────────────────────── */

function initSessionMonitor() {
    const goc = document.getElementById('session-root');
    if (!goc) return;

    const sid = goc.dataset.sid;
    const lucVe = { state: goc.dataset.state, started: goc.dataset.started, submitted: goc.dataset.submitted };
    let soLanLoi = 0;

    // Ca đã đóng hoặc đã huỷ và không còn ai đang làm thì không còn gì để theo dõi.
    const daDong = lucVe.state === 'Closed' || lucVe.state === 'Cancelled';
    if (daDong && lucVe.started === lucVe.submitted) return;

    // Ca đã đóng mà còn bài "đang làm": máy chủ chốt các bài đó (từ bản lưu tự động) ở lần TẢI TRANG
    // kế tiếp sau khi qua dung sai nộp bài. Điểm cuối /state không chốt gì, nên phải tự tải lại một
    // lần sau 30 giây thay vì hỏi /state mãi mà không bao giờ thấy đổi.
    if (daDong) { setTimeout(function () { location.reload(); }, 30000); return; }

    function hoi() {
        zenithFetch('/admin/exams/session/' + encodeURIComponent(sid) + '/state')
            .then(function (r) { return r.ok ? r.json() : Promise.reject(r.status); })
            .then(function (s) {
                soLanLoi = 0;
                const doi = s.state !== lucVe.state || String(s.started) !== lucVe.started || String(s.submitted) !== lucVe.submitted;
                if (doi) { location.reload(); return; }
                setTimeout(hoi, 5000);
            })
            .catch(function () {
                if (++soLanLoi <= 5) setTimeout(hoi, 5000 * soLanLoi);
            });
    }
    setTimeout(hoi, 5000);
}
