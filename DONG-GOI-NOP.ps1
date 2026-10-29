# 🆕 (2026-10-25, đợt 29) ĐÓNG GÓI BẢN NỘP — không bao giờ mang khoá thật theo.
#
# VÌ SAO: .gitignore chỉ chặn được Git. Nhưng đồ án thường được nộp bằng tệp .zip, và nén cả thư mục bằng
# tay là mang luôn appsettings.json (khoá OpenRouter có tính tiền, Cohere, Cloudinary, Qdrant, JWT) và
# appsettings.Admin.json (mật khẩu Admin). Tệp này chỉ chép những gì là MÃ NGUỒN, rồi QUÉT lại bản chép
# tìm thứ trông giống khoá — thấy là dừng, không tạo zip.
#
# Cách chạy: chuột phải tệp → "Run with PowerShell". Kết quả: nop-bai\Zenith-nop-<ngày>.zip
# Tệp này KHÔNG mở, KHÔNG sửa appsettings*.json của bạn — chỉ bỏ chúng ra khỏi bản chép.
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
if (-not (Test-Path 'Zenith.sln')) { Write-Host 'Khong tim thay Zenith.sln'; Read-Host 'Enter de dong'; exit 1 }

$ngay  = Get-Date -Format 'yyyy-MM-dd-HHmm'
$tam   = Join-Path $env:TEMP "zenith-nop-$ngay"
$dich  = Join-Path $PSScriptRoot "nop-bai\Zenith-nop-$ngay.zip"

# Thư mục và tệp KHÔNG bao giờ vào bản nộp.
$boThuMuc = @('bin','obj','.vs','.git','Logs','node_modules','TestResults','Claude outputs','nop-bai')
$boTep    = @('appsettings.json','appsettings.Development.json','appsettings.Production.json','appsettings.Admin.json','*.user','log*.txt','*.log','*.bak')

Write-Host "[1/3] Chep ma nguon vao thu muc tam ..."
$thuMucBo = ($boThuMuc | ForEach-Object { '/XD "' + $_ + '"' }) -join ' '
$tepBo    = ($boTep    | ForEach-Object { '/XF "' + $_ + '"' }) -join ' '
cmd /c "robocopy `"$PSScriptRoot`" `"$tam`" /E /NFL /NDL /NJH /NJS /NP $thuMucBo $tepBo" | Out-Null

Write-Host "[2/3] Quet tim khoa that ..."
# Mẫu của các loại khoá dự án dùng. appsettings.Example.json chỉ có placeholder nên không bị bắt.
$mau = @(
  'sk-or-v1-[0-9a-f]{20,}',            # OpenRouter
  'AIza[0-9A-Za-z_\-]{30,}',           # Google / Gemini
  '"(ApiKey|ApiSecret|Secret|Password)"\s*:\s*"(?!placeholder|YOUR_|<|\s*")[^"]{16,}"'
)
$nghi = Get-ChildItem -LiteralPath $tam -Recurse -File -Include *.json,*.cs,*.cshtml,*.js,*.md,*.ps1,*.cmd,*.yml |
        Select-String -Pattern $mau -AllMatches
if ($nghi) {
  Write-Host ''
  Write-Host 'DUNG LAI: tim thay chuoi giong khoa that trong cac tep sau:' -ForegroundColor Red
  $nghi | ForEach-Object { Write-Host ('  ' + $_.Path.Replace($tam,'') + ':' + $_.LineNumber) }
  Write-Host 'Xoa khoa khoi cac tep do roi chay lai. Chua tao zip.'
  Remove-Item -LiteralPath $tam -Recurse -Force
  Read-Host 'Enter de dong'; exit 1
}

Write-Host "[3/3] Nen thanh zip ..."
New-Item -ItemType Directory -Force -Path (Split-Path $dich) | Out-Null
Compress-Archive -Path (Join-Path $tam '*') -DestinationPath $dich -Force
Remove-Item -LiteralPath $tam -Recurse -Force
Write-Host ''
Write-Host "Xong: $dich" -ForegroundColor Green
Write-Host 'Nguoi nhan: chep appsettings.Example.json thanh appsettings.json roi dien khoa cua ho.'
Read-Host 'Enter de dong'
