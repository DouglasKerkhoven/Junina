# Hierarquia de escopos

```mermaid
flowchart TD
  T[Tenant] --> C[Empresa]
  C --> E[Estabelecimento]
  E --> V[Evento ou operação]
  V -. contrato futuro .-> X[Caixa]
```

A hierarquia efetiva é comprovada pelas relações do modelo experimental. Produtos pertencem à empresa e estoque ao estabelecimento. Caixa permanece reservado e sua resolução é negada. Cada permissão declara os tipos de escopo dos quais pode herdar. Uma concessão de empresa alcança seus produtos, desde que product.read esteja autorizado. Um evento não concede acesso a produtos da empresa. IDs de empresas irmãs e de outros tenants não são ancestrais válidos.
