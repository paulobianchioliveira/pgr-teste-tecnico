# CR Digital — nova API (.NET 10)

Substitui a aplicação de referência em `../legado/`, com os mesmos 6 endpoints de consulta e os mesmos contratos JSON,
mas sem consultas em laço: cada rota faz **uma ida ao banco** (duas em `/api/piaps`), apoiada por índices nas chaves
estrangeiras. As escolhas técnicas, o que mudou em relação ao legado e os trade-offs estão em [DECISOES.md](DECISOES.md).

Foco: backend (o item 4.2 do desafio deixa a interface opcional para esse perfil).

## Estrutura

```
nova-solucao/
├── CrDigital.slnx
├── sql/indices.sql                  # índices de apoio (idempotente; aplicado na subida da API)
├── src/CrDigital.Api/
│   ├── Program.cs                   # host, JSON snake_case, DI
│   ├── Endpoints/                   # as 6 rotas (minimal API)
│   ├── Aplicacao/                   # validação de parâmetros + montagem das respostas
│   ├── Dominio/Regras.cs            # regras de negócio puras (semáforo, override, meta, tendência, níveis, turnos)
│   ├── Dados/                       # ConsultasSql (SQL puro, testável) + repositório Dapper/Npgsql
│   ├── Contratos/                   # formato das respostas
│   └── Infra/                       # conexão, índices na subida, tratamento de erros
├── tests/CrDigital.Tests/
│   ├── Unidade/                     # regras, validação, montagem do SQL, serviço com repositório falso
│   ├── Api/                         # pipeline HTTP completo (400/404/405/500/503) com banco falso
│   └── Integracao/                  # as 6 rotas contra PostgreSQL 16 real (Testcontainers) + massa própria
└── ferramentas/validar-sql/         # executa o SQL da API no PGlite (Postgres em WASM) quando não há Docker
```

## Pré-requisitos

- .NET 10 SDK
- Docker (banco do desafio e testes de integração)
- Node.js 20+ (geração da massa do desafio; e a ferramenta opcional de validação sem Docker)

## 1. Subir o banco com a massa do desafio

Na raiz do repositório do teste (pasta acima desta), como descrito no README principal:

```powershell
$env:PGR_DB_PORT = "55432"
.\scripts\carga.ps1
```

```bash
PGR_DB_PORT=55432 ./scripts/carga.sh
```

## 2. Compilar e executar a API

```bash
dotnet build nova-solucao/CrDigital.slnx -c Release
dotnet run --project nova-solucao/src/CrDigital.Api -c Release
```

Escuta em `http://localhost:3300` (mesma porta padrão do legado). Para rodar os dois lado a lado e comparar,
use outra porta: `PORT=3301` (bash) ou `$env:PORT = "3301"` (PowerShell), ou `--port 3301`.

Na subida a API aplica `sql/indices.sql` (cria os índices que faltarem e roda `ANALYZE`; leva poucos segundos na massa
do desafio). Para aplicar à parte, por exemplo via DBA:

```bash
docker compose exec -T pgr-postgres psql -U pgr_dev -d pgr_teste < nova-solucao/sql/indices.sql
```

e suba a API com `CRDIGITAL_APLICAR_INDICES=false`.

### Configuração (variáveis de ambiente)

| Variável | Padrão | Uso |
|---|---|---|
| `PORT` | `3300` | Porta HTTP (também `--port`) |
| `PGR_DB_HOST` / `PGR_DB_PORT` | `localhost` / `55432` | Servidor PostgreSQL (mesmas variáveis do legado) |
| `PGR_DB_NAME` / `PGR_DB_USER` / `PGR_DB_PASSWORD` | `pgr_teste` / `pgr_dev` / `pgr_dev_password` | Banco e credenciais |
| `ConnectionStrings__CrDigital` | — | Connection string completa; tem precedência sobre `PGR_DB_*` |
| `CRDIGITAL_APLICAR_INDICES` | `true` | `false` desliga a aplicação de índices na subida |

### Verificação rápida

```bash
curl http://localhost:3300/health
curl "http://localhost:3300/api/reunioes?plantaId=1&nivel=N2"
curl http://localhost:3300/api/dashboard/1
curl "http://localhost:3300/api/piaps?top3=true"
curl "http://localhost:3300/api/escalonamentos?nivelOrigem=N1"
curl http://localhost:3300/api/reunioes/1/resumo
```

## Endpoints

| Rota | Parâmetros | Observações |
|---|---|---|
| `GET /health` | — | 200 com banco ok; 503 com banco fora |
| `GET /api/reunioes` | `plantaId`, `nivel` (N1–N5), `turno` (A/B/C ou MANHA/TARDE/NOITE), `limite` (1–100, padrão 12), `aposId` | Totais de presença, PIAPs e planos em aberto por reunião |
| `GET /api/dashboard/{plantaId}` | `dias` (1–30, padrão 10) | Snapshots mais recentes com os KPIs do dia (meta, override, semáforo); 404 se a planta não existe |
| `GET /api/piaps` | `status`, `top3`, `limite` (padrão 12), `aposId` | Autor, cadeia de escalonamentos e 5 comentários mais recentes |
| `GET /api/escalonamentos` | `nivelOrigem`, `nivelDestino`, `limite` (padrão 15), `aposId` | Escalonamento anterior (`campo_escalonado_id`) e resumo do PIAP |
| `GET /api/reunioes/{id}/resumo` | — | Síntese completa; 404 com mensagem se a reunião não existe |

Listas trazem `total`, `tempo_ms`, `consultas_sql`, `itens` (como o legado) e `proximo_apos_id`: quando não é nulo,
há mais itens; passe-o em `aposId` para a próxima página (paginação por cursor). Erros são sempre JSON com `erro`:
400 (parâmetro inválido, mesmas mensagens do legado), 404, 405 (qualquer método além de GET), 500 (com `rastreio`,
sem detalhes internos) e 503 (banco indisponível).

## 3. Testes

```bash
dotnet test nova-solucao/CrDigital.slnx -c Release
```

- **Unitários e de API** (146 casos) rodam sempre, sem banco.
- **Integração** (24 casos): sobem um PostgreSQL 16 com Testcontainers, aplicam o `sql/schema.sql` original, os
  índices e a massa `tests/CrDigital.Tests/Integracao/Sql/massa.sql` (pequena, com os casos de borda), e chamam as
  6 rotas pela API real. Precisam de **Docker**. Sem Docker, aparecem como *ignorados* com o motivo — não falham.
  Para usar um PostgreSQL já existente em vez do Docker, informe um usuário que possa criar bancos (é criado e removido
  um banco temporário `crdigital_teste_*`):

  ```powershell
  $env:CRDIGITAL_TESTE_PG = "Host=localhost;Port=5432;Username=postgres;Password=..."
  dotnet test nova-solucao/CrDigital.slnx -c Release
  ```

- Só os testes sem banco: `dotnet test nova-solucao/CrDigital.slnx --filter "Categoria!=Integracao"`.

### Validar o SQL sem Docker (opcional)

`ferramentas/validar-sql/validar.ps1` gera o SQL de 21 cenários a partir de `ConsultasSql` (o mesmo texto que a API
executa) e o executa no [PGlite](https://pglite.dev) — PostgreSQL compilado para WebAssembly, em memória, sem servidor —
sobre o esquema original + a massa de integração + os índices. Imprime as linhas de cada cenário, o plano que usa o
índice e quantos cenários rodaram sem erro. Precisa de Node 20+ (instala `@electric-sql/pglite` na própria pasta).

```powershell
.\nova-solucao\ferramentas\validar-sql\validar.ps1
```
