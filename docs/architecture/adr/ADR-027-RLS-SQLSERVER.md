# ADR-027 — RLS no SQL Server

**Estado** Proposta experimental para revisão independente.

## Proposta

Aplicar FILTER e BLOCK após INSERT e UPDATE com SESSION_CONTEXT. A aplicação usa login de privilégio mínimo e fixa a chave em modo read_only a cada abertura.

## Consequências

SQL arbitrário com a credencial da aplicação permite escolher um tenant em conexão nova. A política não autentica o vínculo. Segregar credenciais, controlar a rede e avaliar mecanismos adicionais antes de produção. A capacidade de alteração da política deve permanecer restrita ao provisionador.
