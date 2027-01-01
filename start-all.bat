@echo off
setlocal

set "ROOT=%~dp0"
if "%ROOT:~-1%"=="\" set "ROOT=%ROOT:~0,-1%"

echo ==================================================
echo   Project Compliance Intelligence - Starting All
echo ==================================================
echo.

if not exist "%ROOT%\.env" (
    echo [WARNING] .env file not found in project root.
    echo Copy .env.example to .env and configure your settings first.
    echo.
)

REM 1. PostgreSQL (portable local instance on port 55432)
if exist "%ROOT%\.local\pgsql\bin\pg_ctl.exe" (
    "%ROOT%\.local\pgsql\bin\pg_isready.exe" -h 127.0.0.1 -p 55432 >nul 2>&1
    if errorlevel 1 (
        echo [1/4] Starting PostgreSQL on port 55432...
        "%ROOT%\.local\pgsql\bin\pg_ctl.exe" -D "%ROOT%\.local\pgdata" -l "%ROOT%\.local\pg.log" start
        timeout /t 3 /nobreak >nul
    ) else (
        echo [1/4] PostgreSQL is already running on port 55432.
    )
) else (
    echo [1/4] Local PostgreSQL not found in .local\pgsql - assuming external Postgres is running.
)

REM 2. Python Document Intelligence Service (port 8000)
echo [2/4] Starting Document Intelligence service on http://127.0.0.1:8000 ...
start "PCI - Doc Intelligence (8000)" /D "%ROOT%\services\document-intelligence" cmd /k ".venv\Scripts\python.exe -m uvicorn app.main:app --host 127.0.0.1 --port 8000"

REM 3. ASP.NET Core Web API (port 5050)
echo [3/4] Starting ASP.NET Core API on http://localhost:5050 ...
start "PCI - API (5050)" /D "%ROOT%\services\api" cmd /k "dotnet run --project src\PCI.Api --launch-profile http"

REM 4. Next.js Web Frontend (port 3000)
echo [4/4] Starting Next.js Web app on http://localhost:3000 ...
start "PCI - Web (3000)" /D "%ROOT%\apps\web" cmd /k "npm run dev"

echo.
echo All services launched in separate windows:
echo   - Frontend:         http://localhost:3000
echo   - API (Swagger):    http://localhost:5050/swagger
echo   - Doc Intelligence: http://127.0.0.1:8000/health
echo   - PostgreSQL:       127.0.0.1:55432
echo.
echo To stop PostgreSQL later:
echo   "%ROOT%\.local\pgsql\bin\pg_ctl.exe" -D "%ROOT%\.local\pgdata" stop
echo.
pause
