/* ═══════════════════════════════════════════════════════════════════════════════════════
   🆕 (2026-10-21, đợt 26) GIA SƯ AI THEO PHIÊN — phía trình duyệt (Views/Tutor/Index.cshtml).

   Một phiên là vòng lặp:  chọn chủ đề → GIẢNG → KIỂM TRA → máy chủ QUYẾT ĐỊNH → (củng cố) → …
     • Giảng      POST /tutor/teach      — bài giảng Markdown + danh sách nguồn theo thứ tự [1]…[n]
     • Kiểm tra   POST /tutor/check      — quiz 5 câu (không kèm đáp án)
     • Nộp        POST /tutor/submit     — máy chủ chấm + TutorPolicy.Decide trả về bước tiếp
     • Củng cố    POST /tutor/reinforce  — câu sai → thẻ ghi nhớ
   Tệp này KHÔNG tự quyết bước tiếp: nó làm theo "verdict" máy chủ trả về. Trạng thái phiên (chủ đề
   đang học, lần giảng thứ mấy, các chủ đề đã học) giữ ở biến + sessionStorage để tải lại trang vẫn
   còn danh sách đã học.

   AN TOÀN: chữ do AI sinh và câu hỏi đều là nội dung không tin cậy. Bài giảng đi qua renderMarkdown
   (thoát ký tự trước rồi mới dựng thẻ — xem zenith.js); mọi chỗ khác dùng textContent.
   Cần zenith.js nạp trước (zenithFetch, renderMarkdown, showToast, luuPhien/docPhien/xoaPhien,
   layBangChung, dungDoanVanCoToSang).
   ═══════════════════════════════════════════════════════════════════════════════════════ */

(function () {
    'use strict';

    const KHOA_PHIEN = 'zenith-tutor-session';
    const goc = document.getElementById('tutor-root');
    if (!goc) return;

    const manDau = document.getElementById('tt-start');
    const vungLam = document.getElementById('tt-work');
    const dsDaHoc = document.getElementById('tt-covered');
    const nutLamMoi = document.getElementById('tt-reset');
    const chonTaiLieu = document.getElementById('tt-doc');

    /** Trạng thái phiên. covered: [{ topic, score, cards, decision }] */
    const phien = docPhienCu() || { covered: [] };
    let hienTai = null;   // { topic, documentId, attempt, mistakes, lesson, sources, quizId, startedAt }

    // ── tiện ích DOM ─────────────────────────────────────────────────────────────────────────

    function el(tag, lop, chu) {
        const e = document.createElement(tag);
        if (lop) e.className = lop;
        if (chu != null) e.textContent = chu;
        return e;
    }

    function nut(chu, lop, onClick) {
        const b = el('button', lop || 'btn btn-secondary', chu);
        b.type = 'button';
        if (onClick) b.addEventListener('click', onClick);
        return b;
    }

    function laGuid(s) { return /^[0-9a-fA-F-]{36}$/.test(String(s || '')); }

    function cuonLenDau() {
        const giam = window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches;
        goc.scrollIntoView({ behavior: giam ? 'auto' : 'smooth', block: 'start' });
    }

    /** Đánh dấu bước đang ở trên cột tiến trình. */
    function datBuoc(buoc) {
        const thuTu = ['diagnose', 'teach', 'check', 'decide'];
        const vt = thuTu.indexOf(buoc);
        document.querySelectorAll('#tt-steps li').forEach(li => {
            const i = thuTu.indexOf(li.dataset.step);
            li.classList.toggle('is-active', i === vt);
            li.classList.toggle('is-done', i < vt);
        });
    }

    /** Khung "đang làm" — có chữ cụ thể để người học biết đang chờ việc gì, không chỉ một vòng xoay. */
    function dangCho(chu) {
        vungLam.textContent = '';
        const k = el('section', 'td-panel tt-wait');
        k.setAttribute('role', 'status');
        k.appendChild(el('span', 'tt-spinner'));
        k.appendChild(el('p', 'td-lead', chu));
        vungLam.appendChild(k);
    }

    function baoLoi(chu, thuLai) {
        vungLam.textContent = '';
        const k = el('section', 'td-panel tt-error');
        k.setAttribute('role', 'alert');
        k.appendChild(el('p', 'td-lead', chu || 'Có lỗi xảy ra.'));
        const hang = el('div', 'td-row-act');
        if (thuLai) hang.appendChild(nut('Thử lại', 'btn btn-primary', thuLai));
        hang.appendChild(nut('Chọn chủ đề khác', 'btn btn-ghost', veManDau));
        k.appendChild(hang);
        vungLam.appendChild(k);
    }

    async function guiJson(url, duLieu) {
        const res = await zenithFetch(url, {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify(duLieu)
        });
        // 429 = bị chặn trước khi gọi AI: hết token (ví đợt 55), vượt hạn mức theo ngày hoặc theo phút.
        // 🔧 (2026-12-22, đợt 56) Đọc lời giải thích của máy chủ thay vì một câu cố định. Câu cũ "nghỉ một chút rồi thử
        // lại" sai khi hết token TUẦN (phải chờ tới thứ Hai hoặc nạp) — người học thử lại mãi không được. Máy chủ đã viết
        // đúng nguyên nhân + giờ hồi; docThongBaoHanMuc (zenith.js, nạp trước tệp này) đọc được cả JSON lẫn văn bản trần.
        if (res.status === 429) throw new Error(await docThongBaoHanMuc(res));
        if (!res.ok) throw new Error('Máy chủ đang bận (' + res.status + '). Thử lại sau ít giây.');
        const data = await res.json();
        if (!data.success) throw new Error(data.message || 'Không thực hiện được.');
        return data;
    }

    // ── lưu phiên ────────────────────────────────────────────────────────────────────────────

    function docPhienCu() {
        try {
            const v = JSON.parse(docPhien(KHOA_PHIEN) || 'null');
            return v && Array.isArray(v.covered) ? v : null;
        } catch (e) { return null; }
    }

    function luuPhienHoc() { luuPhien(KHOA_PHIEN, JSON.stringify({ covered: phien.covered.slice(-30) })); }

    function veDanhSachDaHoc() {
        dsDaHoc.textContent = '';
        if (phien.covered.length === 0) {
            dsDaHoc.appendChild(el('li', 'td-muted-note', 'Chưa có chủ đề nào.'));
            nutLamMoi.hidden = true;
            return;
        }
        phien.covered.forEach(c => {
            const li = el('li', 'tt-covered-item ' + (c.score >= 80 ? 'is-ok' : c.score >= 60 ? 'is-mid' : 'is-low'));
            li.appendChild(el('b', null, c.topic));
            li.appendChild(el('small', null, Math.round(Number(c.score) || 0) + '%' + (c.cards > 0 ? ' · ' + c.cards + ' thẻ mới' : '')));
            dsDaHoc.appendChild(li);
        });
        nutLamMoi.hidden = false;
    }

    // ── ① CHỌN CHỦ ĐỀ ────────────────────────────────────────────────────────────────────────

    function veManDau() {
        hienTai = null;
        vungLam.textContent = '';
        manDau.hidden = false;
        datBuoc('diagnose');
        cuonLenDau();
    }

    function batDau(chuDe, maTaiLieu) {
        const topic = String(chuDe || '').trim().slice(0, 120);
        if (!topic) { showToast('Chọn hoặc gõ một chủ đề trước đã', 'info'); return; }
        hienTai = {
            topic: topic,
            documentId: laGuid(maTaiLieu) ? maTaiLieu : null,
            attempt: 1,
            mistakes: [],
            lesson: '',
            sources: []
        };
        manDau.hidden = true;
        giang();
    }

    // Uỷ quyền sự kiện: thẻ đề nghị + chip nhánh sơ đồ.
    goc.addEventListener('click', e => {
        const chon = e.target.closest('[data-tutor-topic]');
        if (!chon || !manDau.contains(chon)) return;
        batDau(chon.dataset.tutorTopic, chon.dataset.tutorDoc || (chonTaiLieu ? chonTaiLieu.value : ''));
    });

    const formTuDo = document.getElementById('tt-free');
    if (formTuDo) {
        formTuDo.addEventListener('submit', e => {
            e.preventDefault();
            batDau(document.getElementById('tt-topic').value, chonTaiLieu ? chonTaiLieu.value : '');
        });
    }

    /** Chỉ hiện nhóm nhánh sơ đồ tư duy của tài liệu đang chọn. */
    function hienNhanhTheoTaiLieu() {
        const ma = chonTaiLieu ? chonTaiLieu.value : '';
        document.querySelectorAll('.tt-branches').forEach(g => { g.hidden = !ma || g.dataset.doc !== ma; });
    }
    if (chonTaiLieu) chonTaiLieu.addEventListener('change', hienNhanhTheoTaiLieu);
    hienNhanhTheoTaiLieu();

    nutLamMoi.addEventListener('click', () => {
        phien.covered = [];
        xoaPhien(KHOA_PHIEN);
        veDanhSachDaHoc();
        veManDau();
    });

    // ── ② GIẢNG ──────────────────────────────────────────────────────────────────────────────

    async function giang() {
        datBuoc('teach');
        dangCho(hienTai.attempt === 1
            ? 'Gia sư đang đọc tài liệu và soạn bài giảng về “' + hienTai.topic + '”…'
            : 'Gia sư đang soạn lại theo cách khác, nhắm đúng các câu bạn vừa sai…');
        cuonLenDau();
        try {
            const d = await guiJson('/tutor/teach', {
                topic: hienTai.topic,
                documentId: hienTai.documentId,
                attempt: hienTai.attempt,
                mistakes: hienTai.mistakes
            });
            hienTai.topic = d.topic;
            hienTai.attempt = d.attempt;
            hienTai.lesson = d.lesson || '';
            hienTai.sources = Array.isArray(d.sources) ? d.sources : [];
            veBaiGiang(d);
        } catch (err) {
            baoLoi(err.message, giang);
        }
    }

    function veBaiGiang(d) {
        vungLam.textContent = '';
        const the = el('article', 'td-panel tt-lesson');

        const dau = el('header', 'tt-lesson-head');
        dau.appendChild(el('span', 'td-eyebrow', 'Bài giảng · lần ' + d.attempt + ' · ' + (d.style || '')));
        dau.appendChild(el('h2', 'td-h2', hienTai.topic));
        the.appendChild(dau);

        if (d.onTarget === false) {
            the.appendChild(el('p', 'td-alert is-warn',
                'Không tìm thấy đoạn nào nhắc đúng cụm “' + hienTai.topic + '”, nên gia sư giảng từ phần đầu tài liệu. Thử gõ đúng thuật ngữ có trong tài liệu để bài giảng trúng hơn.'));
        }

        // Nguồn theo thứ tự [1]…[n] — định dạng "mã:số" mà renderMarkdown dùng để biến [2] thành nút.
        const nguon = hienTai.sources.map(s => s.documentId + ':' + s.chunkIndex);
        const than = el('div', 'tt-lesson-body md');
        than.innerHTML = renderMarkdown(hienTai.lesson, nguon);   // an toàn: renderMarkdown thoát ký tự trước khi dựng thẻ
        the.appendChild(than);

        if (hienTai.sources.length > 0) {
            const khoiNguon = el('div', 'tt-sources');
            khoiNguon.appendChild(el('span', 'td-muted-note', 'Nguồn:'));
            hienTai.sources.forEach((s, i) => {
                const chip = el('button', 'td-chip source-chip-btn', '[' + (i + 1) + '] ' + (s.title || 'Tài liệu') + ' · đoạn #' + s.chunkIndex);
                chip.type = 'button';
                chip.dataset.doc = s.documentId;
                chip.dataset.chunk = s.chunkIndex;
                khoiNguon.appendChild(chip);
            });
            the.appendChild(khoiNguon);
        }
        the.appendChild(el('div', 'tt-evidence-slot'));

        const hang = el('div', 'tt-actions');
        hang.appendChild(nut('Làm bài kiểm tra', 'btn btn-primary', kiemTra));
        if (hienTai.attempt < 3) {
            hang.appendChild(nut('Giảng theo cách khác', 'btn btn-secondary', () => {
                hienTai.attempt += 1;
                giang();
            }));
        }
        hang.appendChild(nut('Đổi chủ đề', 'btn btn-ghost', veManDau));
        the.appendChild(hang);

        vungLam.appendChild(the);
    }

    /**
     * Bấm một nguồn ([2] trong bài hoặc chip bên dưới): mở đoạn tài liệu ngay dưới bài giảng, tô sáng
     * đúng những câu bài giảng dựa vào — cùng /chat/evidence của tính năng "Bấm nguồn mở đúng trang".
     */
    vungLam.addEventListener('click', async e => {
        const chip = e.target.closest('.source-chip-btn');
        if (!chip || !laGuid(chip.dataset.doc)) return;
        const o = vungLam.querySelector('.tt-evidence-slot');
        if (!o) return;

        if (o.dataset.key === chip.dataset.doc + ':' + chip.dataset.chunk && o.childElementCount > 0) {
            o.textContent = ''; o.dataset.key = '';
            return;
        }
        o.dataset.key = chip.dataset.doc + ':' + chip.dataset.chunk;
        o.textContent = '';
        const p = el('div', 'source-panel');
        p.appendChild(el('div', 'source-panel-body', 'Đang tải đoạn tài liệu…'));
        o.appendChild(p);
        try {
            const d = await layBangChung(chip.dataset.doc, chip.dataset.chunk, hienTai ? hienTai.lesson : '');
            p.textContent = '';
            // 🔧 (2026-11-04, đợt 36) icon tài liệu SVG (zIcon, zenith.js) thay emoji 📄.
            const dau = el('div', 'source-panel-head', ' ' + (d.title || '') + ' · Đoạn ' + (d.chunkIndex + 1) + (d.totalChunks ? ' / ' + d.totalChunks : ''));
            if (typeof zIcon === 'function') dau.prepend(zIcon('doc'));
            p.appendChild(dau);
            const t = el('div', 'source-panel-body');
            (d.paragraphs || []).forEach((doanVan, i) => {
                const para = document.createElement('p');
                dungDoanVanCoToSang(para, doanVan, (d.evidence || []).filter(x => x.paragraph === i).map(x => x.text));
                t.appendChild(para);
            });
            p.appendChild(t);
            const chan = el('div', 'source-panel-foot', (d.evidence || []).length > 0
                ? 'Phần tô sáng là những câu bài giảng dựa vào. '
                : 'Đoạn này là nền của bài giảng — tự đối chiếu nguyên văn nhé. ');
            const moDoc = el('a', null, 'Mở trong trình đọc →');
            moDoc.href = '/document/study/' + encodeURIComponent(chip.dataset.doc) + '?chunk=' + encodeURIComponent(chip.dataset.chunk);
            moDoc.target = '_blank';
            moDoc.addEventListener('click', () => luuPhien(BANG_CHUNG_KEY, JSON.stringify({
                doc: String(chip.dataset.doc).toLowerCase(), chunk: String(chip.dataset.chunk), answer: hienTai ? hienTai.lesson : ''
            })));
            chan.appendChild(moDoc);
            p.appendChild(chan);
        } catch (err) {
            p.textContent = '';
            p.appendChild(el('div', 'source-panel-body source-panel-error', err.message));
        }
    });

    // ── ③ KIỂM TRA ───────────────────────────────────────────────────────────────────────────

    async function kiemTra() {
        datBuoc('check');
        dangCho('Đang soạn 5 câu kiểm tra về “' + hienTai.topic + '” từ đúng các đoạn vừa học…');
        cuonLenDau();
        try {
            const d = await guiJson('/tutor/check', { topic: hienTai.topic, documentId: hienTai.documentId });
            hienTai.quizId = d.quizId;
            hienTai.startedAt = Date.now();
            veBaiKiemTra(d.questions || []);
        } catch (err) {
            baoLoi(err.message, kiemTra);
        }
    }

    function veBaiKiemTra(cauHoi) {
        vungLam.textContent = '';
        const form = el('form', 'td-panel tt-quiz');
        form.noValidate = true;
        const dau = el('header', 'tt-lesson-head');
        dau.appendChild(el('span', 'td-eyebrow', 'Kiểm tra nhanh · ' + cauHoi.length + ' câu'));
        dau.appendChild(el('h2', 'td-h2', hienTai.topic));
        form.appendChild(dau);

        // Bài giảng gập lại ngay trên đề — xem lại được mà không phải sinh lại bài kiểm tra.
        if (hienTai.lesson) {
            const gap = el('details', 'tt-lesson-mini');
            gap.appendChild(el('summary', null, 'Xem lại bài giảng'));
            const md = el('div', 'md');
            md.innerHTML = renderMarkdown(hienTai.lesson, hienTai.sources.map(s => s.documentId + ':' + s.chunkIndex));
            gap.appendChild(md);
            form.appendChild(gap);
        }

        cauHoi.forEach((q, i) => {
            const fs = el('fieldset', 'tt-q');
            fs.dataset.qid = q.id;
            fs.appendChild(el('legend', 'tt-q-title', (i + 1) + '. ' + q.content));
            (q.options || []).forEach((pa, j) => {
                const nhan = el('label', 'tt-opt');
                const r = document.createElement('input');
                r.type = 'radio';
                r.name = 'q-' + q.id;
                r.value = pa;
                r.id = 'q-' + q.id + '-' + j;
                nhan.appendChild(r);
                nhan.appendChild(el('span', null, pa));
                fs.appendChild(nhan);
            });
            form.appendChild(fs);
        });

        const hang = el('div', 'tt-actions');
        const gui = el('button', 'btn btn-primary', 'Nộp bài');
        gui.type = 'submit';
        hang.appendChild(gui);
        form.appendChild(hang);

        form.addEventListener('submit', async e => {
            e.preventDefault();
            const traLoi = {};
            let thieu = 0;
            form.querySelectorAll('fieldset[data-qid]').forEach(fs => {
                const chon = fs.querySelector('input[type="radio"]:checked');
                if (chon) traLoi[fs.dataset.qid] = chon.value; else thieu++;
            });
            if (thieu > 0 && !window.confirm('Còn ' + thieu + ' câu chưa chọn — câu bỏ trống tính là sai. Vẫn nộp?')) return;
            gui.disabled = true;
            gui.textContent = 'Đang chấm…';
            await nop(traLoi);
        });

        vungLam.appendChild(form);
        const dau1 = form.querySelector('input[type="radio"]');
        if (dau1) dau1.focus({ preventScroll: true });
    }

    // ── ④ NỘP + QUYẾT ĐỊNH ───────────────────────────────────────────────────────────────────

    async function nop(traLoi) {
        datBuoc('decide');
        try {
            const d = await guiJson('/tutor/submit', {
                quizId: hienTai.quizId,
                answers: traLoi,
                timeTakenSeconds: Math.max(1, Math.round((Date.now() - (hienTai.startedAt || Date.now())) / 1000)),
                attempt: hienTai.attempt,
                covered: phien.covered.map(c => c.topic).concat([hienTai.topic])
            });

            // Câu sai mang sang lần giảng sau (nếu có) — gia sư sẽ giảng nhắm đúng chỗ đó.
            hienTai.mistakes = (d.questions || []).filter(q => !q.isCorrect).slice(0, 4).map(q => ({
                question: q.content, chosen: q.selected || null, correctAnswer: q.correctAnswer, explanation: q.explanation || null
            }));

            const muc = { topic: hienTai.topic, score: d.score, cards: 0, decision: d.verdict.decision };
            const ketQua = veKetQua(d);

            // ⑤ Củng cố: máy chủ bảo tạo thẻ thì tạo luôn — đó là một phần của quyết định, không bắt bấm thêm.
            if (d.verdict.makeFlashcards && d.correct < d.total) {
                const dong = ketQua.querySelector('.tt-reinforce');
                dong.textContent = 'Đang biến các câu sai thành thẻ ghi nhớ…';
                try {
                    const r = await guiJson('/tutor/reinforce', { attemptId: d.attemptId });
                    muc.cards = r.created || 0;
                    dong.textContent = muc.cards > 0
                        ? 'Đã tạo ' + muc.cards + ' thẻ ghi nhớ từ câu sai — chúng sẽ đến hạn ôn theo lịch FSRS. '
                        : (r.message || 'Không có thẻ mới (các câu này đã có thẻ).') + ' ';
                    if (muc.cards > 0) {
                        const a = el('a', null, 'Ôn ngay →');
                        a.href = '/flashcard/review';
                        dong.appendChild(a);
                    }
                } catch (err) {
                    dong.textContent = 'Chưa tạo được thẻ: ' + err.message;
                }
            }

            // Lần giảng lại vẫn là cùng chủ đề — chỉ ghi vào "đã học" khi chủ đề KHÉP LẠI.
            if (d.verdict.decision !== 'Reteach') {
                phien.covered.push(muc);
                luuPhienHoc();
                veDanhSachDaHoc();
            }
        } catch (err) {
            baoLoi(err.message, null);
        }
    }

    function veKetQua(d) {
        vungLam.textContent = '';
        const the = el('section', 'td-panel tt-result is-' + String(d.verdict.decision).toLowerCase());

        const dau = el('header', 'tt-result-head');
        // 🔧 (2026-12-02, đợt 47) Điểm có đơn vị "%": bản cũ in "20" sát "1/5 câu" thành "201/5 câu" (ảnh August chụp).
        // Bỏ dòng "Gia sư quyết định" — tiêu đề bên dưới đã nói quyết định là gì.
        const vong = el('div', 'tt-score');
        vong.appendChild(el('b', null, Math.round(Number(d.score) || 0) + '%'));
        vong.appendChild(el('small', null, d.correct + '/' + d.total + ' câu đúng'));
        dau.appendChild(vong);
        const chu = el('div');
        chu.appendChild(el('h2', 'td-h2', d.verdict.title));
        chu.appendChild(el('p', 'td-lead', d.verdict.message));
        dau.appendChild(chu);
        the.appendChild(dau);

        the.appendChild(el('p', 'tt-reinforce td-muted-note'));

        // Xem lại từng câu.
        const chiTiet = el('details', 'tt-review');
        chiTiet.open = d.correct < d.total;
        chiTiet.appendChild(el('summary', null, 'Xem lại ' + (d.questions || []).length + ' câu'));
        // 🔧 (2026-12-02, đợt 47) Mỗi câu một khối: nhãn Đúng/Sai bằng chữ (không chỉ dựa vào màu), câu hỏi đậm, đáp án in
        // đậm sau nhãn — bản cũ là chuỗi chữ trơn nối nhau, không phân biệt được đâu là câu hỏi đâu là đáp án.
        const dongNhan = (nhan, giaTri, lop) => {
            const p = el('p', lop);
            p.appendChild(document.createTextNode(nhan + ' '));
            p.appendChild(el('b', null, giaTri));
            return p;
        };
        (d.questions || []).forEach((q, i) => {
            const k = el('div', 'tt-rv ' + (q.isCorrect ? 'is-ok' : 'is-bad'));
            const dauCau = el('p', 'tt-rv-q');
            dauCau.appendChild(el('span', 'tt-rv-tag', q.isCorrect ? 'Đúng' : 'Sai'));
            dauCau.appendChild(document.createTextNode((i + 1) + '. ' + q.content));
            k.appendChild(dauCau);
            if (!q.isCorrect) {
                k.appendChild(dongNhan('Bạn chọn:', q.selected || '(bỏ trống)', 'tt-rv-a'));
                k.appendChild(dongNhan('Đáp án đúng:', q.correctAnswer, 'tt-rv-a is-correct'));
            }
            if (q.explanation) k.appendChild(el('p', 'tt-rv-x', q.explanation));
            chiTiet.appendChild(k);
        });
        the.appendChild(chiTiet);

        // Bước tiếp — ĐÚNG như máy chủ quyết định.
        const hang = el('div', 'tt-actions');
        if (d.verdict.decision === 'Reteach') {
            hang.appendChild(nut('Giảng lại theo kiểu “' + d.verdict.nextStyle + '”', 'btn btn-primary', () => {
                hienTai.attempt = d.verdict.nextAttempt;
                giang();
            }));
            hang.appendChild(nut('Bỏ qua, chọn chủ đề khác', 'btn btn-ghost', veManDau));
        } else {
            const tiep = Array.isArray(d.nextTopics) ? d.nextTopics : [];
            tiep.forEach((t, i) => {
                const b = nut((i === 0 ? 'Học tiếp: ' : '') + t.topic + ' (' + Math.round(t.percent) + '%)', i === 0 ? 'btn btn-primary' : 'btn btn-secondary', () => batDau(t.topic, hienTai.documentId));
                b.title = t.reason || '';
                hang.appendChild(b);
            });
            if (d.verdict.decision === 'Escalate' && hienTai.sources.length > 0) {
                const s = hienTai.sources[0];
                const a = el('a', 'btn btn-secondary', 'Đọc nguyên văn đoạn nguồn');
                a.href = '/document/study/' + encodeURIComponent(s.documentId) + '?chunk=' + encodeURIComponent(s.chunkIndex);
                hang.appendChild(a);
            }
            hang.appendChild(nut(tiep.length > 0 ? 'Chọn chủ đề khác' : 'Chọn chủ đề tiếp', 'btn btn-ghost', veManDau));
            hang.appendChild(nut('Kết thúc phiên', 'btn btn-ghost', ketThuc));
        }
        the.appendChild(hang);

        vungLam.appendChild(the);
        cuonLenDau();
        return the;
    }

    // ── KẾT THÚC ─────────────────────────────────────────────────────────────────────────────

    function ketThuc() {
        vungLam.textContent = '';
        manDau.hidden = true;
        datBuoc('decide');
        const the = el('section', 'td-panel tt-summary');
        the.appendChild(el('span', 'td-eyebrow', 'Tổng kết phiên'));
        const soThe = phien.covered.reduce((s, c) => s + (c.cards || 0), 0);
        the.appendChild(el('h2', 'td-h2', 'Bạn đã học ' + phien.covered.length + ' chủ đề' + (soThe > 0 ? ' và có thêm ' + soThe + ' thẻ ôn' : '')));
        const ds = el('ul', 'tt-summary-list');
        phien.covered.forEach(c => {
            const li = el('li', null);
            li.appendChild(el('b', null, c.topic));
            li.appendChild(el('span', null, ' — ' + Math.round(Number(c.score) || 0) + '%'));
            ds.appendChild(li);
        });
        the.appendChild(ds);
        the.appendChild(el('p', 'td-muted-note', 'Kết quả đã vào trang Điểm yếu và Báo cáo tuần. Thẻ mới sẽ đến hạn ôn trong vài ngày tới.'));
        const hang = el('div', 'tt-actions');
        const a1 = el('a', 'btn btn-primary', 'Xem báo cáo tuần'); a1.href = '/report';
        const a2 = el('a', 'btn btn-secondary', 'Về Tổng quan'); a2.href = '/dashboard';
        hang.appendChild(a1); hang.appendChild(a2);
        hang.appendChild(nut('Bắt đầu phiên mới', 'btn btn-ghost', () => { nutLamMoi.click(); }));
        the.appendChild(hang);
        vungLam.appendChild(the);
        cuonLenDau();
    }

    // ── KHỞI ĐỘNG ────────────────────────────────────────────────────────────────────────────

    veDanhSachDaHoc();
    // Đến từ sơ đồ tư duy / báo cáo tuần với chủ đề định sẵn ⇒ vào thẳng bài giảng.
    if (goc.dataset.presetTopic) batDau(goc.dataset.presetTopic, goc.dataset.presetDoc || '');
})();
