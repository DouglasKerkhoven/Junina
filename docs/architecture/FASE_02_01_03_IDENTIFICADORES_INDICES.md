# Identificadores e índices

Novos IDs sintéticos usam Guid.CreateVersion7 do .NET. Os testes verificam formato, round-trip e unicidade amostral. IDs históricos inteiros permanecem intactos. A representação SQLite do provedor é textual e SQL Server usa uniqueidentifier. A ordenação de uniqueidentifier não deve ser tratada como ordem cronológica de UUID v7.

As PKs compostas iniciam por TenantId. FKs incluem tenant e empresa ou estabelecimento conforme a relação. Índices únicos protegem SKU, estoque e idempotência. Planos do laboratório e latências são coletados nos artefatos de benchmark.

Alternativas a avaliar incluem binary(16) com convenção explícita de bytes, índice clustered sequencial separado e PK simples com chave alternativa composta. Validar ordenação, tamanho, fragmentação e interoperabilidade Cloud/Edge com carga representativa. Timestamp do UUID não autoriza acesso.
