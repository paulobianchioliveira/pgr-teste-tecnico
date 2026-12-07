# Decisões técnicas — nova API do CR Digital

## 1. Diagnóstico do legado

O legado (`../legado/`) funciona, mas o custo de cada requisição cresce com o número de itens retornados:

| Problema | Onde | Efeito |
|---|---|---|
| **Consultas em laço (N+1)** | todas as rotas | `/api/reunioes` faz 1 + 12×5 = **61** consultas; o resumo da reunião 1 da massa, **28**; dashboard até ~96; PIAPs até ~97; escalonamentos até ~91 (1 + 15 × até 6 saltos) |
| **Sem pool de conexões** (`Pooling=false`) | `Program.cs` | cada uma dessas consultas abre conexão TCP + autenticação nova |
| **Nenhum índice** além das PKs | `sql/schema.sql` | toda busca "filhos da reunião/PIAP" é varredura completa (ex.: `reuniao_pilar`, 120 mil linhas, varrida 12 vezes por listagem) |
| SQL por concatenação | todo o código | protegido só por regex nos parâmetros; frágil |
| Estado global estático sem uso na resposta | caches, "históricos", contadores | memória crescente, `lock` global em toda requisição |
| `detalhe = ex.Message` nas respostas 500 | todos os `catch` | pode expor SQL, host e usuário do banco |
| Regra de semáforo duplicada e divergente | dashboard × resumo | OEE entre 75 e 85 era AMARELO no dashboard e VERDE no resumo |
| Leitura de número com vírgula | `NumberStyles.Any` + cultura invariante | override `"4,49"` virava **449** |

## 2. Stack

- **.NET 10 (C#)**, ASP.NET Core **minimal API**. O legado é C#; manter a linguagem reaproveita o conhecimento do time
  e permite comparar regra a regra. Minimal API em vez de controllers: 6 rotas GET não justificam a cerimônia de MVC.
- **Npgsql 10 + `NpgsqlDataSource`** (pool de conexões) e **Dapper** para mapear linhas → objetos.
  Sem EF Core: as consultas são de leitura, agregadas e com formato específico (LATERAL, janelas, várias instruções
  num comando); escrever o SQL dá controle total do plano de execução, que é o centro do desafio. Dapper só tira o
  código repetitivo de leitura do `DataReader`.
- **xUnit**, `WebApplicationFactory` (testes de API em processo) e **Testcontainers** (PostgreSQL 16 real).

## 3. Arquitetura

Camadas finas, sem cerimônia de DDD (o domínio aqui é de consulta):

```
Endpoints (HTTP) → ValidadorParametros → CrDigitalServico (monta respostas, aplica regras)
                                               │
                         Dominio/Regras.cs ────┤ (funções puras: semáforo, override, meta, tendência…)
                                               ▼
                              ICrDigitalRepositorio → ConsultasSql (texto SQL + parâmetros, puro)
```

- **Regras de negócio puras** (`Dominio/Regras.cs`): nada de banco nem HTTP, testadas por tabela de casos.
- **Valores padrão de exibição no serviço, não no SQL**: o SQL devolve nulos como estão; o serviço decide
  `"ABERTA"`, `"Desconhecido"`, `"Unidade #id"` etc. Assim o comportamento do legado para dados incompletos fica
  testável sem banco.
- **SQL isolado em `ConsultasSql`** (funções puras que devolvem texto + parâmetros + nº de instruções): o repositório
  só executa. Permite testar a montagem (filtros viram parâmetros, nunca texto) e executar o mesmo SQL fora da API
  (ferramenta de validação no PGlite).
- **Sem estado estático**. Repositório por requisição (conta as instruções para `consultas_sql`), `NpgsqlDataSource` singleton.

## 4. Estratégias de otimização

### 4.1 Uma ida ao banco por rota, sem N+1

| Rota | Legado (consultas / conexões por requisição) | Nova (instruções / idas ao banco) | Como |
|---|---|---|---|
| `/api/reunioes` | 61 / 61 | 1 / 1 | contagens em subconsultas `LATERAL`; o `LIMIT` é aplicado antes delas, então só as reuniões da página são agregadas |
| `/api/dashboard/{id}` | até ~96 / ~96 | 3 / 1 | planta, snapshots e **todas** as medições da janela (com indicador e meta do dia por `JOIN`/`LATERAL`) num comando; as 8 medições por dia via `row_number()` |
| `/api/piaps` | até ~97 / ~97 | 3 / 2 | página de PIAPs com autor por `JOIN`; depois escalonamentos e os 5 comentários mais recentes de **todos** os PIAPs da página com `= ANY(@ids)` + `row_number()` |
| `/api/escalonamentos` | até ~91 / ~91 | 1 / 1 | escalonamento anterior (`campo_escalonado_id`) por auto-`JOIN`, PIAP por `JOIN` |
| `/api/reunioes/{id}/resumo` | ~28 (reunião 1) / ~28 | 9 / 1 | 9 instruções num comando (`QueryMultiple`), cada uma filtrada pela reunião e resolvendo pessoa/pilar/indicador/meta por `JOIN` |

`consultas_sql` continua na resposta e agora conta instruções SQL; a quantidade de idas ao banco está na tabela.
O número fica **constante**, não cresce com o tamanho da página nem com a quantidade de participantes, pilares, planos ou comentários.

### 4.2 Índices (`sql/indices.sql`)

Nove índices nas chaves estrangeiras e nas ordenações usadas, por exemplo `piap(reuniao_id)`,
`escalonamento(piap_id, id)`, `comentario(entidade_tipo, entidade_id, criado_em DESC, id DESC)`,
`dashboard_snapshot(planta_id, periodo DESC, id DESC)`, `meta_indicador(planta_id, indicador_id, periodo, id)`,
`reuniao(planta_id, id)`. As PKs compostas de `reuniao_usuario` e `reuniao_pilar` já começam por `reuniao_id` e servem.
O script termina com `ANALYZE` para o planejador ter estatísticas logo após a carga por `COPY`.

### 4.3 Medição

Carreguei a massa completa do desafio (424 mil linhas) no PGlite (PostgreSQL 19 em WebAssembly, em processo) e medi
cada comando (média de 5 execuções após aquecimento):

| Cenário | Sem índices | Com índices | Padrão do legado (sem índices) |
|---|---|---|---|
| `/api/reunioes` | 20,3 ms | **1,2 ms** | 27,3 ms em 61 consultas |
| `/api/reunioes?plantaId=2` | 19,0 ms | **1,6 ms** | — |
| `/api/dashboard/1` | 20,5 ms | **1,4 ms** | — |
| `/api/piaps` (página + filhos) | 4,3 ms | **0,9 ms** | — |
| `/api/escalonamentos` | 0,6 ms | 0,6 ms | — |
| `/api/reunioes/1/resumo` | 9,8 ms | **2,1 ms** | 11,1 ms em 28 consultas |

Ressalvas: WASM em processo não é um servidor PostgreSQL; os números servem para **comparar** e não como valores de
produção. Essa medição **não inclui** o custo que mais pesa no legado: abrir uma conexão TCP com autenticação a cada
consulta (61 por listagem). No PostgreSQL real a diferença tende a ser bem maior que a da tabela.

### 4.4 Outras decisões de desempenho

- **Pool de conexões** (`MinPoolSize=2`, `MaxPoolSize=50`) e uma conexão por requisição.
- **Paginação por cursor** (`aposId` + `ORDER BY id LIMIT n`, sobre índice) em vez de `OFFSET`: custo constante em
  qualquer página. Os limites padrão do legado (12/12/15) foram mantidos; `limite` vai até 100.
- **Formatação de datas no PostgreSQL** (`to_char`), no formato exato do legado, sem conversões no .NET.
- **Cancelamento**: o `CancellationToken` da requisição chega ao Npgsql; cliente que desconecta cancela a consulta.

## 5. Compatibilidade com o legado

Rotas, parâmetros, chaves JSON (snake_case), valores padrão e mensagens de erro 400 foram mantidos. Diferenças:

**Correções de regra (bugs do legado):**
1. **Semáforo único** para dashboard e resumo, igual ao de `docs/use-cases.md` 2.2 (OEE: maior é melhor). No resumo,
   OEE 80 passa de VERDE para AMARELO.
2. **Override/meta com vírgula decimal**: `"4,49"` = 4,49 (o legado lia 449). Também aceita `1.234,5` e `1,234.5`.
3. **Tendência por variação de OEE** (usada só quando o `kpi_json` não pode ser lido): compara com o snapshot
   **anterior no tempo**. O legado comparava com o mais recente da lista, invertendo o sentido de MELHORA e QUEDA.

**Acréscimos (não quebram clientes):**
4. `proximo_apos_id` nas listas; parâmetros `limite` e `aposId`.
5. `meta` e `tipo_periodo` nos indicadores do resumo (pedidos em `docs/use-cases.md` 3.6: "real, acumulado, override, meta e semáforo").
6. 404 com o id procurado (`id` / `planta_id`).

**Mudanças de comportamento:**
7. **Erro 500 não expõe `ex.Message`**: devolve `erro` + `rastreio` (o `TraceIdentifier`, que está no log com a exceção).
   Banco indisponível é **503** (em `/health` também, que antes era 500), para o orquestrador e o cliente saberem que podem tentar de novo.
8. `/health`: `servico` = `cr-digital`; saíram `ultimaRequisicaoEm` e `consultasAcumuladas` (vinham do estado global removido).
9. **Ordem determinística** onde o legado não tinha `ORDER BY`: participantes por pessoa, pilares pela `ordem` do pilar
   (a pauta tem "ordem estrita", 2.1), medições/planos/PIAPs por id, comentários por data.
10. Indicador sem cadastro aparece como `"Desconhecido"` nas duas rotas (o resumo usava `"KPI"`); nível de escalonamento
    nulo vira `""` (a listagem de PIAPs usava `N1`/`N2`). Não ocorre na massa do desafio.
11. JSON com acentos legíveis (`"Reunião"` em vez de `"Reunião"`); o conteúdo é o mesmo para qualquer parser.

## 6. Tratamento de erros

- Parâmetros validados antes de tocar o banco (`ValidadorParametros`), com as mensagens do legado; ids que estouram
  `int`/`long` são 400 (no legado, `int.Parse` estourava e virava 500).
- Middleware único de exceções: loga com o rastreio, classifica falha de conexão/timeout do Npgsql como 503 e o resto como 500.
- 405 em JSON para qualquer método diferente de GET/HEAD (API só de leitura) e 404 em JSON para rota desconhecida.
- Falha ao aplicar índices na subida não derruba a API (só fica mais lenta; aviso no log).

## 7. Testes

| Grupo | O que cobre |
|---|---|
| `Unidade/RegrasTests` | semáforo (bordas dos 4 KPIs, OEE invertido), leitura de número (vírgula, milhar, NaN, lixo), valor efetivo, meta, tendência (tendencia/trend/JSON inválido/valor não texto), plano em aberto, níveis, turnos |
| `Unidade/ValidadorParametrosTests` | todos os filtros, limites, cursor, tentativas de injeção, estouro de id |
| `Unidade/ConsultasSqlTests` | filtros viram parâmetros (nunca texto), nº de instruções por rota |
| `Unidade/CrDigitalServicoTests` | montagem de cada resposta com repositório falso: padrões para dados incompletos, agrupamentos, cursor |
| `Api/ApiTests` | pipeline HTTP real: snake_case, 400 com mensagens, 404, 405, 500 sem vazar segredo, 503 com banco fora, `/health` |
| `Integracao/RotasComPostgresTests` | as 6 rotas contra PostgreSQL 16 com o esquema original e massa própria: contagens, filtros, cursor, top 5 comentários, cadeia de escalonamento, ordem dos pilares, override com vírgula, 404, índices presentes e usados |

Total: 146 casos sem banco + 24 de integração.

**O que foi executado neste ambiente:** a máquina onde a solução foi construída não tinha Docker nem PostgreSQL. Os 146
testes sem banco passaram; os 24 de integração ficaram como *ignorados*. Para não entregar SQL sem execução, criei
`ferramentas/validar-sql`: ela gera o SQL de 21 cenários a partir de `ConsultasSql` e o executa no PGlite sobre o
esquema original + a mesma massa de integração + os índices. Os 21 rodaram sem erro e as linhas conferem com o que os
testes de integração esperam; foi também com ela que medi a seção 4.3. Faltou rodar a API inteira (Dapper + Npgsql)
contra um servidor PostgreSQL de verdade: é o que `dotnet test` faz numa máquina com Docker.

## 8. Trade-offs e o que ficou de fora

- **Índices criados na subida da API**: prático para o avaliador (nada a rodar à parte) e idempotente. Em produção
  seriam uma migração versionada com `CREATE INDEX CONCURRENTLY` (o `CREATE INDEX` comum bloqueia escrita durante a
  criação — segundos nesta massa). Desligável com `CRDIGITAL_APLICAR_INDICES=false`.
- **Sem cache** (nem para `indicador`/`pilar`, que são minúsculas): com índices, as consultas ficam em poucos
  milissegundos, e cache traria invalidação justamente onde o domínio exige refletir overrides e reprocessamentos.
  Se o volume de leitura crescer, o primeiro candidato é cache curto (segundos) do dashboard por planta, ou uma
  *materialized view* dos totais por reunião.
- **`UPPER(status)` no filtro de PIAPs** não usa índice; mantido por compatibilidade (o legado comparava sem caixa) e
  porque a busca é por `ORDER BY id LIMIT n`, que para cedo. Com status normalizados na gravação, vira igualdade simples.
- **Filtro de turno** usa `EXTRACT(HOUR …)` (não indexável); como acima, para cedo pelo `LIMIT`. Um índice de expressão resolveria se o filtro ficar frequente.
- **8 medições por dia no dashboard** e **5 comentários por PIAP**: limites do legado mantidos (agora em constantes nomeadas e com ordem definida por id/data).
- **Sem interface web**: o desafio a torna opcional para foco em backend.
- **Sem autenticação**: o legado não tinha e o desafio não pede. Seria um *middleware* antes das rotas `/api`.
- **Regras de escrita** (registrar presença, cronômetro, overrides, reprocessamento, escalonar) estão descritas em
  `docs/use-cases.md`, mas a API de referência e o item 4 tratam só das rotas de consulta; não foram implementadas.
