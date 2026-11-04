// 🆕 (2026-09-13, đợt 12) THI ĐẤU 1-1 — phần trình duyệt. Máy chủ là DuelHub.
//
// Nguyên tắc: trình duyệt KHÔNG giữ đáp án đúng và KHÔNG tự chấm. Nó chỉ vẽ câu hỏi, đếm ngược
// cho người chơi thấy, và gửi lựa chọn lên. Mọi con số điểm hiện trên màn hình đều do máy chủ
// gửi xuống — nếu tự tính ở đây thì hai người chơi có thể thấy hai bảng điểm khác nhau, và
// người thua sẽ luôn tin là mình bị tính sai.
(function () {
    'use strict';
    if (typeof signalR === 'undefined') return;
    const $ = id => document.getElementById(id);
    const lobby = $('duel-lobby'), room = $('duel-room'), play = $('duel-play'), result = $('duel-result'), err = $('duel-err');
    if (!lobby || !room || !play) return;

    let conn = null, maPhong = null, laChuPhong = false, cauHienTai = -1, dongHo = null, toiId = document.body.dataset.userId;

    function hienLoi(msg) {
        err.hidden = false;
        err.textContent = msg;   // 🔧 đợt 36: bỏ ⚠️ — khung lỗi đã có vạch đỏ bên trái
        // Lỗi tự ẩn sau 6 giây: phần lớn là lỗi thao tác ("phòng đủ người"), để mãi trên màn
        // hình sẽ che mất trạng thái thật của trận đang diễn ra.
        setTimeout(() => { err.hidden = true; }, 6000);
    }

    function man(ten) {
        lobby.hidden = ten !== 'lobby';
        room.hidden = ten !== 'room';
        play.hidden = ten !== 'play';
        result.hidden = ten !== 'result';
    }

    async function noi() {
        if (conn) return conn;
        conn = new signalR.HubConnectionBuilder()
            .withUrl('/hubs/duel')
            .withAutomaticReconnect([0, 2000, 5000])
            .configureLogging(signalR.LogLevel.Warning)
            .build();

        conn.on('DuelLoi', hienLoi);

        // Kết nối lại được cấp connectionId MỚI, tức là đã rơi khỏi nhóm SignalR của phòng và sẽ
        // không nhận câu hỏi nào nữa — im lặng, không báo lỗi. Phải tự xin vào lại phòng cũ.
        conn.onreconnected(() => { if (maPhong) conn.invoke('Vao', maPhong).catch(() => hienLoi('Không vào lại được phòng.')); });

        conn.on('DuelDoiThuRoi', msg => {
            dungDongHo();
            hienLoi(msg || 'Đối thủ đã rời trận.');
            // Về sảnh thay vì đứng nhìn một câu hỏi không bao giờ sang câu tiếp.
            if (!result.hidden) return;
            maPhong = null;
            man('lobby');
        });

        conn.on('DuelTaoXong', d => {
            maPhong = d.code; laChuPhong = true;
            $('duel-room-code').textContent = d.code;
            $('duel-room-quiz').textContent = d.quizTitle + ' · ' + d.total + ' câu';
            man('room');
        });

        conn.on('DuelVaoXong', d => {
            maPhong = d.code; laChuPhong = !!d.isHost;
            $('duel-room-code').textContent = d.code;
            $('duel-room-quiz').textContent = d.quizTitle + ' · ' + d.total + ' câu';
            man('room');
        });

        conn.on('DuelNguoiChoi', d => {
            const ds = $('duel-players');
            ds.textContent = '';
            (d.players || []).forEach(p => {
                const li = document.createElement('li');
                li.className = 'td-list-row';
                const main = document.createElement('span');
                main.className = 'td-list-main';
                const b = document.createElement('b');
                b.textContent = p.name + (String(p.userId) === String(toiId) ? ' (bạn)' : '');
                const s = document.createElement('small');
                s.textContent = p.answered + ' câu đã trả lời';
                main.append(b, s);
                const diem = document.createElement('b');
                diem.className = 'duel-score';
                diem.textContent = p.score;
                li.append(main, diem);
                ds.append(li);
            });
            // Nút Bắt đầu chỉ hiện cho chủ phòng và chỉ khi đủ hai người — máy chủ vẫn kiểm lại.
            $('duel-start').hidden = !(laChuPhong && !d.started && (d.players || []).length >= 2);
        });

        conn.on('DuelCauHoi', d => {
            man('play');
            cauHienTai = d.index;
            $('duel-progress').textContent = 'Câu ' + (d.index + 1) + '/' + d.total;
            $('duel-question').textContent = d.content;
            $('duel-wait').hidden = true;

            const oOptions = $('duel-options'), oFill = $('duel-fill');
            oOptions.textContent = '';
            if (d.isFill) {
                oFill.hidden = false; oFill.value = ''; oFill.focus();
            } else {
                oFill.hidden = true;
                (d.options || []).forEach(opt => {
                    const b = document.createElement('button');
                    b.type = 'button';
                    b.className = 'duel-opt';
                    b.textContent = opt;
                    b.addEventListener('click', () => guiTraLoi(opt));
                    oOptions.append(b);
                });
            }
            demNguoc(d.seconds);
        });

        conn.on('DuelKetThuc', ds => {
            dungDongHo();
            man('result');
            const toi = (ds || []).find(p => String(p.userId) === String(toiId));
            const doiThu = (ds || []).find(p => String(p.userId) !== String(toiId));
            let nhan = 'Kết thúc';
            if (toi && doiThu) nhan = toi.score > doiThu.score ? 'Bạn thắng!' : toi.score < doiThu.score ? 'Bạn thua — ván sau gỡ nhé' : 'Hoà';
            $('duel-result-title').textContent = nhan;
            const list = $('duel-result-list');
            list.textContent = '';
            (ds || []).forEach((p, i) => {
                const li = document.createElement('li');
                li.className = 'td-list-row';
                const main = document.createElement('span');
                main.className = 'td-list-main';
                const b = document.createElement('b');
                b.textContent = String(i + 1).padStart(2, '0') + '  ' + p.name;   // 🔧 đợt 36: số hạng in to thay huy chương emoji
                main.append(b);
                const s = document.createElement('b');
                s.className = 'duel-score';
                s.textContent = p.score + ' điểm';
                li.append(main, s);
                list.append(li);
            });
            maPhong = null;
        });

        await conn.start();
        return conn;
    }

    function dungDongHo() { if (dongHo) { clearInterval(dongHo); dongHo = null; } }

    function demNguoc(giay) {
        dungDongHo();
        let conLai = giay;
        const o = $('duel-timer');
        o.textContent = conLai;
        o.classList.remove('is-hot');
        dongHo = setInterval(() => {
            conLai -= 1;
            o.textContent = Math.max(0, conLai);
            if (conLai <= 5) o.classList.add('is-hot');
            if (conLai <= 0) {
                dungDongHo();
                // Hết giờ vẫn phải GỬI (đáp án rỗng): máy chủ chờ cả hai người trả lời mới sang
                // câu kế. Không gửi thì trận đứng im vĩnh viễn khi một người bỏ đi giữa chừng.
                guiTraLoi('');
            }
        }, 1000);
    }

    async function guiTraLoi(dapAn) {
        // Dừng đồng hồ TRƯỚC khi kiểm điều kiện: nếu thoát sớm mà đồng hồ còn chạy thì nó tiếp
        // tục đếm và cứ mỗi giây lại gọi guiTraLoi một lần — vòng lặp vô tận trong nền.
        dungDongHo();
        if (!maPhong || cauHienTai < 0) return;
        $('duel-options').querySelectorAll('button').forEach(b => { b.disabled = true; });
        $('duel-fill').hidden = true;
        $('duel-wait').hidden = false;
        try { await conn.invoke('TraLoi', maPhong, cauHienTai, dapAn); } catch (_) { hienLoi('Mất kết nối tới phòng.'); }
    }

    $('duel-create')?.addEventListener('click', async () => {
        const q = $('duel-quiz');
        if (!q || !q.value) return;
        try { await (await noi()).invoke('Tao', q.value); } catch (_) { hienLoi('Không mở được phòng.'); }
    });

    $('duel-join')?.addEventListener('click', async () => {
        const ma = ($('duel-code').value || '').trim().toUpperCase();
        if (!ma) { hienLoi('Hãy nhập mã phòng.'); return; }
        try { await (await noi()).invoke('Vao', ma); } catch (_) { hienLoi('Không vào được phòng.'); }
    });

    $('duel-start')?.addEventListener('click', async () => {
        try { await conn.invoke('BatDau', maPhong); } catch (_) { hienLoi('Không bắt đầu được.'); }
    });

    $('duel-leave')?.addEventListener('click', async () => {
        if (conn && maPhong) { try { await conn.invoke('Roi', maPhong); } catch (_) { /* rời phòng lỗi thì thôi, vẫn về sảnh */ } }
        dungDongHo();
        maPhong = null; cauHienTai = -1; man('lobby');
    });

    $('duel-copy')?.addEventListener('click', async () => {
        const ma = $('duel-room-code').textContent;
        try { await navigator.clipboard.writeText(ma); if (typeof showToast === 'function') showToast('Đã chép mã ' + ma, 'success'); }
        catch (_) { hienLoi('Trình duyệt không cho chép tự động — hãy chép tay mã ' + ma + '.'); }
    });

    $('duel-again')?.addEventListener('click', () => { dungDongHo(); cauHienTai = -1; man('lobby'); });

    $('duel-fill')?.addEventListener('keydown', e => {
        if (e.key === 'Enter' && !e.isComposing) { e.preventDefault(); guiTraLoi(e.target.value || ''); }
    });

    // Mã phòng gõ tới đâu chuyển hoa tới đó: mã luôn là chữ hoa, để người dùng thấy đúng thứ
    // họ sẽ gửi đi thay vì bị chuyển đổi âm thầm ở máy chủ.
    $('duel-code')?.addEventListener('input', e => { e.target.value = e.target.value.toUpperCase(); });
})();
