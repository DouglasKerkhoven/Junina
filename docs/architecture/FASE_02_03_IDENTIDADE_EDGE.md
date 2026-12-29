# Fase 2.0.3 — Fundação da identidade Edge

## Decisão e fronteiras

A API valida access tokens JWT Bearer por HTTPS, com assinatura, emissor, audiência, validade e tipo `at+jwt` ou `application/at+jwt`. A audiência comercial e a audiência Edge são distintas. O cliente OAuth autenticado vem de `azp` ou `client_id`; valores conflitantes ou ausentes são rejeitados. A identidade externa usa o emissor e o sujeito validados. Headers, query e corpo não estabelecem identidade.

A policy comercial utiliza o esquema Bearer e exige um cliente humano explicitamente permitido em `Authentication:HumanClients`. O provedor deve configurar esses clientes sem service accounts e sem fluxos de credenciais de máquina. A policy Edge usa o esquema EdgeBearer, audiência própria e um cliente distinto dos humanos. Cada registro vincula emissor, sujeito e cliente OAuth. Os clientes Edge devem ser confidenciais, exclusivos por dispositivo, com fluxos humanos desabilitados. Tokens com múltiplas audiências continuam sujeitos à verificação do cliente.

A autorização comercial da fase anterior permanece vinculada a concessões explícitas. Um dispositivo não recebe perfis comerciais. A configuração de clientes humanos é obrigatória para continuar aceitando sessões humanas. A ausência de configuração nega acesso.

## Registro e ciclo de vida

EdgeDevice representa EdgeId global, emissor, sujeito externo, cliente OAuth, estado, datas, versão da credencial e referências futuras de escopo. Os estados são PendingActivation, Active, Suspended e Revoked. Somente Active com ativação registrada, sem revogação e com permissão explícita recebe acesso. Identificadores de dispositivo, cliente e sujeito duplicados são recusados.

IEdgeRegistry resolve a identidade autenticada. HomologationEdgeRegistry usa um snapshot de configuração exclusivamente em Development e Homologation, mediante habilitação explícita. Em outros ambientes o registro temporário fica desabilitado e não concede acesso. Alterações de estado exigem reinício nesta implementação. Falhas de resolução negam acesso. Não existe cadastro público.

IEdgeEnrollment define contratos futuros de autorização e prova de ativação. Não há implementação ou endpoint de ativação. A implementação futura deverá autorizar administradores no escopo, emitir desafios de curta duração e uso único, verificar prova de posse e consumir o desafio atomicamente. O dispositivo não escolhe seu escopo.

## Policies

| Método | Rota | Policy |
|---|---|---|
| GET | /api/edge/me | edge.identity.read |
| POST | /api/edge/heartbeat | edge.heartbeat.write |

O heartbeat devolve um reconhecimento técnico com horário do servidor. Não grava estoque, venda ou licença e não atesta integridade do dispositivo. As permissões Edge são independentes das comerciais. A ausência de policy explícita continua negando acesso.

## Alternativas de autenticação

Client Credentials com segredo exclusivo é o candidato de homologação. É simples de provisionar e rotacionar, mas o segredo simétrico exige armazenamento protegido e sua posse permite solicitar tokens. Private_key_jwt permite autenticação assimétrica do cliente e exige gestão de chaves, audiência, expiração e prevenção de replay de assertions. mTLS oferece autenticação por certificado e pode vincular tokens ao certificado, com maior custo de emissão, renovação e operação de proxy. A evolução deverá avaliar suporte do provedor e proteção de chaves por dispositivo. A implementação atual usa tokens bearer e não comprova posse da chave em cada requisição.

## Rotação, revogação e ameaças

Rotacionar o segredo impede novas emissões com o segredo antigo. Tokens anteriormente emitidos continuam válidos até expirar, enquanto o registro estiver ativo. Suspensão e revogação são verificadas no registro a cada autorização. O snapshot temporário requer reinício para refletir mudanças. Em produção será necessário registro persistente com consistência, auditoria, revogação e disponibilidade adequadas.

Ameaças consideradas incluem roubo e replay de bearer, falsificação de headers, troca de identidade, audiência indevida, client compartilhado e registro duplicado. A mitigação combina TLS, validação JWT, clientes exclusivos, concessões mínimas e consulta ao registro. Não há garantia de revogação em ambiente desconectado. Ainda faltam armazenamento seguro de chaves, atestação e credenciais assimétricas.

## Evolução

Referências de cliente, empresa, estabelecimento, evento e caixa são reservadas para vínculos validados futuramente no servidor. Não são usadas como filtros de dados nem conferem acesso comercial. O domínio multiempresa, a persistência do registro, a autorização administrativa e a autenticação offline permanecem pendentes. Não foram criadas migrations.

## Armazenamento futuro de credenciais

No Windows, avaliar DPAPI com identidade de serviço dedicada e ACLs restritas. Para chaves assimétricas, avaliar CNG com chave não exportável e TPM quando disponível. No Linux, avaliar credenciais de serviço do systemd, arquivos com permissões mínimas fornecidos por um gerenciador de segredos e TPM2 ou PKCS#11 para chaves não exportáveis. A escolha depende do modelo de instalação e recuperação. Nenhuma dessas integrações foi implementada nesta fase.

## Transições previstas

O registro futuro inicia em PendingActivation. A prova autorizada e de uso único permite Active. Suspended bloqueia o acesso e pode voltar a Active mediante autorização administrativa. Revoked é terminal para a identidade registrada. A substituição ou rotação de credencial altera sua versão e exige auditoria própria. As transições administrativas e sua persistência ainda deverão ser implementadas.
