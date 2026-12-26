@echo off
title Tabletop Casino practice server
cd /d "%~dp0server"
if not exist node_modules call npm install
echo Leave this window open while you play. Close it to stop the server.
call npm run local
pause
