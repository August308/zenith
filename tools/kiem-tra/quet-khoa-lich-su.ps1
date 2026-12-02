# 🆕 (2026-11-30, đợt 46) QUÉT KHOÁ API TRONG TOÀN BỘ LỊCH SỬ GIT
#
# VÌ SAO: kho sắp chuyển sang CÔNG KHAI để giảng viên xem mã nguồn. .gitignore và DAY-LEN-GITHUB.cmd chỉ chặn được các tệp
# appsettings*.json ở lần commit SẮP TỚI; một khoá từng được viết vào bất kỳ tệp nào khác (tài liệu, script, test) ở một
# commit CŨ thì vẫn nằm trong lịch sử và ai clone kho cũng đọc được. Công khai rồi mới phát hiện thì phải đổi khoá ở mọi
# nhà cung cấp. Tệp này quét MỌI commit (git rev-list --all) và cả phần đã git add (--cached).
#
# Chỉ in "commit:đường dẫn" và tên loại khoá — KHÔNG BAO GIỜ in giá trị khoá ra màn hình hay ra log.
# Thoát 0 = sạch, 1 = có nghi vấn (DAY-LEN-GITHUB.cmd dừng, không push).
# Chuỗi thông báo viết không dấu: Windows PowerShell 5.1 trong cmd không chắc in đúng tiếng Việt có dấu.

$ErrorActionPreference = 'Continue'
Set-Location (Join-Path $PSScriptRoot '..\..')

# Mẫu khoá của đúng các nhà cung cấp Zenith dùng, cộng vài dạng chung. Mẫu "JSON khoa" chỉ khớp giá trị ≥ 20 ký tự KHÔNG có
# khoảng trắng hay dấu chấm than — loại được các giá trị mẫu kiểu "your-32-char-random-secret-here!!!" và "…khoá …".
$mau = [ordered]@{
    'OpenRouter'   = 'sk-or-v1-[0-9a-fA-F]{20,}'
    'OpenAI'       = 'sk-[A-Za-z0-9]{32,}'
    'Google'       = 'AIza[0-9A-Za-z_-]{30,}'
    'Cloudinary'   = 'cloudinary://[0-9]+:[A-Za-z0-9_-]+@'
    'GitHub token' = 'gh[pousr]_[A-Za-z0-9]{30,}'
    'Khoa rieng'   = '-----BEGIN [A-Z ]*PRIVATE KEY-----'
    'JWT'          = 'eyJ[A-Za-z0-9_-]{10,}[.]eyJ[A-Za-z0-9_-]{10,}[.][A-Za-z0-9_-]{10,}'
    'JSON khoa'    = '"(ApiKey|ApiSecret|Secret|Password|Token)"[[:space:]]*:[[:space:]]*"[A-Za-z0-9_./+=:-]{20,}"'
}

$commits = @(git rev-list --all)
Write-Host ("Quet {0} commit + phan da git add ..." -f $commits.Count)

$thay = New-Object System.Collections.Generic.List[string]
foreach ($ten in $mau.Keys) {
    $re = $mau[$ten]
    $dong = @()
    # -l: chỉ in tên tệp (dạng sha:đường-dẫn với lịch sử) — không in dòng chứa khoá. -I: bỏ tệp nhị phân.
    if ($commits.Count -gt 0) { $dong += @(git grep -I -l -E -e $re @commits 2>$null) }
    $dong += @(git grep -I -l -E --cached -e $re 2>$null | ForEach-Object { "da-git-add:$_" })
    foreach ($d in ($dong | Where-Object { $_ } | Sort-Object -Unique)) {
        $p = $d.IndexOf(':')
        $sha = $d.Substring(0, $p); $tep = $d.Substring($p + 1)
        if ($sha.Length -ge 7 -and $sha -ne 'da-git-add') { $sha = $sha.Substring(0, 7) }
        $thay.Add(("{0,-13} {1}  {2}" -f $ten, $sha, $tep))
    }
}

if ($thay.Count -eq 0) {
    Write-Host 'SACH: khong thay khoa API nao trong lich su git.'
    exit 0
}
Write-Host ''
Write-Host 'CO NGHI VAN KHOA API (chi in vi tri, khong in gia tri):'
$thay | Sort-Object -Unique | ForEach-Object { Write-Host ('  ' + $_) }
Write-Host ''
Write-Host 'Mo tung tep o tren de xem. Neu la khoa THAT: doi khoa o nha cung cap TRUOC, roi moi cong khai kho.'
exit 1
