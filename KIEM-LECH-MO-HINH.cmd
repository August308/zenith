@echo off
rem 🆕 (2026-10-25, đợt 29) TÌM CHỖ LỆCH giữa mô hình EF và snapshot viết tay.
rem
rem VÌ SAO: "has-pending-model-changes" chỉ nói CÓ lệch, không nói lệch ở đâu. Cách chắc nhất để biết là cho
rem EF tự sinh thử một migration rồi đọc nó: phần Up() chính là danh sách chỗ lệch. Tệp này sinh thử vào
rem thư mục tạm, chép kết quả ra log-lech-*.txt, rồi XOÁ migration thử và TRẢ snapshot về bản cũ —
rem dự án và cơ sở dữ liệu không đổi gì. Không đụng tới appsettings*.json.
chcp 65001 >nul
cd /d "%~dp0"
if not exist "Zenith.sln" cd /d "C:\Users\August\Downloads\ĐỒ ÁN\Zenith-skeleton-final\ZenithFinal"
if not exist "Zenith.sln" (
  echo Khong tim thay Zenith.sln - hay mo tep nay trong thu muc ZenithFinal.
  pause
  exit /b 1
)
echo Thu muc: %CD%

echo [1/3] dotnet build (doi het, dung bam Ctrl+C) ...
dotnet build > log-build.txt 2>&1
echo     ma thoat %ERRORLEVEL% >> log-build.txt

echo [2/3] sinh thu migration de xem cho lech ...
set SNAP=Zenith.Infrastructure\Migrations\AppDbContextModelSnapshot.cs
copy /y "%SNAP%" "%TEMP%\zenith-snapshot.bak" >nul
dotnet ef migrations add ZzKiemTraLech --project Zenith.Infrastructure --startup-project Zenith.Web --no-build --output-dir Migrations\_lech > log-lech.txt 2>&1
echo     ma thoat %ERRORLEVEL% >> log-lech.txt
for %%f in (Zenith.Infrastructure\Migrations\_lech\*_ZzKiemTraLech.cs) do copy /y "%%f" log-lech-migration.txt >nul
fc /n "%TEMP%\zenith-snapshot.bak" "%SNAP%" > log-lech-snapshot.txt 2>&1
if exist Zenith.Infrastructure\Migrations\_lech\AppDbContextModelSnapshot.cs fc /n "%TEMP%\zenith-snapshot.bak" Zenith.Infrastructure\Migrations\_lech\AppDbContextModelSnapshot.cs >> log-lech-snapshot.txt 2>&1

echo [3/3] don dep: xoa migration thu, tra snapshot ve ban cu ...
rmdir /s /q Zenith.Infrastructure\Migrations\_lech 2>nul
copy /y "%TEMP%\zenith-snapshot.bak" "%SNAP%" >nul

echo.
echo Xong. Quay lai Claude va nhan "xong".
pause
