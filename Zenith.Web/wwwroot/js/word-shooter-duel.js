/* ═══════════════════════════════════════════════════════════════════════════════════════
   BẮN CHỮ — ĐẤU TAY ĐÔI (SignalR) — ♻️ chuyển sang bộ máy dùng chung (2026-09-30, đợt 21)
   ───────────────────────────────────────────────────────────────────────────────────────
   ━━ KHÁC VÁN SOLO Ở CHỖ AI CHẤM ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
   Ván solo (word-shooter.js) tự chấm trên trình duyệt. Ở đây thì MÁY CHỦ chấm:
     • Máy chủ gửi LỊCH SINH — gợi nhắc, thời điểm xuất hiện, thời gian rơi, đáp án của thẻ
       THƯỜNG, và với thuyền vàng thì chỉ có số ký tự (đáp án giữ lại ở máy chủ).
     • Người chơi gõ ⇒ gửi chuỗi lên; máy chủ so và tính điểm, rồi phát kết quả cho cả hai.
   Nghĩa là tệp này KHÔNG chứa luật chấm điểm nào — điểm luôn đến từ BanChuNguoiChoi.

   ━━ VÌ SAO onBan TRẢ VỀ `false` ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
   Bộ máy hiểu `false` là "chưa biết đúng sai": nó chỉ kêu tiếng pháo, KHÔNG nổ thuyền. Nổ ngay
   rồi mới nhận tin gõ sai thì thuyền đã biến mất và không bao giờ bắn lại được — đúng thứ mà
   WordShooterHub cố ý tránh khi gỡ thẻ khỏi DaXuLy lúc gõ sai (thuyền vàng phải được thử nhiều
   lần vì trình duyệt không có đáp án của nó). Thuyền chỉ vỡ khi BanChuKetQuaBan về với
   correct = true, qua dk.banTheoId().

   ━━ VÌ SAO BỌC TRONG IIFE ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
   Trang này gắn sự kiện bằng addEventListener trên các id cố định (giống duel.js) chứ không qua
   data-act, nên không cần hàm nào ở window — và vì không cần, thì bọc lại: biến của game không rò
   ra phạm vi toàn cục và không đụng word-shooter.js nếu một ngày hai tệp cùng được nạp.
   ═══════════════════════════════════════════════════════════════════════════════════════ */
(function () {
    'use strict';

    var oSanh = document.getElementById('wd-lobby');
    if (!oSanh) return;   // không phải trang đấu

    var oLoi = document.getElementById('wd-err');
    var oPhong = document.getElementById('wd-room');
    var oGame = document.getElementById('wd-game');
    var oDsNguoi = document.getElementById('wd-players');
    var oMaPhong = document.getElementById('wd-room-code');
    var oTenBo = document.getElementById('wd-room-pack');
    var oNutBatDau = document.getElementById('wd-start');
    var oCho = document.getElementById('wd-wait');
    var oChepTin = document.getElementById('wd-copy-msg');
    var oSan = document.getElementById('wd-field');
    var oCanvas = document.getElementById('wd-canvas');
    var oGoiNhac = document.getElementById('wd-prompts');
    var oNhap = document.getElementById('wd-input');
    var oHud = document.getElementById('wd-hud');
    var oManKetThuc = document.getElementById('wd-over');
    var oDem = document.getElementById('wd-count');

    if (!window.ZenithShooter) {
        console.error('[BanChuDau] Thiếu word-shooter-engine.js — kiểm tra thứ tự thẻ <script>.');
        return;
    }

    var maHienTai = null;
    var toiId = null;          // userId của chính mình, máy chủ gửi kèm khi tạo/vào phòng
    var toiLaChuPhong = false;
    var dangTrongVan = false;  // ván đã bắt đầu — chặn phòng chờ đè lên sân đấu khi nối lại
    var dk = null;             // bộ máy trình bày
    var lichVan = [];
    var keTiepSinh = 0;
    // Bộ máy đánh số thuyền theo thứ tự tạo, máy chủ theo spawnIndex. Cần cả hai chiều: gửi phát
    // bắn thì cần spawnIndex, nhận kết quả từ máy chủ thì cần id của bộ máy.
    var idTheoChiSo = {};
    // Máy chủ gửi kèm mọi gói BanChuNguoiChoi. 3 chỉ là giá trị đỡ cho khung hình đầu tiên — và
    // CỐ Ý không để 0: để 0 thì HUD nháy "♥ 0" trước gói đầu, trông như người chơi đã thua.
    var soMang = 3;

    function baoLoi(tin) {
        oLoi.textContent = tin;
        oLoi.hidden = false;
    }

    function xoaLoi() { oLoi.hidden = true; }

    // ══ KẾT NỐI ═════════════════════════════════════════════════════════════════════════

    var ket = new signalR.HubConnectionBuilder()
        .withUrl('/hubs/wordshooter')
        // ♻️ Cùng cấu hình nối lại với duel.js. Không có nó thì một nhịp mạng chập là mất ván mà
        // không có thông báo nào.
        .withAutomaticReconnect([0, 2000, 5000])
        .build();

    ket.onreconnected(function () {
        // Vào lại đúng phòng cũ. Hub cho phép người ĐÃ ở trong phòng nối lại giữa ván (xem
        // WordShooterHub.Vao) — không gọi lại thì mọi phát bắn sau đó bị bỏ vì người này không
        // còn trong nhóm SignalR.
        if (maHienTai) ket.invoke('Vao', maHienTai).catch(function () { });
    });

    ket.start().catch(function (err) {
        baoLoi('Không kết nối được máy chủ. Thử tải lại trang.');
        console.warn('[BanChuDau] Lỗi kết nối:', err);
    });

    // ══ SỰ KIỆN TỪ MÁY CHỦ ══════════════════════════════════════════════════════════════

    ket.on('BanChuLoi', function (tin) { baoLoi(tin); });

    ket.on('BanChuTaoXong', function (d) {
        maHienTai = d.code;
        toiId = d.meId;
        toiLaChuPhong = true;
        vaoManPhongCho(d);
    });

    ket.on('BanChuVaoXong', function (d) {
        maHienTai = d.code;
        toiId = d.meId;
        vaoManPhongCho(d);
    });

    ket.on('BanChuNguoiChoi', function (d) {
        // 🔧 SUY quyền chủ phòng từ dữ liệu MÁY CHỦ mỗi lần, không giữ trong một biến đặt một lần.
        //
        // Bản đầu chỉ đặt toiLaChuPhong = true trong BanChuTaoXong. Nhưng WordShooterHub.RoiPhong
        // CHUYỂN HostId cho người còn lại khi chủ phòng thoát (và chú thích ở đó ghi rõ vì sao:
        // không chuyển thì phòng khoá cứng). Người được chuyển quyền vẫn thấy toiLaChuPhong = false
        // và màn hình vẫn ghi "Chờ chủ phòng bấm Bắt đầu" — tức phòng khoá cứng đúng như hub đã cố
        // tránh. Lỗi này từng bị che bởi một lỗi CSS khác làm nút Bắt đầu luôn hiện.
        if (toiId !== null && d.hostId) toiLaChuPhong = (d.hostId === toiId);

        // Số mạng đến từ ĐÂY chứ không chỉ từ BanChuBatDau: người nối lại giữa ván không nhận lại
        // BanChuBatDau, nên nếu chỉ đọc ở đó thì HUD của họ hiện số mạng theo giá trị đỡ.
        if (typeof d.lives === 'number') soMang = d.lives;

        veDanhSachNguoi(d);
        veHud(d);
    });

    ket.on('BanChuBatDau', function (d) {
        oPhong.hidden = true;
        oGame.hidden = false;
        document.getElementById('wd-game-pack').textContent = d.packName;
        if (typeof d.lives === 'number') soMang = d.lives;
        batDauVan(d.cards);
    });

    ket.on('BanChuKetQuaBan', function (d) {
        // Máy chủ đã chấm. Trình duyệt chỉ cho phản hồi thị giác — KHÔNG tự cộng điểm, vì điểm
        // luôn đến từ BanChuNguoiChoi ngay sau đó. Tự cộng ở đây là tạo hai nguồn sự thật cho
        // cùng một con số, và chúng sẽ lệch khi có gói tin mất.
        if (!dk) return;

        if (!d.correct) { dk.bienBaoSai(); return; }

        var id = idTheoChiSo[d.spawnIndex];
        // `points` có thì hiện bay lên từ chỗ nổ; không có thì thôi — bộ máy chịu được null.
        if (id) dk.banTheoId(id, typeof d.points === 'number' ? d.points : null);
    });

    ket.on('BanChuDoiThuRoi', function (tin) { baoLoi(tin); });

    ket.on('BanChuKetThuc', function (ds) {
        ketThucVan(ds);
    });

    // ══ SẢNH & PHÒNG CHỜ ════════════════════════════════════════════════════════════════

    function vaoManPhongCho(d) {
        xoaLoi();
        oMaPhong.textContent = d.code;
        oTenBo.textContent = d.packName;

        // 🔧 KHÔNG mở phòng chờ nếu ván đang chạy.
        //
        // onreconnected gọi lại invoke('Vao'), hub cho người ĐÃ ở trong phòng nối lại giữa ván và
        // gửi BanChuVaoXong — bản đầu chạy thẳng vào đây và kéo panel "Phòng XXXXX / Rời phòng /
        // Bắt đầu" chèn lên trên sân đấu đang chạy, trong khi thuyền vẫn rơi ngoài tầm mắt và bị
        // tính trượt. Một nhịp mạng chập là mất ván mà không hiểu vì sao.
        if (dangTrongVan) return;

        oSanh.hidden = true;
        oPhong.hidden = false;
    }

    function veDanhSachNguoi(d) {
        oDsNguoi.textContent = '';

        (d.players || []).forEach(function (p) {
            var li = document.createElement('li');
            li.className = 'td-list-row';

            var chinh = document.createElement('div');
            chinh.className = 'td-list-main';

            var ten = document.createElement('b');
            // textContent: tên người chơi do người khác đặt, không được tin là an toàn để chèn HTML.
            ten.textContent = p.name + (p.userId === d.hostId ? ' (chủ phòng)' : '');

            var phu = document.createElement('small');
            phu.textContent = d.started
                ? (p.score + ' điểm · ' + p.hits + ' trúng · ' + p.misses + ' trượt'
                    + (p.finished ? ' · đã xong' : ''))
                : 'đã vào phòng';

            chinh.appendChild(ten);
            chinh.appendChild(phu);
            li.appendChild(chinh);
            oDsNguoi.appendChild(li);
        });

        var soNguoi = (d.players || []).length;
        oNutBatDau.hidden = !(toiLaChuPhong && !d.started && soNguoi >= 2);
        oCho.textContent = d.started ? ''
            : (soNguoi < 2 ? 'Đang chờ người thứ hai…'
                : (toiLaChuPhong ? 'Đủ người — bấm Bắt đầu.' : 'Chờ chủ phòng bấm Bắt đầu.'));
    }

    function veHud(d) {
        if (!d.started) { oHud.textContent = ''; return; }
        oHud.textContent = '';
        (d.players || []).forEach(function (p) {
            var s = document.createElement('span');
            s.className = 'ws-hud-player' + (p.userId === toiId ? ' is-me' : '');
            s.textContent = p.name + ': ';
            var b = document.createElement('b');
            b.textContent = String(p.score);
            s.appendChild(b);

            // 🔧 HIỆN SỐ MẠNG. Máy chủ vẫn gửi `lives` trong BanChuBatDau nhưng bản đầu không ai đọc,
            // và giao diện đấu không có ô Mạng nào — người chơi không biết mình còn mấy mạng trong
            // khi 3 lần để rơi là hết lượt. Tính từ misses chứ không giữ bộ đếm riêng: máy chủ là
            // nguồn sự thật duy nhất cho con số đó.
            var conMang = Math.max(0, soMang - p.misses);
            var mang = document.createElement('span');
            mang.className = 'ws-hud-hearts';
            mang.textContent = ' ' + new Array(conMang + 1).join('♥') + new Array(soMang - conMang + 1).join('♡');
            mang.setAttribute('aria-label', conMang + ' mạng');
            s.appendChild(mang);

            oHud.appendChild(s);
        });
    }

    // ══ VÁN ĐẤU ═════════════════════════════════════════════════════════════════════════

    function batDauVan(lich) {
        // 🔧 Chốt chống gọi hai lần. Hub đã chặn bằng `if (phong.Started) return`, nhưng nếu gói tin
        // BanChuBatDau tới hai lần thì ở đây sẽ có HAI bộ máy cùng chạy, mỗi bộ một vòng vẽ riêng
        // ⇒ mỗi thẻ sinh hai lần, chỉ số trùng. Phòng xa một dòng, rẻ hơn hẳn việc gỡ lỗi kiểu đó.
        if (dangTrongVan) return;
        dangTrongVan = true;

        lichVan = lich || [];
        keTiepSinh = 0;
        idTheoChiSo = {};
        oGoiNhac.textContent = '';

        dk = window.ZenithShooter.create({
            san: oSan,
            canvas: oCanvas,
            oNhap: oNhap,
            oGoiNhac: oGoiNhac,
            onBan: guiPhatBan,
            onTruot: baoDeRoi,
            onKhung: moiKhung,
            onTamDung: null   // ván đấu KHÔNG cho tạm dừng — xem chú thích ở chặn Escape cuối tệp
        });

        // 🔧 (đợt 20, lượt soi thứ ba) HẸN GIỜ CHỐT VÁN.
        //
        // Không có nó thì ván treo trong một ca rất thường: đối thủ chuyển tab ⇒ vòng vẽ của họ bị
        // trình duyệt tạm dừng ⇒ họ không gửi gì nữa; mình chơi hết lịch rồi vòng vẽ của mình cũng
        // dừng ⇒ không ai gửi gì ⇒ máy chủ không có dịp xét mốc kết thúc ⇒ hai người ngồi chờ tới
        // khi phòng hết hạn 20 phút. Xem WordShooterHub.Chot để biết kịch bản đầy đủ.
        //
        // setTimeout chứ không requestAnimationFrame: ở tab ẩn, rAF bị TẠM DỪNG HẲN còn setTimeout
        // chỉ bị giảm nhịp (thường xuống 1 lần/giây). Nhờ vậy cả người đang chuyển tab cũng tự chốt.
        // Cộng 2 giây sau thẻ cuối để không gọi trước lúc mình còn đang bắn.
        var xongMs = 0;
        lichVan.forEach(function (c) {
            var het = c.appearAtMs + c.fallSeconds * 1000;
            if (het > xongMs) xongMs = het;
        });

        // Đếm ngược 3 nhịp giống ván solo. Cộng phần đếm ngược vào hẹn giờ chốt: bộ máy chỉ bắt đầu
        // tính giờ SAU khi đếm xong, nên chốt theo mốc cũ sẽ chốt sớm gần 3 giây.
        var DEM = 3;
        setTimeout(function () {
            if (maHienTai) ket.invoke('Chot', maHienTai).catch(function () { });
        }, xongMs + DEM * 800 + 2000);

        dk.batDau(DEM, function (con) {
            oDem.hidden = con <= 0;
            oDem.textContent = con > 0 ? String(con) : '';
        });
    }

    /**
     * Mỗi khung hình: sinh thuyền theo LỊCH của máy chủ.
     *
     * Không tự quyết thời điểm sinh — hai máy phải thấy thuyền xuất hiện cùng lúc, và thời điểm đó
     * do máy chủ ấn định trong appearAtMs.
     */
    function moiKhung(troiMs) {
        while (keTiepSinh < lichVan.length && troiMs >= lichVan[keTiepSinh].appearAtMs) {
            var c = lichVan[keTiepSinh];
            var thuyen = dk.themThuyen({
                spawnIndex: c.spawnIndex,
                prompt: c.prompt,
                // Thẻ thường hiện ĐÁP ÁN (y như ván solo) — máy chủ gửi kèm. Thuyền vàng KHÔNG có
                // đáp án trong gói tin, bộ máy sẽ hiện số ô trống theo answerLength.
                answer: c.golden ? null : (c.answer || ''),
                answerLength: c.answerLength,
                hint: c.hint,
                golden: c.golden === true,
                giayRoi: c.fallSeconds
            });
            idTheoChiSo[c.spawnIndex] = thuyen.id;
            keTiepSinh++;
        }

        // Ván của MÌNH xong khi hết lịch và không còn gì rơi. Máy chủ mới là nơi quyết định ván
        // CHUNG kết thúc (nó chờ cả hai người xong) — nên ở đây chỉ khoá ô nhập, KHÔNG gọi dk.dung():
        // nền biển phải còn đó trong lúc chờ đối thủ, nếu không màn hình trông như đã treo.
        if (keTiepSinh >= lichVan.length && dk.soThuyen() === 0) oNhap.disabled = true;
    }

    /** Trả về `false`: bộ máy hiểu là "chưa biết đúng sai" — xem phần đầu tệp. */
    function guiPhatBan(thuyen, tyLeConLai, goTho) {
        if (maHienTai) {
            // Máy chủ cần biết người chơi nhắm thuyền NÀO — nó không đoán hộ được, vì hai thẻ có
            // thể cùng đáp án hoặc cùng độ dài. Bộ máy đã chọn mục tiêu (khớp tiền tố, gần mặt nước
            // nhất; không khớp ai thì là thuyền vàng), ở đây chỉ chuyển spawnIndex của nó lên.
            ket.invoke('Ban', maHienTai, thuyen.the.spawnIndex, goTho).catch(function (err) {
                console.warn('[BanChuDau] Không gửi được phát bắn:', err);
            });
        }
        return false;
    }

    function baoDeRoi(thuyen) {
        // Máy chủ TIN báo cáo này vì nó chỉ làm hại người báo (mất mạng, đứt chuỗi) — xem chú
        // thích đầu WordShooterHub.
        if (maHienTai) ket.invoke('DeRoi', maHienTai, thuyen.the.spawnIndex).catch(function () { });
    }

    function ketThucVan(ds) {
        dangTrongVan = false;
        oDem.hidden = true;
        if (dk) { dk.dung(); dk = null; }

        var oKq = document.getElementById('wd-result');
        oKq.textContent = '';

        (ds || []).forEach(function (p, chiSo) {
            var li = document.createElement('li');
            li.className = 'td-list-row';
            var b = document.createElement('b');
            b.textContent = String(chiSo + 1).padStart(2, '0') + '  ' + p.name;   // 🔧 đợt 36: số hạng thay 🏆
            var s = document.createElement('small');
            s.textContent = p.score + ' điểm · ' + p.hits + ' trúng · ' + p.misses + ' trượt';
            var main = document.createElement('div');
            main.className = 'td-list-main';
            main.appendChild(b);
            main.appendChild(s);
            li.appendChild(main);
            oKq.appendChild(li);
        });

        oManKetThuc.hidden = false;
        maHienTai = null;   // phòng đã bị máy chủ đóng; giữ mã lại thì onreconnected sẽ đòi vào lại
    }

    // ══ GẮN SỰ KIỆN ═════════════════════════════════════════════════════════════════════

    var oNutTao = document.getElementById('wd-create');
    if (oNutTao) {
        oNutTao.addEventListener('click', function () {
            xoaLoi();
            var packId = document.getElementById('wd-pack').value;
            ket.invoke('Tao', packId).catch(function (err) {
                baoLoi('Không mở được phòng.');
                console.warn('[BanChuDau]', err);
            });
        });
    }

    document.getElementById('wd-join').addEventListener('click', function () {
        xoaLoi();
        var ma = (document.getElementById('wd-code').value || '').trim().toUpperCase();
        if (ma.length === 0) { baoLoi('Bạn nhập mã phòng giúp mình nhé.'); return; }
        ket.invoke('Vao', ma).catch(function (err) {
            baoLoi('Không vào được phòng.');
            console.warn('[BanChuDau]', err);
        });
    });

    oNutBatDau.addEventListener('click', function () {
        if (maHienTai) ket.invoke('BatDau', maHienTai).catch(function () { });
    });

    document.getElementById('wd-leave').addEventListener('click', function () {
        if (maHienTai) ket.invoke('Roi', maHienTai).catch(function () { });
        window.location.href = '/wordshooter';
    });

    document.getElementById('wd-copy').addEventListener('click', function () {
        var ma = oMaPhong.textContent || '';
        if (!ma) return;
        // 🔧 Báo vào #wd-copy-msg, KHÔNG vào #wd-wait: veDanhSachNguoi ghi đè #wd-wait mỗi lần có
        // sự kiện BanChuNguoiChoi, nên người thứ hai vào phòng ngay sau cú bấm Chép sẽ xoá mất
        // dòng "Đã chép mã…" — người dùng không biết cú bấm có ăn hay không.
        // navigator.clipboard chỉ có trên ngữ cảnh bảo mật (https hoặc localhost). Không có thì
        // nói thẳng thay vì im lặng — mã vẫn hiện trên màn hình để người dùng tự đọc.
        if (navigator.clipboard && navigator.clipboard.writeText) {
            navigator.clipboard.writeText(ma).then(function () {
                oChepTin.textContent = 'Đã chép mã ' + ma + '.';
            }).catch(function () {
                oChepTin.textContent = 'Không chép được — bạn đọc mã ' + ma + ' cho bạn mình nhé.';
            });
        } else {
            oChepTin.textContent = 'Trình duyệt không cho chép tự động — mã phòng là ' + ma + '.';
        }
    });

    // ⚠️ CHẶN Escape Ở VÁN ĐẤU. Bộ máy nghe Escape để tạm dừng, và điều đó ĐÚNG cho ván solo nhưng
    // SAI ở đây: lịch rơi do máy chủ ấn định theo đồng hồ của nó, nên dừng một bên chỉ làm thuyền
    // của bên đó rơi hết trong lúc "đang dừng" — vừa mất mạng oan vừa là một cách gian lận nếu nó
    // thật sự dừng được.
    //
    // ⚠️ stopImmediatePropagation, KHÔNG phải stopPropagation. Bộ nghe của bộ máy nằm trên CHÍNH ô
    // nhập này, tức cùng một phần tử — và stopPropagation chỉ chặn việc nổi lên phần tử CHA, không
    // chặn các bộ nghe khác trên cùng phần tử. Dùng sai hàm thì dòng này trông như có tác dụng mà
    // Escape vẫn dừng được ván đấu.
    //
    // Bộ nghe này phải được gắn TRƯỚC bộ nghe của bộ máy để chạy trước: ở phần tử đích, trình duyệt
    // gọi các bộ nghe theo thứ tự GẮN, không theo cờ capture. Điều đó đúng ở đây vì bộ máy chỉ được
    // tạo khi máy chủ gửi BanChuBatDau, còn dòng này chạy ngay lúc nạp trang.
    oNhap.addEventListener('keydown', function (e) {
        if (e.key === 'Escape') e.stopImmediatePropagation();
    });
})();
