# Matriz de rastreabilidade

| Requisito | Componente e implementação | Teste ou evidência | Limitação | Resultado |
|---|---|---|---|---|
| JWT assinatura, issuer, audience, validade, tipo e client | API, `Security/ApiSecurity.cs`, `Security/EdgeIdentity.cs` | `ApiAuthenticationTests.InvalidTokensAreRejected`, `EdgeAuthorizationTests.InvalidAccessTokensAreRejected`, OIDC real | Provedor de laboratório | Coberto nos cenários indicados |
| OIDC code, PKCE, state, nonce e sessão | Frontend, `Security/FrontendSecurity.cs` | `homologation/oidc_tests.py`, `browser_tests.py`, Playwright | Dependência do comportamento do middleware OIDC | Exige CI integrado |
| Cookie, destino do bearer e isolamento | Frontend, `Security/FrontendSecurity.cs` | `FrontendSecurityTests`, OIDC e navegador | Token em memória do servidor; reinício encerra sessão | Cobertura parcial |
| Origem de WebSocket | Frontend, `Security/BrowserOrigin.cs`, `Program.cs` | `BrowserOriginTests`, Playwright | Host e proxy devem ser confiáveis | Coberto por testes unitários |
| Negação por padrão e concessão explícita | API, `Security/JuninaAuthorization.cs` | `AuthorizationTests`, `IntegratedSecurityAdversarialTests.DefaultAndFallbackPoliciesDenyEvenAuthenticatedIdentities` | Resolvedor temporário | Coberto |
| Acesso direto, headers e revogação | API, `Security/JuninaAuthorization.cs` | `AuthorizationTests.NoGrantsCannotBypassWithHeadersOrBody`, `RevokedAndForeignIdentityCannotReplayOrChangeStock` | Concessões de laboratório | Coberto |
| Transação, estoque e idempotência | `Application/RegistrarVendaService.cs` | `InventoryAndSalesCharacterizationTests`, auditoria integrada | SQLite sintético; PATCH legado sem chave | Coberto para POST |
| Manipulação do ID de edição | `Controllers/ItemController.cs`, `Application/AtualizarItem.cs` | `IntegratedSecurityAdversarialTests.RouteIdCannotBeReplacedByBodyAndMissingItemsReturnNotFound` | Não há escopo multiempresa | Coberto |
| Identidade de dispositivo e revogação | `Security/EdgeIdentity.cs` | `EdgeAuthorizationTests`, `edge_tests.py` | Registro temporário e bearer | Cobertura de laboratório |
| Assinatura, escopo, tempo e replay offline | `Junina.OfflineSecurity/GrantValidator.cs`, `OfflineRuntime.cs`, `TrustedTime.cs` | `OfflineSecurityTests`, `OfflineSessionPolicyTests`, `offline_tests.py` | Relógio simulado não prova 72 horas reais | Cobertura de laboratório |
| Reinício sem rede e restauração de confiança | `Junina.OfflineEdge/EdgeProgram.cs`, `MemoryStores.cs` | `offline_tests.py` reinício e reconexão | Ausência de persistência durável | Exige CI integrado |
| Auditoria, cadeia e limites | `Junina.SecurityAudit/Store.cs`, `Integrity.cs`, `Catalog.cs` | `SecurityAuditTests`, `security_audit_tests.py` | Memória volátil e sem âncora externa | Cobertura de laboratório |
| Saturação anônima | `Security/AuditIntegration.cs`, `Junina.SecurityAudit/Store.cs` | `IntegratedSecurityAdversarialTests.UnauthenticatedRequestsCannotSaturateAuthorizationOrExposeBusinessData` | Teste confirma negação e falha observável após lotação; eventos podem ser perdidos | Bloqueador operacional |
| Segredos e dependências | `scripts/security_scan.py`, workflows CI e OIDC | Scanner de formatos, NuGet e pip-audit | Não detecta todos os segredos ou vulnerabilidades | Exige CI |

## Inventário das rotas da API

Humana usa bearer comercial. Edge usa esquema e audiência próprios. A ausência de credencial válida resulta em 401. Identidade autenticada sem concessão exigida recebe 403. A rota de identidade permite qualquer identidade humana válida e retorna apenas suas concessões.

| Método | Rota | Policy | Identidade | Permissão |
|---|---|---|---|---|
| `GET` | `/api/me/permissions` | `junina.identity` | `Humana` | `identidade válida` |
| `GET` | `/api/item` | `items.read` | `Humana` | `items.read` |
| `GET` | `/api/item/id/{id}` | `items.read` | `Humana` | `items.read` |
| `POST` | `/api/item` | `items.create` | `Humana` | `items.create` |
| `PATCH` | `/api/item/id/{id}` | `items.update` | `Humana` | `items.update` |
| `DELETE` | `/api/item/id/{id}` | `items.deactivate` | `Humana` | `items.deactivate` |
| `PATCH` | `/api/item/baixa` | `sales.create` | `Humana` | `sales.create` |
| `POST` | `/api/vendas` | `sales.create` | `Humana` | `sales.create` |
| `GET` | `/api/vendas` | `reports.read` | `Humana` | `reports.read` |
| `GET` | `/api/vendas/inicio/{inicio}/fim/{fim}` | `reports.read` | `Humana` | `reports.read` |
| `GET` | `/api/edge/me` | `edge.identity.read` | `Edge` | `edge.identity.read` |
| `POST` | `/api/edge/heartbeat` | `edge.heartbeat.write` | `Edge` | `edge.heartbeat.write` |

A política padrão e a fallback negam acesso. Os testes inspecionam os 12 endpoints de controllers e exercitam chamadas HTTP diretas. Novas rotas devem receber policy explícita e testes negativos.
