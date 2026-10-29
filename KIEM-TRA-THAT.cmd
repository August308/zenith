@echo off
rem 🆕 (2026-10-25, đợt 29) KIỂM TRA THẬT — bấm đúp tệp này là chạy đủ ba bước build → migrate → test.
rem
rem VÌ SAO có tệp này: từ đợt 25 tới 28, mã chỉ được kiểm bằng công cụ thay thế (Python, tree-sitter) vì máy
rem làm việc của Claude không có .NET SDK. Một lần chạy thật bắt được những lỗi mà không công cụ nào thay
rem được (Razor, DI, migration). Kết quả ghi ra bốn tệp log-*.txt ở thư mục gốc để Claude đọc lại được.
rem Tệp này KHÔNG đụng tới appsettings*.json.
chcp 65001 >nul
cd /d "%~dp0"
rem Chạy nhầm bản sao ở chỗ khác (ví dụ bấm thẳng từ khung chat) thì vẫn nhảy về đúng thư mục dự án.
if not exist "Zenith.sln" cd /d "C:\Users\August\Downloads\ĐỒ ÁN\Zenith-skeleton-final\ZenithFinal"
if not exist "Zenith.sln" (
  echo Khong tim thay Zenith.sln - hay mo tep nay trong thu muc ZenithFinal.
  pause
  exit /b 1
)
echo Thu muc: %CD%

echo [1/4] dotnet build ...
dotnet build > log-build.txt 2>&1
rem 🔧 (25/10) Build đỏ thì dừng: các bước sau chạy --no-build sẽ dùng bản dựng CŨ và báo xanh giả.
if errorlevel 1 ( echo     ma thoat 1 >> log-build.txt & echo BUILD LOI - dung lai. Nhan "xong" cho Claude doc log. & pause & exit /b 1 )
echo     ma thoat 0 >> log-build.txt

echo [2/4] dotnet ef database update ...
dotnet ef database update --project Zenith.Infrastructure --startup-project Zenith.Web --no-build > log-ef.txt 2>&1
echo     ma thoat %ERRORLEVEL% >> log-ef.txt

echo [3/4] kiem migration co khop mo hinh khong ...
dotnet ef migrations has-pending-model-changes --project Zenith.Infrastructure --startup-project Zenith.Web --no-build > log-ef-model.txt 2>&1
echo     ma thoat %ERRORLEVEL% >> log-ef-model.txt

echo [4/4] dotnet test ...
dotnet test --no-build > log-test.txt 2>&1
echo     ma thoat %ERRORLEVEL% >> log-test.txt

echo.
echo Xong. Quay lai Claude va nhan "xong".
pause
