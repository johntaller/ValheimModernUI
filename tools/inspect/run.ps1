param([Parameter(Mandatory, Position=0)][string]$Assembly, [Parameter(ValueFromRemainingArguments)][string[]]$Queries)
$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'Inspect.csproj'
$managed = dotnet msbuild $project -getProperty:ManagedDir
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
if (!$managed -or !(Test-Path -LiteralPath "$managed/$Assembly.dll")) {
    throw "Cannot find $Assembly.dll. Check VALHEIM_GAME_DIR."
}
dotnet run --project $project -- "$managed/$Assembly.dll" @Queries
exit $LASTEXITCODE
