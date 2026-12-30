# Modelo de domínio proposto

## Convenções

O modelo é conceitual. Entidades têm identidade e ciclo de vida; agregados delimitam invariantes e transações. Referências externas identificam registros mantidos por outro domínio. Projeções atendem consultas e podem ser reconstruídas. IDs não concedem acesso por si mesmos. Definir limites finais de agregados por testes de concorrência.

## Agregados e responsabilidades

- Tenant controla o ciclo de vida do cliente. Company contém identidade jurídica. Establishment referencia Company. Event pertence a um estabelecimento e pode coexistir com outros eventos.
- CashRegister identifica o caixa físico ou lógico. CashSession delimita abertura, operador, fechamento e reconciliação. Uma sessão aberta por caixa é a hipótese inicial a validar.
- User é identidade global baseada em issuer e subject. TenantMembership vincula usuário a cliente. Role agrupa permissões e PermissionGrant atribui escopo explícito. Administrador de plataforma usa fluxo separado e auditado.
- Product pertence à empresa e preserva identidade comercial. Preço pode variar por estabelecimento ou evento por tabela de preços com vigência. Inventory pertence ao estabelecimento e produto, com segregação adicional por evento quando necessário. InventoryMovement é registro append-only de origem, quantidade, motivo e correlação.
- Sale agrega SaleItem e Payment. O preço, descontos, moeda, quantidade e totais praticados ficam congelados na venda. Cancelamento e estorno geram movimentos compensatórios e referências ao original. Relatórios são projeções por escopo autorizado.
- FiscalDocument referencia venda e estabelecimento emissor. Guarda chave, série, número, situação, protocolo e evidência conforme política fiscal futura. Uma venda pode originar documentos conforme regras fiscais. Falha fiscal cria estado pendente e reconciliação explícita.
- EdgeDevice representa uma identidade técnica. DeviceAssignment delimita períodos e escopo autorizado. License e Subscription representam direitos contratuais distintos de permissões. AuditEvent registra ação, sujeito, escopo e correlação.

## Ciclo de vida do tenant

| Estado | Transições e efeitos propostos |
|---|---|
| Provisioning | Criado sem acesso comercial. Preparar dados, administrador inicial verificado e infraestrutura. Falhas podem ser retomadas com idempotência. |
| Active | Permitir login condicionado ao vínculo e autorização. Emitir concessões offline apenas conforme licença e política de risco. |
| Suspended | Bloquear novas operações comerciais e concessões. Revogar dispositivos online. Preservar histórico e obrigações fiscais. Consulta e exportação dependem de política específica. |
| Active após reativação | Exigir decisão autorizada, revalidar vínculos, dispositivos e licenças. Não restaurar concessões revogadas automaticamente. |
| Closing | Encerrar operações, reconciliar pendências, exportar mediante autorização e cumprir retenção fiscal. |
| Archived | Dados preservados conforme retenção e obrigações. Acesso excepcional, auditado e limitado. Exclusão depende de política aprovada. |

Estado contratual e estado da licença são independentes do estado do tenant. Login pode permitir acesso limitado à situação contratual sem autorizar comércio. Suspensão offline só se torna conhecida após comunicação ou expiração da concessão. Dados pendentes são preservados para reconciliação autorizada. Emissão, cancelamento e obrigações fiscais pendentes exigem tratamento específico e revisão jurídica.

## Autorização

A identidade humana é global, autenticada por issuer e subject validados. O vínculo ativo contém estado e concessões. Permissões são explícitas, com escopo de tenant, empresa, estabelecimento, evento ou caixa. Uma concessão ampla só se estende a descendentes se declarada. A interseção entre vínculo, permissão, recurso e estado determina acesso. Permissões não são inferidas do nome de perfil ou licença.

O seletor Blazor solicita um tenant. O servidor verifica associação ativa e cria contexto imutável para a operação. Troca de tenant revalida a associação e invalida dados de interface e caches do contexto anterior. Cada chamada e tarefa revalida o escopo. Revogação prevalece em chamadas posteriores.

## Licenciamento e fiscal

Avaliar assinatura por tenant com limites contratuais por empresa, estabelecimento, caixa ou dispositivo. Operadores, eventos e volume são métricas possíveis que exigem definição comercial. Licença válida não concede permissão. Expiração bloqueia novas operações conforme política contratual, preservando consulta autorizada e reconciliação fiscal. Não definir preços nesta fase.

A empresa e o estabelecimento emissor mantêm CNPJ, inscrições estaduais ou municipais e referência protegida a certificado. Séries e numeração devem ter unicidade no contexto fiscal aplicável e controle concorrente. NF-e, NFC-e e NFS-e exigem avaliação específica de regras, jurisdição, contingência, cancelamento e retenção. O documento fiscal referencia a venda, com estado próprio. A indisponibilidade do provedor exige fila e reconciliação conforme regras fiscais aprovadas. Não prometer emissão em contingência antes da validação especializada.

