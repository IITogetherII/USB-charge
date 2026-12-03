$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw '需要 Windows 自带的 .NET Framework 4.x 编译器。' }
New-Item -ItemType Directory -Path 'bin','release' -Force | Out-Null
& $compiler /nologo /target:exe /out:bin\ProtocolTests.exe tools\ProtocolTests.cs src\HidNative.cs src\BatteryMonitor.cs
if ($LASTEXITCODE -ne 0) { throw '协议测试编译失败' }
& .\bin\ProtocolTests.exe
if ($LASTEXITCODE -ne 0) { throw '协议测试失败' }
& $compiler /nologo /target:exe /main:SidebarTests /out:bin\SidebarTests.exe /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Web.Extensions.dll tools\SidebarTests.cs src\Program.cs src\Sidebar.cs src\BatteryMonitor.cs src\HidNative.cs
if ($LASTEXITCODE -ne 0) { throw '侧边栏测试编译失败' }
& .\bin\SidebarTests.exe
if ($LASTEXITCODE -ne 0) { throw '侧边栏测试失败' }
& $compiler /nologo /target:winexe /platform:x64 /optimize+ /win32manifest:app.manifest /out:release\PeripheralBattery.exe /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Web.Extensions.dll src\Program.cs src\Sidebar.cs src\BatteryMonitor.cs src\HidNative.cs
if ($LASTEXITCODE -ne 0) { throw '程序编译失败' }
Copy-Item -LiteralPath '.\使用说明.txt' -Destination '.\release\使用说明.txt' -Force
Write-Output (Join-Path $PSScriptRoot 'release\PeripheralBattery.exe')
