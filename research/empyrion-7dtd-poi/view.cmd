@echo off
rem Double-click to open the Empyrion and 7 Days to Die place inspector. Close this window to stop it.
rem Reads the games from Z:\Steam unless EMPYRION_DIR and SDTD_DIR say otherwise.
start "" /b cmd /c "timeout /t 3 /nobreak >nul & start http://127.0.0.1:8770/"
python "%~dp0inspector.py"
pause
