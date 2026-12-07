-- Massa pequena e controlada para os testes de integração (cada caso de borda é proposital).
INSERT INTO planta (id, nome, codigo, ativa) VALUES
  (1, 'Unidade Industrial Alfa', 'PL-01', TRUE),
  (2, 'Unidade Industrial Beta', 'PL-02', TRUE);

INSERT INTO pessoa (id, nome, email, cargo, planta_id) VALUES
  (1, 'Ana Facilitadora', 'ana@simulado.local', 'Coordenadora', 1),
  (2, 'Bruno Operador', 'bruno@simulado.local', 'Operador de Linha', 1),
  (3, 'Carla Técnica', NULL, 'Técnica de Processo', 1);

-- Ordem do pilar diferente do id: o resumo deve seguir a ordem.
INSERT INTO pilar (id, descricao, ordem) VALUES (1, 'Segurança', 2), (2, 'Qualidade', 1), (3, 'Custo', 3);

INSERT INTO indicador (id, nome, unidade, meta, limite_verde, limite_amarelo) VALUES
  (1, 'Delay', '%', 8, 4, 8),
  (4, 'OEE', '%', 85, 85, 75);

INSERT INTO reuniao (id, planta_id, nivel, data_reuniao, dia_semana, inicio, fim, status, campo_timer_segundos, resumo_texto) VALUES
  (1, 1, 'N1', '2026-01-10', 'sábado', '2026-01-10 07:00:00', '2026-01-10 07:20:00', 'CONCLUIDA', 700, 'Síntese N1'),
  (2, 1, 'N2', '2026-01-10', 'sábado', '2026-01-10 15:00:00', '2026-01-10 15:30:00', 'CONCLUIDA', 900, 'Síntese N2'),
  (3, 2, 'N3', '2026-01-11', 'domingo', '2026-01-11 23:00:00', NULL, 'EM_ANDAMENTO', 0, NULL),
  (4, NULL, 'N4', '2026-01-12', NULL, NULL, NULL, NULL, NULL, NULL);

INSERT INTO reuniao_usuario (reuniao_id, pessoa_id, presente, papel) VALUES
  (1, 1, TRUE, 'Facilitador'),
  (1, 2, FALSE, 'Participante'),
  (1, 3, TRUE, NULL);

INSERT INTO reuniao_pilar (reuniao_id, pilar_id, timer_segundos, observacao) VALUES
  (1, 1, 100, 'Sem acidentes'),
  (1, 2, 50, NULL);

INSERT INTO indicador_valor (id, planta_id, reuniao_id, indicador_id, periodo, real, acumulado, override_valor, origem, payload) VALUES
  (1, 1, 1, 1, '2026-01-10', 5, 4.5, NULL, 'TELEMETRIA', '{}'),
  -- override com vírgula decimal: efetivo 80,5 (o legado leria 805)
  (2, 1, 1, 4, '2026-01-10', 70, 72, '80,5', 'OVERRIDE_MANUAL', '{"justificativa":"contingência"}'),
  (3, 1, 2, 1, '2026-01-09', 9, 8, NULL, 'SISTEMA', '{}');

INSERT INTO meta_indicador (id, planta_id, indicador_id, periodo, valor, tipo_periodo) VALUES
  (1, 1, 1, '2026-01-10', '7,5', 'MES');

INSERT INTO dashboard_snapshot (id, planta_id, periodo, delay, speed_loss, waste, oee, kpi_json, recalculado) VALUES
  (1, 1, '2026-01-08', 3, 2, 1, 90, '{"tendencia":"ESTAVEL"}', FALSE),
  -- tendencia que não é texto: cai na comparação de OEE com o dia anterior (90 -> 78 = QUEDA)
  (2, 1, '2026-01-09', 9, 4, 2, 78, '{"tendencia":5}', FALSE),
  (3, 1, '2026-01-10', 5, 3, 2, 80.5, '{"trend":"MELHORA"}', TRUE);

INSERT INTO plano_acao (id, reuniao_id, planta_id, dono_id, descricao, prazo, status, semaforo, concluido) VALUES
  (1, 1, 1, 1, 'Trocar rolamento', '2026-01-20', 'EM_ANDAMENTO', 'VERMELHO', FALSE),
  (2, 1, 1, 2, 'Treinar turno', '2026-01-25', 'CONCLUIDO', 'VERDE', FALSE),
  (3, 1, 1, NULL, 'Comprar sensor', '2026-02-01', 'cancelado', 'VERDE', FALSE),
  (4, 1, 1, 3, 'Revisar padrão', '2026-02-05', 'EM_ANDAMENTO', 'AMARELO', TRUE);

INSERT INTO piap (id, planta_id, reuniao_id, criado_por, problema, impacto, acao_imediata, top3, go_and_see, suporte_solicitado, status, criado_em) VALUES
  (1, 1, 1, 1, 'Vazamento na linha 2', 'Parada de linha', 'Isolamento da área', TRUE, TRUE, FALSE, 'ABERTO', '2026-01-10 07:05:00'),
  (2, 1, 1, 2, 'Ruído no redutor', 'Perda de velocidade', 'Redução de carga', FALSE, FALSE, TRUE, 'CONCLUIDO', '2026-01-10 07:10:00'),
  (3, 1, 2, 3,'Refugo acima do normal', 'Qualidade', 'Segregação', FALSE, FALSE, FALSE, 'EM_ANALISE', '2026-01-10 15:05:00');

INSERT INTO escalonamento (id, piap_id, nivel_origem, nivel_destino, campo_escalonado_id, motivo, criado_em) VALUES
  (1, 1, 'N1', 'N2', NULL, 'Sem peça no turno', '2026-01-10 08:00:00'),
  (2, 1, 'N2', 'N3', 1, 'Precisa de verba', '2026-01-11 08:00:00'),
  (3, 3, 'N2', 'N4', NULL, 'Reincidente', '2026-01-11 09:00:00');

INSERT INTO comentario (id, entidade_tipo, entidade_id, pessoa_id, texto, criado_em) VALUES
  (1, 'PIAP', 1, 1, 'c1', '2026-01-10 08:01:00'),
  (2, 'PIAP', 1, 2, 'c2', '2026-01-10 08:02:00'),
  (3, 'PIAP', 1, 3, 'c3', '2026-01-10 08:03:00'),
  (4, 'PIAP', 1, 1, 'c4', '2026-01-10 08:04:00'),
  (5, 'PIAP', 1, 2, 'c5', '2026-01-10 08:05:00'),
  (6, 'PIAP', 1, 3, 'c6', '2026-01-10 08:06:00'),
  (7, 'PIAP', 1, NULL, 'c7', '2026-01-10 08:07:00'),
  (8, 'PLANO', 1, 1, 'Pedido de compra aberto', '2026-01-11 10:00:00'),
  (9, 'PLANO', 1, 2, 'Peça chegou', '2026-01-12 10:00:00'),
  (10, 'REUNIAO', 1, 2, 'Ata publicada', '2026-01-10 08:30:00'),
  (11, 'REUNIAO', 2, 1, 'Outra reunião', '2026-01-10 16:00:00');
