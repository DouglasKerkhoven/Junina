# ADR-024 — Contexto e autorização de tenant

**Estado** Diretriz aprovada para desenvolvimento experimental. Condições de produção pendentes.

## Contexto

Issuer e subject identificam a pessoa. Um usuário pode pertencer a vários tenants e a autorização atual é global.

## Alternativas

- Confiar no header ou corpo permite seleção arbitrária.
- Embutir todas as concessões no token dificulta revogação imediata.
- Resolver vínculo no servidor permite estado e versão atuais com custo de consulta.

## Decisão proposta

Resolver vínculo ativo por identidade validada e seleção solicitada. Criar contexto imutável por operação e autorizar ação e recurso no escopo. Administrador da plataforma usa política separada e auditada.

## Consequências e riscos

Cache precisa de versão e invalidação. Nenhum acesso implícito quando o contexto estiver ausente. Revalidar em jobs, circuitos e mudanças de tenant.

## Critérios para aprovação

Aprovar hierarquia de concessões, política de revogação e semântica de 401, 403 e 404. Testar usuários com múltiplos vínculos e falha do resolvedor.


## Registro da Fase 2.1.2

Aprovados identidade global por issuer e subject, vínculos independentes e concessões explícitas por escopo, com negação por padrão. Administrador de tenant não é administrador global. Hierarquia definitiva de permissões e autorização de recursos permanecem pendentes.

