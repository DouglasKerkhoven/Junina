# Fase 2.1.2 — Contexto confiável de tenant

A fundação é experimental e habilitada explicitamente em Homologation. Os endpoints comerciais existentes continuam globais. A seleção não concede permissões comerciais nem isola produtos, estoque ou vendas.

## Fluxo

```mermaid
sequenceDiagram
    participant B as Circuito Blazor
    participant A as API
    participant S as Fonte de vínculos
    B->>A: GET /api/tenants/me (Bearer)
    A->>S: issuer + subject validados
    S-->>A: vínculos
    A-->>B: opções ativas
    B->>A: GET /api/tenants/context + X-Tenant-Id
    A->>S: consultar vínculo atual
    A->>A: validar identidade, estados e versão
    A-->>B: contexto confirmado ou negação
```

TenantContext é imutável e válido para uma requisição. TenantContextState e o resolvedor são scoped. O store singleton guarda apenas o caminho da fonte, sem contexto de usuário ou cache de autorização. Cada operação lê a fonte novamente. O serviço de seleção do frontend é scoped ao circuito.

## Diretrizes e limites

As diretrizes da Fase 2.1.1 foram aprovadas para desenvolvimento experimental. Banco compartilhado com TenantId obrigatório nos futuros dados de clientes, identidade por issuer e subject, vínculos independentes e concessões explícitas são as diretrizes adotadas. SQL Server permanece candidato preferencial sujeito a provas de custo, desempenho, recuperação e isolamento. UUID v7 depende de validação de representação e índices.

Catálogo por empresa, preços e estoques por estabelecimento e evento opcional são diretrizes futuras. Licenciamento permanece independente. RLS, recuperação seletiva, migração de histórico, retenção fiscal e hierarquia definitiva de permissões seguem pendentes.

## Rastreabilidade

| Requisito | Implementação | Evidência automatizada |
|---|---|---|
| Identidade humana e seleção | TenantHandler, TenantSelection | TenantContextTests, tenant_tests.py |
| Vínculo atual e negação | TenantContextResolver, HomologationTenantStore | revogação, suspensão e falha de fonte |
| Circuitos independentes | TenantSelectionState | TenantSelectionTests |
| Comércio global | TenantSelector | teste de navegador e aviso visível |
| Auditoria sem segredo | catálogo de auditoria, TenantHandler | AuditNeverRecordsTokenOrUnvalidatedTenant |

A Fase 2.1.3 depende de revisão independente, modelo de persistência aprovado e desenho de autorização de ação e recurso. O isolamento comercial permanece bloqueador de produção.


## Evidências da validação

No commit 8b75e412447dee3a197f35906275e5350bbcd5f1, o CI backend aprovou 179 testes e o build Release sem avisos. [Backend CI](https://github.com/DouglasKerkhoven/Junina/actions/runs/52803181370). O frontend em 71e080767cd6d12905c7511b6d851666076fe874 aprovou 72 testes e o build Release sem avisos. [Frontend CI](https://github.com/DouglasKerkhoven/Junina_Front/actions/runs/52803105398).

A [homologação integrada](https://github.com/DouglasKerkhoven/Junina/actions/runs/52803181243) concluiu com 14 cenários de tenant, 15 OIDC, 11 de autorização, 9 Edge, 45 offline, 6 de auditoria, 15 de navegador e 2 smoke. Foram verificados 69 eventos de auditoria, distribuídos entre API (27), Cloud offline (13) e Edge offline (29). Os quatro controles de segredos nos logs passaram. A auditoria Python, a revisão NuGet transitiva e a limpeza dos recursos descartáveis também passaram. O CI dos repositórios executou a verificação de segredos e não detectou vulnerabilidades NuGet altas ou críticas.

Este registro descreve o commit de código validado. O commit que acrescenta esta seção dispara nova execução de CI.