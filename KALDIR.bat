@echo off
setlocal
title AutoCAD Asistan - Kaldirma
set "HEDEF=%APPDATA%\Autodesk\ApplicationPlugins\AutocadAsistan.bundle"

tasklist /FI "IMAGENAME eq acad.exe" 2>nul | find /I "acad.exe" >nul
if not errorlevel 1 goto acik

if exist "%HEDEF%" rmdir /S /Q "%HEDEF%"
echo.
if exist "%HEDEF%" (echo  Kaldirilamadi: %HEDEF%) else (echo  AutoCAD Asistan kaldirildi.)
echo.
pause
exit /b 0

:acik
echo.
echo  Once AutoCAD'i kapat, sonra KALDIR.bat dosyasini yeniden calistir.
echo.
pause
exit /b 1
