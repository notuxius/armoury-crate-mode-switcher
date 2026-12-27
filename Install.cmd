@echo off
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -STA -ExecutionPolicy Bypass -File "%~dp0Setup.ps1" %*
if "%errorlevel%"=="2" exit /b 2
if errorlevel 1 (
    echo Setup did not complete. See the error message above.
) else (
    echo Use the tray or any mode switch options you enabled.
    echo If you enabled the desktop submenu, select Show more options on Windows 11 if needed.
    echo Silent: Ctrl+Alt+Shift+S    Performance: Ctrl+Alt+Shift+P    Turbo: Ctrl+Alt+Shift+T
    echo Windows: Ctrl+Alt+Shift+W   Manual: Ctrl+Alt+Shift+M
    echo Each change shows a brief mode indicator. No admin or confirmation prompts.
)
pause
