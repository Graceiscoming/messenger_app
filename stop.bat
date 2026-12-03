@echo off
setlocal
REM Stop the Messenger App. Accounts, messages and uploaded images are kept.
REM To wipe all data instead, run:  docker compose down -v
cd /d "%~dp0"

docker info >nul 2>&1
if errorlevel 1 (
  echo [!] Docker is not running, so the app is already stopped.
  pause
  exit /b 0
)

echo Stopping Messenger App...
docker compose down
echo.
echo Stopped. Your data is kept; run start.bat to start again.
pause
