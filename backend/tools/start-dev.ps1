[CmdletBinding()]
param([switch]$Watch, [switch]$Stop)

$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path
$project = Join-Path $repo 'backend/src/MediPOS.Api/MediPOS.Api.csproj'
$listeners = @(Get-NetTCPConnection -State Listen -LocalPort 7243 -ErrorAction SilentlyContinue |
    Select-Object -ExpandProperty OwningProcess -Unique)
if ($Stop) {
    if (!$listeners.Count) { return }
    if ($listeners.Count -ne 1) { throw 'No se identificó un único proceso DEV en 7243.' }
    $process = Get-CimInstance Win32_Process -Filter "ProcessId=$($listeners[0])"
    $appHost = Join-Path (Split-Path -Parent $project) 'bin/Debug/net10.0/MediPOS.Api.exe'
    if ($process.ExecutablePath -ne $appHost) { throw 'El listener de 7243 no pertenece al proyecto local.' }
    Stop-Process -Id $listeners[0]
    return
}
if ($listeners.Count) {
    throw 'El puerto 7243 ya está ocupado. Cierra la instancia DEV desde su terminal antes de arrancar otra.'
}

$secretId = ([xml](Get-Content -LiteralPath $project -Raw)).Project.PropertyGroup.UserSecretsId
$secretPath = Join-Path $env:APPDATA "Microsoft/UserSecrets/$secretId/secrets.json"
$privateConfig = Get-Content -LiteralPath $secretPath -Raw -Encoding UTF8 | ConvertFrom-Json
$settings = @{}
foreach ($setting in $privateConfig.PSObject.Properties) {
    $settings[$setting.Name] = $setting.Value
}
$connection = [System.Data.Common.DbConnectionStringBuilder]::new()
$connection.set_ConnectionString($settings['ConnectionStrings:MediPosDatabase'])
if ($connection.get_Item('Host') -ne '127.0.0.1' -or $connection.get_Item('Port') -ne '5434' -or
    $connection.get_Item('Database') -ne 'medipos_dev' -or $connection.get_Item('Username') -ne 'medipos_runtime' -or
    $connection.get_Item('SSL Mode') -ne 'VerifyFull') {
    throw 'La configuración privada debe apuntar al PostgreSQL DEV de 5434 con TLS VerifyFull.'
}

if (!(Test-NetConnection -ComputerName 127.0.0.1 -Port 5434 -InformationLevel Quiet -WarningAction SilentlyContinue)) {
    throw 'PostgreSQL DEV no responde en 127.0.0.1:5434.'
}

& npm.cmd --prefix (Join-Path $repo 'frontend') run build
if ($LASTEXITCODE -ne 0) { throw 'Falló el build de frontend/dist.' }

# Conserva los ajustes del corte DEV de Personal. Las credenciales vienen de la configuración privada.
$apiArguments = @(
    '--PublishedFrontend:Enabled=false'
    '--Authentication:Google:PreauthorizedEmployeeInvitations=true'
    '--Authentication:Google:CommercialSessions=true'
    '--Notifications:ExpirationAlerts:Enabled=false'
    '--PlatformAdministration:Development:Enabled=true'
    '--PlatformAdministration:Development:UseIsolatedDatabase=true'
    '--OfficialCatalogWeb:Enabled=false'
    '--Commerce:PresentationPricing:Enabled=false'
)
$previousEnvironment = @{DOTNET_ENVIRONMENT = $env:DOTNET_ENVIRONMENT}
try {
    # El lanzador puede ejecutarse desde VS Code o desde una terminal con otro contexto de perfil.
    # Entrega los User Secrets al proceso hijo sin escribirlos en argumentos, logs ni archivos nuevos.
    foreach ($key in $settings.Keys) {
        $name = $key.Replace(':','__')
        $previousEnvironment[$name] = [Environment]::GetEnvironmentVariable($name,'Process')
        [Environment]::SetEnvironmentVariable($name,[string]$settings[$key],'Process')
    }
    $env:DOTNET_ENVIRONMENT = 'Development'
    if ($Watch) {
        & dotnet watch --non-interactive --project $project run --no-restore --launch-profile https-local -- @apiArguments
    } else {
        & dotnet run --project $project --no-restore --launch-profile https-local -- @apiArguments
    }
    if ($LASTEXITCODE -ne 0) { throw "La API DEV terminó con código $LASTEXITCODE." }
} finally {
    foreach ($name in $previousEnvironment.Keys) {
        [Environment]::SetEnvironmentVariable($name,$previousEnvironment[$name],'Process')
    }
}
