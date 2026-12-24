// 🆕 (2026-12-22, đợt 56) Bị chặn vì HẾT HẠN MỨC thì mọi nút gọi AI bằng JavaScript phải hiện ĐÚNG lý do máy chủ gửi về.
//
// Vì sao có tệp này: máy chủ trả 429 theo hai định dạng — JSON có "message" (hết token / hết lượt trong ngày, xem
// ZenithControllerBase.TuChoiVuotHanMuc) và văn bản trần (giới hạn theo phút, xem OnRejected trong Program.cs). Trang chat
// đọc được cả hai từ đợt 23, nhưng nút "Giảng câu sai" đọc data.error, nút "Phân tích hiểu nhầm" đọc data.text ⇒ người
// hết token chỉ thấy "Chưa giảng được câu này", và bấm hơi nhanh thì bị báo "Mất kết nối". Test C# không thấy được lỗi
// này vì nó nằm ở phía trình duyệt.
//
// Cách làm: cắt ĐÚNG đoạn mã đang chạy trong trang (không chép lại), chạy với DOM tối thiểu và một fetch giả.
// Chạy: node tools/kiem-tra/hanmuc_js_test.mjs
import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const goc = join(dirname(fileURLToPath(import.meta.url)), '..', '..');
const doc = p => readFileSync(join(goc, p), 'utf8');

/** Hàm cấp ngoài cùng của zenith.js: từ dòng khai báo tới dấu "}" đứng đầu dòng. Không đếm ngoặc — chuỗi '{' trong mã làm đếm sai. */
function catHam(nguon, mo) {
    const i = nguon.indexOf(mo);
    const k = nguon.indexOf('\n}\n', i);
    if (i < 0 || k < 0) throw new Error('Không tìm thấy hàm: ' + mo);
    return nguon.slice(i, k + 2);
}

/** IIFE chứa chuỗi `dau` trong một trang Razor: từ "(function () {" gần nhất phía trước tới "})();" CÙNG mức thụt lề. */
function catIife(nguon, dau) {
    const j = nguon.indexOf(dau);
    if (j < 0) throw new Error('Không tìm thấy: ' + dau);
    const i = nguon.lastIndexOf('(function () {', j);
    const le = nguon.slice(nguon.lastIndexOf('\n', i) + 1, i);
    const dong = '\n' + le + '})();';
    const k = nguon.indexOf(dong, j);
    if (k < 0) throw new Error('Không thấy chỗ đóng của đoạn mã quanh: ' + dau);
    return nguon.slice(i, k + dong.length);
}

const zenith = doc('Zenith.Web/wwwroot/js/zenith.js');
const chung = [
    catHam(zenith, 'function layTokenChongCsrf()'),
    catHam(zenith, 'async function zenithFetch('),
    catHam(zenith, 'async function docThongBaoHanMuc('),
].join('\n');

function phanTu(chu = '') {
    const lop = new Set();
    return {
        textContent: chu, hidden: true, disabled: false, dataset: {}, nghe: {}, con: [], className: '',
        classList: {
            add: c => lop.add(c), remove: c => lop.delete(c), contains: c => lop.has(c),
            toggle: (c, bat) => (bat ? lop.add(c) : lop.delete(c)),
        },
        addEventListener(ten, f) { this.nghe[ten] = f; },
        appendChild(x) { this.con.push(x); }, remove() { this.daXoa = true; },
    };
}

const CHU_HET_TOKEN = 'Bạn đã dùng hết token miễn phí của tuần này. Hồi lại lúc 00:00 thứ Hai, hoặc nạp thêm để dùng tiếp.';
const CHU_THEO_PHUT = 'Bạn thao tác hơi nhanh — vui lòng chờ khoảng một phút rồi thử lại.';
const PHAN_HOI = {
    'hết token (JSON)': { chu: CHU_HET_TOKEN, tao: () => new Response(
        JSON.stringify({ success: false, quota: true, tokens: true, topUpUrl: '/token', message: CHU_HET_TOKEN }),
        { status: 429, headers: { 'Content-Type': 'application/json', 'X-Zenith-Tokens': 'blocked' } }) },
    'quá nhanh trong phút (văn bản)': { chu: CHU_THEO_PHUT, tao: () => new Response(
        CHU_THEO_PHUT, { status: 429, headers: { 'Content-Type': 'text/plain; charset=utf-8' } }) },
};

/** Ba nút gọi AI không đi qua trang chat/gia sư. `dung` trả về [nút, ô kết quả] sau khi gắn sự kiện. */
const NUT = {
    'Giảng câu sai (Quiz/Result)': {
        ma: catIife(doc('Zenith.Web/Views/Quiz/Result.cshtml'), "getElementById('coach-root')"),
        dung() {
            const nut = phanTu('Giảng câu này'), o = phanTu(), khoi = phanTu(), g = phanTu();
            khoi.dataset.question = 'q'; g.dataset.attempt = 'a';
            khoi.querySelector = s => (s === '.td-coach-btn' ? nut : o);
            return { nut, o, theoId: { 'coach-root': g }, danhSach: { '.td-coach': [khoi] } };
        },
    },
    'Phân tích hiểu nhầm (Analysis)': {
        ma: catIife(doc('Zenith.Web/Views/Analysis/Index.cshtml'), 'getElementById("misconception-btn")'),
        dung() {
            const nut = phanTu('Phân tích'), o = phanTu();
            return { nut, o, theoId: { 'misconception-btn': nut, 'misconception-out': o }, danhSach: {} };
        },
    },
    'Nên bắt đầu từ đâu (Analysis)': {
        ma: catIife(doc('Zenith.Web/Views/Analysis/Index.cshtml'), 'getElementById("rootcause-btn")'),
        dung() {
            const nut = phanTu('Dò'), o = phanTu();
            return { nut, o, theoId: { 'rootcause-btn': nut, 'rootcause-out': o }, danhSach: {} };
        },
    },
};

let dat = 0, hong = 0;
for (const [tenNut, n] of Object.entries(NUT)) {
    for (const [tenPh, ph] of Object.entries(PHAN_HOI)) {
        const m = n.dung();
        const document = {
            getElementById: id => m.theoId[id] ?? null,
            querySelectorAll: s => m.danhSach[s] ?? [],
            querySelector: () => null,
            createElement: () => phanTu(),
            dispatchEvent() {},
        };
        new Function('document', 'window', 'fetch', 'CustomEvent', chung + '\n' + n.ma)(
            document, { location: { pathname: '/', search: '' } }, async () => ph.tao(), class { });
        await m.nut.nghe.click();
        const loi = [];
        if (m.o.textContent !== ph.chu) loi.push(`hiện "${m.o.textContent}" — phải là "${ph.chu}"`);
        if (m.nut.disabled) loi.push('nút vẫn bị khoá, không thử lại được');
        if (loi.length === 0) { dat++; console.log(`  ✓ ${tenNut} · ${tenPh}`); }
        else { hong++; console.log(`  ✗ ${tenNut} · ${tenPh}: ${loi.join('; ')}`); }
    }
}
console.log(`${dat} PASS, ${hong} FAIL`);
process.exit(hong ? 1 : 0);
