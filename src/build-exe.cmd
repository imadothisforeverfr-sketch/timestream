@echo off
rem Rebuilds RivalsCompanion.exe with the C# compiler that ships with Windows (.NET Framework 4).
set FW=C:\Windows\Microsoft.NET\Framework64\v4.0.30319
cd /d "%~dp0.."
set WM=
for /d %%d in ("%ProgramFiles(x86)%\Windows Kits\10\UnionMetadata\10.*") do if exist "%%d\Windows.winmd" set "WM=%%d\Windows.winmd"
if "%WM%"=="" echo Windows SDK (UnionMetadata\Windows.winmd) not found & exit /b 1
"%FW%\csc.exe" /nologo /target:winexe /optimize+ /out:Timestream.exe /win32manifest:src\app.manifest /win32icon:src\app.ico /resource:data\creators.json,creators.json /resource:data\season.json,season.json /r:"%FW%\WPF\PresentationFramework.dll" /r:"%FW%\WPF\PresentationCore.dll" /r:"%FW%\WPF\WindowsBase.dll" /r:"%FW%\System.Xaml.dll" /r:"%FW%\System.Web.Extensions.dll" /r:System.Core.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:"%WM%" /r:"%FW%\System.Runtime.WindowsRuntime.dll" /r:"%FW%\System.Runtime.dll" src\RivalsCompanion.cs src\ScreenReader.cs src\MatchReader.cs src\Matchup.cs src\GuideText.cs src\LiveMatch.cs src\BrowserBridge.cs src\HomePage.cs src\MapsPage.cs src\Impact.cs src\ProfTrack.cs src\Wrapped.cs src\RankedImpact.cs src\Coach165.cs src\Party.cs src\MatchHeroes.cs src\ReplayCompanion.cs src\ReplayEvents.cs src\Bundles.cs src\Polish169.cs src\Public1610.cs src\Ingest17.cs src\Engine17.cs src\Local17.cs src\Local20.cs src\Maps20.cs src\Fix201.cs src\Pass202.cs src\Capture202.cs src\Coach201.cs src\Pass204.cs src\Pass205.cs
