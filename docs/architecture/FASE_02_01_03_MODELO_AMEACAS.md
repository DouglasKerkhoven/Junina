# Modelo de ameaças

| Ameaça | Controle | Limitação |
|---|---|---|
| ID de outro tenant | filtro por instância, RLS e PK composta | acesso direto ao arquivo SQLite |
| FK de outro tenant ou empresa | FKs compostas | autorização de ação e recurso ainda futura |
| Alterar TenantId | validação de SaveChanges e bloqueio SQL | acesso administrativo mantém poder |
| IgnoreQueryFilters e FromSql | guardas EF e RLS SQL | código com conexão direta pode contornar guardas |
| ExecuteUpdate e ExecuteDelete | bloqueados na camada experimental | novos caminhos precisam de revisão |
| Sessão reaproveitada | configuração verificada a cada abertura, pooling desabilitado | credencial com SQL arbitrário escolhe sessão nova |
| Revogação durante transação | revalidação por nova operação | transação já iniciada pode concluir |
| Replay cruzado | índice único com escopo e hash | proprietário e dispositivo precisam de identidade confiável |
| Vazamento em logs | auditoria pseudonimizada e erro genérico | auditoria experimental volátil |

A fronteira inclui aplicação, identidade SQL de privilégio mínimo e infraestrutura. Nenhum controle de banco autentica sozinho a identidade humana. Não registrar tokens, strings de conexão ou payloads completos.
