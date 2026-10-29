# 🆕 (2026-10-21, đợt 25) ĐO ĐỘ PHỦ TEST (code coverage) — ra con số thật để đưa vào báo cáo.
#
# Cách chạy (PowerShell, đứng ở thư mục ZenithFinal):
#     powershell -ExecutionPolicy Bypass -File tools\bao-ve\do-phu-test.ps1
#
# Kết quả: TestResults\do-phu\Summary.txt (tóm tắt) và TestResults\do-phu\index.html (chi tiết
# từng tệp, mở bằng trình duyệt).
#
# Lưu ý khi trình bày: bộ test chỉ tham chiếu tầng Application (nơi đặt toàn bộ thuật toán thuần),
# nên con số là độ phủ CỦA TẦNG APPLICATION — nói rõ điều đó, đừng gọi là độ phủ toàn hệ thống.

$ErrorActionPreference = 'Stop'
$goc = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Set-Location $goc

$thuMuc = Join-Path $goc 'TestResults'
if (Test-Path (Join-Path $thuMuc 'tho')) { Remove-Item -Recurse -Force (Join-Path $thuMuc 'tho') }

# 1. Chạy test kèm bộ thu độ phủ coverlet (gói coverlet.collector đã có sẵn trong dự án test).
dotnet test Zenith.Application.Tests --collect:"XPlat Code Coverage" --results-directory (Join-Path $thuMuc 'tho')
if ($LASTEXITCODE -ne 0) { Write-Host "Có test hỏng — sửa trước rồi mới đo độ phủ." -ForegroundColor Red; exit 1 }

# 2. Cài công cụ dựng báo cáo nếu máy chưa có (chỉ lần đầu).
if (-not (Get-Command reportgenerator -ErrorAction SilentlyContinue)) {
    dotnet tool install -g dotnet-reportgenerator-globaltool
    $env:PATH += ";$env:USERPROFILE\.dotnet\tools"
}

# 3. Dựng báo cáo, CHỈ tính hai dự án mã nguồn (bỏ chính dự án test ra khỏi mẫu số).
reportgenerator "-reports:$thuMuc\tho\**\coverage.cobertura.xml" "-targetdir:$thuMuc\do-phu" `
    "-reporttypes:Html;TextSummary" "-assemblyfilters:+Zenith.Application;+Zenith.Domain"

Get-Content (Join-Path $thuMuc 'do-phu\Summary.txt') | Select-Object -First 20
