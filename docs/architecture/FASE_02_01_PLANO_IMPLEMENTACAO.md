# Fase 2.0.1 — Plano de implementação da fundação de autenticação

## Objetivo e autorização

Planejar a autenticação da API ASP.NET Core com access tokens OIDC/OAuth 2.0 e acesso autenticado por padrão. A implementação depende de autorização explícita após revisão deste plano. Nenhum código, pacote ou configuração de execução foi alterado nesta fase.

O escopo inicial é validar identidade. A autorização completa por tenant depende do modelo de domínio e de memberships confiáveis. A autenticação isolada não garante isolamento entre clientes.

## Inventário atual

Referência backend `4d841ac67af7eda392e6d3c97f7f21904d13ac76` e frontend `227eb9d2460dfe8477b4a0b2648cfc3b26e52102`. As rotas abaixo vêm de `Controllers/ItemController.cs` e `Controllers/VendasController.cs`.

| Método e rota | Operação | Consumidor identificado |
|---|---|---|
| GET /api/item | Lista operacional | ItemService.ObterTodos |
| GET /api/item/id/{id} | Consulta de item | ItemService.ObterPorId |
| POST /api/item | Cadastro | ItemService.Adicionar |
| PATCH /api/item/id/{id} | Edição | ItemService.Atualizar |
| DELETE /api/item/id/{id} | Desativação lógica | ItemService.Desativar |
| PATCH /api/item/baixa | Baixa legada | Consumidores externos não confirmados |
| POST /api/vendas | Venda com Idempotency-Key | VendasService.RegistrarVendaAsync |
| GET /api/vendas | Relatório de vendas | VendasService.ObterTodos |
| GET /api/vendas/inicio/{inicio}/fim/{fim} | Relatório por período | VendasService.ObterTodosPorData |

O frontend usa Blazor Interactive Server e HttpClient com URL_JUNINA_API. Os serviços examinados não adicionam access tokens. Inventariar consumidores externos, integrações, versões e responsáveis antes de ativar negação por padrão. Swagger é habilitado em Development. A exposição efetiva em rede não foi verificada.

## Estado da autenticação e riscos

O startup registra controllers e chama UseAuthorization. Não há registro de autenticação por bearer ou políticas efetivas nos controllers examinados. A API deve ser tratada como desprotegida. Leitura de vendas, alteração de itens, desativação e baixa podem ficar expostas conforme a rede.

Há risco de interrupção de consumidores na ativação, de aceitação de tokens de emissor ou audiência indevidos e de acesso cruzado quando existirem tenants. A contenção temporária de rede depende do inventário de consumidores e de aprovação operacional. A exposição pública exige políticas de autorização e isolamento homologados.

## Comparação de provedores

| Opção | Integração e operação | Custos e riscos a avaliar |
|---|---|---|
| Keycloak | Servidor OIDC/OAuth 2.0 operável localmente, com administração de clientes e usuários. Permite ambiente de teste reproduzível. | Hospedagem, atualizações, disponibilidade, backup e equipe responsável. Validar MFA, isolamento e operação em produção. |
| Microsoft Entra External ID | Serviço gerenciado para identidades externas. Integração por padrões e recursos Microsoft. | Cobrança por usuários ativos e recursos adicionais conforme oferta. Avaliar disponibilidade, MFA, dispositivos e dependência do serviço. |
| Auth0 | Serviço gerenciado com OIDC e recursos para organizações e aplicações de máquina. | Planos e recursos variam por oferta. Avaliar custo por usuários ativos, organizações, MFA e identidades de máquina. |
| OpenIddict | Framework .NET para construir servidor e cliente OAuth/OIDC. Permite controle de implementação. | A equipe assume autenticação de usuários, recuperação, MFA, operação e manutenção das partes implementadas. |

Recomendação técnica condicional para avaliação inicial com Keycloak local, pela possibilidade de reproduzir fluxos OIDC e testes sem serviço externo. Comparar com Entra External ID e Auth0 se a equipe preferir operação gerenciada. OpenIddict é adequado quando houver capacidade de manter o servidor de identidade e os fluxos de usuário. A escolha definitiva depende de cotação, equipe, requisitos de MFA, residência de dados, disponibilidade e identidade Edge. Nenhum fornecedor foi contratado ou escolhido.

Fontes de referência [Keycloak](https://www.keycloak.org/securing-apps/oidc-layers), [Entra External ID](https://learn.microsoft.com/en-us/entra/external-id/customers/faq-customers), [Auth0](https://auth0.com/faq), [OpenIddict](https://documentation.openiddict.com/introduction).

## Desenho proposto

1. Configurar a API como resource server que valida access tokens por assinatura, emissor, audiência e validade. Obter chaves por metadados OIDC confiáveis e tratar rotação e indisponibilidade com segurança.
2. Aplicar política autenticada por padrão, com exceções públicas mínimas e justificadas. Ordenar os middlewares de autenticação e autorização antes dos endpoints. Configurar HTTPS e origens confiáveis por ambiente.
3. Manter configuração de emissor, audiência e parâmetros sem segredos no código. Gerenciar credenciais por mecanismo seguro. Não registrar tokens.
4. No frontend servidor, integrar login OIDC com authorization code e proteção adequada ao cliente confidencial. Usar sessão segura e encaminhar access token da sessão do usuário à API. Evitar compartilhar token entre usuários por HttpClient ou estado global. A renovação e a saída precisam ser definidas no fluxo de integração.
5. Introduzir contratos para contexto de identidade sem confiar em tenant enviado pelo cliente. Memberships, políticas por recurso e identidade Edge serão implementadas nas fases dependentes.

## Arquivos provavelmente afetados

- Backend `Program.cs`, configuração por ambiente, projeto da API para pacotes compatíveis e testes de autenticação no `Junina.Tests`.
- Controllers e políticas de autorização quando houver necessidade de exceções explícitas ou proteção por operação.
- Frontend `Program.cs`, serviços HTTP e componentes de login e sessão, após autorização de mudanças nesse repositório.
- Documentação operacional de configuração e testes. A lista é previsão de escopo, sujeita à revisão técnica.

## Estratégia de testes

- Usar emissor e chaves exclusivos de teste para tokens assinados localmente. Configurar a API de teste para esse emissor e audiência, preservando as validações reais.
- Testar ausência de token, assinatura inválida, emissor e audiência incorretos, expiração, token válido, rotação de chaves e falha de obtenção de metadados.
- Verificar 401 para identidade ausente ou inválida e 403 para identidade válida sem permissão quando as políticas estiverem disponíveis.
- Testar endpoints de leitura e escrita em bancos SQLite sintéticos temporários. Preservar idempotência e regras de venda. Não usar bancos versionados.
- Validar fluxo OIDC com provedor local em teste de integração separado quando disponível. Tokens assinados de teste cobrem validação da API e não substituem o teste do login.
- Testar sessões concorrentes, saída, renovação, falha do emissor e tentativa de acesso sem credencial no frontend. Testar isolamento entre tenants após o domínio existir.

## Compatibilidade e transição

Inventariar todos os consumidores e preparar uma versão compatível do frontend antes da ativação. Validar as rotas e o envio de tokens por sessão. Ensaiar a transição em ambiente isolado. Uma mudança que negue requisições anônimas pode interromper clientes antigos. A ativação em ambiente compartilhado requer janela e responsáveis definidos.

## Rollback proposto

Versionar configuração e binários da mudança. Se houver falha, restringir a API à rede autorizada e reverter a versão conforme procedimento aprovado. Validar a contenção antes de reabrir acesso. Não desabilitar validação de token como solução permanente. Preservar evidências de auditoria e revogar credenciais comprometidas. Ensaiar reversão em ambiente isolado.

## Critérios de aceite

- Provedor e escopo de transição aprovados pelo responsável.
- Rotas inventariadas protegidas por padrão, com exceções explícitas revisadas.
- Testes positivos e negativos executados e aprovados com emissor local de teste.
- Consumidores existentes identificados e fluxo de sessão do frontend homologado.
- Configuração de segredos, auditoria, rollback e contenção revisados.
- Limites da autenticação registrados. Exposição SaaS com dados de múltiplos tenants depende de autorização por recurso e testes de isolamento.

## Fora do escopo

Esta fase documental não implementa autenticação. A futura subfase 2.0.1 não inclui contratação, domínio multi-tenant completo, identidade Edge operacional, concessões offline, licenciamento, fiscal, migrations Cloud ou deploy. A implementação depende de autorização explícita.
