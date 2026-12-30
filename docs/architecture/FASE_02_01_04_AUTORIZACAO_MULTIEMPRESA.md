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
