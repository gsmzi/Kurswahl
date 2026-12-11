@echo off
rem Richtet das Programm auf vrwapp01 ein. Den Ordner vorher auf den Server kopieren (z. B. Desktop).
rem Ohne Klammerbloecke: exit /b gibt seinen Code darin nicht zuverlaessig an den Aufrufer weiter.
fltmc >nul 2>&1
if not errorlevel 1 goto admin
echo Administratorrechte werden angefordert ...
rem Als Umgebungsvariablen, damit Hochkommas und Anfuehrungszeichen nicht stoeren.
set "GSM_SELBST=%~f0"
set "GSM_ARGUMENTE=%*"
powershell.exe -NoProfile -Command "try { $p = Start-Process -FilePath $env:ComSpec -ArgumentList ('/c \"\"' + $env:GSM_SELBST + '\" ' + $env:GSM_ARGUMENTE + '\"') -Verb RunAs -Wait -PassThru -ErrorAction Stop; exit $p.ExitCode } catch { Write-Host $_.Exception.Message; exit 1 }"
exit /b %ERRORLEVEL%

:admin
set "PSModulePath="
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Einrichten.ps1" %*
set "CODE=%ERRORLEVEL%"
echo.
pause
exit /b %CODE%
