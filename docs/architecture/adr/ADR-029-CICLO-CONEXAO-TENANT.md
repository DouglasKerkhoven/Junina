# ADR-029 — Ciclo de conexão por tenant

**Estado** Proposta experimental para revisão independente.

## Proposta

Criar DbContext por operação, sem pooling de contexto. Abrir conexão SQL com pooling e MARS desabilitados no laboratório. Configurar e verificar SESSION_CONTEXT antes de comandos. Fechar em caso de falha.

## Consequências

A abertura física tem custo mensurável. Um teste separado avalia reset e reuso físico do pool. Retries exigem novo contexto e nova validação do vínculo. A seleção exibida na interface pode ficar desatualizada até revalidação.
