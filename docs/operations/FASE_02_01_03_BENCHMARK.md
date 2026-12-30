# Benchmark experimental

Os testes BenchmarkSqlite e BenchmarkSqlServer medem inserções em lotes de 100 e 1.000 produtos, uma transação explícita, abertura e configuração de sessão em 20 amostras e leituras indexadas de dois tenants com concorrência 4 e 40 amostras por volume. Coletam p50, p95, p99, throughput, erros, CPU lógica e memória disponível ao runtime. Planos são coletados por EXPLAIN QUERY PLAN e SET STATISTICS XML com identidade de laboratório.

Defina TENANT_LAB_BENCHMARK_PATH para diretório exclusivo de saída. O workflow publica somente JSON agregado. As medidas incluem custos do ambiente, do driver e da abertura sem pooling. A memória informada pelo runtime não equivale necessariamente ao limite do container SQL.

## Custos e licença

SQL Server Developer é destinado a desenvolvimento, teste e demonstração. Produção requer edição e licença apropriadas ou serviço gerenciado. Avaliar licenciamento por núcleo ou servidor e CAL conforme edição, modalidade e contrato, custos de CPU, memória, armazenamento, backup, disponibilidade e operação. Não há estimativa comercial sem dimensionamento e proposta do fornecedor.

Referências [guia de licenciamento SQL Server 2022](https://download.microsoft.com/download/9/3/d/93d32de6-f268-45ed-ba25-2f9a6756b6af/SQL_Server_2022_Licensing_guide.pdf) e [edições suportadas](https://learn.microsoft.com/sql/sql-server/editions-and-components-of-sql-server-2022). Resultados locais não garantem capacidade comercial.

## Medição local

Ambiente Windows, .NET 10 alvo, SQL Server 2022 Developer 16.0.4236.2 em Docker Desktop e SQLite local. O runtime informou 16 CPUs lógicas e 34.091.548.672 bytes de memória disponível. Dois tenants, concorrência 4, 40 leituras por volume. Latências em ms e vazão em operações/s.

| Provedor | Inserções por lote | p50 | p95 | p99 | Vazão | Erros |
|---|---:|---:|---:|---:|---:|---:|
| SQLite | 100 | 1,09 | 1,52 | 1,63 | 2.410 | 0 |
| SQLite | 1.000 | 1,24 | 4,73 | 4,91 | 2.288 | 0 |
| SQL Server | 100 | 23,70 | 26,98 | 27,03 | 169 | 0 |
| SQL Server | 1.000 | 23,60 | 26,47 | 26,48 | 172 | 0 |

| Operação | SQLite | SQL Server |
|---|---:|---:|
| Inserção de 100 | 10,07 ms | 35,93 ms |
| Inserção de 1.000 | 30,93 ms | 102,93 ms |
| Transação | 12,32 ms | 26,15 ms |
| Abrir e configurar, p50 / p95 / p99 | 0,13 / 0,25 / 0,66 ms | 12,72 / 14,64 / 15,22 ms |
| Gerar 10.000 UUID v4 / v7 | 2,37 / 0,67 ms | 0,56 / 0,83 ms |

Os planos usaram índice de cobertura da chave composta no SQLite e Clustered Index Seek em PK_Products no SQL Server. Cada lote de UUID teve 10.000 valores distintos. O teste de ordenação mostra que uniqueidentifier no SQL Server não segue a ordem temporal de UUID v7. A geração foi medida uma vez por provedor e sofre influência de aquecimento do runtime. As amostras são pequenas e servem apenas como referência experimental.
