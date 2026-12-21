@echo off
setlocal
cd /d "%~dp0"
set "PYTHONPATH=%LOCALAPPDATA%\OpusAgent-Android\libs"
py -3 -c "import segno, cryptography.x509, websockets.sync.client" >nul 2>&1
if errorlevel 1 (
    echo Preparando o pareamento do Alvis...
    py -3 -m pip install --disable-pip-version-check --only-binary=:all: --target "%PYTHONPATH%" "cryptography==51.0.1" "segno==1.6.6" "websockets==15.0.1"
    if errorlevel 1 goto failed
)
py -3 connect.py
if not errorlevel 1 exit /b 0
:failed
echo Verifique se o Python e o Alvis estao instalados neste PC.
pause
exit /b 1
