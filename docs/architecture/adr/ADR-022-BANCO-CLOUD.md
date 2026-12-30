# ADR-022 — Banco Cloud

**Estado** Diretriz aprovada para desenvolvimento experimental. Condições de produção pendentes.

## Contexto

SQLite atende a base experimental. SQL Server é candidato para concorrência, operação e recursos de segurança Cloud.

## Alternativas

- SQL Server gerenciado oferece recursos operacionais e RLS, com custo e dependência do provedor.
- SQL Server em container exige operação, backup, HA e licenciamento próprios.
- Manter SQLite central limita concorrência e operação distribuída.
- Outro banco relacional exige avaliar suporte, ferramentas e custos de mudança.

## Decisão proposta

Avaliar SQL Server gerenciado como candidato principal. Provar desempenho, índices, backup, restauração seletiva e política de acesso antes de aprovar. Manter SQLite como hipótese local Edge sob controles próprios.

## Consequências e riscos

RLS exige contexto de sessão inicializado em toda conexão e teste de pooling. Não usar filtro EF como única barreira. Migração futura deve preservar histórico e identificar proprietários com evidência.

## Critérios para aprovação

Executar prova isolada de carga, restauração, pool entre tenants e custos. Aprovar política de recuperação e migração antes de criar migrations.


## Registro da Fase 2.1.2

SQL Server é o candidato preferencial. Desempenho, custo, isolamento e recuperação ainda exigem provas. A aplicação atual permanece em SQLite.

