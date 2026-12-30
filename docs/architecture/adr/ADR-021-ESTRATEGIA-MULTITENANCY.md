# ADR-021 — Estratégia de multitenancy

**Estado** Diretriz aprovada para desenvolvimento experimental. Condições de produção pendentes.

## Contexto

A aplicação atual tem dados globais. O SaaS exige isolamento verificável por cliente e capacidade de recuperação.

## Alternativas

- Banco compartilhado com TenantId oferece operação e evolução de esquema centralizadas, com maior responsabilidade por consultas e políticas.
- Schema por tenant aumenta a gestão de objetos e migrações e exige roteamento seguro.
- Banco por tenant facilita restauração individual e isolamento operacional, com custo de provisionamento e conexões.
- Híbrido permite exceções dedicadas e exige roteamento e automação adicionais.

## Decisão proposta

Propor banco compartilhado com TenantId obrigatório, FKs compostas e defesa em profundidade. Reservar banco dedicado para requisitos contratuais ou de escala comprovados.

## Consequências e riscos

Uma falha de filtro pode expor dados. Validar RLS, autorização de recurso, constraints e testes adversariais. Recuperação individual exige procedimento de extração e reconciliação.

## Critérios para aprovação

Aprovar limites de isolamento, custos, residência de dados, teste de restauração seletiva e metas de recuperação.


## Registro da Fase 2.1.2

Diretriz aprovada para desenvolvimento experimental. Banco compartilhado com TenantId obrigatório em futuros dados de clientes. FKs, RLS e recuperação seletiva exigem provas e aprovação próprias.

