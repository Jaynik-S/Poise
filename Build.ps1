param([switch]$CameraTests)
$ErrorActionPreference = 'Stop'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'

Push-Location $PSScriptRoot
try {
    $sdk = if (Test-Path .tools/dotnet/dotnet.exe) { (Resolve-Path .tools/dotnet/dotnet.exe).Path } else { 'dotnet.exe' }
    function Invoke-PoiseDotnet {
        & $sdk @args
        if ($LASTEXITCODE -ne 0) { throw "dotnet $($args[0]) failed with exit code $LASTEXITCODE" }
    }

    Invoke-PoiseDotnet restore Poise.slnx --locked-mode
    Invoke-PoiseDotnet build Poise.slnx --no-restore -c Release
    $checks = @('--ui')
    if ($CameraTests) { $checks += '--camera' }
    Invoke-PoiseDotnet run --project Tests --no-build -c Release -- @checks

    $out = Join-Path $PSScriptRoot 'dist/Poise'
    Invoke-PoiseDotnet publish App -c Release -r win-arm64 --self-contained true -o $out '-p:RestoreLockedMode=true' '-p:DebugType=None' '-p:DebugSymbols=false'
    Copy-Item README.md -Destination $out

    $assets = Get-Content App/obj/project.assets.json -Raw | ConvertFrom-Json
    $config = Get-Content "$out/Poise.runtimeconfig.json" -Raw | ConvertFrom-Json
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

    $shortcut = (New-Object -ComObject WScript.Shell).CreateShortcut("$PSScriptRoot\dist\Poise.lnk")
    $shortcut.TargetPath = "$out\Poise.exe"
    $shortcut.WorkingDirectory = $out
    $shortcut.Save()
    Compress-Archive -LiteralPath $out -DestinationPath dist/Poise-win-arm64.zip -Force
    Write-Host "Ready to run $out\Poise.exe"
}
finally {
    Pop-Location
}
