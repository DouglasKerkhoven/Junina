# Catálogo de permissões versão 1

| Permissão | Estado experimental | Escopos de origem permitidos |
|---|---|---|
| tenant.read | Implementada | Tenant |
| company.read | Implementada | Tenant, Empresa |
| establishment.read | Implementada | Tenant, Empresa, Estabelecimento |
| event.read | Implementada | Tenant, Empresa, Estabelecimento, Evento |
| product.read | Implementada | Tenant, Empresa |
| product.create | Implementada | Tenant, Empresa |
| inventory.read | Implementada | Tenant, Empresa, Estabelecimento |
| product.update, product.deactivate | Reservadas | Nenhum |
| inventory.adjust | Reservada | Nenhum |
| sale.create, sale.read, sale.cancel | Reservadas | Nenhum |
| payment.read | Reservada | Nenhum |
| cashregister.open, cashregister.close | Reservadas | Nenhum |
| report.read, report.export, audit.read | Reservadas | Nenhum |

As permissões reservadas nunca autorizam operações. O catálogo é definido em GranularCatalog. A criação produz exclusivamente um produto sintético no laboratório.
