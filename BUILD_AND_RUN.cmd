@echo off
setlocal
cd /d "%~dp0"
if exist "Smart 3D Converter.exe" goto run
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
 echo .NET Framework C# compiler not found. Enable .NET Framework 4.x on Windows.
 pause
 exit /b 1
)
"%CSC%" /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Web.Extensions.dll /win32icon:SmartSPP.ico /resource:source\Painter.png,Painter.png /resource:source\ZBrush.png,ZBrush.png /out:"Smart 3D Converter.exe" "source\Design.cs" "source\SmartSPP.cs" "source\ZtlEngine.cs" "source\ZtlEngine2.cs" "source\AdaptiveZtl.cs" "source\Recovery.cs" "source\MultiYear.cs"
if errorlevel 1 (
 echo Build failed. Please send a screenshot of the errors.
 pause
 exit /b 1
)
:run
start "" "Smart 3D Converter.exe"
