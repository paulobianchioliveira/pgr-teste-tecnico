-- Índices de apoio às consultas da nova API do CR Digital.
-- Idempotente: pode ser executado várias vezes (a API aplica na subida, ver DECISOES.md).
-- O esquema original (sql/schema.sql) só tem as chaves primárias; nenhuma chave estrangeira é indexada,
-- então toda busca "filhos de uma reunião/PIAP" era uma varredura completa da tabela filha.

-- GET /api/reunioes?plantaId=...  (filtro + ORDER BY id LIMIT n)
CREATE INDEX IF NOT EXISTS ix_reuniao_planta_id ON reuniao (planta_id, id);

-- Contagens por reunião (listagem) e blocos do resumo
CREATE INDEX IF NOT EXISTS ix_piap_reuniao ON piap (reuniao_id);
CREATE INDEX IF NOT EXISTS ix_plano_acao_reuniao ON plano_acao (reuniao_id);
CREATE INDEX IF NOT EXISTS ix_indicador_valor_reuniao ON indicador_valor (reuniao_id);
-- reuniao_usuario e reuniao_pilar já têm PK (reuniao_id, ...), que atende o filtro por reunião.

-- Cadeia de escalonamentos de um PIAP (ORDER BY id)
CREATE INDEX IF NOT EXISTS ix_escalonamento_piap ON escalonamento (piap_id, id);

-- Comentários por entidade (PIAP / PLANO / REUNIAO), mais recentes primeiro
CREATE INDEX IF NOT EXISTS ix_comentario_entidade ON comentario (entidade_tipo, entidade_id, criado_em DESC, id DESC);

-- Dashboard: últimos snapshots da planta, medições e metas do dia
CREATE INDEX IF NOT EXISTS ix_dashboard_snapshot_planta_periodo ON dashboard_snapshot (planta_id, periodo DESC, id DESC);
CREATE INDEX IF NOT EXISTS ix_indicador_valor_planta_periodo ON indicador_valor (planta_id, periodo, id);
CREATE INDEX IF NOT EXISTS ix_meta_indicador_planta_ind_periodo ON meta_indicador (planta_id, indicador_id, periodo, id);

-- Estatísticas atualizadas logo após a carga em massa (COPY) para o planejador escolher os índices.
ANALYZE reuniao;
ANALYZE reuniao_usuario;
ANALYZE reuniao_pilar;
ANALYZE piap;
ANALYZE plano_acao;
ANALYZE escalonamento;
ANALYZE comentario;
ANALYZE indicador_valor;
ANALYZE meta_indicador;
ANALYZE dashboard_snapshot;
