# Fase 1.11 — Decisões aprovadas

## Registro da autorização

O responsável pelo produto aprovou a Fase 1.10. A solicitação da Fase 1.11 autoriza formalizar as diretrizes abaixo e preparar o plano da Fase 2.0. A evidência é o texto fornecido pelo responsável na solicitação desta fase. Não foi informada identidade nominal ou data de assinatura de cada área.

O backend de referência é `4d841ac67af7eda392e6d3c97f7f21904d13ac76` na branch `feature/fase-00-baseline`. O CI 102 passou. O frontend foi consultado na mesma branch em `227eb9d2460dfe8477b4a0b2648cfc3b26e52102`.

Esta autorização cobre somente documentação. A Fase 2.0.1 exige autorização explícita futura para implementação. Os documentos das Fases 1.9 e 1.10 preservam o estado conhecido naquelas etapas.

## Diretrizes autorizadas

### Arquitetura geral

Aprovados Cloud + Edge, monólito modular inicial, .NET 10 no backend e separação por módulos de negócio. Serviços independentes poderão ser avaliados quando houver justificativa técnica ou comercial. A divisão em microserviços não é requisito inicial.

### DEC-001 — Banco Cloud

Aprovação parcial. SQL Server é candidato preferencial, PostgreSQL é alternativa e EF Core é a tecnologia de persistência. A escolha definitiva depende da comparação de custos, hospedagem, licenciamento e operação. Avaliar carga, disponibilidade, recuperação, suporte e dependência de fornecedor com cotações equivalentes. Não há autorização para migrations específicas do banco Cloud.

### DEC-002 — Multi-tenancy

Aprovado como diretriz o banco compartilhado com TenantId inicialmente. Tenant é a fronteira obrigatória de isolamento. A hierarquia proposta é Cliente/Tenant → Empresa → Estabelecimento → Evento → Edge → Caixa. Memberships e permissões explícitas devem usar o contexto autenticado. Constraints e relacionamentos devem impedir vínculos cruzados. Testes negativos de acesso entre tenants são obrigatórios. Banco dedicado por cliente permanece uma possibilidade futura mediante requisitos próprios.

A implementação do domínio depende de fase específica. A hierarquia não concede acesso automaticamente aos recursos subordinados.

### DEC-003 — Edge

Aprovados SQLite local, uma autoridade ativa de escrita por escopo de estoque, comunicação dos caixas com o Edge pela LAN e continuidade sem Internet conforme as políticas de segurança e licenciamento. A venda só pode ser confirmada após persistência transacional durável. Não admitir escritores independentes sobre o mesmo estoque. Recuperação exige fencing e controle da geração de autoridade.

Hardware, standby, failover automático, RPO, RTO, procedimento de recuperação, operação sem LAN e tempo máximo desconectado seguem pendentes. Uma lease remota não interrompe um Edge isolado. A troca exige comprovar que o escritor anterior não pode continuar escrevendo.

### DEC-004 — PDV

Aprovada a avaliação futura de Blazor WebAssembly/PWA como candidato preferencial. O PDV se comunica com a API Edge. IndexedDB guarda comandos pendentes e não confirma a venda. Avaliar agente local para periféricos. Blazor Interactive Server local e desktop permanecem alternativas.

A escolha definitiva depende de prova de conceito com impressoras térmicas, leitores, operação sem Internet, perda da LAN, reinício, atualizações, segurança e recuperação de pendências. A prova não foi iniciada e o frontend não foi convertido.

### DEC-005 — Sincronização

Aprovados Outbox/Inbox, OperationId globalmente único, idempotência, deduplicação, entrega at-least-once com efeitos idempotentes, checkpoints transacionais, retry com backoff, dead-letter, replay auditado e versionamento de contratos. Movimentos de estoque são imutáveis e a reconciliação ocorre por movimentos. Last-write-wins não deve ser usado para saldo.

Antes de implementar, aprovar regras detalhadas de conflitos, cancelamentos, compensações, ordenação e transferências. A diretriz não define essas regras.

### DEC-006 — Segurança e identidade

Aprovada e priorizada a direção OIDC/OAuth 2.0, com access tokens e validação de assinatura, emissor, audiência e expiração. Aplicar políticas com negação por padrão, autorização por tenant, estabelecimento e permissão, MFA administrativo e identidade individual de Edge com credenciais rotacionáveis. Prever gestão segura de segredos, auditoria de operações sensíveis e suporte limitado e auditável. Para operação offline, usar concessões assinadas e temporárias, com regras de expiração e revogação a definir.

O provedor definitivo permanece pendente. Keycloak, Microsoft Entra External ID, Auth0 e OpenIddict são candidatos à avaliação. Não há contratação ou escolha de fornecedor autorizada. O [plano da Fase 2.0](FASE_02_00_PLANO_SEGURANCA_IDENTIDADE.md) descreve as dependências.

### DEC-007 — Fiscal

Aprovada a separação entre registro da venda e autorização fiscal, com integração desacoplada, estados fiscais independentes, guarda segura de certificados e XML, histórico e auditoria. Provedor, modelos aplicáveis, regimes tributários, cobertura por UF, contingência, custos e validação contábil e fiscal permanecem pendentes. Nenhuma integração fiscal foi autorizada nesta fase.

### COM-001 — Licenciamento

Aprovada como diretriz comercial inicial a cobrança SaaS por estabelecimento e capacidade contratada, com quantidade de caixas e eventos conforme o plano. Ativação e renovação centralizadas, concessões offline assinadas digitalmente, transferência controlada de dispositivos e auditoria de ativação e uso.

Preços, planos, limites, tolerância offline, suspensão e política comercial exigem aprovação posterior.

### OPS-001 — Continuidade

A aprovação definitiva permanece pendente. Metas anteriores são hipóteses de planejamento. RPO, RTO, disponibilidade e capacidade dependem de requisitos, custos e ensaios. O [checklist operacional](../operations/FASE_01_10_PENDENCIAS_OPERACIONAIS.md) permanece aberto, inclusive identificação e recuperação do SQLite operacional.

### GOV-001 — LGPD e governança

Aprovadas como diretrizes técnicas privacidade desde a concepção, minimização de dados, isolamento entre clientes, controle de acesso, auditoria e proteção de dados e segredos. Minimizar informações pessoais em logs. Definições jurídicas, contratuais, fiscais e de retenção permanecem pendentes de validação pelas áreas responsáveis.

## Matriz consolidada

| ID | Situação autorizada | Condição ou decisão pendente | Responsável proposto |
|---|---|---|---|
| Arquitetura geral | Diretriz aprovada | Evolução para serviços independentes exige justificativa | Produto e TI |
| DEC-001 | Parcial | Escolha e hospedagem do banco Cloud | TI e financeiro |
| DEC-002 | Diretriz aprovada | Modelagem e implementação em fase própria | TI e segurança |
| DEC-003 | Diretriz aprovada | Hardware, standby, failover, RPO/RTO, recuperação e desconexão | TI e operações |
| DEC-004 | Avaliação futura aprovada | Escolha após prova de conceito | Produto e operações |
| DEC-005 | Diretriz aprovada | Regras de conflitos, cancelamento, compensação, ordenação e transferências | TI e produto |
| DEC-006 | Diretriz aprovada e priorizada | Provedor, custos, integração e políticas offline | Segurança, TI e produto |
| DEC-007 | Diretriz aprovada | Provedor, modelos, UF, regime, contingência e custos | Fiscal e contador |
| COM-001 | Diretriz comercial inicial aprovada | Preços, planos, limites, tolerância e suspensão | Produto e financeiro |
| OPS-001 | Pendente | Metas e responsabilidades de continuidade | Operações e produto |
| GOV-001 | Diretriz técnica aprovada | Regras jurídicas, contratuais, fiscais e de retenção | Jurídico e privacidade |

As áreas são indicações de responsabilidade, sujeitas à designação de pessoas. Aprovar uma diretriz não autoriza automaticamente sua implementação ou contratação.

## Condições e revisão

Revisar cada decisão quando houver mudança de requisito, evidência de segurança, custo, desempenho, obrigação fiscal ou capacidade operacional. Registrar a alternativa escolhida, responsável, data, evidências, riscos e efeitos no roadmap. Preservar o histórico das decisões anteriores.

A Fase 2.0.1 permanece aguardando autorização de implementação. Não houve alteração de código, dependências, infraestrutura, bancos ou migrations nesta fase.
