# Fase 2.0.4 — Segurança offline

## Estado e decisões

A implementação é experimental e restrita ao laboratório de homologação. A API comercial e o frontend comercial não aceitam concessões ou sessões offline. Não há persistência definitiva, sincronização comercial, licenciamento ou isolamento multiempresa nesta fase.

As decisões aprovadas anteriormente permanecem em `FASE_01_11_DECISOES_APROVADAS.md`. A validade máxima de 72 horas, sessão de 8 horas, inatividade de 15 minutos, atualização online candidata de 15 minutos e tolerância de 30 segundos são hipóteses de homologação. Os valores são configuráveis por `OfflineLimits`. O laboratório emite concessões de uma hora, limitadas pelo máximo configurado.

## Fronteiras de confiança

- A identidade humana central é validada pelo Keycloak com JWT, issuer, audience e cliente autorizados. O vínculo sintético é resolvido no servidor.
- A identidade de dispositivo usa client credentials próprios e audience Edge. A Cloud vincula o subject ao dispositivo autorizado. A credencial OAuth não assina concessões.
- A Cloud emite JWS ES256 com chave privada mantida no processo emissor. O Edge recebe chaves públicas por HTTPS autenticado. A chave de emissão nunca é montada no Edge.
- O navegador não guarda chaves privadas nem tokens offline. No laboratório, o operador assina o desafio com uma chave RSA sintética externa ao container. O navegador só participa do login central.
- A concessão delimita permissões. Uma sessão local exige prova independente de posse da credencial vinculada ao operador, Edge e desafio.
- A sessão local usa identificador aleatório e esquema `OfflineSession` exclusivo do serviço Edge experimental. Os esquemas existentes da API comercial permanecem inalterados.

## Contratos e emissão

`OfflineGrant`, `OperatorId`, `LocalOperator`, `TrustedState`, `PublicSigningKey`, `ScopeReference`, `LocalChallenge` e `LocalSession` estão em Junina.OfflineSecurity. O token contém `jti`, `fmt`, `iss`, `aud`, `operator_iss`, `operator_sub`, `edge_id`, `credential_id`, `auth_version`, `permissions`, `iat`, `nbf`, `exp` e `scope`. O cabeçalho exige `typ=junina-offline-grant+jwt`, `alg=ES256` e `kid`. O validador usa somente chaves públicas previamente recebidas e rejeita cabeçalhos adicionais e campos duplicados.

A rota autenticada de laboratório resolve o vínculo humano, credencial, dispositivo ativo e permissões no servidor. O cliente não escolhe permissões, validade ou Edge. A emissão e a validação utilizam Microsoft IdentityModel e as primitivas criptográficas do .NET. As referências de escopo são metadados futuros. Não constituem isolamento multiempresa.

## Prova local e sessões

O Edge gera desafio aleatório de curta duração vinculado à concessão, identidade, credencial e dispositivo. A assinatura RSA/SHA-256 é validada com a chave pública cadastrada. O desafio é consumido atomicamente mesmo em caso de prova inválida. A sessão só nasce após a validação e expira no menor prazo entre a concessão e a duração máxima. Cada operação revalida a concessão e as permissões atuais. Há expiração por inatividade e encerramento explícito. Alterações de estado confiável invalidam sessões existentes. Reiniciar o processo perde sessões e exige nova sincronização.

WebAuthn/FIDO2 é candidato para autenticação humana resistente a phishing. Credenciais assimétricas protegidas pelo dispositivo podem usar CNG/TPM ou PKCS#11. Senhas locais exigiriam verificador resistente a ataques offline e gestão de recuperação. PIN deve desbloquear uma credencial protegida e ter limitação de tentativas. O laboratório usa uma chave RSA sintética e não entrega cadastro humano ou integração WebAuthn de produção.

## Reconexão e rotação

O Edge autentica seu dispositivo na Cloud e recebe estado de autorização por HTTPS. O estado contém versão, horário da Cloud, operadores, permissões, revogações e chaves públicas. Versões menores ou conteúdo divergente na mesma versão são rejeitados durante a vida do processo. A atualização invalida sessões incompatíveis. O laboratório também invalida sessões ao receber uma falha explícita de autenticação na sincronização. Indisponibilidade de rede preserva o último estado confiável dentro dos limites temporais. A atualização online não renova concessões automaticamente.

A chave anterior pode permanecer no conjunto público durante a transição. A remoção torna suas concessões inválidas após a atualização. Revogações ainda não recebidas são desconhecidas durante a desconexão. A chave de assinatura é distinta da credencial OAuth do dispositivo.

## Tempo e armazenamento

O relógio combina horário recebido da Cloud, maior horário observado e tempo monotônico do processo. Regressão além da tolerância invalida a referência. Após reinicialização, o laboratório exige nova referência autenticada. O armazenamento em memória mantém concessões, estado público, operadores, revogações e sessões. Não resiste a restauração de snapshot de todo o sistema ou ao controle administrativo do host. A persistência futura em SQLite Edge precisa de proteção de integridade, versão e referência temporal fora do domínio de rollback. DPAPI, CNG/TPM, PKCS#11 e credenciais protegidas pelo sistema operacional são alternativas a avaliar. Criptografia de arquivos isoladamente não impede rollback.

## Modelo de ameaças

| Ameaça | Controle e limite |
| --- | --- |
| Token adulterado ou chave desconhecida | Assinatura ES256, algoritmo e tipo fixos, chave pública confiável. |
| Roubo de concessão | Prova local independente e desafio de uso único. |
| Replay | Consumo atômico do desafio, prazo curto e sessão aleatória. |
| Escalada de privilégios | Permissões explícitas, vínculo local e negação por padrão. |
| Revogação durante desconexão | Prazo limitado e aplicação na reconexão. O Edge não conhece revogações ainda não recebidas. |
| Relógio alterado | Âncora confiável, tempo monotônico e marca de máximo em memória. |
| Administrador local ou snapshot | Limitação relevante. Exige armazenamento e relógio protegidos para garantias adicionais. |
| Comprometimento da chave de emissão | Remoção da chave pública após atualização. A desconexão limita a velocidade de propagação. |

## Auditoria

Eventos estruturados usam identificadores de correlação e motivos curtos. A homologação audita logs para detectar JWTs, credenciais e chaves privadas. Não registrar provas, senhas, tokens completos ou dados pessoais. A sincronização definitiva de auditoria permanece fora do escopo.

## Evidências e dependências futuras

Os resultados de validação são registrados no workflow Backend CI e no workflow OIDC homologation. O procedimento e os cenários de desconexão constam em `FASE_02_04_HOMOLOGACAO_OFFLINE.md`. A aprovação técnica depende dos workflows concluídos com sucesso.

A integração futura com o runtime Edge deverá definir policies comerciais, cadastro e recuperação de credenciais, armazenamento protegido, limites operacionais e autorização por recurso. O domínio multiempresa deverá estabelecer os vínculos reais de tenant, empresa, estabelecimento e evento antes de qualquer uso dessas referências. Licenciamento e sincronização comercial terão contratos próprios e não estão habilitados aqui.

## Resultado técnico observado

O [Backend CI](https://github.com/DouglasKerkhoven/Junina/actions/runs/52599115474) aprovou 136 testes, incluindo 33 casos novos de segurança offline. A [homologação OIDC](https://github.com/DouglasKerkhoven/Junina/actions/runs/52599115461) aprovou 40 cenários offline e as verificações anteriores. O [CI do frontend fixado](https://github.com/DouglasKerkhoven/Junina_Front/actions/runs/52532685610) aprovou 48 testes. A evidência corresponde ao commit `bdce6058f7af145eabef27a8ea7362f26c67b02b`. A aprovação de produto permanece sujeita à revisão explícita.
