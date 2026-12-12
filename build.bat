@echo off
rem Builds RoTrap.exe with the C# compiler that ships inside Windows.
cd /d "%~dp0"
if not exist dist mkdir dist
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
"%CSC%" /nologo /target:winexe /optimize+ /win32icon:rotrap.ico /out:dist\RoTrap.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Net.Http.dll /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll src\*.cs
pause
