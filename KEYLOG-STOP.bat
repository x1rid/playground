@echo off
rem Stops the Stealth Keylogger (release + debug builds) and reports what was killed.
taskkill /im keylogger.exe /f >nul 2>&1 && echo [OK] keylogger.exe stopped || echo [--] keylogger.exe not running
taskkill /im keylogger_debug.exe /f >nul 2>&1 && echo [OK] keylogger_debug.exe stopped || echo [--] debug build not running
