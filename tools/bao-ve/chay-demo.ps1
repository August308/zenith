# 🆕 (2026-10-21, đợt 25) CHẠY ZENITH VỚI QDRANT TRÊN MÁY — một lệnh cho buổi bảo vệ.
#
# Cách chạy (PowerShell, đứng ở thư mục ZenithFinal):
#     powershell -ExecutionPolicy Bypass -File tools\bao-ve\chay-demo.ps1
#
# Script KHÔNG sửa appsettings.json (tệp đó chứa khoá thật). Nó chỉ đặt BIẾN MÔI TRƯỜNG cho đúng
# phiên chạy này: ASP.NET Core đọc biến môi trường SAU appsettings.json, nên Qdrant:Host... ở đây
# thắng giá trị cloud trong tệp. Đóng cửa sổ là mọi thứ trở lại như cũ.

$ErrorActionPreference = 'Stop'
$goc = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)   # thư mục ZenithFinal
Set-Location $goc

# 1. Docker có chạy không? Không có thì dừng sớm với lời nhắn dễ hiểu, thay vì lỗi kết nối khó đọc.
docker info *> $null
if ($LASTEXITCODE -ne 0) {
    Write-Host "Docker Desktop chưa chạy. Mở Docker Desktop, đợi biểu tượng cá voi đứng yên rồi chạy lại." -ForegroundColor Red
    exit 1
}

# 2. Bật Qdrant (lần đầu sẽ tải ảnh khoảng 70 MB).
Write-Host "Đang bật Qdrant trên máy..." -ForegroundColor Cyan
docker compose up -d qdrant
if ($LASTEXITCODE -ne 0) { Write-Host "Không bật được Qdrant." -ForegroundColor Red; exit 1 }

# 3. Đợi Qdrant sẵn sàng (tối đa 30 giây) — hỏi cổng REST cho tới khi trả lời.
$sanSang = $false
for ($i = 0; $i -lt 30; $i++) {
    try { Invoke-WebRequest -UseBasicParsing -TimeoutSec 2 http://localhost:6333/readyz | Out-Null; $sanSang = $true; break }
    catch { Start-Sleep -Seconds 1 }
}
if (-not $sanSang) { Write-Host "Qdrant chưa trả lời sau 30 giây — xem: docker logs zenith-qdrant" -ForegroundColor Red; exit 1 }
Write-Host "Qdrant đã sẵn sàng." -ForegroundColor Green

# 4. Trỏ Zenith vào Qdrant cục bộ cho riêng phiên này (gRPC 6334, không HTTPS, không khoá).
$env:Qdrant__Host  = 'localhost'
$env:Qdrant__Port  = '6334'
$env:Qdrant__Https = 'false'
$env:Qdrant__ApiKey = ''

Write-Host ""
Write-Host "LẦN ĐẦU dùng Qdrant cục bộ: kho vector đang RỖNG." -ForegroundColor Yellow
Write-Host "Đăng nhập -> Tài liệu -> bấm 'Xử lý lại tất cả' (mỗi tài khoản có tài liệu đều làm một lần)." -ForegroundColor Yellow
Write-Host ""

# 5. Chạy web.
dotnet run --project Zenith.Web
