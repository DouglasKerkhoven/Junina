# Modelo relacional experimental

```mermaid
erDiagram
    TENANTS ||--o{ COMPANIES : owns
    COMPANIES ||--o{ ESTABLISHMENTS : owns
    COMPANIES ||--o{ PRODUCTS : owns
    ESTABLISHMENTS ||--o{ STOCKS : holds
    PRODUCTS ||--o{ STOCKS : references
    ESTABLISHMENTS ||--o{ EVENTS : hosts
    ESTABLISHMENTS ||--o{ SALES : records
    EVENTS o|--o{ SALES : optionally
    SALES ||--o{ SALEITEMS : contains
    PRODUCTS ||--o{ SALEITEMS : references
    SALES ||--o{ PAYMENTS : contains
    ESTABLISHMENTS ||--o{ IDEMPOTENCY : scopes
```

Todas as tabelas têm TenantId obrigatório. A PK da raiz é TenantId. As demais usam PK (TenantId, Id) e chaves alternativas para referências que incluem CompanyId e, quando necessário, EstablishmentId. SaleItem referencia a venda e o produto pela mesma empresa. Stock referencia produto e estabelecimento da mesma empresa. Evento opcional deve pertencer ao estabelecimento da venda. Exclusão é Restrict.

Índices únicos incluem SKU por empresa, estoque por estabelecimento e produto, e idempotência por tenant, estabelecimento, proprietário, dispositivo, operação e chave. DeviceScope vazio representa ausência de dispositivo somente no laboratório. A identidade do proprietário e o dispositivo precisam de resolução confiável antes de uso comercial.

A PK composta aumenta o tamanho de índices. Alternativas com PK simples e chaves alternativas compostas podem reduzir custos de índices secundários. Medir carga real antes de escolher. A autorização por empresa e estabelecimento continua necessária mesmo quando a FK garante consistência estrutural.
