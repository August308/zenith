@echo off
rem 🆕 (2026-12-22, đợt 56) CHẠY TEST — bấm đúp để build + chạy toàn bộ test, KHÔNG đụng cơ sở dữ liệu, KHÔNG push.
rem
rem VÌ SAO có tệp này: KIEM-TRA-THAT.cmd còn chạy "dotnet ef database update" vào CSDL thật, DAY-LEN-GITHUB.cmd thì push
rem khi xanh. Khi chỉ muốn biết mã trên máy còn xanh không (ví dụ ngay sau khi Claude ghi tệp mới), dùng tệp này.
rem Kết quả ghi ra log-build.txt và log-test.txt ở thư mục gốc để Claude đọc lại; dòng cuối log-test.txt là "KET THUC".
chcp 65001 >nul
cd /d "%~dp0"
if not exist "Zenith.sln" cd /d "C:\Users\August\Downloads\ĐỒ ÁN\Zenith-skeleton-final\ZenithFinal"
if not exist "Zenith.sln" ( echo Khong tim thay Zenith.sln - hay mo tep nay trong thu muc ZenithFinal. & pause & exit /b 1 )
echo Thu muc: %CD%
rem Cùng chốt chạy chồng như DAY-LEN-GITHUB.cmd: testhost đang giữ DLL thì build sẽ báo MSB3027 trông như lỗi code.
tasklist /fi "imagename eq testhost.exe" 2>nul | findstr /i "testhost.exe" >nul
if not errorlevel 1 ( echo DANG CO TIEN TRINH TEST KHAC CHAY - testhost.exe. Doi no xong roi chay lai. & pause & exit /b 1 )
echo bat dau %DATE% %TIME% > log-test.txt

echo [1/2] dotnet build ...
dotnet build > log-build.txt 2>&1
if errorlevel 1 ( echo BUILD LOI - xem log-build.txt & echo BUILD LOI >> log-test.txt & echo KET THUC >> log-test.txt & pause & exit /b 1 )
echo     ma thoat 0 >> log-build.txt

echo [2/2] dotnet test ... (khoang 5-7 phut)
dotnet test --no-build >> log-test.txt 2>&1
echo     ma thoat %ERRORLEVEL% >> log-test.txt
findstr /c:"Passed!" /c:"Failed!" log-test.txt
echo KET THUC >> log-test.txt

echo.
echo Xong. Quay lai Claude va nhan "xong".
pause
