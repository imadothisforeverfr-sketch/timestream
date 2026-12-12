@echo off
rem Rebuilds RivalsCompanion.exe with the C# compiler that ships with Windows (.NET Framework 4).
set FW=C:\Windows\Microsoft.NET\Framework64\v4.0.30319
cd /d "%~dp0.."
"%FW%\csc.exe" /nologo /target:winexe /optimize+ /out:Timestream.exe /win32manifest:src\app.manifest /win32icon:src\app.ico /r:"%FW%\WPF\PresentationFramework.dll" /r:"%FW%\WPF\PresentationCore.dll" /r:"%FW%\WPF\WindowsBase.dll" /r:"%FW%\System.Xaml.dll" /r:"%FW%\System.Web.Extensions.dll" /r:System.Core.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll src\RivalsCompanion.cs
