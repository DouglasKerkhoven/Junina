# Matriz de riscos residuais

A classificação descreve o laboratório atual. A severidade considera o impacto em produção.

| Risco | Severidade | Estado | Tratamento futuro |
|---|---|---|---|
| Ausência de isolamento multiempresa | Crítica | Bloqueador de produção | Definir escopo e aplicar isolamento em consultas, autorização e persistência |
| Registro de dispositivos temporário | Alta | Aceitável apenas em homologação | Registro persistente com ciclo de vida auditado |
| Resolvedor de permissões temporário | Alta | Aceitável apenas em homologação | Concessões persistentes, revogação e administração controlada |
| Provedor OIDC experimental | Alta | Dependente de decisão futura | Selecionar provedor e política de operação |
| Bearer reutilizável até expiração | Alta | Mitigado | TTL curto, TLS e revogação de dispositivo. Avaliar private_key_jwt ou mTLS |
| Persistência offline volátil | Alta | Bloqueador de produção | Projetar armazenamento protegido e recuperação segura |
| Credenciais humanas offline sintéticas | Alta | Aceitável apenas em homologação | Definir autenticação forte e validação de hardware |
| Revogação desconhecida durante desconexão | Alta | Mitigado | Limitar concessões e exigir sincronização conforme risco |
| Relógio confiável | Alta | Bloqueador de produção | Projetar fonte e proteção persistente contra regressão |
| Rollback de snapshots | Alta | Bloqueador de produção | Âncora externa ou hardware e testes de recuperação |
| Auditoria volátil | Alta | Bloqueador de produção | Armazenamento durável, métricas e alertas |
| Checkpoints externos ausentes | Alta | Bloqueador de produção | Assinar e armazenar checkpoints fora do host |
| Auditoria comercial não transacional | Alta | Bloqueador de produção | Outbox transacional e entrega idempotente |
| PATCH legado sem idempotência | Alta | Dependente de decisão futura | Descontinuar ou adicionar protocolo idempotente com consumidores verificados |
| Gestão de segredos de produção | Crítica | Bloqueador de produção | Cofre, rotação, acesso mínimo e resposta a incidentes |
| Retenção e LGPD | Alta | Bloqueador de produção | Definir finalidade, retenção, acesso e descarte com responsáveis |
| Recuperação de desastre | Alta | Bloqueador de produção | Backups verificados e exercícios de restauração |
| Banco operacional não validado | Alta | Bloqueador de produção | Identificar banco ativo e validar backup e migrações em cópia autorizada |
| Saturação de auditoria por tráfego anônimo | Alta | Mitigado parcialmente | Limites evitam crescimento ilimitado, mas podem esgotar espaço de eventos. Adicionar rate limiting e canal durável independente |
| Cadeia reescrita integralmente | Alta | Mitigado parcialmente | Verificação com checkpoint conhecido, posterior ancoragem autenticada externa |
| Isolamento de identidade online, Edge e offline | Média | Resolvido no escopo testado | Manter testes negativos e revisar novas rotas |
| Manipulação de ID de edição | Média | Resolvido no escopo testado | Validar rota e corpo e retornar 404 quando ausente |

Nenhum resultado de homologação autoriza operações comerciais offline. Os controles experimentais têm limites de confiança no host.
