# ADR-031 — Autorização por recurso

**Estado** Proposta experimental para revisão independente.

## Proposta

Resolver a propriedade no banco isolado e avaliar o recurso por IAuthorizationService. Limitar herança aos tipos de escopo declarados por permissão.

## Consequências

Consultas adicionais aumentam latência. IDs do cliente servem somente como localizadores.
