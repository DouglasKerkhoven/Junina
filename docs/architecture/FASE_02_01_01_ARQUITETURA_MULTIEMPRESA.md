# Fase 2.1.1 — Arquitetura multiempresa proposta

**Estado** Proposta para revisão independente. Nenhuma decisão foi aprovada nesta fase.

## Baseline e limites

Backend na origem `f0ed65c9a18339196129e47509857ccb6d6f66c6` e frontend na origem `6504355e0b2108a9cca417cb45ae19e8cfb1f269`. A aplicação atual usa SQLite via EF Core, itens e vendas globais, JWT humano, políticas explícitas com concessões temporárias e identidade Edge experimental. O frontend é Blazor Server. A segurança offline e a auditoria têm armazenamento volátil. Não existe isolamento multiempresa operacional.

Esta fase entrega somente documentos e ajustes de CI. Não cria entidades persistentes, migrations, licenças, documentos fiscais nem operações comerciais offline.

## Hierarquia proposta

Tenant é o cliente contratante. Company é a entidade jurídica responsável por operações e documentos fiscais. Um tenant pode contratar uma ou várias empresas. Uma empresa possui um ou vários estabelecimentos, com inscrições e CNPJs próprios quando aplicável. Um estabelecimento suporta eventos simultâneos e operação permanente. Event é opcional na venda e não substitui o estabelecimento. CashRegister pertence ao estabelecimento. CashSession vincula caixa, operador e intervalo de operação.

CNPJ e inscrições são atributos fiscais validados conforme regras aplicáveis. Não são chaves primárias nem fronteiras de isolamento. Um usuário global pode ter vínculos independentes com vários tenants.

```mermaid
erDiagram
    TENANT ||--o{ COMPANY : contrata
    COMPANY ||--o{ ESTABLISHMENT : opera
    ESTABLISHMENT ||--o{ EVENT : sedia
    ESTABLISHMENT ||--o{ CASH_REGISTER : possui
    CASH_REGISTER ||--o{ CASH_SESSION : abre
    USER ||--o{ TENANT_MEMBERSHIP : participa
    TENANT ||--o{ TENANT_MEMBERSHIP : vincula
    TENANT_MEMBERSHIP ||--o{ PERMISSION_GRANT : recebe
    COMPANY ||--o{ PRODUCT : publica
    ESTABLISHMENT ||--o{ INVENTORY : controla
    PRODUCT ||--o{ INVENTORY : referencia
    INVENTORY ||--o{ INVENTORY_MOVEMENT : registra
    CASH_SESSION ||--o{ SALE : registra
    SALE ||--|{ SALE_ITEM : contem
    SALE ||--o{ PAYMENT : liquida
    SALE ||--o{ FISCAL_DOCUMENT : origina
    EDGE_DEVICE ||--o{ DEVICE_ASSIGNMENT : recebe
    TENANT ||--o{ DEVICE_ASSIGNMENT : delimita
```

Todos os vínculos comerciais carregam o tenant. Cardinalidades do diagrama são conceituais. A associação opcional a evento e as restrições de empresa e estabelecimento precisam ser materializadas por chaves compostas e validação de domínio.

## Recomendação

Começar com banco Cloud compartilhado e `TenantId` obrigatório em dados de clientes, escopo de empresa explícito e chaves estrangeiras compostas. SQL Server é o candidato principal, condicionado a prova de carga, custo, recuperação seletiva e requisitos fiscais. Avaliar RLS como defesa adicional depois de provar o ciclo de conexão e pooling. A opção híbrida fica reservada a requisitos comprovados de isolamento dedicado.

Usar UUID v7 para novos identificadores distribuídos, após validar representação e ordenação nos provedores. Preservar IDs históricos e sua correspondência por tenant. O contexto ativo é resolvido no servidor a partir de identidade validada e vínculo ativo. Toda operação exige permissão no escopo e validação de propriedade do recurso.

## Fronteiras e autorização

```mermaid
flowchart LR
    B[Navegador] -->|sessão OIDC| F[Blazor Server]
    F -->|bearer validado e seleção solicitada| A[API]
    A --> I[Identidade issuer e subject]
    I --> M[Resolver vínculo ativo]
    M --> P[Autorizar ação e recurso]
    P --> R[Serviço e repositório com escopo]
    R --> D[(Banco Cloud)]
    E[Edge autenticado] --> G[Registro e atribuição]
    G --> M
    R --> Q[Outbox e auditoria]
```

A seleção enviada pelo cliente é uma solicitação. A API valida vínculo, hierarquia e concessão em cada operação. O acesso falha fechado sem contexto válido. Não existe bypass global implícito para administradores. Consultar os documentos de modelo, isolamento, ameaças e evolução e os cinco ADRs propostos.

## Riscos e decisões abertas

A escolha do banco, a estratégia de restore por tenant, o catálogo por empresa, a obrigatoriedade de sessão de caixa, a hierarquia de concessões e o escopo de atribuição Edge exigem aprovação. Também requerem validação as obrigações fiscais e a política de retenção. A fase seguinte depende dessa revisão.

