param([switch]$CameraTests)
$ErrorActionPreference = 'Stop'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'

Push-Location $PSScriptRoot
try {
    $sdk = if (Test-Path .tools/dotnet/dotnet.exe) { (Resolve-Path .tools/dotnet/dotnet.exe).Path } else { 'dotnet.exe' }
    function Invoke-PlumbDotnet {
        & $sdk @args
        if ($LASTEXITCODE -ne 0) { throw "dotnet $($args[0]) failed with exit code $LASTEXITCODE" }
    }

    Invoke-PlumbDotnet restore Plumb.slnx --locked-mode
    Invoke-PlumbDotnet build Plumb.slnx --no-restore -c Release
    $checks = @('--ui')
    if ($CameraTests) { $checks += '--camera' }
    Invoke-PlumbDotnet run --project Tests --no-build -c Release -- @checks

    $out = Join-Path $PSScriptRoot 'dist/Plumb'
    Invoke-PlumbDotnet publish App -c Release -r win-arm64 --self-contained true -o $out '-p:RestoreLockedMode=true' '-p:DebugType=None' '-p:DebugSymbols=false'
    Copy-Item README.md -Destination $out

    $assets = Get-Content App/obj/project.assets.json -Raw | ConvertFrom-Json
    $config = Get-Content "$out/Plumb.runtimeconfig.json" -Raw | ConvertFrom-Json
    foreach ($framework in $config.runtimeOptions.includedFrameworks) {
        $id = $framework.name.ToLowerInvariant() + '.runtime.win-arm64'
        foreach ($root in $assets.packageFolders.PSObject.Properties.Name) {
            $pack = Join-Path $root "$id/$($framework.version)"
            if (Test-Path $pack) {
                Get-ChildItem -LiteralPath $pack -File | Where-Object { $_.Name -match '^(LICENSE|THIRD-PARTY-NOTICES)' } |
                    ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination "$out/Assets/$id-$($_.Name)" }
                break
            }
        }
    }

    $shortcut = (New-Object -ComObject WScript.Shell).CreateShortcut("$PSScriptRoot\dist\Plumb.lnk")
    $shortcut.TargetPath = "$out\Plumb.exe"
    $shortcut.WorkingDirectory = $out
    $shortcut.Save()
    Compress-Archive -LiteralPath $out -DestinationPath dist/Plumb-win-arm64.zip -Force
    Write-Host "Ready to run $out\Plumb.exe"
}
finally {
    Pop-Location
}
