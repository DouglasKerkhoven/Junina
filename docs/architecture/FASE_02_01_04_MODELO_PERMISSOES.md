# Modelo de permissões

Role define uma lista explícita de permissões do catálogo versão 1. RoleAssignment associa função, vínculo, tenant, escopo e vigência. PermissionGrant representa concessão ou negação explícita com os mesmos limites. AuthorizationVersion deve coincidir com a versão atual do vínculo. ResourceDescriptor contém a propriedade obtida do banco.

```mermaid
flowchart LR
  I[Issuer e subject] --> M[Vínculo]
  M --> A[Atribuição com escopo]
  A --> R[Role]
  R --> P[Permission]
  M --> G[PermissionGrant]
  G --> P
```

| Perfil | Permissões implementadas |
|---|---|
| PlatformAdministrator | Nenhuma comercial |
| TenantAdministrator | tenant.read, company.read, establishment.read, event.read, product.read, product.create, inventory.read |
| CompanyAdministrator | company.read, establishment.read, event.read, product.read, product.create, inventory.read |
| EstablishmentManager | establishment.read, event.read, inventory.read |
| EventSupervisor | event.read |
| CashierOperator | product.read |
| InventoryOperator | product.read, inventory.read |
| Auditor | tenant.read, company.read, establishment.read, event.read, product.read, inventory.read |

Funções podem se acumular dentro dos escopos atribuídos. Uma negação explícita vigente prevalece sobre concessões correspondentes. A função Auditor não concede escrita. Administrador de plataforma não recebe acesso comercial automático. Atribuições revogadas, futuras ou expiradas não concedem acesso.
