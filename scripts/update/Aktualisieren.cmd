@echo off
rem Spielt das neueste Programmpaket aus dem Tauschordner ein. Protokoll: Updates\update-protokoll.txt
rem Der Block wird vor dem Start vollstaendig eingelesen; das Update darf diese Datei daher ersetzen.
(
  fltmc >nul 2>&1
  if errorlevel 1 (
    echo Administratorrechte werden angefordert ...
    rem Als Umgebungsvariablen, damit Hochkommas und Anfuehrungszeichen nicht stoeren.
    set "GSM_SELBST=%~f0"
    set "GSM_ARGUMENTE=%*"
    powershell.exe -NoProfile -Command "try { $p = Start-Process -FilePath $env:ComSpec -ArgumentList ('/c \"\"' + $env:GSM_SELBST + '\" ' + $env:GSM_ARGUMENTE + '\"') -Verb RunAs -Wait -PassThru -ErrorAction Stop; exit $p.ExitCode } catch { Write-Host $_.Exception.Message; exit 1 }"
    exit /b
  )
  rem Modulpfad einer evtl. aufrufenden PowerShell 7 nicht vererben.
  set "PSModulePath="
  powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0_Update\Update-GsmProgramm.ps1" -Stammordner "%~dp0." %*
  if errorlevel 2 (
    echo.
    echo Es gibt keine neuere Version.
    pause
    exit /b 2
  )
  if errorlevel 1 (
    echo.
    echo Aktualisierung NICHT durchgefuehrt. Einzelheiten stehen oben und in Updates\update-protokoll.txt
    pause
    exit /b 1
  )
  echo.
  echo Aktualisierung abgeschlossen.
  pause
  exit /b 0
)
