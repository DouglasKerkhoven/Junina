# Fase 2.0.2 — Autorização e permissões

## Arquitetura

A API valida JWT Bearer pelo provedor OIDC configurado. A autorização usa policies do ASP.NET Core com PermissionRequirement e PermissionHandler. O principal validado fornece `iss` e `sub` como par de identidade, com comparação ordinal. E-mail, nomes, claims de perfil, corpo e headers enviados pelo cliente não concedem acesso. Identidade ausente ou ambígua é rejeitada.

A policy padrão e a fallback negam acesso. Cada operação comercial declara sua policy específica. Token ausente ou inválido recebe 401, token válido sem concessão recebe 403. Falha no resolvedor nega a operação. O endpoint de identidade retorna 503 quando não consegue consultar as concessões.

## Catálogo e perfis

| Permissão | Operador | Supervisor | Administrador |
|---|---|---|---|
| items.read | Sim | Sim | Sim |
| items.create | | Sim | Sim |
| items.update | | Sim | Sim |
| items.deactivate | | | Sim |
| sales.create | Sim | Sim | Sim |
| payment-methods.read | Sim | Sim | Sim |
| reports.read | | Sim | Sim |

Os perfis são listas explícitas. `users.read`, `users.manage` e `permissions.manage` são nomes reservados para desenho futuro, sem policies ou operações administrativas habilitadas. Formas de pagamento são opções estáticas do frontend nesta versão. Não existe endpoint de consulta de formas de pagamento. A gravação de venda continua protegida por sales.create.

## Inventário de rotas

| Método | Rota | Policy |
|---|---|---|
| GET | /api/item | items.read |
| GET | /api/item/id/{id} | items.read |
| POST | /api/item | items.create |
| PATCH | /api/item/id/{id} | items.update |
| DELETE | /api/item/id/{id} | items.deactivate |
| PATCH | /api/item/baixa | sales.create |
| POST | /api/vendas | sales.create |
| GET | /api/vendas | reports.read |
| GET | /api/vendas/inicio/{inicio}/fim/{fim} | reports.read |
| GET | /api/me/permissions | junina.identity |

A última rota é uma exceção de identidade autenticada. Retorna somente as permissões efetivas do principal, com Cache-Control no-store. Não recebe identificador de usuário. Swagger mantém a configuração de desenvolvimento existente. Consumidores identificados no repositório são os serviços HTTP do frontend e os testes de homologação. Consumidores externos precisam de inventário operacional.

## Origem das concessões

IPermissionResolver separa o catálogo da persistência. HomologationPermissionResolver só aceita concessões de configuração quando Authorization:EnableHomologationGrants está habilitado em Development ou Homologation. Cada entrada exige Issuer, Subject e Profile explícitos. Sem concessão, o conjunto é vazio. O ambiente de homologação atribui perfis a sujeitos fictícios. Fora desses ambientes a fonte temporária não concede acesso.

## Vendas e identidade

O hash idempotente inclui a identidade autenticada e o conteúdo canônico da venda. Uma chave existente com outra identidade ou conteúdo retorna conflito sem revelar a resposta. O índice global existente permanece. Registros anteriores à mudança não têm vínculo verificável com a identidade e seu hash não corresponde ao novo formato. A recuperação desses registros retorna 409 e exige reconciliação operacional antes de uma nova venda. Não reatribuir chaves antigas automaticamente. A autorização ocorre antes da transação e da leitura da resposta idempotente.

## Evolução e riscos

A autorização por operação não isola dados entre clientes. A API deve permanecer restrita até existir isolamento comprovado. A futura resolução de memberships deve receber contexto de escopo validado no servidor e verificar vínculos de cliente, empresa, estabelecimento, evento, Edge e caixa. O escopo deve também participar das consultas, comandos, auditoria e chaves idempotentes. Planejar persistência de identidades externas por emissor e sujeito, concessões e vínculos por escopo, com revogação e auditoria. Nenhuma tabela ou migration foi criada nesta fase.

A configuração temporária é adequada somente à homologação controlada. A persistência definitiva, gestão de concessões e isolamento multiempresa permanecem pendentes.

## Homologação e segurança OIDC

Os access tokens devem conter `iss` e `sub` autenticados. A configuração descartável do Keycloak inclui o mapper Subject (sub) no escopo dos clientes. O provisionamento de homologação consulta o identificador dos usuários fictícios pelo cliente administrativo descartável e grava concessões explícitas para a API. O nome de usuário só participa dessa preparação controlada. As decisões em tempo de execução usam exclusivamente o par validado.

O endpoint legado de baixa exige sales.create e mantém a semântica existente sem chave idempotente. Para vendas com chave, o hash vincula conteúdo e identidade. O escopo global da chave não concede isolamento de dados entre empresas. Revogações são avaliadas antes de qualquer replay.
