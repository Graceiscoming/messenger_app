@echo off
setlocal
REM Start the whole Messenger App (db, api, web, pgadmin) with Docker Compose.
cd /d "%~dp0"

docker info >nul 2>&1
if errorlevel 1 (
  echo [!] Docker is not running. Open Docker Desktop, wait until it says "Engine running", then run start.bat again.
  pause
  exit /b 1
)

if not exist ".env" (
  copy ".env.example" ".env" >nul
  echo [!] Created .env from .env.example.
  echo     Set DB_PASSWORD and JWT_KEY ^(at least 32 characters^) in .env, save it, then run start.bat again.
  notepad ".env"
  pause
  exit /b 1
)

echo Starting Messenger App... the first build can take a few minutes.
docker compose up -d --build
if errorlevel 1 (
  echo [!] docker compose failed. Check the messages above ^(a port such as 80, 5432 or 5050 may already be in use^).
  pause
  exit /b 1
)

echo.
docker compose ps
echo.
echo App:     http://localhost
echo pgAdmin: http://localhost:5050
ping -n 6 127.0.0.1 >nul
start "" http://localhost
pause
