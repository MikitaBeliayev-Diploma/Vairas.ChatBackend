param(
    [string]$Configuration = 'Release',
    [switch]$SkipIntegration,
    [switch]$SkipAudit,
    [switch]$IncludeServices,
    [switch]$BuildImage
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path

# Reads the line coverage of one assembly from the report the coverage collector wrote under $results.
function Get-LineCoverage([string]$results, [string]$assembly) {
    # TRX also copies attachments under <machine>/In; read the collector output, once.
    $reports = @(Get-ChildItem -LiteralPath $results -Directory | ForEach-Object {
        Get-ChildItem -LiteralPath $_.FullName -File -Filter coverage.cobertura.xml
    })
    if ($reports.Count -ne 1) { throw "Expected exactly one fresh coverage report in $results." }
    [xml]$report = Get-Content -Raw -LiteralPath $reports[0].FullName
    $package = @($report.coverage.packages.package | Where-Object name -eq $assembly)
    if ($package.Count -ne 1) { throw "The whole $assembly assembly must be present in coverage." }
    $rate = [double]::Parse($package[0].'line-rate', [Globalization.CultureInfo]::InvariantCulture)
    return [Math]::Round(100 * $rate, 2)
}

# Writes the state of this verification where the other scripts and people look for it.
function Write-Summary([hashtable]$summary) {
    $summary | ConvertTo-Json -Depth 4 | Set-Content -Encoding UTF8 (Join-Path $root 'evidence/verification-summary.json')
}

Push-Location $root
$previousExport = $env:VAIRAS_CHAT_EXPORT_CONTRACTS
try {
    $run = Join-Path $root ('evidence/runs/' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
    New-Item -ItemType Directory -Force -Path $run | Out-Null
    Write-Summary @{ checkedAt = (Get-Date).ToUniversalTime().ToString('o'); run = $run; status = 'RUNNING' }
    if (-not (Test-Path (Join-Path $root 'evidence/image-smoke.json'))) {
        @{ status = 'NOT RUN' } | ConvertTo-Json | Set-Content -Encoding UTF8 (Join-Path $root 'evidence/image-smoke.json')
    }

    py -3 scripts/check-artifacts.py
    if ($LASTEXITCODE -ne 0) { throw 'Source or documentation validation failed.' }

    # This repository treats warnings as errors, so a NuGet advisory on any package stops the restore.
    # -SkipAudit turns the audit off for a run when the advisory is known and the package decision is still open.
    $audit = @()
    if ($SkipAudit) { $audit += '-p:NuGetAudit=false' }
    dotnet restore Vairas.ChatBackend.slnx @audit
    if ($LASTEXITCODE -ne 0) { throw 'Restore or NuGet audit failed.' }
    dotnet tool restore
    if ($LASTEXITCODE -ne 0) { throw 'EF tool restore failed.' }
    dotnet build Vairas.ChatBackend.slnx -c $Configuration --no-restore --nologo @audit
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
    dotnet ef migrations has-pending-model-changes --project Vairas.ChatBackend.Persistence --startup-project Vairas.ChatBackend --configuration $Configuration --no-build
    if ($LASTEXITCODE -ne 0) { throw 'EF model differs from its snapshot.' }

    # Unit tests need no Docker: Domain and Business have their own projects, the API project has a few of its own.
    dotnet test Vairas.ChatBackend.Domain.Tests -c $Configuration --no-build --no-restore --settings coverage.runsettings --collect:'XPlat Code Coverage' --logger 'trx;LogFileName=domain.trx' --results-directory (Join-Path $run 'domain')
    if ($LASTEXITCODE -ne 0) { throw 'Domain unit tests failed.' }
    dotnet test Vairas.ChatBackend.Business.Tests -c $Configuration --no-build --no-restore --settings coverage.runsettings --collect:'XPlat Code Coverage' --logger 'trx;LogFileName=business.trx' --results-directory (Join-Path $run 'business')
    if ($LASTEXITCODE -ne 0) { throw 'Business unit tests failed.' }
    dotnet test Vairas.ChatBackend.Tests -c $Configuration --no-build --no-restore --filter 'TestCategory=Unit' --logger 'trx;LogFileName=api-unit.trx' --results-directory (Join-Path $run 'api-unit')
    if ($LASTEXITCODE -ne 0) { throw 'API unit tests failed.' }

    # Each layer is measured by its own unit tests: Domain by Domain.Tests, Business by Business.Tests.
    $metrics = [ordered]@{
        'Vairas.ChatBackend.Business' = Get-LineCoverage (Join-Path $run 'business') 'Vairas.ChatBackend.Business'
        'Vairas.ChatBackend.Domain'   = Get-LineCoverage (Join-Path $run 'domain') 'Vairas.ChatBackend.Domain'
    }
    foreach ($name in $metrics.Keys) {
        if ($metrics[$name] -lt 70) { throw "Unit coverage below 70% for ${name}: $($metrics[$name])" }
        Write-Output "Unit-test line coverage of ${name}: $($metrics[$name])%"
    }

    $integration = 'NOT RUN'; $services = 'NOT RUN'; $image = 'NOT RUN'
    if ($SkipIntegration) {
        Write-Output 'Integration tests NOT RUN: unit-only verification requested.'
    } else {
        # The API over HTTP and the database rules, with a PostgreSQL container. One of these tests writes the
        # OpenAPI document of the running host into api/, which the Gateway check below compares.
        $env:VAIRAS_CHAT_EXPORT_CONTRACTS = 'on'
        dotnet test Vairas.ChatBackend.Tests -c $Configuration --no-build --no-restore --filter 'TestCategory=Integration' --logger 'trx;LogFileName=integration.trx' --results-directory (Join-Path $run 'integration')
        $passed = $LASTEXITCODE -eq 0
        # The multi-service tests below would rewrite the exports of the neighbour services with the same switch.
        $env:VAIRAS_CHAT_EXPORT_CONTRACTS = $previousExport
        if (-not $passed) { throw 'PostgreSQL/HTTP integration tests failed.' }
        $integration = 'PASSED'
    }
    if ($IncludeServices) {
        # Chat with the real neighbour services, each on its own database.
        dotnet restore Vairas.ChatBackend.ServiceTests @audit
        if ($LASTEXITCODE -ne 0) { throw 'Owner service smoke restore failed.' }
        dotnet test Vairas.ChatBackend.ServiceTests -c $Configuration --no-restore @audit --logger 'trx;LogFileName=services.trx' --results-directory (Join-Path $run 'services')
        if ($LASTEXITCODE -ne 0) { throw 'Real owner service smoke failed.' }
        $services = 'PASSED'
    }

    node ../Vairas.Gateway/scripts/check-contracts.cjs
    if ($LASTEXITCODE -ne 0) { throw 'Gateway catalogue drift; review exports before --write.' }
    dotnet restore ../Vairas.Gateway/Vairas.Gateway.slnx
    if ($LASTEXITCODE -ne 0) { throw 'Gateway restore failed.' }
    dotnet test ../Vairas.Gateway/Vairas.Gateway.slnx -c $Configuration --no-restore --logger 'trx;LogFileName=gateway.trx' --results-directory (Join-Path $run 'gateway')
    if ($LASTEXITCODE -ne 0) { throw 'Gateway regression failed.' }

    if ($BuildImage) {
        docker build -t vairas-chat:local .
        if ($LASTEXITCODE -ne 0) { throw 'Chat Docker build failed.' }
        & (Join-Path $PSScriptRoot 'verify-image.ps1')
        $image = 'PASSED'
    }

    $packages = dotnet list Vairas.ChatBackend.slnx package --vulnerable --include-transitive --format json
    if ($LASTEXITCODE -ne 0) { throw 'Dependency vulnerability query failed.' }
    $packages | Set-Content -Encoding UTF8 (Join-Path $run 'dependency-audit.json')
    $data = ($packages -join "`n") | ConvertFrom-Json
    foreach ($project in $data.projects) {
        foreach ($framework in $project.frameworks) {
            foreach ($package in @($framework.topLevelPackages) + @($framework.transitivePackages)) {
                if ($package.vulnerabilities) { throw 'Vulnerable dependency detected.' }
            }
        }
    }

    py -3 scripts/check-artifacts.py
    if ($LASTEXITCODE -ne 0) { throw 'Final artifacts invalid.' }
    Write-Summary @{
        checkedAt            = (Get-Date).ToUniversalTime().ToString('o')
        run                  = $run
        unitLineCoverage     = $metrics
        integration          = $integration
        services             = $services
        image                = $image
        liveCloud            = 'NOT RUN'
        businessDispatch     = 'DISABLED'
        productionDeployment = 'NOT RUN'
    }
    py -3 scripts/summarize.py
    if ($LASTEXITCODE -ne 0) { throw 'Cannot summarize fresh test results.' }
    Get-Content (Join-Path $root 'evidence/verification-summary.json')
} catch {
    Write-Summary @{
        checkedAt = (Get-Date).ToUniversalTime().ToString('o')
        run       = $run
        status    = 'FAILED'
        note      = 'See console and fresh run artifacts; a failed verification is not a passing result.'
    }
    throw
} finally {
    $env:VAIRAS_CHAT_EXPORT_CONTRACTS = $previousExport
    Pop-Location
}
