/* ═══════════════════════════════════════════════════════════════════════════════════════
   BẮN CHỮ — ván MỘT MÌNH — ♻️ viết lại lớp trình bày (2026-09-30, đợt 21)
   ───────────────────────────────────────────────────────────────────────────────────────
   Tệp này KHÔNG còn vẽ gì. Toàn bộ phần thấy được — biển đêm, thuyền, khẩu pháo, đạn, mảnh
   vỡ, rung, chớp, âm thanh — nằm ở word-shooter-engine.js và dùng chung với ván đấu.
   Ở đây chỉ còn ba việc: LUẬT (bản sao của WordShooterRules), NHỊP SINH, và BẢNG ĐIỀU KHIỂN
   cùng phần lưu ván.

   ━━ VÌ SAO PHẢI VIẾT LẠI ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
   🔧 (2026-09-30, đợt 21) Bản đợt 20 chạy đúng luật nhưng August mở lên và nói: "không có
   thuyền và cũng không có đạn bắn ra từ thuyền". Đúng. Bản đó chỉ có chữ trôi xuống và biến
   mất — tôi dựng CƠ CHẾ, không dựng GAME. Thứ thiếu lớn nhất không phải hiệu ứng nổ mà là
   phần NGẮM: người chơi không thấy mình đang nhắm chữ nào, nên gõ mù. Bộ máy mới sửa đúng
   chỗ đó (khẩu pháo xoay theo mục tiêu + tô sáng phần đã gõ), và bắn TỰ ĐỘNG khi gõ trọn
   đáp án thay vì bắt nhấn Enter từng chữ.

   ━━ LUẬT CHƠI KHÔNG NẰM TRONG TỆP NÀY ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
   Mọi hằng số đọc từ ổ JSON #ws-config do máy chủ sinh từ WordShooterRules. Viết lại số ở
   đây là tạo bản sao thứ hai của luật, và bản sao sẽ lệch.
   ⚠️ Phần TÍNH thì vẫn phải viết lại (giayRoi, tinhDiem) vì game chạy trong trình duyệt. Mỗi
   hàm ghi rõ nó là bản sao của hàm C# nào — sửa một bên phải sửa cả hai, và
   tools/kiem-tra/shooter_sim.py là nơi kiểm cả hai cùng lúc.
   ═══════════════════════════════════════════════════════════════════════════════════════ */
(function () {
    'use strict';

    var oCauHinh = document.getElementById('ws-config');
    if (!oCauHinh) return;   // không phải trang chơi

    // Bộ máy nạp trước tệp này trong Play.cshtml. Nếu thiếu thì im lặng mà không chơi được là
    // trường hợp khó lần ra nhất, nên nói thẳng ra console.
    if (!window.ZenithShooter) {
        console.error('[BanChu] Thiếu word-shooter-engine.js — kiểm tra thứ tự thẻ <script>.');
        return;
    }

    var CAU_HINH;
    try {
        CAU_HINH = JSON.parse(oCauHinh.textContent);
    } catch (err) {
        console.error('[BanChu] Không đọc được cấu hình ván:', err);
        return;
    }

    var LUAT = CAU_HINH.rules;
    var THE = CAU_HINH.cards || [];

    if (THE.length === 0) {
        console.warn('[BanChu] Bộ thẻ rỗng — không có gì để chơi.');
        return;
    }

    // ── Phần tử ─────────────────────────────────────────────────────────────────────────
    var oSan = document.getElementById('ws-field');
    var oCanvas = document.getElementById('ws-canvas');
    var oGoiNhac = document.getElementById('ws-prompts');
    var oNhap = document.getElementById('ws-input');
    var oDiem = document.getElementById('ws-score');
    var oCap = document.getElementById('ws-level');
    var oMang = document.getElementById('ws-lives');
    var oChuoi = document.getElementById('ws-streak');
    var oManBatDau = document.getElementById('ws-start');
    var oManKetThuc = document.getElementById('ws-over');
    var oDem = document.getElementById('ws-count');
    var oManDung = document.getElementById('ws-paused');
    var oAm = document.getElementById('ws-sound');

    // ── Trạng thái ván ──────────────────────────────────────────────────────────────────
    var trangThai = {
        dangChay: false,
        ketThucRoi: false,   // chặn ketThuc() chạy hai lần (mất mạng cuối + hết thẻ cùng khung)
        chiSoSinh: 0,        // lượt sinh kế tiếp, đếm từ 0 — quyết định thuyền vàng
        theKeTiep: 0,        // chỉ số trong THE
        diem: 0,
        mang: LUAT.lives,
        chuoi: 0,
        daPha: 0,
        capCaoNhat: 1,
        batDauLuc: 0,
        lanSinhCuoi: 0,
        idTruot: []          // Id thẻ để rơi — gửi lên máy chủ cuối ván
    };

    // ══ BẢN SAO CỦA LUẬT C# ═════════════════════════════════════════════════════════════

    /** Bản sao của WordShooterRules.LevelFor. */
    function capDo(daPha) {
        if (daPha < 0) daPha = 0;
        var c = Math.floor(daPha / LUAT.destroyedPerLevel) + 1;
        return c > LUAT.maxLevel ? LUAT.maxLevel : c;
    }

    /** Bản sao của WordShooterRules.MaxOnScreen. */
    function soToiDaTrenManHinh(cap) {
        if (cap < 1) cap = 1;
        var n = 2 + Math.floor((cap - 1) / 2);
        return n > LUAT.maxOnScreenCap ? LUAT.maxOnScreenCap : n;
    }

    /** Bản sao của WordShooterRules.MinFallSeconds. */
    function sanThoiGian(soKyTu) {
        if (soKyTu < 1) soKyTu = 1;
        return 3.0 + 0.2 * soKyTu;
    }

    /** Bản sao của WordShooterRules.FallSeconds. */
    function giayRoi(cap, soKyTu, daVung) {
        if (cap < 1) cap = 1;
        if (soKyTu < 1) soKyTu = 1;
        var g = 9.0 + 0.25 * soKyTu - 0.6 * (cap - 1) - (daVung ? 1.5 : 0.0);
        var san = sanThoiGian(soKyTu);
        if (g < san) g = san;
        return g > 20.0 ? 20.0 : g;
    }

    /** Bản sao của WordShooterRules.IsGolden. */
    function laThuyenVang(chiSoSinh) {
        return chiSoSinh > 0 && chiSoSinh % LUAT.goldenEveryNth === 0;
    }

    /** Bản sao của WordShooterRules.PointsFor. */
    function tinhDiem(vang, tyLeConLai, chuoi) {
        if (tyLeConLai < 0) tyLeConLai = 0;
        if (tyLeConLai > 1) tyLeConLai = 1;
        if (chuoi < 0) chuoi = 0;
        var thuong = Math.round(LUAT.maxTimeBonus * tyLeConLai);
        var tcChuoi = Math.min(chuoi, LUAT.maxStreakCounted) * LUAT.streakBonusPerHit;
        var d = LUAT.basePoints + thuong + tcChuoi;
        return vang ? d * LUAT.goldenMultiplier : d;
    }

    // ══ NHỊP SINH ═══════════════════════════════════════════════════════════════════════

    /**
     * Sàn khoảng cách giữa hai lượt sinh, mili-giây. Khớp WordShooterRoomStore.MinSpawnGapMs.
     *
     * ⚠️ Solo và đấu dùng cùng CÔNG THỨC nhưng KHÔNG cùng đầu vào: máy chủ tính cấp theo CHỈ SỐ
     * SINH (LevelFor(i)), còn ở đây theo SỐ THẺ ĐÃ PHÁ. Người bắn trượt nhiều sẽ lên cấp chậm
     * hơn ở ván solo — cố ý, vì solo là để học còn ván đấu phải cùng nhịp cho hai người. Nói rõ
     * ra đây vì "cùng công thức" rất dễ bị đọc thành "nhịp y nhau", và nó không y nhau.
     */
    var SAN_CACH_SINH_MS = 900;
    var cachSinhHienTai = SAN_CACH_SINH_MS;

    var dk = null;   // bộ máy, tạo ở wsStart

    function sinhThuyen(troiMs) {
        var the = THE[trangThai.theKeTiep];
        var chiSo = trangThai.chiSoSinh;
        var vang = laThuyenVang(chiSo);
        var cap = capDo(trangThai.daPha);
        var giay = giayRoi(cap, (the.answer || '').length, the.known === true);

        dk.themThuyen({
            id: the.id,
            prompt: the.prompt,
            answer: the.answer,
            hint: the.hint,
            golden: vang,
            giayRoi: giay
        });

        trangThai.chiSoSinh++;
        trangThai.theKeTiep++;
        trangThai.lanSinhCuoi = troiMs;
        cachSinhHienTai = Math.max(giay * 1000 / soToiDaTrenManHinh(cap), SAN_CACH_SINH_MS);
    }

    // ══ BẢNG ĐIỀU KHIỂN ═════════════════════════════════════════════════════════════════

    function capNhatBangDieuKhien() {
        oDiem.textContent = String(trangThai.diem);
        oCap.textContent = String(capDo(trangThai.daPha));
        oChuoi.textContent = String(trangThai.chuoi);

        // Mạng vẽ bằng trái tim thay vì con số: lúc đang gõ, mắt không rời khỏi vùng chữ rơi, và
        // ba hình dễ đếm bằng thị giác ngoại vi hơn một chữ số đổi từ 3 sang 2.
        oMang.textContent = '';
        for (var i = 0; i < LUAT.lives; i++) {
            var tim = document.createElement('span');
            tim.className = 'ws-heart' + (i < trangThai.mang ? '' : ' is-lost');
            tim.textContent = i < trangThai.mang ? '♥' : '♡';
            oMang.appendChild(tim);
        }
        oMang.setAttribute('aria-label', trangThai.mang + ' mạng còn lại');
    }

    // ══ MÓC NỐI VỚI BỘ MÁY ══════════════════════════════════════════════════════════════

    /** Bắn trúng. Trả về số điểm để bộ máy hiện nó bay lên từ chỗ nổ. */
    function khiBan(thuyen, tyLeConLai) {
        var d = tinhDiem(thuyen.vang, tyLeConLai, trangThai.chuoi);
        trangThai.diem += d;
        trangThai.chuoi++;
        trangThai.daPha++;
        var cap = capDo(trangThai.daPha);
        if (cap > trangThai.capCaoNhat) trangThai.capCaoNhat = cap;
        capNhatBangDieuKhien();
        return d;
    }

    /**
     * Thuyền chạm nước.
     *
     * 🔧 KẸP ở 0. Bộ máy xử lý TOÀN BỘ mảng thuyền trước khi gọi onKhung, nên hai thuyền chạm
     * nước trong CÙNG một khung hình khi còn 1 mạng sẽ cho mang = -1. Hậu quả: `misses` gửi lên
     * máy chủ thành 4 trong khi một ván chỉ có 3 mạng — số liệu học tập sai.
     */
    function khiTruot(thuyen) {
        trangThai.mang = Math.max(0, trangThai.mang - 1);
        trangThai.chuoi = 0;
        if (thuyen.the.id) trangThai.idTruot.push(thuyen.the.id);
        capNhatBangDieuKhien();
        // KHÔNG gọi ketThuc() ở đây: hàm này chạy GIỮA lúc bộ máy đang duyệt mảng thuyền, và
        // ketThuc() gỡ sạch mảng đó. Điều kiện kết thúc kiểm ở onKhung — chạy sau vòng duyệt.
    }

    /** Gõ sai: ĐỨT CHUỖI nhưng KHÔNG mất mạng — mất mạng vì gõ sai thì không ai dám thử thuyền vàng. */
    function khiGoSai() {
        trangThai.chuoi = 0;
        capNhatBangDieuKhien();
    }

    function moiKhung(troiMs) {
        if (trangThai.ketThucRoi) return;

        // ── Điều kiện kết thúc ─────────────────────────────────────────────────────────
        if (trangThai.mang <= 0) { ketThuc(false); return; }
        if (trangThai.theKeTiep >= THE.length && dk.soThuyen() === 0) { ketThuc(true); return; }

        // ── Sinh thuyền mới ────────────────────────────────────────────────────────────
        var cap = capDo(trangThai.daPha);
        if (trangThai.theKeTiep < THE.length
            && dk.soThuyen() < soToiDaTrenManHinh(cap)
            && troiMs - trangThai.lanSinhCuoi >= cachSinhHienTai) {
            sinhThuyen(troiMs);
        }
    }

    // ══ BẮT ĐẦU / KẾT THÚC ══════════════════════════════════════════════════════════════

    window.wsStart = function () {
        if (trangThai.dangChay) return;
        trangThai.dangChay = true;
        oManBatDau.hidden = true;

        dk = window.ZenithShooter.create({
            san: oSan,
            canvas: oCanvas,
            oNhap: oNhap,
            oGoiNhac: oGoiNhac,
            onBan: khiBan,
            onTruot: khiTruot,
            onGoSai: khiGoSai,
            onKhung: moiKhung,
            onVaoVan: function () {
                trangThai.batDauLuc = performance.now();
                // Trừ đi khoảng cách sinh để thuyền đầu tiên xuất hiện NGAY, không bắt người chơi
                // nhìn mặt biển trống vài giây rồi tưởng game không chạy.
                cachSinhHienTai = SAN_CACH_SINH_MS;
                trangThai.lanSinhCuoi = -SAN_CACH_SINH_MS;
            },
            onTamDung: function (dangDung) { oManDung.hidden = !dangDung; }
        });

        capNhatBangDieuKhien();
        capNhatNutAm();

        // Đếm ngược 3 nhịp: người chơi cần kịp đặt tay lên bàn phím, và cũng để nhìn thấy mặt
        // biển một lượt trước khi thuyền đầu tiên xuống.
        dk.batDau(3, function (con) {
            oDem.hidden = con <= 0;
            oDem.textContent = con > 0 ? String(con) : '';
        });
    };

    window.wsPause = function () { if (dk) dk.doiTamDung(); };

    window.wsSound = function () {
        if (!dk) return;
        dk.datAmThanh(!dk.dangBatAmThanh());
        capNhatNutAm();
    };

    function capNhatNutAm() {
        if (!oAm || !dk) return;
        var bat = dk.dangBatAmThanh();
        // 🔧 (2026-11-04, đợt 36) loa SVG thay 🔊 🔇 — textContent sẽ xoá thẻ <svg>, nên thay cả nút con.
        if (typeof zIcon === 'function') oAm.replaceChildren(zIcon(bat ? 'volume' : 'volume-x'));
        else oAm.textContent = bat ? 'Âm: bật' : 'Âm: tắt';
        oAm.setAttribute('aria-label', bat ? 'Tắt âm' : 'Bật âm');
        oAm.setAttribute('aria-pressed', bat ? 'true' : 'false');
    }

    function ketThuc(hetThe) {
        if (trangThai.ketThucRoi) return;
        trangThai.ketThucRoi = true;
        trangThai.dangChay = false;

        // Thuyền còn trên màn hình KHÔNG vào danh sách cần ôn, và điều đó đúng cho cả hai loại:
        //   • thẻ chưa xuất hiện — người chơi không có cơ hội bắn, ghi vào là vu oan;
        //   • thẻ ĐANG rơi lúc hết mạng — cũng chưa chạm nước, nên cũng chưa phải "trượt".
        // Chỉ khiTruot() mới ghi vào idTruot.
        dk.dung();
        oDem.hidden = true;
        oManDung.hidden = true;

        document.getElementById('ws-over-title').textContent = hetThe ? 'Hết bộ thẻ!' : 'Hết mạng';
        oManKetThuc.hidden = false;

        luuVan();
    }

    function luuVan() {
        var oTomTat = document.getElementById('ws-over-sum');
        var giay = Math.round((performance.now() - trangThai.batDauLuc) / 1000);

        zenithFetch('/wordshooter/saverun', {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({
                packId: CAU_HINH.packId,
                score: trangThai.diem,
                hits: trangThai.daPha,
                misses: LUAT.lives - trangThai.mang,
                maxLevel: trangThai.capCaoNhat,
                durationSeconds: giay,
                missedItemIds: trangThai.idTruot
            })
        }).then(function (res) { return res.json(); }).then(function (kq) {
            if (!kq || !kq.success || !kq.data) {
                oTomTat.textContent = trangThai.diem + ' điểm · ' + trangThai.daPha + ' thẻ bắn vỡ.';
                console.warn('[BanChu] Không lưu được ván:', kq && kq.message);
                return;
            }

            var d = kq.data;
            oTomTat.textContent = d.score + ' điểm · ' + d.hits + ' thẻ bắn vỡ · cấp cao nhất ' + d.maxLevel
                + (d.isNewRecord ? ' — kỷ lục mới!' : ' (kỷ lục: ' + d.previousBest + ')');

            veDanhSachTruot(d.id, d.missed || []);
        }).catch(function (err) {
            // Mất mạng lúc lưu: vẫn hiện kết quả để người chơi không mất trắng cảm giác hoàn
            // thành ván. Chỉ phần đưa vào lịch ôn là không dùng được, và nói rõ điều đó.
            oTomTat.textContent = trangThai.diem + ' điểm · ' + trangThai.daPha + ' thẻ bắn vỡ. '
                + '(Không lưu được kết quả — kiểm tra kết nối mạng.)';
            console.warn('[BanChu] Lỗi lưu ván:', err);
        });
    }

    function veDanhSachTruot(runId, truot) {
        if (truot.length === 0) return;

        var oHop = document.getElementById('ws-missed-box');
        var oDs = document.getElementById('ws-missed');
        oDs.textContent = '';

        truot.forEach(function (t) {
            var li = document.createElement('li');
            li.className = 'td-list-row';

            var nhan = document.createElement('label');
            nhan.className = 'ws-missed-label';

            var tick = document.createElement('input');
            tick.type = 'checkbox';
            tick.checked = true;                   // mặc định chọn hết: đó là lựa chọn người dùng muốn
            tick.value = t.itemId;
            tick.className = 'ws-missed-tick';

            var chu = document.createElement('span');
            // textContent cho CẢ hai phần — nội dung do AI sinh từ tài liệu người dùng.
            chu.textContent = t.prompt + ' → ' + t.answer;

            nhan.appendChild(tick);
            nhan.appendChild(chu);
            li.appendChild(nhan);
            oDs.appendChild(li);
        });

        oHop.hidden = false;
        oHop.dataset.runId = runId;
    }

    window.wsReviewMissed = function () {
        var oHop = document.getElementById('ws-missed-box');
        var oTin = document.getElementById('ws-review-msg');
        var runId = oHop.dataset.runId;
        if (!runId) return;

        var ids = Array.prototype.slice
            .call(oHop.querySelectorAll('.ws-missed-tick:checked'))
            .map(function (o) { return o.value; });

        if (ids.length === 0) {
            oTin.textContent = 'Bạn chưa chọn thẻ nào.';
            return;
        }

        oTin.textContent = 'Đang thêm…';

        zenithFetch('/wordshooter/reviewmissed', {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({ runId: runId, itemIds: ids })
        }).then(function (res) { return res.json(); }).then(function (kq) {
            oTin.textContent = (kq && kq.message) || 'Đã thêm vào lịch ôn.';
            // Chặn bấm lần hai: lần hai sẽ đánh dấu "quên" thêm một lần nữa cho cùng những thẻ
            // đó, và lịch ôn bị kéo lùi mà người dùng không hề có ý đó.
            Array.prototype.forEach.call(oHop.querySelectorAll('button'),
                function (b) { b.disabled = true; });
        }).catch(function (err) {
            oTin.textContent = 'Không thêm được — kiểm tra kết nối mạng rồi thử lại.';
            console.warn('[BanChu] Lỗi đưa vào lịch ôn:', err);
        });
    };

    // ── Phím tắt ────────────────────────────────────────────────────────────────────────
    // Escape ngay trong ô nhập do bộ máy lo (nó cần dời mốc thời gian). Ở đây chỉ bắt Escape khi
    // tiêu điểm đã rời ô nhập — người chơi bấm ra ngoài rồi muốn tạm dừng thì vẫn được.
    //
    // addEventListener chứ không thuộc tính onkeydown: CSP đặt script-src-attr 'none' nên mọi
    // thuộc tính on* nội tuyến bị chặn IM LẶNG (bài học đợt 17). Cùng lý do mà wsStart /
    // wsPause / wsSound / wsReviewMissed gắn qua data-act của zenith.js — vì thế chúng phải là
    // window.<tên>, không được bọc trong closure này.
    document.addEventListener('keydown', function (e) {
        if (e.key !== 'Escape' || !dk || document.activeElement === oNhap) return;
        e.preventDefault();
        dk.doiTamDung();
    });

    // Vẽ HUD ngay lúc nạp trang, trước cả khi bấm Bắt đầu: ô "Mạng" là các trái tim do JS sinh, nên
    // không gọi ở đây thì màn chờ hiện chữ "Mạng" với một khoảng trắng bên cạnh.
    capNhatBangDieuKhien();
})();
