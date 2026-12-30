# ADR-032 — Revogação e versão

**Estado** Proposta experimental para revisão independente.

## Proposta

Revalidar vínculo e concessões sem cache positivo em cada decisão. Revalidar escritas antes do commit e exigir versão compatível.

## Consequências

A fonte e o banco têm transações independentes. Revogação após a última leitura pode preceder o commit.
