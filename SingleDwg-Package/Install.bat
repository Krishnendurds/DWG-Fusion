@echo off
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Install.ps1" %*
echo.
echo Restart Revit, then look for RDS Tool ^> Export ^> DWG.
pause

