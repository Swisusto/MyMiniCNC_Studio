@echo off
cd /d "%~dp0"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /reference:"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\WPF\PresentationCore.dll" /reference:"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\WPF\WindowsBase.dll" /platform:anycpu /codepage:65001 /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Xml.dll /win32icon:media\studio.ico /out:MyMiniCNC-Studio.exe Studio.cs AssemblyInfo.cs
