# Build Release lalu bungkus menjadi Installer\Output\Bamboo-Setup.exe
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw 'Inno Setup 6 belum terpasang. Unduh dari https://jrsoftware.org/isdl.php' }
$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$msbuild = & $vswhere -latest -prerelease -products * -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
if (-not $msbuild) { throw 'MSBuild tidak ditemukan. Pasang Visual Studio dengan workload .NET desktop development.' }
$stage = Join-Path $PSScriptRoot 'Output\app'
if (Test-Path $stage) { Remove-Item -Recurse -Force $stage }
& $msbuild "$root\Bamboo.sln" -restore -t:Build -p:Configuration=Release -p:DebugType=none -p:DebugSymbols=false "-p:OutputPath=$stage\" "-p:IntermediateOutputPath=$PSScriptRoot\Output\obj\" -v:m -nologo
if ($LASTEXITCODE) { throw 'Build gagal.' }
& $iscc /Qp "$PSScriptRoot\Bamboo.iss"
if ($LASTEXITCODE) { throw 'Pembuatan installer gagal.' }
# Daftar versi untuk website. Salin ke docs\versi.json setelah rilisnya terbit, karena Bamboo langsung mengabarkannya.
$setup = Get-Item "$PSScriptRoot\Output\Bamboo-Setup.exe"
$feed = [IO.File]::ReadAllText("$root\Bamboo\riwayat.json") | ConvertFrom-Json
$latest = $feed.versions[0]
if ([version]"$($latest.version)" -ne [version](([version](Get-Item "$stage\Bamboo.exe").VersionInfo.FileVersion).ToString($latest.version.Split('.').Count))) { throw 'Versi teratas di riwayat.json tidak sama dengan AssemblyInfo.cs.' }
$latest | Add-Member size $setup.Length
$latest | Add-Member sha256 (Get-FileHash $setup).Hash.ToLowerInvariant()
[IO.File]::WriteAllText("$PSScriptRoot\Output\versi.json", ($feed | ConvertTo-Json -Depth 5))
Get-FileHash "$PSScriptRoot\Output\Bamboo-Setup.exe" | Select-Object Hash, Path | Format-List
