# Estratégia de evolução

## Sequência proposta

### 2.1.2 — Contexto confiável de tenant

1. Aprovar definições de tenant, vínculo, estados e política de seleção.
2. Projetar contratos de resolução de identidade e associação com negação por padrão.
3. Definir seleção e troca de tenant no Blazor com revalidação e descarte do estado anterior.
4. Especificar testes de vínculo revogado, usuário sem vínculo, seleção falsificada e falha do resolvedor.
5. Revisar o modelo de persistência antes de criar entidades e migrations. Se exigir persistência para provar o vínculo, aprovar primeiro uma estratégia isolada de registro e fixtures sintéticas.

### 2.1.3 — Isolamento de persistência

1. Aprovar provedor Cloud e estratégia de restore por tenant.
2. Projetar chaves compostas, constraints, índices e validação de escrita.
3. Planejar migração dos dados existentes com atribuição de proprietário verificada, contagens e reconciliação.
4. Testar em bancos descartáveis os caminhos EF, SQL direto, operações em lote, concorrência e pooling.
5. Avaliar RLS e custos de operação com prova de conceito. Nenhum acesso a banco operacional sem autorização específica.

### 2.1.4 — Autorização multiempresa

1. Implementar políticas de ação e escopo após aprovação dos contratos.
2. Validar propriedade de recursos e hierarquia de concessões.
3. Integrar consultas, relatórios, cache, SignalR, jobs, auditoria e Edge.
4. Projetar idempotência por tenant, identidade e operação. Tratar a baixa legada e consumidores antes de descontinuar ou alterar seu contrato.

### 2.1.5 — Homologação de isolamento

1. Usar fixtures sintéticas de pelo menos dois tenants e múltiplas empresas.
2. Cobrir acesso direto, escrita, FK cruzada, replay, troca de sessão, cache, exportação, jobs e dispositivo transferido.
3. Verificar negação em falhas de infraestrutura, revogação, recuperação e desempenho.
4. Demonstrar backups, restauração seletiva, auditoria durável e checkpoints. Obter aceite independente antes de produção.

## Dependências e decisões

A seleção do banco Cloud, o registro persistente de usuários e dispositivos e a política de segredos precedem a operação real. Outbox e auditoria durável devem acompanhar a primeira transação multiempresa. A migração de histórico exige identificação autorizada do proprietário e plano de rollback em cópia isolada. Licenciamento e integração fiscal dependem de decisões contratuais e validação especializada. A ordem proposta pode ser revisada se a prova de recuperação ou o provedor escolhido exigir ajustes.

## Gate de aprovação

Os ADRs permanecem propostos. A Fase 2.1.2 exige autorização explícita. Não executar migrations, deploy, sincronização comercial ou alterações de produção nesta etapa.

