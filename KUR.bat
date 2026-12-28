@echo off
setlocal
title AutoCAD Asistan - Kurulum
set "KAYNAK=%~dp0AutocadAsistan.bundle"
set "HEDEF=%APPDATA%\Autodesk\ApplicationPlugins\AutocadAsistan.bundle"

if not exist "%KAYNAK%\Contents\AutocadAsistan.dll" goto eksik

tasklist /FI "IMAGENAME eq acad.exe" 2>nul | find /I "acad.exe" >nul
if not errorlevel 1 goto acik

rem Once yan klasore kopyala; eski surum ancak kopya tamamsa kalkar
if exist "%HEDEF%.yeni" rmdir /S /Q "%HEDEF%.yeni"
xcopy "%KAYNAK%" "%HEDEF%.yeni" /E /I /Y /Q >nul
if errorlevel 1 goto olmadi
if not exist "%HEDEF%.yeni\Contents\AutocadAsistan.dll" goto olmadi

rem Onceki kurulum yarida kaldiysa elde yalnizca .eski olabilir: hedef yoksa onu geri al
if not exist "%HEDEF%" if exist "%HEDEF%.eski" move "%HEDEF%.eski" "%HEDEF%" >nul
if exist "%HEDEF%.eski" rmdir /S /Q "%HEDEF%.eski"
if exist "%HEDEF%.eski" goto kilitli
if not exist "%HEDEF%" goto tasi
move "%HEDEF%" "%HEDEF%.eski" >nul 2>nul
if errorlevel 1 goto kilitli
:tasi
move "%HEDEF%.yeni" "%HEDEF%" >nul 2>nul
if errorlevel 1 goto geri
if exist "%HEDEF%.eski" rmdir /S /Q "%HEDEF%.eski" 2>nul
powershell -NoProfile -Command "Get-ChildItem -LiteralPath $env:HEDEF -Recurse -File | Unblock-File" >nul 2>nul

echo.
echo  Kurulum tamam.
echo.
echo  Simdi AutoCAD 2027'yi ac ve yeni bir cizim baslat.
echo  Asistan paneli sagda kendiliginden acilir.
echo  Acilmazsa komut satirina ASISTAN yazip Enter'a bas.
echo.
echo  AutoCAD guvenlik uyarisi gosterirse "Always Load" sec.
echo.
pause
exit /b 0

:acik
echo.
echo  AutoCAD acik gorunuyor. Cizimini kaydet, AutoCAD'i kapat
echo  ve KUR.bat dosyasini yeniden calistir.
echo.
pause
exit /b 1

:eksik
echo.
echo  AutocadAsistan.bundle klasoru bulunamadi.
echo  KUR.bat, bu klasorle ayni yerde durmali.
echo.
pause
exit /b 1

:olmadi
echo.
echo  Dosyalar kopyalanamadi. Hedef klasor:
echo  %HEDEF%
echo.
pause
exit /b 1

:geri
if exist "%HEDEF%.eski" if not exist "%HEDEF%" move "%HEDEF%.eski" "%HEDEF%" >nul
:kilitli
if exist "%HEDEF%.yeni" rmdir /S /Q "%HEDEF%.yeni"
echo.
echo  Eski surum degistirilemedi: dosyalari baska bir program kullaniyor.
echo  AutoCAD'i ve acik klasor pencerelerini kapat, olmazsa bilgisayari
echo  yeniden baslat, sonra KUR.bat dosyasini bir daha calistir.
echo.
pause
exit /b 1
