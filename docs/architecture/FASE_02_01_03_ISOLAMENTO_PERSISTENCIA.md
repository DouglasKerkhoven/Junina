# Fase 2.1.3 — Isolamento de persistência

Prova de conceito experimental em Junina.TenantPersistence, separada do JuninaDbContext comercial. O endpoint GET /api/lab/tenant-persistence/products existe somente em Homologation com TenantLab e TenantPersistence explicitamente habilitados. A política de contexto humano existente resolve o vínculo a cada requisição. O adaptador lê exclusivamente o contexto validado no servidor.

```mermaid
flowchart LR
    H[Identidade humana] --> P[Política de tenant]
    P --> C[Contexto validado]
    C --> D[DbContext por operação]
    D --> F[Filtros e validação]
    F --> R[SQL Server com RLS]
```

O modelo demonstra propriedade e integridade, sem alterar itens e vendas globais existentes. O seletor Blazor pode exibir uma seleção temporariamente desatualizada até a próxima revalidação. A API revalida antes da operação. Autorizações de empresa, estabelecimento e ação ainda exigem políticas próprias.

## Controles

O contexto exige um tenant não vazio e é imutável durante sua vida. Filtros parametrizados pela instância restringem leituras. SaveChanges valida propriedade e atribui o tenant a novas entidades sem valor. Chaves compostas protegem vínculos. A camada de comandos limita operações a métodos internos de leitura e SaveChanges e rejeita caminhos EF de contorno. O controle não protege contra código com acesso direto à conexão.

SQL Server aplica filtros e bloqueios por SESSION_CONTEXT. SQLite usa FKs e validação de arquivo, sem RLS nativa. Ver os documentos específicos para fronteiras e riscos. A aplicação comercial e migrations anteriores permanecem intactas.

## Rastreabilidade

| Requisito | Controle | Evidência |
|---|---|---|
| Contexto confiável | ValidatedTenantScope e política existente | testes TenantContextTests e bloqueio de configuração |
| Leitura e escrita | filtros e ValidateWrites | PersistenceTests read, cross-read, insert-mismatch, change-owner |
| Integridade | FKs compostas e índices | cross-fk, company-fk, stock-fk, sale-product-fk, event-fk |
| Contornos | QueryGuard e CommandGuard | ignore-filters, from-sql, raw-sql, bulk-update, bulk-delete |
| Concorrência | contexto por operação e índice único | concurrency, model-cache, idempotency-race |
| Banco | RLS e sessão por abertura | RlsBlocksUnscopedAndCrossTenantSqlAndPolicyChanges, PooledConnectionResetAndSessionFailureAreObserved |
| Edge | arquivo identificado e FK | EdgeFileTests |
| Recuperação | backup, restore e reconciliação controlada | SelectiveRecovery |

A validação de vínculo antecede a transação. Uma revogação posterior não desfaz operações confirmadas. A fase seguinte deve avaliar revalidação para operações críticas e autorização por recurso. Produção permanece bloqueada até revisão independente, persistência de vínculos e provas operacionais.

## Matriz de cenários adversariais

Os casos de PersistenceTests são executados em SQLite e SQL Server reais no workflow dedicado. Os testes de contexto e registro pertencem a Junina.Tests. Limitações não contam como aprovações de segurança.

| Nº | Cenário | Classificação | Evidência |
|---|---|---|---|
| 1 | Leitura autorizada | Aprovado | read |
| 2 | Leitura cruzada | Aprovado | cross-read |
| 3 | ID conhecido de outro tenant | Aprovado | cross-read |
| 4 | Inserção divergente | Aprovado | insert-mismatch |
| 5 | Mudança de proprietário | Aprovado | change-owner |
| 6 | Alteração cruzada | Aprovado | cross-update |
| 7 | Exclusão cruzada | Aprovado | cross-delete |
| 8 | Relacionamento entre tenants | Aprovado | cross-fk |
| 9 | Relacionamento entre empresas | Aprovado | company-fk |
| 10 | Venda com produto de outro tenant | Aprovado | sale-product-fk |
| 11 | Estoque em estabelecimento incorreto | Aprovado | stock-fk |
| 12 | Ausência de contexto | Aprovado | missing-context |
| 13 | Contexto inválido | Aprovado | missing-context e TenantContextTests |
| 14 | Tenant suspenso | Aprovado | TenantContextTests.SourceFailureSuspensionAndVersionChangeAreRechecked |
| 15 | Vínculo revogado | Aprovado | HumanMembershipControlsRealSqlPersistence e TenantContextTests |
| 16 | Fonte de vínculos indisponível | Aprovado | HumanMembershipControlsRealSqlPersistence e TenantContextTests |
| 17 | IgnoreQueryFilters | Aprovado | ignore-filters |
| 18 | SQL direto | Limitação conhecida | raw-sql bloqueia EF; ADO com credencial direta permanece fora da fronteira |
| 19 | FromSql | Aprovado | from-sql |
| 20 | ExecuteUpdate | Aprovado | bulk-update |
| 21 | ExecuteDelete | Aprovado | bulk-delete |
| 22 | Entidade anexada | Aprovado | manual-attach |
| 23 | Concorrência | Aprovado | concurrency |
| 24 | Cache do modelo | Aprovado | model-cache |
| 25 | Reutilização de conexão | Aprovado | PooledConnectionResetAndSessionFailureAreObserved e UnverifiedExternalOpenAndPoolingAreRejected |
| 26 | Falha de sessão | Aprovado | PooledConnectionResetAndSessionFailureAreObserved e UnsafeSqlIdentityFailsClosedAndIsAudited |
| 27 | Rollback | Aprovado | rollback |
| 28 | Retry após falha | Aprovado | retry |
| 29 | Idempotência | Aprovado | idempotency e idempotency-race |
| 30 | Recuperação seletiva | Aprovado | SelectiveRecovery |
| 31 | Fora de Homologation | Aprovado | TenantPersistenceRegistrationTests e TenantContextTests |
| 32 | Segredos em logs | Limitação conhecida | Scanners de CI cobrem padrões conhecidos e testes de auditoria cobrem exclusão de tokens. Revisão de logs continua necessária. |
| 33 | Alteração da política RLS | Aprovado | RlsBlocksUnscopedAndCrossTenantSqlAndPolicyChanges |
| 34 | Alteração de SESSION_CONTEXT | Limitação conhecida | A sessão read_only bloqueia alteração. Credencial com SQL arbitrário pode escolher tenant em nova sessão. |
| 35 | SQLite com tenant incompatível | Aprovado | EdgeFileTests |

## Auditoria e validação local

O adaptador registra leitura permitida, falha da operação, divergência de propriedade, falha de integridade e falha de configuração de sessão. Os sinais não incluem payloads ou identificadores solicitados. A integração preserva a pseudonimização e os limites do gravador existente. A auditoria não é transacional e pode perder eventos em falhas do armazenamento de auditoria.

A solução foi restaurada e compilada em Release em cópia isolada. Os testes passaram com 189 em Junina.Tests e 61 em Junina.TenantPersistence.Tests, sem falhas ou testes ignorados, com SQL Server real habilitado. A execução de CI é necessária para confirmar o ambiente Linux e os workflows integrados.
