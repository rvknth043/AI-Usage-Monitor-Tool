@echo off
setlocal
echo ============================================
echo  AI Usage Tracker - Python Setup
echo ============================================
echo.

set PYTHON_CMD=

where py >nul 2>nul
if %ERRORLEVEL%==0 (
    set PYTHON_CMD=py -3
    goto :found_python
)

where python >nul 2>nul
if %ERRORLEVEL%==0 (
    set PYTHON_CMD=python
    goto :found_python
)

where python3 >nul 2>nul
if %ERRORLEVEL%==0 (
    set PYTHON_CMD=python3
    goto :found_python
)

for /d %%D in ("%LOCALAPPDATA%\Programs\Python\Python3*") do (
    if exist "%%~fD\python.exe" (
        set "PYTHON_CMD=%%~fD\python.exe"
        goto :found_python
    )
)

for /d %%D in ("C:\Program Files\Python3*") do (
    if exist "%%~fD\python.exe" (
        set "PYTHON_CMD=%%~fD\python.exe"
        goto :found_python
    )
)

echo Python was not found on PATH or in common install folders.
echo.
echo Please install Python 3.10+ or set the Python executable path in the app Settings page.
pause
exit /b 1

:found_python
echo Using Python: %PYTHON_CMD%
%PYTHON_CMD% --version
echo.
echo Ensuring pip is available...
%PYTHON_CMD% -m ensurepip --upgrade
echo.
echo Installing required Python packages...
%PYTHON_CMD% -m pip install --upgrade pip
%PYTHON_CMD% -m pip install -r requirements.txt

if not %ERRORLEVEL%==0 (
    echo.
    echo Setup failed. Try running this file again as your normal user, or set Python path in Settings.
    pause
    exit /b 1
)

echo.
echo Setup complete. You can now start AI Usage Tracker.
pause
