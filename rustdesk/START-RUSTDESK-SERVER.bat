@echo off
title RustDesk Server
cd /d C:\ADMIN\rustdesk\x86_64
start "RustDesk hbbs" hbbs.exe -r 192.168.10.172:21117
start "RustDesk hbbr" hbbr.exe
echo RustDesk server started (hbbs + hbbr).
echo Public key will be in C:\ADMIN\rustdesk\x86_64\id_ed25519.pub
pause
