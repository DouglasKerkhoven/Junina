# Matriz de rastreabilidade

Os testes GranularAuthorizationTests verificam o motor. GranularSqlTests exercita API, SQL Server, escrita e rollback. granular_tests.py cobre identidade Keycloak, SQLite e navegador. GranularAuthorizationTests do frontend cobre estado por circuito.

| Nº | Cenário | Evidência |
|---:|---|---|
| 1 | Acesso autorizado | GranularSqlTests.RealSqlResourceAuthorizationAndCommitRevalidation |
| 2 | Sem permissão | ExplicitRoleAndActualScopeAreRequired |
| 3 | Sem vínculo | granular_tests: No membership |
| 4 | Entre tenants | GranularSqlTests e granular_tests |
| 5 | Entre empresas | ExplicitRoleAndActualScopeAreRequired e granular_tests |
| 6 | Estabelecimentos | MultipleRolesAndExplicitInheritanceRespectHierarchy e granular_tests |
| 7 | Eventos incompatíveis | MultipleRolesAndExplicitInheritanceRespectHierarchy |
| 8 | ID conhecido alheio | GranularSqlTests e granular_tests |
| 9 | Header adulterado | granular_tests: Header and body |
| 10 | Corpo adulterado | granular_tests: Header and body |
| 11 | Escopo inexistente | granular_tests: Unknown and missing |
| 12 | Recurso inexistente | granular_tests: Unknown and missing |
| 13 | Função inexistente | FailsClosed unknown-role |
| 14 | Permissão desconhecida | ExplicitRoleAndActualScopeAreRequired |
| 15 | Expiração | FailsClosed expired e future |
| 16 | Revogação | RevocationAndVersionAreRecheckedWithoutCache |
| 17 | Tenant suspenso | FailsClosed suspended e TenantContextTests |
| 18 | Fonte indisponível | FailsClosed source e GranularSqlTests |
| 19 | Administrador da plataforma | ExplicitRoleAndActualScopeAreRequired |
| 20 | Auditor escreve | ExplicitRoleAndActualScopeAreRequired |
| 21 | Múltiplas funções | MultipleRolesAndExplicitInheritanceRespectHierarchy |
| 22 | Múltiplos tenants | granular_tests: concurrent e browser switch |
| 23 | Troca durante requisição | Frontend LateResponseCannotRestorePreviousTenantPermissions |
| 24 | Concorrência | ConcurrentDecisionsDoNotShareIdentityOrTenant e granular_tests |
| 25 | Circuitos isolados | Frontend CircuitsDoNotShareState |
| 26 | Resposta atrasada | Frontend LateResponseCannotRestorePreviousTenantPermissions |
| 27 | Token de dispositivo | GranularSqlTests e granular_tests |
| 28 | Grant offline | offline_tests: negação no endpoint humano |
| 29 | Sessão offline | offline_tests: negação no endpoint humano |
| 30 | Escrita autorizada | GranularSqlTests e granular_tests |
| 31 | Escrita negada | GranularSqlTests: revalidação e rollback |
| 32 | Auditoria sem segredos | audit_logs.py e security_audit_tests.py |
| 33 | Fora de Homologation | GranularRegistrationTests |

A matriz identifica a prova prevista. O resultado efetivo depende da execução do CI e dos testes SQL habilitados. Caixa não possui modelo operacional e sua negação é verificada.
