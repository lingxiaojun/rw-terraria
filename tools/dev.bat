@echo off
chcp 65001 >nul
title 雨世界泰拉 开发工具
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0build.ps1" -Start %*
if errorlevel 1 pause
