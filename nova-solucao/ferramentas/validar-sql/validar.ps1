# Valida o SQL da API num PostgreSQL em memória (PGlite), sem Docker e sem servidor de rede.
# Esquema original (../../../sql/schema.sql) + massa dos testes de integração + índices da solução.
$ErrorActionPreference = 'Stop'
$aqui = $PSScriptRoot
$solucao = Resolve-Path (Join-Path $aqui '..\..')
$raiz = Resolve-Path (Join-Path $solucao '..')
$cenarios = Join-Path ([System.IO.Path]::GetTempPath()) 'crdigital-cenarios.json'

Push-Location $aqui
try {
  if (-not (Test-Path (Join-Path $aqui 'node_modules\@electric-sql\pglite'))) { npm install --no-audit --no-fund | Out-Host }
  dotnet run gerar-cenarios.cs -- $cenarios
  if ($LASTEXITCODE -ne 0) { throw 'Geração dos cenários falhou' }
  node validar.mjs (Join-Path $raiz 'sql\schema.sql') `
    (Join-Path $solucao 'tests\CrDigital.Tests\Integracao\Sql\massa.sql') `
    (Join-Path $solucao 'sql\indices.sql') $cenarios
  if ($LASTEXITCODE -ne 0) { throw 'Algum cenário falhou no PGlite' }
}
finally { Pop-Location }
