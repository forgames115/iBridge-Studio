Set-Location -LiteralPath $PSScriptRoot
$fw="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$win="$env:windir\System32\WinMetadata"
$rt=(Get-ChildItem "$env:windir\Microsoft.NET\assembly\GAC_MSIL\System.Runtime" -Recurse -Filter System.Runtime.dll | Select-Object -First 1).FullName
& "$fw\csc.exe" /nologo /codepage:65001 /r:System.Web.Extensions.dll /r:"$fw\System.Runtime.WindowsRuntime.dll" /r:"$rt" /r:"$win\Windows.Foundation.winmd" /r:"$win\Windows.Media.winmd" /r:"$win\Windows.Graphics.winmd" /r:"$win\Windows.Storage.winmd" /r:"$win\Windows.Globalization.winmd" /r:"$fw\WPF\WindowsBase.dll" /r:"$fw\WPF\PresentationCore.dll" /r:"$fw\WPF\PresentationFramework.dll" /r:"$fw\WPF\WindowsFormsIntegration.dll" /r:System.Xaml.dll /resource:Theme.xaml,Theme.xaml /optimize+ /unsafe /target:winexe /out:iBridgeStudio5.exe Studio.cs Devices.cs Fleet.cs Reader.cs Switch.cs Plans.cs Assist.cs Routes.cs Board.cs Flow.cs UITest.cs Gestures.cs Wall.cs Quick.cs WallTest.cs Library.cs Recovery.cs Reels.cs Editor.cs MediaDetail.cs Perf.cs Preview.cs Instagram.cs IgPicker.cs Variation.cs MouseTouch.cs CinemaPanel.cs Cinema.cs ReelTimeline.cs Continue56.cs Schedule56.cs ScheduleBoard.cs ScheduledMedia.cs MovieStep.cs TouchRing.cs Explore56.cs Zoom56.cs ScheduleTest56.cs ReelDelay.cs DelayTest.cs DashboardFiles.cs Advanced60.cs Calendar60.cs ReelPost.cs SourceRules.cs StudioAudit.cs PublishingGroup.cs ContainerStory.cs IgDashboard.cs ChangeBio.cs
exit $LASTEXITCODE


