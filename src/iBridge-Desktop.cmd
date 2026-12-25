@echo off
setlocal
cd /d "%~dp0"
if not exist "Advanced60.cs" goto failed
echo iBridge Studio 6.24 - zostavenie a kontrola
set "fw=%windir%\Microsoft.NET\Framework64\v4.0.30319"
set "win=%windir%\System32\WinMetadata"
set "rt="
for /r "%windir%\Microsoft.NET\assembly\GAC_MSIL\System.Runtime" %%F in (System.Runtime.dll) do if exist "%%F" set "rt=%%F"
if not defined rt goto failed
set "ibexe=%TEMP%\iBridge60-%RANDOM%-%RANDOM%.exe"
if exist "%ibexe%" goto failed
"%fw%\csc.exe" /nologo /codepage:65001 /r:System.Web.Extensions.dll /r:"%fw%\System.Runtime.WindowsRuntime.dll" /r:"%rt%" /r:"%win%\Windows.Foundation.winmd" /r:"%win%\Windows.Media.winmd" /r:"%win%\Windows.Graphics.winmd" /r:"%win%\Windows.Storage.winmd" /r:"%win%\Windows.Globalization.winmd" /r:"%fw%\WPF\WindowsBase.dll" /r:"%fw%\WPF\PresentationCore.dll" /r:"%fw%\WPF\PresentationFramework.dll" /r:"%fw%\WPF\WindowsFormsIntegration.dll" /r:System.Xaml.dll /resource:Theme.xaml,Theme.xaml /optimize+ /unsafe /target:winexe /out:"%ibexe%" Studio.cs Devices.cs Fleet.cs Reader.cs Switch.cs Plans.cs Assist.cs Routes.cs Board.cs Flow.cs UITest.cs Gestures.cs Wall.cs Quick.cs WallTest.cs Library.cs Recovery.cs Reels.cs Editor.cs MediaDetail.cs Perf.cs Preview.cs Instagram.cs IgPicker.cs Variation.cs MouseTouch.cs CinemaPanel.cs Cinema.cs ReelTimeline.cs Continue56.cs Schedule56.cs ScheduleBoard.cs ScheduledMedia.cs MovieStep.cs TouchRing.cs Explore56.cs Zoom56.cs ScheduleTest56.cs ReelDelay.cs DelayTest.cs DashboardFiles.cs Advanced60.cs Calendar60.cs ReelPost.cs SourceRules.cs StudioAudit.cs PublishingGroup.cs ContainerStory.cs IgDashboard.cs ChangeBio.cs
if errorlevel 1 goto failed
echo Testujem zostavu...
start "" /wait "%ibexe%" --selftest
if errorlevel 1 goto failed
powershell.exe -NoProfile -NonInteractive -Command "$ErrorActionPreference='Stop'; $exe=$env:ibexe; $target=Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) 'iBridge Studio 6.24.exe'; if(Test-Path -LiteralPath $target){if((Get-FileHash $target).Hash -ne (Get-FileHash $exe).Hash){$target=Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) ('iBridge Studio 6.24 '+(Get-Date -Format yyyyMMdd-HHmmss)+'.exe')}}; if(!(Test-Path -LiteralPath $target)){[IO.File]::Copy($exe,$target)}; if((Get-FileHash $target).Hash -ne (Get-FileHash $exe).Hash){throw 'Kontrola kopie zlyhala'}; Write-Host $target; Start-Process -FilePath $target"
if errorlevel 1 goto failed
exit /b 0
:failed
echo Instalacia nepresla. Skontroluj vypis vyssie.
pause
exit /b 1