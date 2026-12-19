param(
    [switch]$CameraTests,
    [string[]]$Runtimes = @('win-arm64', 'win-x64')
)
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

    $hostRid = if ([System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture -eq [System.Runtime.InteropServices.Architecture]::Arm64) {
        'win-arm64'
    } else {
        'win-x64'
    }

    Invoke-PoiseDotnet restore Poise.slnx --locked-mode
    Invoke-PoiseDotnet build Tests/Tests.csproj --no-restore -c Release -r $hostRid
    $checks = @('--ui')
    if ($CameraTests) { $checks += '--camera' }
    Invoke-PoiseDotnet run --project Tests --no-build -c Release -r $hostRid -- @checks

    $assets = Get-Content App/obj/project.assets.json -Raw | ConvertFrom-Json
    $shortcutTarget = $null

    foreach ($rid in $Runtimes) {
        $out = Join-Path $PSScriptRoot "dist/$rid/Poise"
        if (Test-Path $out) { Remove-Item -LiteralPath $out -Recurse -Force }

        Invoke-PoiseDotnet publish App -c Release -r $rid --self-contained true -o $out '-p:RestoreLockedMode=true' '-p:DebugType=None' '-p:DebugSymbols=false'
        Copy-Item README.md -Destination $out

        $config = Get-Content "$out/Poise.runtimeconfig.json" -Raw | ConvertFrom-Json
        foreach ($framework in $config.runtimeOptions.includedFrameworks) {
            $id = $framework.name.ToLowerInvariant() + ".runtime.$rid"
            foreach ($root in $assets.packageFolders.PSObject.Properties.Name) {
                $pack = Join-Path $root "$id/$($framework.version)"
                if (Test-Path $pack) {
                    Get-ChildItem -LiteralPath $pack -File | Where-Object { $_.Name -match '^(LICENSE|THIRD-PARTY-NOTICES)' } |
                        ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination "$out/Assets/$id-$($_.Name)" }
                    break
                }
            }
        }

        $zip = Join-Path $PSScriptRoot "dist/Poise-$rid.zip"
        Compress-Archive -LiteralPath $out -DestinationPath $zip -Force
        Write-Host "Packaged $zip"

        if ($rid -eq $hostRid) { $shortcutTarget = $out }
    }

    if ($shortcutTarget) {
        $shortcut = (New-Object -ComObject WScript.Shell).CreateShortcut("$PSScriptRoot\dist\Poise.lnk")
        $shortcut.TargetPath = "$shortcutTarget\Poise.exe"
        $shortcut.WorkingDirectory = $shortcutTarget
        $shortcut.Save()
        Write-Host "Ready to run $shortcutTarget\Poise.exe"
    }
}
finally {
    Pop-Location
}
