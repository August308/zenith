/* ═══════════════════════════════════════════════════════════════════════════════════════
   🆕 (2026-10-21, đợt 26) TƯƠNG TÁC CỦA TRANG SƠ ĐỒ TƯ DUY (Views/Document/MindMap.cshtml).

   Hình SVG đã được máy chủ vẽ đủ — tệp này KHÔNG dựng gì, chỉ thêm ba việc:
     ① CHỌN một nút (bấm, Enter/Space): nhánh của nó sáng lên, các nhánh khác mờ đi, và dải CHI TIẾT
        ngay dưới hình hiện tên + giải thích + nút "Hỏi AI" của ý đó. KHÔNG cuộn trang đi chỗ khác:
        người đang dò sơ đồ cần hình đứng yên; muốn xem cả nhánh thì bấm "Xem thẻ nhánh ↓".
        Bấm vào nền trống hoặc Esc để bỏ chọn.
     ② Chiều ngược lại: rê chuột / đưa tiêu điểm vào một mục trong danh sách thì nhánh tương ứng
        trên hình sáng lên — người đọc danh sách vẫn biết ý đó nằm đâu trong toàn cảnh.
     ③ THU PHÓNG bằng lớp CSS (mm-z0…mm-z3) trên SVG, khung chứa tự cuộn. Không đổi viewBox: giữ
        viewBox thì chữ luôn nét ở mọi mức phóng và in ra giấy vẫn vừa trang.

   Tệp riêng vì chỉ một trang dùng; tự khởi động, không cần script nội tuyến (CSP).
   Không đưa dữ liệu nào vào trang bằng innerHTML — chỉ đổi lớp CSS và cuộn.
   ═══════════════════════════════════════════════════════════════════════════════════════ */

(function () {
    'use strict';

    const MUC_PHONG = ['mm-z0', 'mm-z1', 'mm-z2', 'mm-z3'];

    function khoiDong() {
        const goc = document.querySelector('[data-mm-root]');
        const svg = document.querySelector('[data-mm-svg]');
        // Chưa có sơ đồ (trang mời dựng) hoặc tài liệu chưa sẵn sàng: không có gì để gắn.
        if (!goc || !svg) return;
        const khung = goc.querySelector('[data-mm-canvas]');
        const chiTiet = goc.querySelector('[data-mm-detail]');

        /** Mã nhánh ("b3") của một mã nút bất kỳ ("b3", "b3c1"). Gốc trả null. */
        function nhanhCua(maNut) {
            const m = /^b(\d+)/.exec(maNut || '');
            return m ? m[1] : null;
        }

        /** Xoá mọi dấu chọn trên hình và danh sách. */
        function boChon() {
            svg.classList.remove('has-focus');
            goc.querySelectorAll('.is-related, .is-active').forEach(el => el.classList.remove('is-related', 'is-active'));
            if (chiTiet) { chiTiet.hidden = true; chiTiet.textContent = ''; }
        }

        /**
         * Dựng dải chi tiết từ CHÍNH thẻ nhánh bên dưới (tên, giải thích, nút hỏi) — không giữ bản sao dữ
         * liệu thứ hai trong JavaScript. Chỉ dùng textContent; nút "Hỏi AI" là bản sao của nút có sẵn
         * (data-act="hoiTaiLieu" do zenith.js xử lý), nên câu hỏi vẫn là chuỗi máy chủ đã soạn.
         */
        function hienChiTiet(muc) {
            if (!chiTiet || !muc) return;
            chiTiet.textContent = '';
            const laNhanh = muc.classList.contains('mm-item');
            const ten = muc.querySelector(laNhanh ? '.mm-item-title' : '.mm-sub-label');
            const ghiChu = muc.querySelector(laNhanh ? '.mm-item-note' : '.mm-sub-note');
            const chu = document.createElement('div');
            chu.className = 'mm-detail-text';
            const b = document.createElement('b');
            b.textContent = ten ? ten.textContent.trim() : '';
            chu.appendChild(b);
            if (ghiChu) {
                const p = document.createElement('p');
                p.textContent = ghiChu.textContent.trim();
                chu.appendChild(p);
            }
            chiTiet.appendChild(chu);

            const hang = document.createElement('div');
            hang.className = 'mm-detail-act';
            const nutHoi = muc.querySelector(laNhanh ? '.mm-item-act [data-act="hoiTaiLieu"]' : '.mm-ask');
            if (nutHoi) {
                const banSao = nutHoi.cloneNode(true);
                banSao.className = 'btn btn-secondary btn-sm';
                banSao.textContent = 'Hỏi AI về ý này';
                hang.appendChild(banSao);
            }
            const xemThe = document.createElement('button');
            xemThe.type = 'button';
            xemThe.className = 'btn btn-ghost btn-sm';
            xemThe.textContent = 'Xem thẻ nhánh ↓';
            xemThe.addEventListener('click', () => {
                const the = muc.closest('.mm-item') || muc;
                the.scrollIntoView({ behavior: giamChuyenDong() ? 'auto' : 'smooth', block: 'center' });
            });
            hang.appendChild(xemThe);
            chiTiet.appendChild(hang);
            chiTiet.hidden = false;
        }

        /**
         * Đánh dấu một nút: cả nhánh của nó "liên quan" (sáng), riêng nút đó "đang chọn".
         * tuHinh = true khi người dùng chọn trên HÌNH: hiện dải chi tiết dưới hình. Khi đến từ thẻ bên
         * dưới (rê chuột) thì không — người dùng đang đọc đúng thẻ đó rồi.
         */
        function chon(maNut, tuHinh) {
            const nhanh = nhanhCua(maNut);
            if (nhanh === null) { boChon(); return; }
            boChon();
            svg.classList.add('has-focus');
            svg.querySelectorAll('[data-branch="' + nhanh + '"]').forEach(el => el.classList.add('is-related'));
            const nut = svg.querySelector('[data-node="' + maNut + '"]');
            if (nut) nut.classList.add('is-active');

            const muc = document.getElementById('mm-item-' + maNut);
            if (muc) {
                muc.classList.add('is-active');
                if (tuHinh) hienChiTiet(muc);
            }
        }

        function giamChuyenDong() {
            return window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches;
        }

        // ① Bấm trên hình.
        svg.addEventListener('click', function (e) {
            const nut = e.target.closest('.mm-node[data-node]');
            if (!nut || nut.dataset.node === 'root') { boChon(); return; }
            // Bấm lại đúng nút đang chọn ⇒ bỏ chọn (như bật/tắt), đỡ phải tìm chỗ trống để bấm.
            if (nut.classList.contains('is-active')) { boChon(); return; }
            chon(nut.dataset.node, true);
        });

        // Bàn phím trên các nút (role="button" + tabindex="0" nên phải tự xử lý Enter/Space).
        svg.addEventListener('keydown', function (e) {
            const nut = e.target.closest('.mm-node[data-node]');
            if (!nut) return;
            if (e.key === 'Enter' || e.key === ' ') {
                e.preventDefault();
                chon(nut.dataset.node, true);
            }
        });

        document.addEventListener('keydown', function (e) {
            if (e.key === 'Escape' && svg.classList.contains('has-focus')) boChon();
        });

        // ② Từ danh sách sang hình. Bắt ở mức danh sách (ủy quyền sự kiện) thay vì gắn cho từng mục.
        const danhSach = goc.querySelector('.mm-list');
        if (danhSach) {
            const theoMuc = function (e) {
                const muc = e.target.closest('li[data-node]');
                if (muc) chon(muc.dataset.node, false);
            };
            danhSach.addEventListener('mouseover', theoMuc);
            danhSach.addEventListener('focusin', theoMuc);
            danhSach.addEventListener('mouseleave', boChon);
        }

        // ③ Thu phóng.
        let mucHienTai = 0;
        function datMuc(moi) {
            mucHienTai = Math.max(0, Math.min(MUC_PHONG.length - 1, moi));
            svg.classList.remove.apply(svg.classList, MUC_PHONG);
            svg.classList.add(MUC_PHONG[mucHienTai]);
            goc.querySelectorAll('[data-mm-zoom]').forEach(function (n) {
                const loai = n.dataset.mmZoom;
                n.disabled = (loai === 'in' && mucHienTai === MUC_PHONG.length - 1)
                          || (loai === 'out' && mucHienTai === 0)
                          || (loai === 'fit' && mucHienTai === 0);
            });
            // Phóng to thì cuộn về giữa khung — gốc sơ đồ nằm ở giữa, không để người dùng lạc ở góc trái.
            if (khung) {
                requestAnimationFrame(function () {
                    khung.scrollLeft = (khung.scrollWidth - khung.clientWidth) / 2;
                    khung.scrollTop = (khung.scrollHeight - khung.clientHeight) / 2;
                });
            }
        }
        goc.addEventListener('click', function (e) {
            const nut = e.target.closest('[data-mm-zoom]');
            if (!nut) return;
            const loai = nut.dataset.mmZoom;
            datMuc(loai === 'in' ? mucHienTai + 1 : loai === 'out' ? mucHienTai - 1 : 0);
        });
        datMuc(0);

        // In / lưu PDF. Nút nằm ở đầu trang (ngoài khối sơ đồ) nên nghe ở document. Trước khi in: bỏ
        // chọn và về mức "vừa khung", để bản in là TOÀN CẢNH chứ không phải một góc đang phóng to.
        // Phần trình bày khi in (ẩn thanh điều hướng, hình chiếm trọn trang) nằm ở @media print.
        document.addEventListener('click', function (e) {
            if (!e.target.closest('[data-mm-print]')) return;
            boChon();
            datMuc(0);
            window.print();
        });
    }

    if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', khoiDong);
    else khoiDong();
})();
