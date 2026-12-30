# Catálogo de eventos — esquema 1

O catálogo define nomes, ação, recurso, severidade e resultado. A coluna de estado distingue instrumentação disponível de nomes reservados. Eventos reservados não são emitidos artificialmente. Eventos de validação JWT representam aceitação de token por requisição e não um novo login humano.

| Evento | Severidade | Resultado | Origem e estado |
| --- | --- | --- | --- |
| `authentication.token.validated` | Information | Success | Validação JWT da API |
| `authentication.succeeded` | Information | Success | Reservado, sem emissão automática |
| `authentication.failed` | Warning | Denied | Reservado, sem emissão automática |
| `authentication.token.rejected` | Warning | Denied | Validação JWT da API |
| `authentication.session.ended` | Information | Success | Reservado, sem emissão automática |
| `authorization.granted` | Information | Success | Resultado da policy da API |
| `authorization.denied` | Warning | Denied | Resultado da policy da API |
| `authorization.permissions.changed` | Warning | Success | Reservado, sem emissão automática |
| `edge.authentication.succeeded` | Information | Success | Validação de identidade ou policy Edge |
| `edge.authentication.failed` | Warning | Denied | Validação de identidade ou policy Edge |
| `edge.identity.rejected` | Warning | Denied | Validação de identidade ou policy Edge |
| `edge.suspended` | Warning | Success | Reservado, sem emissão automática |
| `edge.revoked` | Warning | Success | Reservado, sem emissão automática |
| `edge.credential.rotated` | Warning | Success | Reservado, sem emissão automática |
| `offline.grant.issued` | Information | Success | Cloud, Edge ou runtime offline conforme a ação |
| `offline.grant.rejected` | Warning | Denied | Cloud, Edge ou runtime offline conforme a ação |
| `offline.authentication.succeeded` | Information | Success | Cloud, Edge ou runtime offline conforme a ação |
| `offline.authentication.failed` | Warning | Denied | Cloud, Edge ou runtime offline conforme a ação |
| `offline.challenge.replay_detected` | Warning | Denied | Cloud, Edge ou runtime offline conforme a ação |
| `offline.session.created` | Information | Success | Cloud, Edge ou runtime offline conforme a ação |
| `offline.session.expired` | Information | Observed | Cloud, Edge ou runtime offline conforme a ação |
| `offline.session.ended` | Information | Success | Cloud, Edge ou runtime offline conforme a ação |
| `offline.permission.denied` | Warning | Denied | Cloud, Edge ou runtime offline conforme a ação |
| `offline.clock.regression_detected` | Critical | Denied | Cloud, Edge ou runtime offline conforme a ação |
| `offline.trust.updated` | Information | Success | Cloud, Edge ou runtime offline conforme a ação |
| `offline.trust.rollback_rejected` | Critical | Denied | Cloud, Edge ou runtime offline conforme a ação |
| `offline.revocation.received` | Warning | Observed | Cloud, Edge ou runtime offline conforme a ação |
| `offline.key.rotated` | Warning | Observed | Cloud, Edge ou runtime offline conforme a ação |
| `offline.connectivity.lost` | Warning | Observed | Cloud, Edge ou runtime offline conforme a ação |
| `offline.connectivity.restored` | Information | Observed | Cloud, Edge ou runtime offline conforme a ação |
| `commercial.sale.created` | Information | Success | Controller após resultado do serviço |
| `commercial.sale.rejected` | Warning | Denied | Controller após resultado do serviço |
| `commercial.sale.idempotent_replay` | Information | Observed | Controller após resultado do serviço |
| `commercial.item.created` | Information | Success | Controller após resultado do serviço |
| `commercial.item.updated` | Information | Success | Controller após resultado do serviço |
| `commercial.item.deactivated` | Information | Success | Controller após resultado do serviço |
| `commercial.stock.debited` | Information | Success | Controller após resultado do serviço |
| `audit.integrity.failed` | Critical | Failure | Reservado, sem emissão automática |
| `audit.storage.failed` | Critical | Failure | Reservado, sem emissão automática |
| `audit.capacity.exceeded` | Critical | Failure | Reservado, sem emissão automática |

## Semântica operacional

A autenticação humana central ocorre no provedor de identidade. A API observa a validação do token, rejeições e decisões de autorização. As mudanças de permissões e o encerramento de sessão no provedor exigem uma fonte de eventos própria. A autenticação Edge registra aceitação do dispositivo registrado ou rejeição observada. Suspensão, revogação e rotação administrativas permanecem reservadas quando não existe operação administrativa correspondente.

O emissor de homologação registra concessão emitida ou recusada. O runtime registra prova local, sessão, replay de desafio, permissão negada e expiração. O Edge registra atualização de confiança, revogação recebida, rotação observada e mudanças de conectividade observadas na sincronização. Regressão temporal e rollback são registrados quando detectados pelo runtime ou pela aplicação do estado. Uma rejeição anterior na Cloud pode impedir que o Edge observe o estado inválido.

Os controllers registram criação e atualização de item após gravação, desativação somente na transição efetiva, venda após commit, rejeição definitiva e replay idempotente. A baixa legada registra a venda e a baixa confirmadas. Uma resposta incerta não produz evento de rejeição definitiva. A correlação liga decisão de autorização e operação da mesma requisição.

Falhas do próprio armazenamento e da capacidade são expostas pelo contador e pelo relato técnico do recorder. Os nomes de integridade, armazenamento e capacidade estão reservados no catálogo. O mecanismo evita tentar registrar recursivamente sua própria falha no fluxo indisponível.
