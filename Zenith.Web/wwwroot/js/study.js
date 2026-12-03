/* ═══════════════════════════════════════════════════════════════════════════════════════
   🆕 (2026-10-07, đợt 23) MÀN CHIA ĐÔI "ĐỌC + HỎI" — nửa TRÁI (trình đọc) và phần nối hai nửa.

   Nửa phải (khung hỏi đáp) do zenith.js lo bằng đúng initChat() của trang Hỏi tài liệu. Tệp này
   chỉ làm ba việc mà trang chat không có:
     ① nạp tài liệu TỪNG TRANG ĐOẠN qua /document/chunks và nối dài khi cuộn tới cuối;
     ② NHẢY TỚI MỘT ĐOẠN rồi tô sáng nó — khi bấm chip nguồn / số trích dẫn trong câu trả lời,
        hoặc gõ số đoạn vào ô "Tới đoạn";
     ③ đưa đoạn đang bôi đen sang ô hỏi.

   Tệp riêng (không nhét vào zenith.js) vì chỉ đúng một trang dùng tới; zenith.js đã hơn 2 400
   dòng và được nạp ở mọi trang.

   AN TOÀN: nội dung tài liệu là văn bản do người dùng tải lên. Mọi chỗ đưa nó vào trang đều dùng
   textContent — KHÔNG BAO GIỜ innerHTML.
   ═══════════════════════════════════════════════════════════════════════════════════════ */

function initStudy() {
    const goc = document.getElementById('study-root');
    const than = document.getElementById('study-body');
    if (!goc || !than) return;

    const maTaiLieu = String(goc.dataset.doc || '').toLowerCase();
    const tongTrang = parseInt(goc.dataset.totalPages, 10) || 1;
    const moiTrang = parseInt(goc.dataset.perPage, 10) || 5;
    const tongDoan = parseInt(goc.dataset.totalChunks, 10) || 0;

    const khungDoc = document.getElementById('study-read');
    const nutTruoc = document.getElementById('study-prev');
    const mocCuoi = document.getElementById('study-next');
    const hetTaiLieu = document.getElementById('study-end');
    const dongViTri = document.getElementById('study-where');

    // Khoảng trang đang có trên màn hình: [trangDau, trangCuoi]. -1 = chưa nạp gì.
    let trangDau = -1, trangCuoi = -1;
    let dangNap = false;

    // ── ① NẠP ────────────────────────────────────────────────────────────────────────

    /** Câu dẫn "Thuật ngữ: …" ⇒ [phần dẫn kèm dấu hai chấm, phần còn lại]; không khớp ⇒ null. Bản JS của
     *  ReaderHeadings.LeadIn (máy chủ) — giữ hai bên cùng luật: ≤ 8 từ, không chứa . : ! ?, sau dấu hai chấm có khoảng trắng. */
    function dauDan(p) {
        const m = /^([^\n:.!?]{2,70}?):\s+(\S[\s\S]*)$/.exec(p.trim());
        if (!m) return null;
        const dan = m[1].trim();
        if (dan.split(/\s+/).length > 8 || dan.startsWith('|') || /^[\d\s]+$/.test(dan)) return null;
        return [dan + ':', ' ' + m[2]];
    }

    /** Dựng một đoạn. Số ở lề là ChunkIndex — đúng con số trên chip nguồn của câu trả lời. */
    function dungDoan(doan) {
        const sec = document.createElement('section');
        sec.className = 'reader-chunk';
        sec.id = 'chunk-' + doan.index;
        sec.dataset.chunkIndex = doan.index;

        const so = document.createElement('div');
        so.className = 'reader-chunk-no';
        so.title = 'Đoạn số ' + doan.index + ' — cũng là số hiệu nguồn AI trích dẫn';
        so.textContent = doan.index;

        const chu = document.createElement('div');
        chu.className = 'reader-chunk-text';
        // 🔧 (2026-12-02, đợt 47) Nhãn "[tiêu đề]" mà SemanticChunker gắn ở dòng đầu đoạn hiện thành tiêu đề in đậm —
        // đúng như trang Đọc + ghi chú (Read.cshtml, DocumentOutline.HeadingOf) vẫn làm. Màn Đọc + hỏi bỏ sót bước này nên
        // khi chạy thử trên web thật, mỗi đoạn mở đầu bằng "[1. Mô hình quan hệ và khoá]" nguyên ngoặc vuông.
        // Tiêu đề là <h3>, không phải <p>: thứ tự các <p> vẫn khớp chỉ số đoạn văn của câu bằng chứng máy chủ trả về
        // (toSangBangChung đếm .reader-chunk-text p); đoạn đầu rỗng sau khi tách vẫn giữ một <p> ẩn để không lệch chỉ số.
        const cacDoan = (doan.paragraphs || []).slice();
        // Nhãn có thể đi chung đoạn văn đầu ("[tiêu đề]\n câu…") hoặc đứng riêng thành cả đoạn — nhận cả hai.
        const nhan = cacDoan.length ? /^\[([^\n\]][^\n]*)\](?:\r?\n|$)/.exec(cacDoan[0]) : null;
        // Cấp tiêu đề do máy chủ quyết (ReaderHeadings — cùng luật với trang Đọc + ghi chú): 1 = tên tài liệu (to nhất,
        // giữa), 2 = chương, 3 = mục con. Bản máy chủ cũ không gửi trường này ⇒ coi là chương như trước.
        if (nhan) {
            const cap = doan.headingLevel || 2;
            const h = document.createElement(cap === 1 ? 'h2' : cap === 3 ? 'h4' : 'h3');
            h.className = cap === 1 ? 'reader-title' : cap === 3 ? 'reader-h is-sub' : 'reader-h';
            h.textContent = nhan[1].trim();
            chu.appendChild(h);
            cacDoan[0] = cacDoan[0].slice(nhan[0].length);
        }
        cacDoan.forEach((p, i) => {
            const el = document.createElement('p');
            const dong = p.split('\n');
            // 🆕 (2026-10-25, đợt 29) Đoạn là bảng ("| ô | ô |") hoặc sơ đồ vẽ bằng ký tự kẻ khung ⇒ giữ khoảng trắng,
            // phông đều nét (CSS .is-pre). Vẫn là một <p> để chỉ số đoạn khớp với câu bằng chứng máy chủ trả về.
            const laPre = /[\u2500-\u257F]/.test(p) || dong.every(d => /^\s*\|.*\|\s*$/.test(d));
            if (i === 0 && doan.titleFirst) {
                // Dòng đầu đoạn 0 là tên tài liệu (không có nhãn riêng). Vẫn là <p> (giữ chỉ số), mang vai trò tiêu đề.
                el.textContent = p;
                el.className = 'reader-title';
                el.setAttribute('role', 'heading');
                el.setAttribute('aria-level', '2');
            } else if (!laPre && dong.length === 1 && dauDan(p)) {
                // "Thuật ngữ: giải thích…" ⇒ đậm phần thuật ngữ (cùng luật ReaderHeadings.LeadIn ở máy chủ).
                const [dan, phanCon] = dauDan(p);
                const b = document.createElement('b');
                b.textContent = dan;
                el.append(b, document.createTextNode(phanCon));
            } else {
                el.textContent = p;
            }
            if (!p.trim()) el.hidden = true;
            if (laPre) el.classList.add('is-pre');
            chu.appendChild(el);
        });

        sec.appendChild(so);
        sec.appendChild(chu);
        return sec;
    }

    async function layTrang(trang) {
        const res = await zenithFetch('/document/chunks/' + encodeURIComponent(maTaiLieu) + '?page=' + trang);
        if (!res.ok) throw new Error('HTTP ' + res.status);
        const data = await res.json();
        if (!data.success) throw new Error(data.message || 'Không tải được nội dung');
        return data;
    }

    function capNhatKhung() {
        if (nutTruoc) nutTruoc.hidden = trangDau <= 0;
        const het = trangCuoi >= tongTrang - 1;
        if (hetTaiLieu) hetTaiLieu.hidden = !het;
        if (mocCuoi) mocCuoi.hidden = het;
    }

    /**
     * Nạp một trang.
     * @param {'thay'|'noi'|'chen'} cach  thay = bỏ hết rồi hiện trang này; noi = thêm vào cuối;
     *                                    chen = thêm vào đầu (giữ nguyên chỗ đang đọc).
     */
    async function napTrang(trang, cach) {
        if (dangNap || trang < 0 || trang > tongTrang - 1) return false;
        dangNap = true;
        try {
            const data = await layTrang(trang);
            const manh = document.createDocumentFragment();
            data.chunks.forEach(d => manh.appendChild(dungDoan(d)));

            if (cach === 'thay') {
                than.textContent = '';
                than.appendChild(manh);
                trangDau = trangCuoi = trang;
                khungDoc.scrollTop = 0;
            } else if (cach === 'chen') {
                // Chèn phía TRÊN làm nội dung bên dưới bị đẩy xuống; bù lại đúng bằng phần cao
                // thêm để dòng đang đọc đứng yên — nếu không, bấm "Tải phần trước" là mất chỗ.
                const caoTruoc = khungDoc.scrollHeight;
                than.insertBefore(manh, than.firstChild);
                khungDoc.scrollTop += khungDoc.scrollHeight - caoTruoc;
                trangDau = trang;
            } else {
                than.appendChild(manh);
                trangCuoi = trang;
            }
            capNhatKhung();
            return true;
        } catch (err) {
            if (trangDau < 0) {
                than.textContent = '';
                const loi = document.createElement('p');
                loi.className = 'td-muted-note td-study-loading';
                loi.textContent = 'Không tải được nội dung tài liệu. Kiểm tra mạng rồi tải lại trang nhé.';
                than.appendChild(loi);
            } else {
                showToast('Không tải thêm được nội dung — thử cuộn lại sau ít giây.', 'error');
            }
            return false;
        } finally {
            dangNap = false;
        }
    }

    // Cuộn tới gần cuối thì tự nối trang kế. IntersectionObserver thay cho nghe sự kiện scroll:
    // không chạy mã ở mỗi điểm ảnh cuộn, và tự bắn ngay cả khi trang đầu ngắn hơn khung nhìn.
    if (mocCuoi && 'IntersectionObserver' in window) {
        new IntersectionObserver(muc => {
            if (muc.some(m => m.isIntersecting) && trangCuoi >= 0 && trangCuoi < tongTrang - 1) napTrang(trangCuoi + 1, 'noi');
        }, { root: khungDoc, rootMargin: '400px 0px' }).observe(mocCuoi);
    }
    nutTruoc?.addEventListener('click', () => { if (trangDau > 0) napTrang(trangDau - 1, 'chen'); });

    // ── ② NHẢY TỚI ĐOẠN ──────────────────────────────────────────────────────────────

    function toSang(el) {
        than.querySelectorAll('.reader-chunk.is-cited').forEach(x => x.classList.remove('is-cited'));
        // Gỡ rồi gắn lại ở khung vẽ kế tiếp để hiệu ứng CHẠY LẠI khi bấm hai lần cùng một nguồn.
        requestAnimationFrame(() => {
            el.classList.add('is-cited');
            el.scrollIntoView({ behavior: 'smooth', block: 'center' });
        });
        if (dongViTri) dongViTri.textContent = 'Đang xem đoạn ' + el.dataset.chunkIndex + ' / ' + Math.max(0, tongDoan - 1);
    }

    async function nhayToi(chiSo) {
        const so = parseInt(chiSo, 10);
        if (!Number.isFinite(so) || so < 0 || (tongDoan > 0 && so >= tongDoan)) {
            showToast('Tài liệu này có các đoạn từ 0 đến ' + Math.max(0, tongDoan - 1) + '.', 'warning');
            return false;
        }

        doiNua('read');   // màn hẹp: chuyển sang tab Đọc trước, nếu không người dùng không thấy gì xảy ra

        let el = document.getElementById('chunk-' + so);
        if (!el) {
            // Đoạn nằm ngoài phần đang hiện ⇒ thay bằng đúng trang chứa nó. Không nạp nối cả
            // quãng giữa: nhảy từ đoạn 3 tới đoạn 400 sẽ là tám chục lượt tải.
            const ok = await napTrang(Math.floor(so / moiTrang), 'thay');
            if (!ok) return false;
            el = document.getElementById('chunk-' + so);
        }
        if (!el) return false;
        toSang(el);
        return true;
    }

    // Chip nguồn / số trích dẫn [1] trong câu trả lời — zenith.js gọi hàm này trước khi mở ô
    // trích dẫn. Trả true = đã xử lý. Nguồn của TÀI LIỆU KHÁC thì trả false để zenith.js hiện
    // theo cách thường (phiên này gắn với một tài liệu nên gần như không xảy ra).
    window.zenithSourceChipHook = function (maNguon, chiSo, chip) {
        if (String(maNguon || '').toLowerCase() !== maTaiLieu) return false;
        // 🔧 (2026-10-21, đợt 26) Nhảy tới đoạn RỒI tô sáng đúng các câu mà câu trả lời dựa vào.
        const traLoi = typeof chuCuaBongBong === 'function' ? chuCuaBongBong(chip?.closest('.bubble')) : '';
        nhayToi(chiSo).then(ok => { if (ok) toSangBangChung(chiSo, traLoi); });
        return true;
    };

    /**
     * 🆕 (2026-10-21, đợt 26) Tô sáng CÂU (không chỉ cả đoạn) mà câu trả lời dựa vào.
     * Hỏi máy chủ câu nào là bằng chứng (/chat/evidence), rồi bọc đúng các câu đó trong đoạn
     * đang hiện. Lỗi thì im lặng: đoạn vẫn được tô cả khối như trước, chỉ thiếu phần chỉ rõ câu.
     */
    async function toSangBangChung(chiSo, traLoi) {
        if (!traLoi) return;
        // Gỡ tô sáng câu của lần bấm trước, trả lại chữ trơn.
        than.querySelectorAll('mark.td-evidence').forEach(m => {
            const cha = m.parentNode;
            m.replaceWith(document.createTextNode(m.textContent));
            cha?.normalize();
        });
        try {
            const data = await layBangChung(maTaiLieu, chiSo, traLoi);
            const sec = document.getElementById('chunk-' + chiSo);
            if (!sec) return;
            const cacP = sec.querySelectorAll('.reader-chunk-text p');
            (data.paragraphs || []).forEach((_, i) => {
                const p = cacP[i];
                const cau = (data.evidence || []).filter(e => e.paragraph === i).map(e => e.text);
                if (p && cau.length) dungDoanVanCoToSang(p, p.textContent, cau);
            });
            sec.querySelector('mark.td-evidence')?.scrollIntoView({ behavior: 'smooth', block: 'center' });
            if (dongViTri && (data.evidence || []).length > 0)
                dongViTri.textContent += ' · tô sáng ' + data.evidence.length + ' câu AI dựa vào';
        } catch (e) {
            /* phần thêm — hỏng thì giữ cách tô cả đoạn như cũ */
        }
    }

    // 🆕 (2026-10-26, đợt 30) Cột MỤC LỤC (bố cục ba cột): bấm một mục ⇒ nhảy tới đúng đoạn bằng cùng đường với ô
    // "Tới đoạn" và chip nguồn. Mục vừa bấm được tô để người đọc biết mình đang ở phần nào.
    document.querySelector('.td-study-toc')?.addEventListener('click', e => {
        const a = e.target.closest('[data-study-chunk]');
        if (!a) return;
        e.preventDefault();
        document.querySelectorAll('.td-study-toc a.is-here').forEach(x => x.classList.remove('is-here'));
        a.classList.add('is-here');
        nhayToi(a.dataset.studyChunk);
    });

    document.getElementById('study-jump')?.addEventListener('submit', e => {
        e.preventDefault();
        const o = document.getElementById('study-jump-no');
        if (o && o.value !== '') nhayToi(o.value);
    });

    // ── ③ BÔI ĐEN → HỎI ──────────────────────────────────────────────────────────────

    const nutHoi = document.getElementById('study-askbtn');
    const SO_KY_TU_TOI_THIEU = 20;

    function chuDangChon() {
        const chon = window.getSelection ? window.getSelection() : null;
        if (!chon || chon.isCollapsed || chon.rangeCount === 0) return '';
        if (!than.contains(chon.getRangeAt(0).commonAncestorContainer)) return '';
        return String(chon).replace(/\s+/g, ' ').trim();
    }

    function xetNutHoi() {
        if (!nutHoi) return;
        nutHoi.hidden = chuDangChon().length < SO_KY_TU_TOI_THIEU;
    }
    document.addEventListener('selectionchange', xetNutHoi);

    nutHoi?.addEventListener('mousedown', e => e.preventDefault());   // giữ vùng chọn khi bấm nút
    nutHoi?.addEventListener('click', () => {
        const chu = chuDangChon();
        if (chu.length < SO_KY_TU_TOI_THIEU) return;
        const o = document.getElementById('chat-input');
        if (!o) return;
        // Giới hạn 800 ký tự: bôi đen cả trang rồi bấm hỏi sẽ gửi nguyên trang đó làm câu hỏi.
        const trich = chu.length > 800 ? chu.slice(0, 800) + '…' : chu;
        // CỐ Ý không gửi luôn — cùng lý do với applyPendingQuestion trong zenith.js: người học
        // cần thấy và sửa câu hỏi trước khi tốn một lượt gọi mô hình.
        o.value = 'Giải thích giúp mình đoạn này trong tài liệu:\n\n"' + trich + '"';
        o.dispatchEvent(new Event('input', { bubbles: true }));
        nutHoi.hidden = true;
        window.getSelection()?.removeAllRanges();
        doiNua('ask');
        o.focus();
    });

    // ── HAI TAB TRÊN MÀN HẸP ─────────────────────────────────────────────────────────
    // Chỉ đổi một thuộc tính trên phần tử gốc; ẩn/hiện do CSS quyết định theo bề rộng màn hình.
    // Trên màn rộng cả hai nửa luôn hiện nên việc đổi thuộc tính này không có tác dụng gì nhìn thấy.
    function doiNua(nua) {
        goc.dataset.pane = nua;
        goc.querySelectorAll('.td-study-tabs [role="tab"]').forEach(t => t.setAttribute('aria-selected', t.dataset.pane === nua ? 'true' : 'false'));
        if (nua === 'ask') requestAnimationFrame(() => typeof scrollChatToBottom === 'function' && scrollChatToBottom());
    }
    goc.querySelectorAll('.td-study-tabs [role="tab"]').forEach(t => t.addEventListener('click', () => doiNua(t.dataset.pane)));

    // ── KHỞI ĐỘNG ────────────────────────────────────────────────────────────────────
    const doanMo = parseInt(goc.dataset.focus, 10);
    const coCauHoiCho = (document.getElementById('chat-input')?.value || '').length > 0;   // applyPendingQuestion vừa điền

    (async function () {
        if (Number.isFinite(doanMo) && doanMo >= 0) {
            const ok = await nhayToi(doanMo);
            // 🆕 (đợt 26) Đến từ nút "Mở trong trình đọc" của ô trích dẫn: trang chat đã cất chữ câu
            // trả lời vào sessionStorage — dùng nó để tô sáng đúng các câu, rồi xoá ngay (dùng một lần).
            try {
                const cat = JSON.parse(docPhien(BANG_CHUNG_KEY) || 'null');
                xoaPhien(BANG_CHUNG_KEY);
                if (ok && cat && cat.doc === maTaiLieu && String(cat.chunk) === String(doanMo)) await toSangBangChung(doanMo, cat.answer);
            } catch (e) { /* dữ liệu cất hỏng ⇒ bỏ qua */ }
        } else {
            await napTrang(0, 'thay');
        }
        // Vào từ một câu hỏi gợi ý (trang chi tiết tài liệu): trên màn hẹp mở sẵn tab Hỏi để
        // người dùng thấy câu hỏi đang chờ gửi.
        if (coCauHoiCho) doiNua('ask');
    })();
}
