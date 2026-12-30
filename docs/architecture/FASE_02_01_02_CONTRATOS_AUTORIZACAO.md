# Contratos e autorização

ITenantMembershipStore lista vínculos por identidade. ITenantContextResolver confere identidade, tenant, estados e versão. ITenantContextAccessor expõe somente o contexto validado. TenantContext é imutável por operação. O handler da política junina.tenant.experimental valida o header X-Tenant-Id para o esquema humano JWT Bearer.

GET /api/tenants/me retorna somente tenantId e name dos vínculos ativos próprios. GET /api/tenants/context retorna tenantId, membershipId, authorizationVersion e correlationId após validação. Os endpoints existem somente em Homologation com TenantLab:Enabled. Não há listagem global.

| HTTP | Significado |
|---|---|
| 400 | seleção ausente, inválida, duplicada ou conflitante |
| 401 | autenticação humana ausente ou inválida |
| 403 | vínculo ausente, inativo ou tenant suspenso, com resposta uniforme |
| 404 | rota indisponível ou recurso fora do escopo quando aplicável |
| 503 | fonte indisponível, sem reutilização de contexto |

O header é uma solicitação sem autoridade. Query e parâmetros alternativos de tenant são rejeitados. Tokens Edge e concessões offline não satisfazem a política humana. Autorização comercial, de recurso, sessão offline e licenciamento permanecem independentes. Não há bypass para administradores.

