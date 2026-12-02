# SPDX-License-Identifier: GPL-2.0-only
# Windows CI integration test. Runs real TUNs only for isolated test routes;
# never installs a default route or changes the runner's DNS configuration.
param(
    [Parameter(Mandatory)][string]$Core,
    [Parameter(Mandatory)][string]$Tool,
    [Parameter(Mandatory)][string]$Directory
)
$ErrorActionPreference = 'Stop'
$alias = 'nekodrop-coexist-test'
$peerAlias = 'awdl0'
foreach ($name in $alias, $peerAlias) {
    if (Get-NetAdapter -Name $name -ErrorAction SilentlyContinue) { throw 'test adapter name already in use' }
}
$original = Join-Path $Directory 'smoke-original.json'
$prepared = Join-Path $Directory 'smoke-prepared.json'
@{
    log = @{ level = 'info' }
    inbounds = @(@{
        type = 'tun'; tag = 'tun-in'; interface_name = $alias
        address = @('198.18.0.1/30'); auto_route = $true; strict_route = $true
        dns_mode = 'disabled'; stack = 'system'
        route_address = @('198.18.0.0/30', 'fd7a:6e65:6b6f:ffff::/126')
    }, @{
        # A second real Wintun instance representing awdl0's IPv6-only role.
        # This exercises adapter coexistence; it does not emulate AWDL radio.
        type = 'tun'; tag = 'awdl-peer'; interface_name = $peerAlias
        address = @('fe80::6e65:6b6f:1/64'); auto_route = $false
        dns_mode = 'disabled'; stack = 'system'
    })
    outbounds = @(@{ type = 'direct'; tag = 'direct' })
    route = @{ auto_detect_interface = $true; final = 'direct' }
} | ConvertTo-Json -Depth 100 | Set-Content -LiteralPath $original -Encoding utf8
& $Tool $original $prepared --check $Core
if ($LASTEXITCODE) { throw 'could not prepare smoke configuration' }

function Test-Tunnel([string]$Config, [bool]$ExpectIpv6Block, [string]$Label) {
    $stdout = Join-Path $Directory "$Label.stdout.log"
    $stderr = Join-Path $Directory "$Label.stderr.log"
    $filters = Join-Path $Directory "$Label.wfp.xml"
    $process = Start-Process -FilePath $Core -ArgumentList @('run', '-c', "`"$Config`"") `
        -RedirectStandardOutput $stdout -RedirectStandardError $stderr -PassThru
    try {
        $ready = $false
        for ($attempt = 0; $attempt -lt 40; $attempt++) {
            if ($process.HasExited) { throw "core exited during $Label bring-up: $(Get-Content -LiteralPath $stderr -Raw)" }
            if ((Test-Path -LiteralPath $stderr) -and (Get-Content -LiteralPath $stderr -Raw) -match 'sing-box started') {
                $ready = $true
                break
            }
            Start-Sleep -Milliseconds 250
        }
        if (-not $ready) { throw "TUN did not start: $(Get-Content -LiteralPath $stderr -Raw)" }
        & netsh.exe wfp show filters "file=$filters" | Out-Null
        if ($LASTEXITCODE) { throw 'could not inspect WFP filters' }
        $dump = Get-Content -LiteralPath $filters -Raw
        $blocked = $dump -match '>\s*block ipv6\s*<'
        if ($blocked -ne $ExpectIpv6Block) { throw "unexpected global IPv6 block in $Label (found=$blocked)" }
        $adapter = Get-NetAdapter -Name $alias -ErrorAction Stop
        $peer = Get-NetAdapter -Name $peerAlias -ErrorAction Stop
        if ($adapter.InterfaceGuid -eq $peer.InterfaceGuid -or $adapter.ifIndex -eq $peer.ifIndex) {
            throw 'Wintun adapter instances are not independent'
        }
        $addresses = @(Get-NetIPAddress -InterfaceIndex $adapter.ifIndex -AddressFamily IPv6 -ErrorAction SilentlyContinue)
        if (-not $ExpectIpv6Block -and -not ($addresses.IPAddress -like 'fd7a:6e65:6b6f:*')) {
            throw 'prepared TUN has no ULA IPv6 address'
        }
        $defaults = @(Get-NetRoute -InterfaceIndex $adapter.ifIndex -ErrorAction Stop |
            Where-Object { $_.DestinationPrefix -in @('0.0.0.0/0', '::/0') })
        if ($defaults.Count) { throw 'smoke test unexpectedly installed a default route' }
        "$Label : two independent Wintun adapters started, global IPv6 block=$blocked, no test default routes"
    } finally {
        if (-not $process.HasExited) { Stop-Process -Id $process.Id -Force }
        [void]$process.WaitForExit(5000)
        $process.Dispose()
    }
}

Test-Tunnel $original $true 'before'
Test-Tunnel $prepared $false 'after'
'Windows WFP coexistence smoke test passed'
