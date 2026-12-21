@echo off
setlocal
cd /d "%~dp0"
set "CSC=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" exit /b 2
"%CSC%" /nologo /target:winexe /platform:x64 /optimize+ /debug- /codepage:65001 /utf8output /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:Microsoft.CSharp.dll /resource:CLIENT.json,CLIENT.json /resource:Aurora.jpg,Aurora.jpg /win32icon:Aurora.ico /out:HeroesArena-Download.exe Download.cs
exit /b %errorlevel%
