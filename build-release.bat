@echo off
rem Builds, tests and publishes the suite to .\release. Extra options are passed to publish.ps1.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0publish.ps1" %*
exit /b %ERRORLEVEL%
