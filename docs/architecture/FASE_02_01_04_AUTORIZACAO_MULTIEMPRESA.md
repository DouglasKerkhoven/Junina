# Fase 2.1.4 — Autorização multiempresa experimental

A identidade humana é validada pelo JWT existente e identificada por issuer e subject. A política de tenant resolve o vínculo vigente. A autorização granular revalida o vínculo e lê a fonte de concessões a cada decisão. O recurso e seus ancestrais vêm do banco experimental filtrado pelo tenant.

```mermaid
flowchart TD
  I[Identidade validada] --> T[Vínculo e tenant ativos]
  T --> R[Recurso na persistência isolada]
  R --> A[IAuthorizationService]
  A --> V[Versão e fonte atuais]
  V --> P[Funções, concessões e escopo]
  P --> D[Decisão e auditoria]
```

A API usa AuthorizationPolicy, AuthorizationRequirement e AuthorizationHandler com recurso carregado no servidor. Ausência de informação, fonte indisponível, versão divergente e escopo incompatível negam acesso. A interface é informativa e a API decide novamente.

Os endpoints estão restritos a Homologation e AuthorizationLab:Enabled. O SQLite temporário do laboratório é criado com nome aleatório e criação exclusiva. O teste dedicado usa SQL Server descartável com RLS da fase anterior. O comércio global permanece inalterado.

## Autorização por recurso

```mermaid
flowchart LR
  Q[Solicitação] --> T[Tenant validado]
  T --> B[Busca isolada do recurso]
  B --> R[Propriedade e ancestrais]
  R --> A[Verificação de ação e escopo]
  A --> D[Permitir ou negar]
```

## Revogação e troca de tenant

```mermaid
sequenceDiagram
  participant UI as Circuito Blazor
  participant API as API
  participant F as Fonte de autorização
  UI->>UI: Limpar permissões ao trocar tenant
  UI->>API: Consultar contexto e permissões
  API->>F: Ler vínculo e versão atuais
  F-->>API: Estado vigente
  API-->>UI: Decisão para o contexto solicitado
  UI->>UI: Descartar resposta de seleção anterior
  UI->>API: Solicitar operação
  API->>F: Revalidar antes da confirmação crítica
```
