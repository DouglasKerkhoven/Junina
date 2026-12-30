# Fase 2.0.1 — Fundação de autenticação

## Escopo

A API valida access tokens JWT emitidos por um provedor OIDC/OAuth 2.0 e exige identidade autenticada por padrão. O frontend Interactive Server usa authorization code com PKCE e encaminha o access token da sessão para a API configurada. A escolha definitiva do provedor continua pendente.

A autenticação não concede isolamento por tenant nem permissões por função. Até a Fase 2.0.2 e a modelagem de domínio serem homologadas, manter a API em rede restrita para usuários de teste autorizados. A contenção deve ser coordenada com os consumidores existentes.

## Configuração

| Aplicação | Configuração | Finalidade |
|---|---|---|
| API | Authentication:Authority | URL HTTPS do emissor OIDC. Deve corresponder ao issuer dos tokens. |
| API | Authentication:Audience | Audiência destinada à API. |
| Frontend | Authentication:Authority | Emissor OIDC confiável. |
| Frontend | Authentication:ClientId | Cliente confidencial do frontend. |
| Frontend | Authentication:ClientSecret | Segredo do cliente fornecido por armazenamento seguro. |
| Frontend | Authentication:ApiScope | Escopo concedido pelo provedor para acessar a API. |
| Frontend | URL_JUNINA_API | URL HTTPS da API. HTTP de loopback é aceito apenas em Development. |

As chaves podem ser fornecidas por variáveis de ambiente com dois sublinhados no lugar de dois pontos. Não incluir segredos no Git. Em Development, HTTP de loopback para metadados exige Authentication:AllowHttpMetadata habilitado explicitamente. Configurar no provedor os redirecionamentos de login para /signin-oidc e os endereços autorizados de acordo com o host do frontend. Confirmar que o access token contém a audiência configurada na API. O escopo sozinho pode exigir configuração adicional no provedor.

Sem autoridade e audiência a API nega a autenticação. Sem configuração completa o login do frontend retorna indisponibilidade. O frontend guarda access tokens em memória no servidor por sessão. Expiração, reinício ou remoção do cache exigem novo login. Para múltiplas instâncias, será necessário armazenamento de sessão compartilhado protegido e gestão de chaves de proteção de dados. Renovação automática de tokens e revogação distribuída permanecem fora desta entrega.

## Verificação

Os testes de integração usam chaves geradas localmente e um emissor de teste. Cobrem rotas anônimas, assinatura inválida, emissor e audiência incorretos, expiração, token malformado e acesso autenticado. O banco desses testes é SQLite temporário criado pelo próprio teste. Os testes do frontend verificam a seleção do token por sessão, a recusa de outro destino e a expiração da sessão.

Para homologar com um provedor, configurar um ambiente isolado e verificar login, chamada à API, logout, expiração e nova autenticação. Validar a audiência e a rotação de chaves. Os testes de tokens locais não comprovam a integração com um provedor externo.

## Transição e rollback

Inventariar consumidores antes de ativar a nova versão. O frontend atualizado precisa de configuração OIDC e de uma conta autorizada no provedor. Clientes legados anônimos receberão 401. Para reversão, restringir a rede, reverter API e frontend de forma coordenada e validar a contenção antes de retomar o tráfego. Não remover a validação de tokens como solução permanente.

Não foram executadas migrations nem operações em banco operacional. Autorização por tenant, identidade Edge, concessões offline e MFA administrativo dependem de etapas posteriores.
