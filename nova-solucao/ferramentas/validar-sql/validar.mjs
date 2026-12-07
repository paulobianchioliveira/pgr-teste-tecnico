// Executa no PGlite (PostgreSQL em WASM, em memória, sem rede) o esquema original, a massa de teste, os índices
// e o SQL gerado pela API para cada cenário. Imprime as linhas de cada instrução.
import { PGlite } from '@electric-sql/pglite';
import { readFileSync } from 'node:fs';

const [schema, massa, indices, cenariosJson] = process.argv.slice(2);
const db = new PGlite();
for (const arquivo of [schema, massa, indices]) {
  await db.exec(readFileSync(arquivo, 'utf8'));
}
const versao = await db.query('select version()');
console.log('#', versao.rows[0].version);

const cenarios = JSON.parse(readFileSync(cenariosJson, 'utf8'));
let falhas = 0;
for (const c of cenarios) {
  try {
    const resultados = await db.exec(c.sql);
    const comLinhas = resultados.filter(r => r.fields.length > 0);
    if (comLinhas.length !== c.instrucoes) {
      throw new Error(`esperava ${c.instrucoes} conjuntos de resultado, veio ${comLinhas.length}`);
    }
    console.log(`\n=== ${c.nome}`);
    comLinhas.forEach((r, i) => {
      console.log(`  [${i}] colunas: ${r.fields.map(f => f.name).join(',')}`);
      for (const linha of r.rows) console.log('     ' + JSON.stringify(linha));
    });
  } catch (e) {
    falhas++;
    console.log(`\n=== ${c.nome} FALHOU: ${e.message}`);
  }
}

// Plano de execução: o índice serve às buscas por chave estrangeira
await db.exec('SET enable_seqscan = off');
const plano = await db.query('EXPLAIN SELECT count(*) FROM piap WHERE reuniao_id = 1');
console.log('\n# EXPLAIN piap por reunião:', plano.rows.map(r => r['QUERY PLAN']).join(' | '));
const idx = await db.query("SELECT indexname FROM pg_indexes WHERE schemaname='public' AND indexname LIKE 'ix\\_%' ORDER BY 1");
console.log('# índices:', idx.rows.map(r => r.indexname).join(', '));
console.log(`\n# ${cenarios.length - falhas}/${cenarios.length} cenários executados sem erro`);
process.exit(falhas ? 1 : 0);
