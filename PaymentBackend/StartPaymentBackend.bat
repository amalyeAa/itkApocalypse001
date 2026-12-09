@echo off
cd /d "%~dp0"
if not exist ".env" (
    echo [PERINGATAN] File .env belum ditemukan di PaymentBackend\.env!
    echo Silakan salin .env.example menjadi .env lalu isi MIDTRANS_SERVER_KEY dan MIDTRANS_CLIENT_KEY Sandbox Anda.
    echo.
)
echo Menjalankan ITK Apocalypse PaymentBackend di http://127.0.0.1:3001 ...
node server.js
pause
