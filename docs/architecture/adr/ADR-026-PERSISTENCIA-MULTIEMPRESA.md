# ADR-026 — Persistência multiempresa

**Estado** Proposta experimental para revisão independente.

## Proposta

Usar TenantId obrigatório e chaves compostas nas relações de dados de clientes. O laboratório usa PK composta e chaves alternativas para empresa e estabelecimento. Filtros EF e validação de escrita são controles adicionais. Manter o modelo comercial atual separado.

## Consequências

A integridade impede associações cruzadas, incluindo empresas distintas no mesmo tenant. Índices maiores aumentam custos. Comparar PK simples com chaves alternativas e medir carga e fragmentação antes da decisão de produção.
