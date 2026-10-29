/* ═══════════════════════════════════════════════════════════════════════════════════════
   BẮN CHỮ — BỘ MÁY HIỂN THỊ — 🆕 (2026-09-30, đợt 21)
   ───────────────────────────────────────────────────────────────────────────────────────
   Biển đêm: thuyền giấy chở chữ trôi xuống, khẩu pháo ở bờ xoay theo mục tiêu đang gõ,
   bắn ra đạn, thuyền vỡ thành mảnh.

   ━━ VÌ SAO VIẾT LẠI (đợt 20 → 21) ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
   Đợt 20 dựng đúng CƠ CHẾ nhưng không dựng ra GAME: chữ trôi xuống trong một khung bo góc,
   không thuyền, không pháo, không đạn, không nền, và bắn trúng thì vật thể chỉ phình 1,5 lần
   rồi biến mất. Người chơi gõ mù vào một ô, nhấn Enter, rồi mới biết trúng hay trượt.

   Thứ thiếu LỚN NHẤT không phải hiệu ứng nổ — mà là NGẮM. Trong thể loại này, cái làm game
   "đã tay" là: vừa gõ ký tự đầu, từ khớp lập tức sáng lên, phần đã gõ đổi màu từng ký tự, và
   khẩu pháo xoay theo nó. Người chơi biết mình đang nhắm ai và gõ đúng tới đâu NGAY TRONG LÚC
   gõ. Đó là phần đợt 20 không có, và là lý do nó không ra dáng game kể cả khi chữ vẫn rơi thật.

   ━━ VÌ SAO LÀ MỘT TỆP DÙNG CHUNG ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
   Ván solo và ván đấu cùng cần đúng bộ hình ảnh này. Viết hai lần là tạo hai bản dựng hình sẽ
   lệch nhau — đúng lớp lỗi "hai nơi giữ cùng một luật" mà dự án đã vấp nhiều lần (xem
   AccuracyPercent đợt 19, hai bản Normalize đợt 20).

   Tệp này CHỈ lo phần NHÌN và phần GÕ. Nó KHÔNG biết luật chơi: không tính điểm, không đếm
   mạng, không quyết định khi nào sinh thuyền. Chủ sở hữu (word-shooter.js cho solo,
   word-shooter-duel.js cho đấu) truyền luật vào qua các hàm gọi lại.

   ━━ VÌ SAO LAI CANVAS + DOM ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
   • CANVAS (lớp dưới): nước, sóng, sao, trăng, pháo, đạn, mảnh vỡ. Những thứ vẽ hàng trăm
     hình mỗi khung hình — làm bằng DOM thì 200 mảnh vỡ là 200 thẻ div và máy yếu sẽ giật.
   • DOM (lớp trên): thân thuyền và CHỮ. Chữ tiếng Việt có dấu vẽ trên canvas phải tự xử lý
     xuống dòng và đo bề rộng; nó cũng không theo biến màu sáng/tối, và trình đọc màn hình
     không đọc được. Thêm nữa, tô màu TỪNG KÝ TỰ đã gõ cần các thẻ <span> — thứ chỉ DOM có.

   Phản bác thường gặp với canvas là "không theo giao diện sáng/tối". Ở đây đã xử lý: màu vẽ
   canvas ĐỌC TỪ chính các biến CSS (xem docMauTheoGiaoDien), và đọc lại khi người dùng đổi
   chế độ. Không có màu nào viết cứng trong tệp này.

   ━━ BỘ GÕ TIẾNG VIỆT ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
   Telex gõ "cá" đi qua chuỗi trung gian "ca". Nếu tự bắn khi chuỗi gõ khớp hoàn toàn một đáp
   án, thì đang gõ "cá" mà trên màn hình có thuyền "ca" là nó tự bắn nhầm.
   Nên: phần NGẮM (tô sáng) chạy theo từng phím, nhưng phần BẮN TỰ ĐỘNG bị chặn trong lúc bộ gõ
   đang soạn (compositionstart → compositionend). Phím Enter thì luôn bắn được, vì lúc nhấn
   Enter bộ gõ đã kết thúc phép soạn.
   ═══════════════════════════════════════════════════════════════════════════════════════ */
(function () {
    'use strict';

    // ── Hằng số hình ảnh. KHÔNG phải luật chơi — luật nằm ở WordShooterRules (C#). ─────────
    var TOC_DO_DAN = 1600;      // pixel/giây
    var DAN_NHANH_NHAT = 70;    // ms — đạn không bao giờ tới tức thì, mắt cần thấy nó bay
    var DAN_CHAM_NHAT = 260;    // ms — và cũng không lê thê
    var MANH_VO_MOI_LAN = 22;
    var TRAN_MANH_VO = 260;     // trần tổng số mảnh trên màn hình, chống tụt khung hình
    var CAO_PHAO = 34;

    /**
     * Đọc màu từ BIẾN CSS thay vì viết cứng.
     *
     * Đây là điều kiện để dùng canvas trong dự án này: lớp giao diện "Thiên đỉnh" có hai chế độ
     * sáng/tối và luật 2.3 cấm hardcode màu. Đọc từ biến thì canvas tự theo chế độ, và đổi bảng
     * màu sau này không phải sờ vào tệp JS nào.
     */
    function docMauTheoGiaoDien() {
        var s = getComputedStyle(document.documentElement);
        function lay(ten, duPhong) {
            var v = (s.getPropertyValue(ten) || '').trim();
            return v.length > 0 ? v : duPhong;
        }
        return {
            nhan: lay('--accent', '#3B82F6'),
            nguyHiem: lay('--danger', '#EF4444'),
            canhBao: lay('--warning', '#FBBF24'),
            chu: lay('--text-primary', '#E8EEF7'),
            mo: lay('--text-muted', '#8A97AB'),
            nenPhu: lay('--bg-secondary', '#131C2B'),
            nenChinh: lay('--bg-primary', '#0B1220'),
            vien: lay('--border', '#25314A')
        };
    }

    /** Chuẩn hoá — BẢN SAO của WordShooterRules.Normalize (C#) và của bản trong shooter_sim.py.
     *
     * toLowerCase() chứ KHÔNG toLocaleLowerCase(): bản có Locale hạ "I" thành "ı" trên máy đặt
     * vùng Thổ Nhĩ Kỳ, và lúc đó "IT" không còn khớp "it".
     * CỐ Ý không bỏ dấu tiếng Việt — bỏ dấu thì "hoc" khớp "học" và người học không bao giờ học
     * được dấu, tức xoá sạch mục đích của game với tài liệu tiếng Việt.
     */
    function chuanHoa(s) {
        if (s === null || s === undefined) return '';
        return String(s).trim().replace(/\s+/g, ' ').toLowerCase();
    }

    /**
     * Âm thanh bằng WebAudio, KHÔNG dùng tệp .mp3.
     *
     * Vì sao: ba tiếng động ngắn tổng cộng chưa tới 40 dòng mã, còn tệp âm thanh là ba lượt tải
     * thêm, ba thứ phải đưa vào service worker, và một đường hỏng nữa khi mạng chậm.
     *
     * AudioContext chỉ được tạo SAU một cú bấm của người dùng (nút Bắt đầu) — trình duyệt chặn
     * âm thanh tự phát, và tạo trước thì nó nằm ở trạng thái "suspended" rồi im lặng mãi.
     */
    function taoAmThanh() {
        var ctx = null;
        var bat = true;

        function baoDamCoContext() {
            if (ctx) return ctx;
            var AC = window.AudioContext || window.webkitAudioContext;
            if (!AC) return null;
            try { ctx = new AC(); } catch (e) { ctx = null; }
            return ctx;
        }

        function keu(tanSoDau, tanSoCuoi, thoiLuong, kieu, amLuong) {
            if (!bat) return;
            var c = baoDamCoContext();
            if (!c) return;
            try {
                var osc = c.createOscillator();
                var gain = c.createGain();
                osc.type = kieu;
                osc.frequency.setValueAtTime(tanSoDau, c.currentTime);
                osc.frequency.exponentialRampToValueAtTime(Math.max(1, tanSoCuoi), c.currentTime + thoiLuong);
                gain.gain.setValueAtTime(amLuong, c.currentTime);
                gain.gain.exponentialRampToValueAtTime(0.0001, c.currentTime + thoiLuong);
                osc.connect(gain);
                gain.connect(c.destination);
                osc.start();
                osc.stop(c.currentTime + thoiLuong);
            } catch (e) { /* âm thanh hỏng thì game vẫn phải chơi được */ }
        }

        return {
            moKhoa: function () { baoDamCoContext(); },
            ban: function () { keu(880, 440, 0.08, 'square', 0.04); },
            trung: function () { keu(520, 1200, 0.14, 'triangle', 0.07); },
            trungVang: function () { keu(660, 1760, 0.26, 'triangle', 0.09); },
            truot: function () { keu(220, 80, 0.3, 'sawtooth', 0.06); },
            sai: function () { keu(180, 140, 0.09, 'square', 0.035); },
            datBat: function (v) { bat = !!v; },
            dangBat: function () { return bat; }
        };
    }

    // ══ BỘ MÁY ══════════════════════════════════════════════════════════════════════════

    function taoBoMay(cauHinh) {
        var san = cauHinh.san;
        var canvas = cauHinh.canvas;
        var oNhap = cauHinh.oNhap;
        var oGoiNhac = cauHinh.oGoiNhac;
        var ctx = canvas.getContext('2d');

        var giamChuyenDong = window.matchMedia
            && window.matchMedia('(prefers-reduced-motion: reduce)').matches;

        var mau = docMauTheoGiaoDien();
        // Người dùng đổi sáng/tối GIỮA ván: đọc lại bảng màu. Không theo dõi thì nửa màn hình
        // đổi màu còn phần vẽ trên canvas giữ nguyên màu cũ, trông như lỗi hiển thị.
        var theoDoiGiaoDien = new MutationObserver(function () { mau = docMauTheoGiaoDien(); });
        theoDoiGiaoDien.observe(document.documentElement, { attributes: true, attributeFilter: ['data-theme'] });

        var am = taoAmThanh();

        var trangThai = {
            dangChay: false,
            tamDung: false,
            batDauLuc: 0,
            thuyen: [],
            dan: [],
            manhVo: [],
            diemBay: [],
            rung: 0,
            chopDo: 0,
            chopVang: 0,
            khoa: null,       // thuyền đang được ngắm
            dangSoan: false,  // bộ gõ tiếng Việt đang soạn ký tự
            idKeTiep: 1
        };

        var rongSan = 0, caoSan = 0;

        // ── Kích thước & tỉ lệ điểm ảnh ────────────────────────────────────────────────
        // Không nhân devicePixelRatio thì trên màn hình retina mọi nét vẽ bị mờ như ảnh phóng to.
        function doLaiKichThuoc() {
            rongSan = san.clientWidth;
            caoSan = san.clientHeight;
            var tiLe = window.devicePixelRatio || 1;
            canvas.width = Math.max(1, Math.round(rongSan * tiLe));
            canvas.height = Math.max(1, Math.round(caoSan * tiLe));
            canvas.style.width = rongSan + 'px';
            canvas.style.height = caoSan + 'px';
            ctx.setTransform(tiLe, 0, 0, tiLe, 0, 0);
        }
        doLaiKichThuoc();
        // addEventListener('resize') chứ không ResizeObserver: dự án đã dùng dạng này ở
        // word-shooter.js đợt 20, còn ResizeObserver là API dùng lần đầu (luật 2.4 bước 7).
        window.addEventListener('resize', doLaiKichThuoc);

        /** Đường rơi: từ đỉnh sân tới mặt nước. Thuyền chạm nước là mất mạng. */
        function mucNuoc() { return caoSan - CAO_PHAO - 6; }

        /** Vị trí nòng pháo, nơi đạn bay ra. */
        function nongPhao() {
            return { x: rongSan / 2, y: caoSan - CAO_PHAO };
        }

        // ══ THUYỀN ══════════════════════════════════════════════════════════════════════

        /**
         * @param the {id, prompt, answer, hint, golden, giayRoi}
         *   answer = null với thuyền vàng ở chế độ ĐẤU (máy chủ giữ đáp án lại).
         */
        function themThuyen(the) {
            var el = document.createElement('div');
            el.className = 'ws-boat' + (the.golden ? ' is-golden' : '');

            var oChu = document.createElement('div');
            oChu.className = 'ws-boat-word';

            var than = document.createElement('div');
            than.className = 'ws-boat-hull';

            el.appendChild(oChu);
            el.appendChild(than);

            // Vị trí ngang: rải đều theo chỉ số để hai thuyền liên tiếp không chồng nhau.
            // 22–78% tính theo TÂM (CSS có translateX(-50%)) nên chữ dài vẫn nằm trong khung.
            var chiSo = trangThai.idKeTiep;
            el.style.left = (22 + (chiSo * 27) % 56) + '%';
            san.appendChild(el);

            var chip = document.createElement('div');
            chip.className = 'ws-chip' + (the.golden ? ' is-golden' : '');
            chip.textContent = the.prompt;
            if (the.golden && the.hint) chip.title = 'Gợi ý: ' + the.hint;
            oGoiNhac.appendChild(chip);

            var thuyen = {
                id: trangThai.idKeTiep++,
                the: the,
                dapAnChuan: chuanHoa(the.answer),
                soKyTu: (the.answer || '').length || (the.answerLength || 0),
                vang: the.golden === true,
                el: el,
                oChu: oChu,
                chip: chip,
                sinhLuc: performance.now(),
                tongMs: Math.max(500, the.giayRoi * 1000),
                daGo: 0,
                dangChet: false   // đã bắn trúng, đạn đang bay tới — không còn là mục tiêu
            };

            // Nhãn cho trình đọc màn hình: phần chữ được chia thành nhiều <span> để tô sáng, nên đọc
            // thô sẽ ra từng mảnh rời. Đặt nhãn một lần ở đây cho gọn.
            el.setAttribute('aria-label', thuyen.vang
                ? ('Thuyền vàng: tự nhớ đáp án, ' + Math.max(1, thuyen.soKyTu) + ' ký tự')
                : (the.answer || ''));

            veChuThuyen(thuyen);
            trangThai.thuyen.push(thuyen);
            return thuyen;
        }

        /**
         * Vẽ chữ trên buồm, tô màu phần ĐÃ GÕ.
         *
         * Đây là nửa còn lại của phần NGẮM: khẩu pháo xoay cho biết đang nhắm ai, còn phần chữ
         * đổi màu cho biết đã gõ đúng tới đâu. Thiếu nó thì người chơi vẫn gõ mù.
         *
         * textContent cho từng mảnh, KHÔNG innerHTML: nội dung thẻ do AI sinh từ tài liệu người
         * dùng tải lên, tức chuỗi không kiểm soát được.
         */
        function veChuThuyen(thuyen) {
            thuyen.oChu.textContent = '';

            // Thuyền vàng: không hiện đáp án, chỉ hiện số ô trống để người chơi tự nhớ.
            //
            // 🔧 (2026-09-30, đợt 21) Điều kiện là `thuyen.vang` MỘT MÌNH, không phải
            // `vang && !the.answer`. Ở ván SOLO đáp án nằm sẵn trong trình duyệt (nó phải nằm đó để
            // tự chấm), nên bản trước vẫn hiện nguyên chữ trên thuyền vàng — xoá sạch phần tự nhớ,
            // tức xoá lý do tồn tại của thuyền vàng, mà nhìn màn hình thì không thấy gì bất thường.
            // Ván ĐẤU thì máy chủ giữ đáp án lại nên cả hai nhánh cùng ra một kết quả.
            if (thuyen.vang) {
                var oTrong = document.createElement('span');
                oTrong.className = 'ws-blank';
                oTrong.textContent = '·'.repeat(Math.max(1, thuyen.soKyTu));
                thuyen.oChu.appendChild(oTrong);
                return;
            }

            var dapAn = thuyen.the.answer || '';
            var n = Math.min(thuyen.daGo, dapAn.length);

            if (n > 0) {
                var daGo = document.createElement('span');
                daGo.className = 'ws-typed';
                daGo.textContent = dapAn.slice(0, n);
                thuyen.oChu.appendChild(daGo);
            }
            var conLai = document.createElement('span');
            conLai.textContent = dapAn.slice(n);
            thuyen.oChu.appendChild(conLai);
        }

        function boThuyen(thuyen) {
            var i = trangThai.thuyen.indexOf(thuyen);
            if (i >= 0) trangThai.thuyen.splice(i, 1);
            if (thuyen.el.parentNode) thuyen.el.parentNode.removeChild(thuyen.el);
            if (thuyen.chip.parentNode) thuyen.chip.parentNode.removeChild(thuyen.chip);
            if (trangThai.khoa === thuyen) trangThai.khoa = null;
        }

        /** Tâm thuyền theo toạ độ canvas — đạn và mảnh vỡ cần con số này. */
        function tamThuyen(thuyen, bayGio) {
            var tienDo = (bayGio - thuyen.sinhLuc) / thuyen.tongMs;
            if (tienDo > 1) tienDo = 1;
            var x = (parseFloat(thuyen.el.style.left) / 100) * rongSan;
            var y = tienDo * mucNuoc();
            return { x: x, y: y + thuyen.el.offsetHeight / 2 };
        }

        // ══ NGẮM ════════════════════════════════════════════════════════════════════════

        /**
         * Tìm thuyền khớp TIỀN TỐ chuỗi đang gõ, khoá mục tiêu, tô sáng phần đã gõ.
         *
         * Chọn thuyền GẦN MẶT NƯỚC NHẤT khi nhiều thuyền cùng khớp — bắn cái sắp mất mạng trước
         * là điều người chơi luôn muốn. So TIẾN ĐỘ RƠI chứ không so thời điểm sinh: thời gian rơi
         * khác nhau theo độ dài đáp án và cấp độ, nên thuyền sinh sau hoàn toàn có thể đang thấp
         * hơn thuyền sinh trước.
         */
        function capNhatNgam(bayGio) {
            var go = chuanHoa(oNhap.value);
            var khoaMoi = null;
            var tienDoNhat = -1;

            for (var i = 0; i < trangThai.thuyen.length; i++) {
                var t = trangThai.thuyen[i];
                t.daGo = 0;
                if (t.dangChet) continue;
                if (go.length === 0) continue;
                if (t.dapAnChuan.length === 0) continue;      // thuyền vàng ở chế độ đấu
                if (t.dapAnChuan.indexOf(go) !== 0) continue; // không khớp tiền tố

                var td = (bayGio - t.sinhLuc) / t.tongMs;
                if (td > tienDoNhat) { tienDoNhat = td; khoaMoi = t; }
            }

            // Độ dài lấy từ chuỗi ĐÃ CHUẨN HOÁ, không phải oNhap.value thô.
            // 🔧 (2026-09-30, đợt 21) Chuỗi thô lệch ở hai ca thật: gõ thêm dấu cách ở cuối làm nó
            // dài hơn một ký tự ⇒ tô sáng lố sang ký tự chưa gõ; và chuanHoa gộp nhiều dấu cách
            // liền nhau thành một ⇒ với đáp án nhiều từ thì càng gõ càng lệch. Phần tiền tố vừa
            // khớp là `go`, nên chính `go` mới là số ký tự đã gõ đúng.
            if (khoaMoi) khoaMoi.daGo = go.length;

            for (var j = 0; j < trangThai.thuyen.length; j++) {
                var t2 = trangThai.thuyen[j];
                t2.el.classList.toggle('is-locked', t2 === khoaMoi);
                t2.chip.classList.toggle('is-locked', t2 === khoaMoi);
                veChuThuyen(t2);
            }

            trangThai.khoa = khoaMoi;
        }

        // ══ BẮN ═════════════════════════════════════════════════════════════════════════

        function ban() {
            var goTho = oNhap.value;
            var go = chuanHoa(goTho);
            if (go.length === 0) return;

            var bayGio = performance.now();

            // Tìm thuyền khớp HOÀN TOÀN, gần mặt nước nhất.
            var trung = null, tienDoNhat = -1;
            for (var i = 0; i < trangThai.thuyen.length; i++) {
                var t = trangThai.thuyen[i];
                if (t.dangChet || t.dapAnChuan !== go) continue;
                var td = (bayGio - t.sinhLuc) / t.tongMs;
                if (td > tienDoNhat) { tienDoNhat = td; trung = t; }
            }

            // Không khớp thuyền nào ĐANG HIỆN ĐÁP ÁN ⇒ coi là đang thử THUYỀN VÀNG (đáp án của nó
            // không hiện nên trình duyệt không thể khớp tiền tố). Ở chế độ đấu, máy chủ mới là nơi
            // quyết định đúng/sai; ở chế độ solo, chủ sở hữu tự kiểm qua onBan.
            if (!trung) {
                for (var j = 0; j < trangThai.thuyen.length; j++) {
                    var v = trangThai.thuyen[j];
                    if (!v.vang || v.dangChet || v.dapAnChuan.length > 0) continue;
                    var td2 = (bayGio - v.sinhLuc) / v.tongMs;
                    if (td2 > tienDoNhat) { tienDoNhat = td2; trung = v; }
                }
            }

            oNhap.value = '';

            if (!trung) {
                goSai();
                capNhatNgam(bayGio);
                return;
            }

            var conLai = trung.tongMs <= 0 ? 0 : 1 - (bayGio - trung.sinhLuc) / trung.tongMs;
            if (conLai < 0) conLai = 0;
            if (conLai > 1) conLai = 1;

            // Chủ sở hữu quyết định điểm (solo) hoặc gửi lên máy chủ (đấu). Trả về số điểm để
            // hiện bay lên, hoặc null nếu chưa biết điểm (chế độ đấu — máy chủ sẽ báo sau).
            var diem = cauHinh.onBan ? cauHinh.onBan(trung, conLai, goTho) : null;

            // ── `false` = CHƯA BIẾT ĐÚNG SAI ───────────────────────────────────────────────
            // Chế độ đấu: máy chủ mới là nơi chấm, và câu trả lời của nó về sau vài chục
            // mili-giây. Nổ thuyền ngay tại đây rồi mới biết là gõ sai thì thuyền đã biến mất và
            // người chơi KHÔNG BAO GIỜ bắn lại được nó — đúng thứ mà WordShooterHub cố ý tránh khi
            // gỡ thẻ khỏi DaXuLy lúc gõ sai (thuyền vàng phải được thử nhiều lần).
            // Nên ở đây chỉ kêu tiếng pháo; chủ sở hữu sẽ gọi banTheoId() khi máy chủ xác nhận.
            // Phân biệt với `null` (= đúng nhưng chưa biết ĐIỂM) bằng `=== false`.
            if (diem === false) {
                am.ban();
                capNhatNgam(bayGio);
                return;
            }

            // Đánh dấu ĐANG CHẾT chứ không gỡ ngay: thuyền phải còn đó để đạn bay tới, nhưng
            // không còn là mục tiêu và không còn tính là trượt khi chạm nước.
            trung.dangChet = true;
            trung.el.classList.add('is-doomed');
            banDan(trung, diem);
            am.ban();
            capNhatNgam(bayGio);
        }

        function goSai() {
            oNhap.classList.remove('is-wrong');
            void oNhap.offsetWidth;   // buộc tính lại lớp để hiệu ứng chạy lại khi sai liên tiếp
            oNhap.classList.add('is-wrong');
            am.sai();
            if (cauHinh.onGoSai) cauHinh.onGoSai();
        }

        function banDan(thuyen, diem) {
            var bayGio = performance.now();
            var tu = nongPhao();
            var den = tamThuyen(thuyen, bayGio);
            var kc = Math.hypot(den.x - tu.x, den.y - tu.y);
            var dur = Math.min(DAN_CHAM_NHAT, Math.max(DAN_NHANH_NHAT, (kc / TOC_DO_DAN) * 1000));

            trangThai.dan.push({
                thuyen: thuyen, batDau: bayGio, dur: dur, tuX: tu.x, tuY: tu.y, diem: diem
            });
        }

        /** Đạn tới nơi: thuyền vỡ. */
        function noThuyen(thuyen, diem) {
            var bayGio = performance.now();
            var tam = tamThuyen(thuyen, bayGio);
            var mauNo = thuyen.vang ? mau.canhBao : mau.nhan;

            tungManhVo(tam.x, tam.y, mauNo, thuyen.vang ? MANH_VO_MOI_LAN * 2 : MANH_VO_MOI_LAN);
            if (diem !== null && diem !== undefined) themDiemBay(tam.x, tam.y, '+' + diem, mauNo);

            trangThai.rung = Math.min(10, trangThai.rung + (thuyen.vang ? 7 : 4));
            if (thuyen.vang) { trangThai.chopVang = 1; am.trungVang(); } else { am.trung(); }

            boThuyen(thuyen);
        }

        /** Thuyền chạm nước. */
        function chamNuoc(thuyen) {
            var bayGio = performance.now();
            var tam = tamThuyen(thuyen, bayGio);
            tungManhVo(tam.x, mucNuoc(), mau.nguyHiem, MANH_VO_MOI_LAN, true);
            trangThai.rung = Math.min(16, trangThai.rung + 12);
            trangThai.chopDo = 1;
            am.truot();
            if (cauHinh.onTruot) cauHinh.onTruot(thuyen);
            boThuyen(thuyen);
        }

        // ══ HẠT ═════════════════════════════════════════════════════════════════════════

        function tungManhVo(x, y, mauHat, soLuong, len) {
            if (giamChuyenDong) soLuong = Math.round(soLuong / 4);
            if (trangThai.manhVo.length > TRAN_MANH_VO) return;

            for (var i = 0; i < soLuong; i++) {
                var goc = len
                    ? (-Math.PI / 2) + (Math.random() - 0.5) * 1.2   // nước bắn LÊN
                    : Math.random() * Math.PI * 2;
                var toc = 40 + Math.random() * (len ? 260 : 200);
                trangThai.manhVo.push({
                    x: x, y: y,
                    vx: Math.cos(goc) * toc,
                    vy: Math.sin(goc) * toc,
                    song: 0,
                    doi: 420 + Math.random() * 320,
                    co: 1.5 + Math.random() * 2.5,
                    mau: mauHat
                });
            }
        }

        function themDiemBay(x, y, chu, mauChu) {
            trangThai.diemBay.push({ x: x, y: y, chu: chu, song: 0, doi: 800, mau: mauChu });
        }

        // ══ VÒNG LẶP ════════════════════════════════════════════════════════════════════

        var khungTruoc = 0;

        function vongLap(bayGio) {
            if (!trangThai.dangChay) return;

            var dt = khungTruoc === 0 ? 16 : Math.min(48, bayGio - khungTruoc);
            khungTruoc = bayGio;

            if (!trangThai.tamDung) {
                capNhatVatThe(bayGio, dt);
                if (cauHinh.onKhung) cauHinh.onKhung(bayGio - trangThai.batDauLuc);
            }

            ve(bayGio);
            requestAnimationFrame(vongLap);
        }

        function capNhatVatThe(bayGio, dt) {
            var i;

            // Thuyền. Lặp NGƯỢC vì chamNuoc() gỡ phần tử khỏi chính mảng đang duyệt.
            for (i = trangThai.thuyen.length - 1; i >= 0; i--) {
                var t = trangThai.thuyen[i];
                var tienDo = (bayGio - t.sinhLuc) / t.tongMs;

                if (tienDo >= 1) {
                    // Thuyền đang chết (đạn chưa tới) thì KHÔNG tính là trượt — người chơi đã bắn
                    // trúng rồi, mất mạng ở đây là phạt oan vì độ trễ của hiệu ứng.
                    if (t.dangChet) { boThuyen(t); continue; }
                    chamNuoc(t);
                    continue;
                }

                t.el.style.setProperty('--ws-y', (tienDo * mucNuoc()) + 'px');
            }

            // Đạn
            for (i = trangThai.dan.length - 1; i >= 0; i--) {
                var d = trangThai.dan[i];
                if ((bayGio - d.batDau) >= d.dur) {
                    trangThai.dan.splice(i, 1);
                    // Thuyền có thể đã bị gỡ (ván kết thúc giữa lúc đạn bay) — khi đó bỏ đạn đi.
                    if (trangThai.thuyen.indexOf(d.thuyen) >= 0) noThuyen(d.thuyen, d.diem);
                }
            }

            // Mảnh vỡ
            for (i = trangThai.manhVo.length - 1; i >= 0; i--) {
                var m = trangThai.manhVo[i];
                m.song += dt;
                if (m.song >= m.doi) { trangThai.manhVo.splice(i, 1); continue; }
                m.x += m.vx * dt / 1000;
                m.y += m.vy * dt / 1000;
                m.vy += 420 * dt / 1000;   // trọng lực
            }

            // Điểm bay lên
            for (i = trangThai.diemBay.length - 1; i >= 0; i--) {
                var p = trangThai.diemBay[i];
                p.song += dt;
                if (p.song >= p.doi) { trangThai.diemBay.splice(i, 1); continue; }
                p.y -= 38 * dt / 1000;
            }

            // Rung và chớp tắt dần
            trangThai.rung *= Math.pow(0.86, dt / 16);
            if (trangThai.rung < 0.3) trangThai.rung = 0;
            trangThai.chopDo *= Math.pow(0.9, dt / 16);
            trangThai.chopVang *= Math.pow(0.9, dt / 16);
        }

        // ══ VẼ ══════════════════════════════════════════════════════════════════════════

        function ve(bayGio) {
            var lech = trangThai.rung > 0 && !giamChuyenDong
                ? { x: (Math.random() - 0.5) * trangThai.rung, y: (Math.random() - 0.5) * trangThai.rung }
                : { x: 0, y: 0 };

            // Rung CẢ sân (canvas lẫn thuyền DOM) chứ không riêng canvas — rung mỗi nền thì
            // thuyền trông như trôi ngược, càng lộ là hiệu ứng giả.
            san.style.transform = lech.x || lech.y
                ? 'translate3d(' + lech.x.toFixed(1) + 'px,' + lech.y.toFixed(1) + 'px,0)'
                : '';

            ctx.clearRect(0, 0, rongSan, caoSan);
            veTroiVaSao(bayGio);
            veNuoc(bayGio);
            vePhao(bayGio);
            veDan(bayGio);
            veManhVo();
            veDiemBay();
            veChop();
        }

        function veTroiVaSao(bayGio) {
            var g = ctx.createLinearGradient(0, 0, 0, mucNuoc());
            g.addColorStop(0, mau.nenChinh);
            g.addColorStop(1, mau.nenPhu);
            ctx.fillStyle = g;
            ctx.fillRect(0, 0, rongSan, mucNuoc());

            // Sao: vị trí TẤT ĐỊNH theo chỉ số (hàm sin), không phải Math.random mỗi khung hình —
            // ngẫu nhiên mỗi khung thì sao nhấp nháy loạn như nhiễu tivi.
            ctx.save();
            for (var i = 0; i < 46; i++) {
                var x = ((Math.sin(i * 12.9898) * 43758.5453) % 1 + 1) % 1 * rongSan;
                var y = ((Math.sin(i * 78.233) * 43758.5453) % 1 + 1) % 1 * mucNuoc() * 0.75;
                var nhap = 0.35 + 0.35 * Math.sin(bayGio / 900 + i);
                ctx.globalAlpha = giamChuyenDong ? 0.5 : nhap;
                ctx.fillStyle = mau.chu;
                ctx.fillRect(x, y, 1.6, 1.6);
            }
            ctx.restore();

            // Trăng
            ctx.save();
            ctx.globalAlpha = 0.18;
            ctx.fillStyle = mau.canhBao;
            ctx.beginPath();
            ctx.arc(rongSan - 64, 58, 26, 0, Math.PI * 2);
            ctx.fill();
            ctx.restore();
        }

        function veNuoc(bayGio) {
            var mn = mucNuoc();
            ctx.fillStyle = mau.nenChinh;
            ctx.fillRect(0, mn, rongSan, caoSan - mn);

            // Hai lớp sóng chạy lệch pha và lệch tốc độ ⇒ cảm giác xa gần.
            veLopSong(bayGio, mn - 2, 7, 0.00042, 0.22, mau.nhan);
            veLopSong(bayGio, mn + 5, 5, 0.00070, 0.34, mau.nhan);
        }

        function veLopSong(bayGio, mocY, bienDo, tocDo, mo, mauSong) {
            ctx.save();
            ctx.globalAlpha = mo;
            ctx.strokeStyle = mauSong;
            ctx.lineWidth = 2;
            ctx.beginPath();
            for (var x = 0; x <= rongSan; x += 6) {
                var y = mocY + Math.sin(x * 0.022 + bayGio * tocDo) * bienDo;
                if (x === 0) ctx.moveTo(x, y); else ctx.lineTo(x, y);
            }
            ctx.stroke();
            ctx.restore();
        }

        function vePhao(bayGio) {
            var n = nongPhao();

            // Góc nòng: hướng về mục tiêu đang khoá. Không có mục tiêu thì chĩa thẳng lên.
            var goc = -Math.PI / 2;
            if (trangThai.khoa) {
                var tam = tamThuyen(trangThai.khoa, bayGio);
                goc = Math.atan2(tam.y - n.y, tam.x - n.x);
            }

            // Nòng
            ctx.save();
            ctx.translate(n.x, n.y);
            ctx.rotate(goc);
            ctx.fillStyle = trangThai.khoa ? mau.nhan : mau.mo;
            ctx.fillRect(0, -4, 30, 8);
            ctx.restore();

            // Bệ
            ctx.fillStyle = mau.vien;
            ctx.beginPath();
            ctx.arc(n.x, n.y, 15, Math.PI, Math.PI * 2);
            ctx.fill();
            ctx.fillRect(n.x - 22, n.y, 44, CAO_PHAO);

            ctx.fillStyle = trangThai.khoa ? mau.nhan : mau.mo;
            ctx.beginPath();
            ctx.arc(n.x, n.y, 7, 0, Math.PI * 2);
            ctx.fill();
        }

        function veDan(bayGio) {
            ctx.save();
            ctx.lineCap = 'round';
            for (var i = 0; i < trangThai.dan.length; i++) {
                var d = trangThai.dan[i];
                var t = Math.min(1, (bayGio - d.batDau) / d.dur);
                var den = tamThuyen(d.thuyen, bayGio);
                var x = d.tuX + (den.x - d.tuX) * t;
                var y = d.tuY + (den.y - d.tuY) * t;

                // Vệt đuôi: vẽ một đoạn từ vị trí trước đó tới vị trí hiện tại.
                var tTruoc = Math.max(0, t - 0.22);
                var xT = d.tuX + (den.x - d.tuX) * tTruoc;
                var yT = d.tuY + (den.y - d.tuY) * tTruoc;

                ctx.strokeStyle = d.thuyen.vang ? mau.canhBao : mau.nhan;
                ctx.lineWidth = 3;
                ctx.globalAlpha = 0.9;
                ctx.beginPath();
                ctx.moveTo(xT, yT);
                ctx.lineTo(x, y);
                ctx.stroke();
            }
            ctx.restore();
        }

        function veManhVo() {
            ctx.save();
            for (var i = 0; i < trangThai.manhVo.length; i++) {
                var m = trangThai.manhVo[i];
                ctx.globalAlpha = Math.max(0, 1 - m.song / m.doi);
                ctx.fillStyle = m.mau;
                ctx.fillRect(m.x, m.y, m.co, m.co);
            }
            ctx.restore();
        }

        function veDiemBay() {
            ctx.save();
            ctx.font = '700 18px ' + (getComputedStyle(document.body).fontFamily || 'sans-serif');
            ctx.textAlign = 'center';
            for (var i = 0; i < trangThai.diemBay.length; i++) {
                var p = trangThai.diemBay[i];
                ctx.globalAlpha = Math.max(0, 1 - p.song / p.doi);
                ctx.fillStyle = p.mau;
                ctx.fillText(p.chu, p.x, p.y);
            }
            ctx.restore();
        }

        function veChop() {
            if (trangThai.chopDo > 0.02) {
                ctx.save();
                ctx.globalAlpha = trangThai.chopDo * 0.35;
                ctx.fillStyle = mau.nguyHiem;
                ctx.fillRect(0, 0, rongSan, caoSan);
                ctx.restore();
            }
            if (trangThai.chopVang > 0.02) {
                ctx.save();
                ctx.globalAlpha = trangThai.chopVang * 0.22;
                ctx.fillStyle = mau.canhBao;
                ctx.fillRect(0, 0, rongSan, caoSan);
                ctx.restore();
            }
        }

        // ══ SỰ KIỆN GÕ ══════════════════════════════════════════════════════════════════

        // compositionstart/end: bộ gõ tiếng Việt (Telex/VNI) tạo chuỗi TRUNG GIAN — "cá" đi qua
        // "ca". Bắn tự động trong lúc đó sẽ bắn nhầm thuyền "ca". Phần NGẮM vẫn chạy (tô sáng sai
        // một nhịp thì vô hại), chỉ phần BẮN TỰ ĐỘNG bị chặn.
        oNhap.addEventListener('compositionstart', function () { trangThai.dangSoan = true; });
        oNhap.addEventListener('compositionend', function () {
            trangThai.dangSoan = false;
            capNhatNgam(performance.now());
        });

        oNhap.addEventListener('input', function () {
            capNhatNgam(performance.now());

            // BẮN TỰ ĐỘNG khi gõ xong đúng một đáp án — đây là nhịp chơi của thể loại này: không
            // phải nhấn Enter cho từng chữ. Enter vẫn dùng được (và là cách DUY NHẤT bắn thuyền
            // vàng, vì đáp án của nó không hiện nên không khớp tiền tố được).
            if (trangThai.dangSoan) return;
            var go = chuanHoa(oNhap.value);
            if (go.length === 0) return;
            for (var i = 0; i < trangThai.thuyen.length; i++) {
                var t = trangThai.thuyen[i];
                if (!t.dangChet && t.dapAnChuan.length > 0 && t.dapAnChuan === go) { ban(); return; }
            }
        });

        oNhap.addEventListener('keydown', function (e) {
            if (e.key === 'Escape') { e.preventDefault(); doiTamDung(); return; }
            if (e.key !== 'Enter') return;
            e.preventDefault();   // Enter trong input nằm trong form sẽ gửi form và tải lại trang
            if (e.isComposing) return;
            ban();
        });

        // Bấm vào sân thì trả tiêu điểm về ô nhập: người chơi hay bấm vào thuyền theo phản xạ, và
        // sau cú bấm đó mọi phím gõ rơi vào hư không — game trông như bị treo.
        san.addEventListener('pointerdown', function () {
            if (trangThai.dangChay && !trangThai.tamDung) oNhap.focus();
        });

        function doiTamDung() {
            if (!trangThai.dangChay) return;
            trangThai.tamDung = !trangThai.tamDung;

            // Khi tiếp tục: dời mốc sinh của MỌI thuyền tới trước đúng khoảng đã dừng, nếu không
            // thì cả đàn thuyền nhảy xuống mặt nước ngay giây đầu tiên sau khi bấm tiếp.
            if (!trangThai.tamDung) {
                var nghi = performance.now() - trangThai.dungLuc;
                for (var i = 0; i < trangThai.thuyen.length; i++) trangThai.thuyen[i].sinhLuc += nghi;
                for (var j = 0; j < trangThai.dan.length; j++) trangThai.dan[j].batDau += nghi;
                trangThai.batDauLuc += nghi;
                oNhap.focus();
            } else {
                trangThai.dungLuc = performance.now();
            }

            if (cauHinh.onTamDung) cauHinh.onTamDung(trangThai.tamDung);
        }

        // ══ ĐIỀU KHIỂN NGOÀI ════════════════════════════════════════════════════════════

        return {
            /** Đếm ngược rồi vào ván. Đếm ngược để người chơi kịp đặt tay lên bàn phím. */
            batDau: function (soGiayDem, onDem) {
                am.moKhoa();
                doLaiKichThuoc();

                var con = soGiayDem || 0;
                var self = this;

                function vao() {
                    trangThai.dangChay = true;
                    trangThai.tamDung = false;
                    trangThai.batDauLuc = performance.now();
                    khungTruoc = 0;
                    oNhap.disabled = false;
                    oNhap.focus();
                    requestAnimationFrame(vongLap);
                    if (cauHinh.onVaoVan) cauHinh.onVaoVan();
                }

                if (con <= 0) { vao(); return; }

                // Vẽ một khung nền ngay để màn hình không trống trong lúc đếm.
                ve(performance.now());
                if (onDem) onDem(con);
                var hen = setInterval(function () {
                    con--;
                    if (con > 0) { if (onDem) onDem(con); ve(performance.now()); return; }
                    clearInterval(hen);
                    if (onDem) onDem(0);
                    vao();
                }, 800);
            },

            themThuyen: themThuyen,

            /** Nháy đỏ ô nhập + tiếng sai, cho ca máy chủ mới là nơi biết gõ sai (chế độ đấu). */
            bienBaoSai: goSai,
            soThuyen: function () { return trangThai.thuyen.length; },
            troiMs: function () { return performance.now() - trangThai.batDauLuc; },
            dangTamDung: function () { return trangThai.tamDung; },
            doiTamDung: doiTamDung,

            /**
             * Bắn một thuyền do MÁY CHỦ xác nhận là đúng (chế độ đấu): đạn bay ra rồi mới nổ.
             *
             * Khác noTheoId ở chỗ CÓ ĐẠN. Dùng hàm này cho phát bắn của CHÍNH người chơi — họ vừa
             * gõ, nên phải thấy viên đạn rời nòng, nếu không thì khẩu pháo chỉ là hình trang trí.
             */
            banTheoId: function (id, diem) {
                for (var i = 0; i < trangThai.thuyen.length; i++) {
                    var t = trangThai.thuyen[i];
                    if (t.id !== id || t.dangChet) continue;
                    t.dangChet = true;
                    t.el.classList.add('is-doomed');
                    banDan(t, diem === undefined ? null : diem);
                    capNhatNgam(performance.now());
                    return;
                }
            },

            /** Gỡ một thuyền do MÁY CHỦ quyết (chế độ đấu), nổ NGAY, không có đạn. */
            noTheoId: function (id, diem) {
                for (var i = 0; i < trangThai.thuyen.length; i++) {
                    if (trangThai.thuyen[i].id === id) { noThuyen(trangThai.thuyen[i], diem); return; }
                }
            },

            dung: function () {
                trangThai.dangChay = false;
                oNhap.disabled = true;
                san.style.transform = '';
                for (var i = trangThai.thuyen.length - 1; i >= 0; i--) boThuyen(trangThai.thuyen[i]);
                trangThai.dan.length = 0;
                trangThai.manhVo.length = 0;
                trangThai.diemBay.length = 0;
                // Vẽ một khung cuối để nền biển còn đó phía sau màn hình kết quả.
                ve(performance.now());
            },

            datAmThanh: function (v) { am.datBat(v); },
            dangBatAmThanh: function () { return am.dangBat(); }
        };
    }

    window.ZenithShooter = { create: taoBoMay, chuanHoa: chuanHoa };
})();
