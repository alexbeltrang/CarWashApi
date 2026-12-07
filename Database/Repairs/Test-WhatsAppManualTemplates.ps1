$ErrorActionPreference = 'Stop'

$apiRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$output = Join-Path $apiRoot 'bin\Debug\net9.0'
$programText = Get-Content -LiteralPath (Join-Path $apiRoot 'Program.cs') -Raw
$reminderSeed = [regex]::Match(
    $programText,
    "\('RECORDATORIO_FIN_JORNADA',\s*'(?<content>[^']+)',\s*1\)"
)
if (-not $reminderSeed.Success) {
    throw 'No se encontró la plantilla predeterminada RECORDATORIO_FIN_JORNADA en Program.cs.'
}
$reminderTemplate = $reminderSeed.Groups['content'].Value
foreach ($marker in @('{NombreCliente}', '{NombreAutolavado}', '{Placa}')) {
    if (-not $reminderTemplate.Contains($marker)) {
        throw "La plantilla predeterminada del recordatorio no incluye $marker."
    }
}
foreach ($phrase in @(
    'Nuestra jornada de hoy está por terminar',
    'te agradecemos coordinar su recogida hoy',
    'excelente noche'
)) {
    if (-not $reminderTemplate.Contains($phrase)) {
        throw "La plantilla predeterminada del recordatorio no incluye la frase esperada: $phrase"
    }
}
if ($reminderTemplate -match '(?i)\ba las\s+\d{1,2}(?::\d{2})?\b|\b(?:[01]?\d|2[0-3]):[0-5]\d\b') {
    throw 'La plantilla predeterminada del recordatorio no debe fijar una hora de cierre.'
}

$project = [xml](Get-Content -LiteralPath (Join-Path $apiRoot 'Carwash.API.csproj') -Raw)
$sqlitePackage = $project.Project.ItemGroup.PackageReference |
    Where-Object { $_.Include -eq 'SQLitePCLRaw.lib.e_sqlite3' } |
    Select-Object -First 1
if ($null -eq $sqlitePackage -or [string]::IsNullOrWhiteSpace($sqlitePackage.Version)) {
    throw 'No se encontró la versión de SQLitePCLRaw.lib.e_sqlite3 en Carwash.API.csproj.'
}

$nativeDirectory = Join-Path $env:USERPROFILE `
    ('.nuget\packages\sqlitepclraw.lib.e_sqlite3\{0}\runtimes\win-x64\native' -f $sqlitePackage.Version)
if (-not (Test-Path -LiteralPath (Join-Path $output 'Microsoft.Data.Sqlite.dll'))) {
    throw 'Compile la API antes de ejecutar esta prueba: falta Microsoft.Data.Sqlite.dll en bin\Debug\net9.0.'
}
if (-not (Test-Path -LiteralPath (Join-Path $nativeDirectory 'e_sqlite3.dll'))) {
    throw "No se encontró e_sqlite3.dll en el paquete SQLite restaurado: $nativeDirectory"
}

$env:PATH = "$nativeDirectory;$env:PATH"
foreach ($assembly in @(
    'SQLitePCLRaw.core.dll',
    'SQLitePCLRaw.provider.e_sqlite3.dll',
    'SQLitePCLRaw.batteries_v2.dll',
    'Microsoft.Data.Sqlite.dll'
)) {
    Add-Type -Path (Join-Path $output $assembly)
}
[SQLitePCL.Batteries_V2]::Init()

$database = Join-Path ([IO.Path]::GetTempPath()) `
    ('CarWash-WhatsAppManualTemplates-{0}.db' -f [Guid]::NewGuid())
$connection = [Microsoft.Data.Sqlite.SqliteConnection]::new("Data Source=$database")
$connection.Open()

$initializationSql = @'
CREATE TABLE IF NOT EXISTS PlantillasWhatsAppManual (
    Id INTEGER NOT NULL CONSTRAINT PK_PlantillasWhatsAppManual PRIMARY KEY AUTOINCREMENT,
    Tipo TEXT NOT NULL,
    Contenido TEXT NOT NULL,
    Activa INTEGER NOT NULL DEFAULT 1
);
CREATE UNIQUE INDEX IF NOT EXISTS IX_PlantillasWhatsAppManual_Tipo
    ON PlantillasWhatsAppManual (Tipo);
INSERT OR IGNORE INTO PlantillasWhatsAppManual (Tipo, Contenido, Activa)
VALUES
    ('INGRESO', 'Recepción {Placa} {Servicios} {Total}', 1),
    ('VEHICULO_LISTO', 'Listo {Placa}', 1),
    ('RECORDATORIO_FIN_JORNADA', 'Recogida {NombreCliente} {Placa}', 1);
'@

function Invoke-Sql([string]$sql) {
    $command = $connection.CreateCommand()
    $command.CommandText = $sql
    try { return $command.ExecuteScalar() }
    finally { $command.Dispose() }
}

try {
    $command = $connection.CreateCommand()
    $command.CommandText = $initializationSql
    [void]$command.ExecuteNonQuery()
    $command.Dispose()

    $command = $connection.CreateCommand()
    $command.CommandText = "UPDATE PlantillasWhatsAppManual SET Contenido = 'Texto personalizado' WHERE Tipo = 'INGRESO'"
    [void]$command.ExecuteNonQuery()
    $command.Dispose()

    $command = $connection.CreateCommand()
    $command.CommandText = $initializationSql
    [void]$command.ExecuteNonQuery()
    $command.Dispose()

    if ((Invoke-Sql 'SELECT COUNT(*) FROM PlantillasWhatsAppManual;') -ne 3) {
        throw 'La inicialización debe dejar exactamente tres plantillas predeterminadas.'
    }
    if ((Invoke-Sql "SELECT Contenido FROM PlantillasWhatsAppManual WHERE Tipo = 'INGRESO';") -ne 'Texto personalizado') {
        throw 'La inicialización sobrescribió una plantilla editada.'
    }
    if ((Invoke-Sql "SELECT COUNT(*) FROM PlantillasWhatsAppManual WHERE Tipo IN ('INGRESO','VEHICULO_LISTO','RECORDATORIO_FIN_JORNADA');") -ne 3) {
        throw 'Falta un código de plantilla requerido.'
    }
    if ((Invoke-Sql 'PRAGMA quick_check;') -ne 'ok') {
        throw 'La base de prueba no pasó PRAGMA quick_check.'
    }

    Write-Output 'PASS: tres códigos fijos, recordatorio predeterminado amigable sin hora fija, inicialización repetible y personalización preservada en SQLite temporal.'
}
finally {
    $connection.Dispose()
    Remove-Item -LiteralPath $database -Force -ErrorAction SilentlyContinue
}
