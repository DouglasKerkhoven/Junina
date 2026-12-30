# Mapa de entidades

## Estado atual verificado

| Elemento e arquivo | Responsabilidade e vínculo atual | Escopo futuro e risco | Evolução proposta |
|---|---|---|---|
| Item, Domain/Entity/Item.cs | PK int Id, descrição, valor, quantidade e Ativo | Global; catálogo e saldo misturados | Separar Product e Inventory, preço por vigência, preservar IDs por mapeamento |
| Estoque, Domain/Entity/Estoque.cs | Coleção em memória; não é DbSet | Sem escopo persistente | Avaliar uso antes de substituir; saldo e movimento por estabelecimento |
| Venda, Domain/Entity/Venda.cs | PK int, FK ItemId, data, quantidade, total e FormaId | Global, referência direta ao item | Sale e SaleItem com snapshot do preço, empresa e estabelecimento |
| FormaPagamento, Domain/Entity/FormaPagamento.cs | Enum de meios de pagamento | Referência de catálogo | Manter códigos históricos; Payment para valores e meios múltiplos |
| IdempotencyRecord, Domain/Entity/IdempotencyRecord.cs | PK int e índice único global de UUID, hash e resposta | Sem tenant; hash vincula identidade e conteúdo no serviço | Chave composta com tenant, identidade, operação e chave |
| JuninaDbContext, Infra/JuninaDbContext.cs | Itens, Venda, IdempotencyRecords; FK restrita de Venda para Item | Sem filtro ou contexto de tenant | Introduzir contexto confiável e regras de escrita na fase futura |
| ItemRepository, Infra/Repository/ItemRepository.cs | Lista itens ativos globalmente e atualiza/desativa por ID | ID direto pode cruzar clientes se expandido sem proteção | Consultas e alterações por escopo e propriedade |
| VendaRepository, Infra/Repository/VendaRepository.cs | Relatórios globais por data com Item incluído; métodos de alteração e remoção | Vazamento de histórico e alterações sem escopo | Relatórios filtrados, histórico preservado e correções compensatórias |
| RegistrarVendaService, Application/RegistrarVendaService.cs | Transação, preço do servidor, baixa condicional, idempotência por identidade | Operação global; PATCH legado sem idempotência | Validar propriedade de cada item e caixa, atomicidade e chave por escopo |
| Identidade, Security/JuninaAuthorization.cs | Issuer e subject, políticas e resolvedor temporário | Sem vínculo persistente por tenant | User global e TenantMembership com concessões |
| Edge, Security/EdgeIdentity.cs | Issuer, subject e client ID, registro temporário, EdgeId e referências opcionais | Escopo declarado experimentalmente | Registro persistente e DeviceAssignment com vigência |
| Offline, Junina.OfflineSecurity/Contracts.cs | Concessões assinadas e sessão local volátil, referências de escopo opcionais | Sem isolamento comercial comprovado | Vínculo obrigatório a tenant e atribuição, revogação e persistência protegida |
| Auditoria, Junina.SecurityAudit/Model.cs | Evento com ator pseudonimizado, correlação e cadeia hash em memória | Sem tenant confiável ou durabilidade | Escopo validado, outbox, segregação de leitura e checkpoints externos |

Controllers Item, Vendas, Permissions e Edge expõem rotas por políticas existentes. A autorização de ação atual não verifica pertencimento a tenant. Migrations e snapshot refletem SQLite. Os testes cobrem transações, idempotência, autenticação, autorização, Edge, offline, auditoria e migrações sintéticas.

## Entidades futuras

| Conceito | Tipo, ID e proprietário | Relações e ciclo | Restrições e auditoria | Sync e fiscal |
|---|---|---|---|---|
| Tenant | Agregado, UUID, plataforma | 1:N Company e vínculos; provisiona, ativa, suspende, encerra | ID imutável; auditar transições | Referência assinada; sem CNPJ como ID |
| Company | Entidade, UUID, tenant | N:1 Tenant, 1:N Establishment; ativa ou encerra | Tenant obrigatório; dados jurídicos versionados | Dados mínimos por escopo; responsável fiscal |
| Establishment | Entidade, UUID, empresa | N:1 Company, 1:N Event e caixa | FK composta; inscrições por vigência | Escopo local; emissor fiscal |
| Event | Entidade, UUID, estabelecimento | N:1 estabelecimento; planejado, aberto, fechado | Datas válidas; simultaneidade permitida | Opcional na venda; não é emissor |
| CashRegister | Entidade, UUID, estabelecimento | 1:N CashSession; ativo ou desativado | Identidade local única no estabelecimento | Atribuição Edge; referência operacional |
| CashSession | Agregado, UUID, caixa | Aberta, fechada, reconciliada | Uma aberta por caixa como hipótese; auditar operador | Futuro sync; referência para venda |
| User | Referência externa, UUID interno, plataforma | Issuer e subject únicos; 1:N vínculos | Identidade validada e desvinculação auditada | Referência mínima; sem papel fiscal |
| TenantMembership | Entidade, UUID, tenant | N:1 User e Tenant; ativo, suspenso, revogado | Único por tenant e usuário | Versão de autorização; sem efeito fiscal |
| Role | Definição, UUID, tenant | N:N permissões via associação; versionado | Nome único no tenant; sem bypass | Projeção de concessões; sem efeito fiscal |
| Permission | Catálogo, código estável, plataforma | Referenciado por roles e grants; versionado | Lista explícita e revisão de escopo | Códigos permitidos; sem efeito fiscal |
| PermissionGrant | Entidade, UUID, tenant | Vínculo, role ou permissão e escopo; revogável | Hierarquia válida e vigência; auditar concessão | Versão e expiração; sem efeito fiscal |
| EdgeDevice | Entidade, UUID, registro Cloud | 1:N DeviceAssignment; pendente, ativo, suspenso, revogado | Identidade técnica distinta; rotação auditada | Chaves e estado confiáveis; sem emissão fiscal própria |
| DeviceAssignment | Entidade, UUID, tenant | N:1 dispositivo e escopo; início e fim | Sem sobreposição incompatível; transferência auditada | Concessão com escopo e versão |
| License | Agregado contratual, UUID, tenant | N:1 Subscription; ativa, expirada, suspensa | Limites versionados e auditados | Direito contratual limitado; sem autorização de ação |
| Subscription | Agregado contratual, UUID, tenant | 1:N licenças; vigência e cancelamento | Termos e mudanças auditados | Referência de direito; sem emissão fiscal automática |
| Product | Entidade, UUID, empresa | 1:N Inventory e preços; ativo ou desativado | SKU único por empresa; histórico preservado | Projeção de catálogo; classificação fiscal futura |
| Inventory | Agregado, UUID, estabelecimento | N:1 Product; 1:N movimentos | Único por escopo e produto; concorrência e saldo | Futuro sync de movimentos; sem documento fiscal |
| InventoryMovement | Registro imutável, UUID, inventory | Entrada, saída ou compensação | Quantidade e origem; chave idempotente | Replicável por identidade; referência da venda |
| Sale | Agregado, UUID, empresa e estabelecimento | 1:N itens e pagamentos, 0:N documentos | Preço congelado, total e estado; auditar commit | Futuro sync autorizado; origem fiscal separada |
| SaleItem | Entidade interna, UUID, venda | N:1 Sale e referência a Product | Quantidade positiva e snapshot de preço | Parte da venda; classificação preservada |
| Payment | Entidade interna, UUID, venda | N:1 Sale; autorizado, liquidado, estornado | Soma conciliada, referência externa protegida | Parte da venda; meio informado ao fiscal |
| FiscalDocument | Agregado, UUID, empresa e emissor | Referência a venda e série; pendente, autorizado, cancelado | Numeração e protocolo sob controle fiscal; auditar | Fluxo futuro próprio; retenção e contingência |
| AuditEvent | Registro, UUID, plataforma ou tenant | Correlaciona ator, operação e recurso | Append-only, cadeia e checkpoint autenticado; acesso segregado | Entrega futura durável; sem conteúdo fiscal sensível |

A atribuição de IDs e cardinalidades é proposta. Usuários e identidades externas são referências, licenças são direitos contratuais e relatórios são projeções. As regras fiscais específicas dependem de validação especializada.

