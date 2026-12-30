# ADR-028 — Recuperação por tenant

**Estado** Proposta experimental para revisão independente.

## Proposta

Restaurar backup em banco isolado, extrair dependências do tenant e reconciliar em transação com hashes e contagens. A prova substitui o estado sintético de A e verifica B por hash.

## Consequências

Alterações posteriores ao backup exigem tratamento de conflitos e validação financeira. RPO e RTO dependem do cenário e precisam de aprovação operacional. Nenhuma restauração automática em produção.
