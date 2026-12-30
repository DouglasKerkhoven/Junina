# Modelo experimental de vínculos

TenantId envolve um Guid não vazio. Tenant contém nome de apresentação e estado. TenantMembership contém identificador, TenantId, identidade autenticada, estado e versão positiva. A identidade é o par exato issuer e subject. Nome, e-mail e CNPJ não identificam o isolamento.

```mermaid
erDiagram
    HUMAN_IDENTITY ||--o{ TENANT_MEMBERSHIP : possui
    TENANT ||--o{ TENANT_MEMBERSHIP : associa
    TENANT_MEMBERSHIP ||--|| TENANT_CONTEXT : valida
```

O arquivo JSON do laboratório contém tenants e vínculos sintéticos provisionados pelo laboratório a partir dos subjects reais do Keycloak descartável. Duplicidades, referências inválidas e estados desconhecidos tornam a fonte indisponível. O caminho é configurado pelo servidor. A API lê o arquivo a cada resolução e nunca aceita vínculos do navegador.

Somente vínculos ativos de tenants ativos são listados. A resolução confirma novamente o vínculo e a versão. Não há tenant padrão. O identificador UUID v7 é usado nas fixtures; a estratégia definitiva de persistência requer validação de índices e representação.

