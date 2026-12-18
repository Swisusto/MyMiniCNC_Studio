@echo off
cd /d "%~dp0"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /platform:anycpu /reference:System.Windows.Forms.dll /out:MyMiniCNC-Studio.exe Studio.cs