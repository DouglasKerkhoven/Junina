# ADR-025 — Escopo de dispositivos Edge

**Estado** Diretriz aprovada para desenvolvimento experimental. Condições de produção pendentes.

## Contexto

O registro Edge é experimental e referências de escopo são opcionais. Dispositivos podem atender vários caixas.

## Alternativas

- Dispositivo fixo por caixa simplifica isolamento e aumenta custo operacional.
- Dispositivo por tenant com atribuições explícitas permite vários caixas sob controle.
- Dispositivo compartilhado entre tenants aumenta risco de resíduos e replay.

## Decisão proposta

Propor um tenant por atribuição ativa, com caixas e eventos explicitamente autorizados no mesmo estabelecimento. Separar identidade técnica de operador humano. Transferência exige encerramento e reprovisionamento.

## Consequências e riscos

Revogações desconectadas só são conhecidas após sincronização ou expiração. Preservar pendências para reconciliação autorizada. Projetar armazenamento local protegido e proteção contra rollback antes de uso real.

## Critérios para aprovação

Aprovar regras de transferência, múltiplos caixas, expiração e recuperação. Testar token do dispositivo errado, concessão de outro tenant e restauração de snapshot.


## Registro da Fase 2.1.2

Aprovado um tenant por atribuição ativa de dispositivo Edge. Transferência, sincronização, recuperação e regras definitivas de atribuição permanecem pendentes.

