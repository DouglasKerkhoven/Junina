# ADR-023 — Identificadores distribuídos

**Estado** Diretriz aprovada para desenvolvimento experimental. Condições de produção pendentes.

## Contexto

Novos registros precisarão de geração independente e possível sincronização futura. Os IDs atuais são inteiros.

## Alternativas

- Inteiros sequenciais são compactos e exigem coordenação ou mapeamento para geração distribuída.
- UUID v4 oferece aleatoriedade com inserções pouco ordenadas.
- UUID v7 inclui tempo e aleatoriedade, com exposição aproximada de horário.
- ULID oferece ordenação temporal textual ou binária e exige convenção de interoperabilidade.
- Chaves compostas protegem relações de escopo e podem ampliar índices.

## Decisão proposta

Propor UUID v7 para novas identidades distribuídas, com geração por biblioteca compatível. Preservar IDs históricos e mapear LegacyId por tenant e origem. Usar chaves compostas para integridade de escopo.

## Consequências e riscos

Ordenação depende da representação e comparação do banco. Medir uniqueidentifier e layout de bytes no SQL Server antes de escolher índice clustered. Relógio não é fonte de autorização.

## Critérios para aprovação

Validar colisão, concorrência, ordem, fragmentação, interoperabilidade .NET e SQLite e mapeamento sem perda de referências. [Guid.CreateVersion7](https://learn.microsoft.com/dotnet/api/system.guid.createversion7).


## Registro da Fase 2.1.2

UUID v7 é a diretriz para novas identidades distribuídas. Representação, ordenação e índices devem ser validados antes da persistência definitiva.

