/* ═══════════════════════════════════════════════════════════════════════════════════════
   🆕 (2026-10-22, đợt 27) MÁY PHÁT "TỔNG QUAN ÂM THANH" (Views/Document/AudioOverview.cshtml).

   Đọc kịch bản hai người dẫn bằng Web Speech API (speechSynthesis) — giọng tiếng Việt có sẵn của hệ điều
   hành/trình duyệt, không tải tệp âm thanh nào. Lời lấy thẳng từ DOM ([data-ao-line]); tệp này chỉ điều
   khiển phát, tô câu đang đọc và nhớ tuỳ chọn.

   BA CÁI BẪY CỦA speechSynthesis, đều đã xử lý:
     ① Chrome ngắt một câu đọc dài quá ~15 giây mà không báo lỗi ⇒ mỗi lượt lời được chia thành các mẩu
        ≤ 180 ký tự theo ranh giới câu/dấu phẩy rồi đọc nối tiếp.
     ② cancel() vẫn bắn onend/onerror của câu ĐANG đọc ⇒ mỗi lần phát mới tăng "phiên"; trình xử lý của phiên
        cũ thấy lệch phiên thì im lặng, không nhảy sang lượt sau.
     ③ Rời trang mà không cancel() thì nhiều trình duyệt VẪN ĐỌC TIẾP ở trang khác ⇒ huỷ ở pagehide.
   pause()/resume() bị bỏ hẳn: trên Chrome/Android chúng hay treo hàng đợi. "Dừng" = huỷ, "phát" = đọc lại
   từ đầu lượt lời hiện tại — mất vài giây nghe lại, đổi lấy việc không bao giờ kẹt.

   Không có speechSynthesis (một số trình duyệt nhúng) ⇒ báo rõ, kịch bản vẫn đọc được bằng mắt.
   CSP: không thuộc tính sự kiện nội tuyến, không innerHTML với dữ liệu — chỉ textContent và lớp CSS.
   ═══════════════════════════════════════════════════════════════════════════════════════ */

(function () {
    'use strict';

    const KHOA_TOC_DO = 'zenith_ao_rate';
    const KHOA_GIONG = { A: 'zenith_ao_voice_a', B: 'zenith_ao_voice_b' };
    const MANH_TOI_DA = 180;              // ký tự mỗi lần gọi speak() — xem bẫy ①
    const TU_MOI_PHUT = 155;              // khớp AudioOverview.WordsPerMinute ở máy chủ
    const NGHI_GIUA_LUOT = 260;           // ms — khoảng lặng nhỏ khi đổi người nói, nghe tự nhiên hơn

    // Gợi ý tên giọng theo người dẫn: Minh ưu tiên giọng nam, Lan giọng nữ. Chỉ là thứ tự ưu tiên —
    // người dùng đổi được trong "Giọng đọc", và lựa chọn đó được nhớ.
    // ⚠️ Không dùng "nam" trơn: tên giọng nào cũng có chữ "Vietnam" ("… - Vietnamese (Vietnam)") ⇒ khớp hết.
    const GOI_Y = {
        A: /nam\s*minh|\ban\b|\bmale\b/i,
        B: /hoai\s*my|hoài\s*my|\blinh\b|\bfemale\b|google/i
    };

    function docTuyChon(k) { try { return localStorage.getItem(k); } catch (e) { return null; } }
    function ghiTuyChon(k, v) { try { localStorage.setItem(k, v); } catch (e) { /* chế độ riêng tư */ } }
    function giamChuyenDong() { return window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches; }

    /** Chia một lượt lời thành các mẩu ≤ MANH_TOI_DA ký tự: theo câu trước, quá dài thì theo dấu phẩy, cuối cùng theo từ. */
    function chiaManh(text) {
        const cau = String(text || '').match(/[^.!?…;:]+[.!?…;:]*\s*/g) || [];
        const ra = [];
        let dang = '';
        const day = (s) => { s = s.trim(); if (s) ra.push(s); };
        const themNho = (s) => {
            if ((dang + s).length <= MANH_TOI_DA) { dang += s; return; }
            day(dang); dang = '';
            if (s.length <= MANH_TOI_DA) { dang = s; return; }
            // Một câu tự nó quá dài: tách theo dấu phẩy, rồi theo từ.
            let tam = '';
            // Không dùng lookbehind (?<=,): Safari dưới 16.4 báo lỗi cú pháp ngay khi nạp tệp ⇒ cả máy phát chết.
            s.replace(/,\s*/g, ',\u0000').split('\u0000').forEach(function (p) {
                if ((tam + ' ' + p).length > MANH_TOI_DA) {
                    if (tam) day(tam);
                    if (p.length > MANH_TOI_DA) {
                        let tu = '';
                        p.split(/\s+/).forEach(function (w) {
                            if ((tu + ' ' + w).length > MANH_TOI_DA) { day(tu); tu = w; } else { tu = tu ? tu + ' ' + w : w; }
                        });
                        tam = tu;
                    } else tam = p;
                } else tam = tam ? tam + ' ' + p : p;
            });
            dang = tam + ' ';
        };
        cau.forEach(themNho);
        day(dang);
        return ra.length ? ra : [String(text || '').trim()].filter(Boolean);
    }

    function khoiDong() {
        const goc = document.querySelector('[data-ao-root]');
        if (!goc) return;
        const cacLuot = Array.from(goc.querySelectorAll('[data-ao-line]'));
        if (cacLuot.length === 0) return;

        const tts = ('speechSynthesis' in window && 'SpeechSynthesisUtterance' in window) ? window.speechSynthesis : null;
        const $ = (sel) => goc.querySelector(sel);
        const nutPhat = $('[data-ao-play]');
        const nutTruoc = $('[data-ao-prev]');
        const nutSau = $('[data-ao-next]');
        const thanh = $('[data-ao-seek]');
        const chonTocDo = $('[data-ao-rate]');
        const chonGiong = { A: $('[data-ao-voice="A"]'), B: $('[data-ao-voice="B"]') };
        const oTen = $('[data-ao-now-name]');
        const oCau = $('[data-ao-now-text]');
        const oViTri = $('[data-ao-pos]');
        const oConLai = $('[data-ao-left]');
        const oBaoLoi = $('[data-ao-notice]');
        const khungKichBan = $('[data-ao-transcript]');
        const cacMat = { A: $('[data-ao-host="A"]'), B: $('[data-ao-host="B"]') };

        const loi = cacLuot.map(function (li) {
            const t = li.querySelector('[data-ao-text]');
            const chu = t ? t.textContent.trim() : '';
            return {
                ai: li.dataset.speaker === 'B' ? 'B' : 'A',
                ten: (li.querySelector('.ao-line-who') || {}).textContent || '',
                chu: chu,
                soTu: chu ? chu.split(/\s+/).length : 0
            };
        });

        let hienTai = 0;
        let dangPhat = false;
        let phien = 0;                     // xem bẫy ②
        let giongViet = [];
        let tocDo = parseFloat(docTuyChon(KHOA_TOC_DO)) || 1;
        if (chonTocDo) {
            const coSan = Array.from(chonTocDo.options).some(o => parseFloat(o.value) === tocDo);
            if (!coSan) tocDo = 1;
            chonTocDo.value = String(tocDo);
        }

        function baoLoi(chu) {
            if (!oBaoLoi) return;
            oBaoLoi.textContent = chu || '';
            oBaoLoi.hidden = !chu;
        }

        // ── Giọng đọc ─────────────────────────────────────────────────────────────────────
        function napGiong() {
            if (!tts) return;
            giongViet = tts.getVoices().filter(v => /^vi([-_]|$)/i.test(v.lang || ''));
            ['A', 'B'].forEach(function (ai) {
                const sel = chonGiong[ai];
                if (!sel) return;
                sel.textContent = '';
                if (giongViet.length === 0) {
                    const o = document.createElement('option');
                    o.value = ''; o.textContent = 'Giọng mặc định của trình duyệt';
                    sel.appendChild(o);
                    return;
                }
                giongViet.forEach(function (v) {
                    const o = document.createElement('option');
                    o.value = v.voiceURI;
                    o.textContent = v.name + (v.localService ? '' : ' · trực tuyến');
                    sel.appendChild(o);
                });
                const daNho = docTuyChon(KHOA_GIONG[ai]);
                const theoNho = giongViet.find(v => v.voiceURI === daNho);
                const theoGoiY = giongViet.find(v => GOI_Y[ai].test(v.name));
                // Hai người dẫn khác giọng nếu máy có từ hai giọng trở lên: B lấy giọng KHÁC A khi gợi ý trùng.
                let chon = theoNho || theoGoiY || giongViet[ai === 'A' ? 0 : Math.min(1, giongViet.length - 1)];
                if (ai === 'B' && !theoNho && giongViet.length > 1 && chonGiong.A && chon.voiceURI === chonGiong.A.value)
                    chon = giongViet.find(v => v.voiceURI !== chonGiong.A.value) || chon;
                sel.value = chon.voiceURI;
            });
            if (giongViet.length === 0)
                baoLoi('Máy này chưa có giọng đọc tiếng Việt nên trình duyệt sẽ đọc bằng giọng mặc định (có thể sai dấu). ' +
                       'Mở bằng Microsoft Edge để có giọng HoaiMy/NamMinh, hoặc thêm giọng tiếng Việt trong Cài đặt → Thời gian & ngôn ngữ → Giọng nói.');
            else baoLoi('');
        }

        function giongCua(ai) {
            const sel = chonGiong[ai];
            const uri = sel ? sel.value : '';
            return giongViet.find(v => v.voiceURI === uri) || null;
        }

        /** Chỉ có MỘT giọng tiếng Việt ⇒ phân biệt hai người dẫn bằng cao độ. */
        function caoDo(ai) {
            const a = giongCua('A'), b = giongCua('B');
            const cungGiong = !a || !b || a.voiceURI === b.voiceURI;
            if (!cungGiong) return 1;
            return ai === 'A' ? 0.92 : 1.12;
        }

        // ── Giao diện ─────────────────────────────────────────────────────────────────────
        function capNhat(cuon) {
            const l = loi[hienTai];
            cacLuot.forEach(function (li, i) {
                li.classList.toggle('is-current', i === hienTai);
                li.classList.toggle('is-done', i < hienTai);
                if (i === hienTai) li.setAttribute('aria-current', 'true'); else li.removeAttribute('aria-current');
            });
            ['A', 'B'].forEach(function (ai) {
                if (!cacMat[ai]) return;
                cacMat[ai].classList.toggle('is-active', l.ai === ai);
                cacMat[ai].classList.toggle('is-speaking', dangPhat && l.ai === ai);
            });
            goc.classList.toggle('is-playing', dangPhat);
            if (oTen) oTen.textContent = l.ten;
            if (oCau) oCau.textContent = l.chu;
            if (thanh) thanh.value = String(hienTai);
            if (oViTri) oViTri.textContent = (hienTai + 1) + ' / ' + loi.length;
            if (oConLai) {
                let tu = 0;
                for (let i = hienTai; i < loi.length; i++) tu += loi[i].soTu;
                const phut = Math.max(1, Math.ceil(tu / (TU_MOI_PHUT * tocDo)));
                oConLai.textContent = 'còn khoảng ' + phut + ' phút';
            }
            if (nutPhat) {
                nutPhat.setAttribute('aria-pressed', dangPhat ? 'true' : 'false');
                nutPhat.setAttribute('aria-label', dangPhat ? 'Dừng' : 'Phát');
            }
            if (nutTruoc) nutTruoc.disabled = hienTai === 0;
            if (nutSau) nutSau.disabled = hienTai === loi.length - 1;
            if (cuon && khungKichBan) giuTrongTamNhin(cacLuot[hienTai]);
        }

        /** Cuộn KHUNG kịch bản (không cuộn cả trang) để câu đang đọc nằm trong tầm nhìn. */
        function giuTrongTamNhin(li) {
            const khung = khungKichBan;
            if (khung.scrollHeight <= khung.clientHeight + 4) return;   // khung không cuộn (màn hẹp) ⇒ để yên
            // Đo bằng getBoundingClientRect chứ không bằng offsetTop: offsetTop tính theo offsetParent, mà
            // offsetParent đổi tuỳ khung có position hay không — đo hai hình chữ nhật thì luôn đúng.
            const tren = li.getBoundingClientRect().top - khung.getBoundingClientRect().top + khung.scrollTop;
            const duoi = tren + li.offsetHeight;
            if (tren >= khung.scrollTop && duoi <= khung.scrollTop + khung.clientHeight) return;
            khung.scrollTo({ top: Math.max(0, tren - khung.clientHeight / 3), behavior: giamChuyenDong() ? 'auto' : 'smooth' });
        }

        // ── Phát ──────────────────────────────────────────────────────────────────────────
        function phatLuot(i) {
            if (!tts) return;
            hienTai = Math.max(0, Math.min(loi.length - 1, i));
            const phienNay = ++phien;
            tts.cancel();
            dangPhat = true;
            capNhat(true);

            const l = loi[hienTai];
            const manh = chiaManh(l.chu);
            let k = 0;

            const docTiep = function () {
                if (phienNay !== phien || !dangPhat) return;
                if (k >= manh.length) {
                    if (hienTai < loi.length - 1) {
                        setTimeout(function () { if (phienNay === phien && dangPhat) phatLuot(hienTai + 1); }, NGHI_GIUA_LUOT);
                    } else {
                        dangPhat = false;
                        capNhat(false);
                    }
                    return;
                }
                const u = new SpeechSynthesisUtterance(manh[k++]);
                u.lang = 'vi-VN';
                const v = giongCua(l.ai);
                if (v) u.voice = v;
                u.rate = tocDo;
                u.pitch = caoDo(l.ai);
                u.onend = docTiep;
                u.onerror = function (e) {
                    if (phienNay !== phien) return;
                    if (e && (e.error === 'interrupted' || e.error === 'canceled')) return;
                    // Lỗi khác (giọng trực tuyến mất mạng…): bỏ qua mẩu này, đọc tiếp — dừng hẳn thì người nghe tưởng hết.
                    docTiep();
                };
                tts.speak(u);
            };
            docTiep();
        }

        function dung() {
            phien++;
            dangPhat = false;
            if (tts) tts.cancel();
            capNhat(false);
        }

        function batTat() { if (dangPhat) dung(); else phatLuot(hienTai); }

        function diToi(i) {
            const moi = Math.max(0, Math.min(loi.length - 1, i));
            if (dangPhat) phatLuot(moi);
            else { hienTai = moi; capNhat(true); }
        }

        // ── Gắn sự kiện ───────────────────────────────────────────────────────────────────
        if (!tts) {
            baoLoi('Trình duyệt này không hỗ trợ đọc thành tiếng. Bạn vẫn đọc được kịch bản bên dưới, hoặc tải bản chữ về máy.');
            if (nutPhat) nutPhat.disabled = true;
        } else {
            napGiong();
            // Chrome nạp danh sách giọng BẤT ĐỒNG BỘ: lần gọi đầu thường trả rỗng.
            if (typeof tts.addEventListener === 'function') tts.addEventListener('voiceschanged', napGiong);
            else tts.onvoiceschanged = napGiong;
        }

        if (nutPhat) nutPhat.addEventListener('click', batTat);
        if (nutTruoc) nutTruoc.addEventListener('click', () => diToi(hienTai - 1));
        if (nutSau) nutSau.addEventListener('click', () => diToi(hienTai + 1));
        if (thanh) thanh.addEventListener('change', () => diToi(parseInt(thanh.value, 10) || 0));
        if (thanh) thanh.addEventListener('input', function () {
            // Kéo thanh: chỉ đổi phần hiển thị cho tới khi thả tay (change), không đọc dồn từng nấc.
            const i = parseInt(thanh.value, 10) || 0;
            if (oViTri) oViTri.textContent = (i + 1) + ' / ' + loi.length;
        });
        if (chonTocDo) chonTocDo.addEventListener('change', function () {
            tocDo = parseFloat(chonTocDo.value) || 1;
            ghiTuyChon(KHOA_TOC_DO, String(tocDo));
            if (dangPhat) phatLuot(hienTai); else capNhat(false);
        });
        ['A', 'B'].forEach(function (ai) {
            const sel = chonGiong[ai];
            if (!sel) return;
            sel.addEventListener('change', function () {
                ghiTuyChon(KHOA_GIONG[ai], sel.value);
                if (dangPhat && loi[hienTai].ai === ai) phatLuot(hienTai);
            });
        });

        // Bấm vào một câu trong kịch bản (trừ liên kết "Đoạn" và nút "Hỏi AI") ⇒ nghe từ câu đó.
        if (khungKichBan) khungKichBan.addEventListener('click', function (e) {
            if (e.target.closest('a, [data-act]')) return;
            const li = e.target.closest('[data-ao-line]');
            if (!li || !tts) return;
            phatLuot(parseInt(li.dataset.aoLine, 10) || 0);
        });

        // Phím tắt kiểu trình phát video: K / phím cách = phát–dừng, J / L = lượt trước–sau.
        document.addEventListener('keydown', function (e) {
            if (e.ctrlKey || e.metaKey || e.altKey) return;
            const t = e.target;
            if (t && (t.isContentEditable || /^(INPUT|TEXTAREA|SELECT)$/.test(t.tagName))) return;
            const k = e.key.toLowerCase();
            if (k === 'k' || (k === ' ' && (t === document.body || goc.contains(t)) && !(t && t.tagName === 'BUTTON'))) {
                e.preventDefault(); batTat();
            } else if (k === 'j') { e.preventDefault(); diToi(hienTai - 1); }
            else if (k === 'l') { e.preventDefault(); diToi(hienTai + 1); }
        });

        // Bẫy ③: rời trang (kể cả vào bộ đệm back/forward) thì phải im.
        window.addEventListener('pagehide', function () { if (tts) { phien++; dangPhat = false; tts.cancel(); } });

        capNhat(false);
    }

    if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', khoiDong);
    else khoiDong();
})();
