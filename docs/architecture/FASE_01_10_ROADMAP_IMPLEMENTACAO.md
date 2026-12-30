# Fase 1.10 — Roadmap proposto de implementação

## Como usar este roadmap

A sequência orienta a discussão de escopo e dependências. Nenhuma etapa foi iniciada nesta fase. As decisões do [pacote de aprovação](FASE_01_10_PACOTE_APROVACAO_ARQUITETURAL.md) seguem pendentes. As áreas indicadas precisam aprovar o escopo de cada entrega e registrar evidências de aceite.

A contenção da API exige ação operacional coordenada com os consumidores existentes. Observabilidade, backup e recuperação começam junto das primeiras etapas e são consolidados na etapa 10. O caminho crítico depende de identidade, isolamento, autoridade de estoque e validação da recuperação. Não há datas ou estimativas aprovadas.

~~~mermaid
flowchart TD
  A["1 Segurança e identidade"] --> B["2 Domínio e tenancy"]
  B --> C["3 Banco Cloud"]
  B --> D["4 Edge"]
  C --> G["7 Sincronização"]
  D --> E["5 Movimentos de estoque"]
  E --> F["6 PDV offline"]
  E --> G
  F --> G
  G --> H["8 Licenciamento"]
  H --> I["9 Fiscal"]
  I --> J["11 Homologação"]
  K["10 Observabilidade e recuperação"] --> J
  A -.-> K
~~~

## 1. Segurança e identidade

- **Objetivo** Proteger a API e estabelecer identidade de usuários e dispositivos.
- **Pré-requisitos** Inventário de consumidores, responsável pela segurança e escolha do provedor de identidade.
- **Entregas** Contenção de rede coordenada, autenticação OIDC, políticas de autorização, identidade Edge, gestão de segredos e trilha de auditoria.
- **Dependências** Infraestrutura, contratos dos consumidores e política de acesso de suporte.
- **Riscos e bloqueios** Interrupção de integrações existentes e exposição durante transição. A ausência de autorização impede disponibilizar o SaaS publicamente.
- **Testes obrigatórios** Tokens inválidos ou expirados, acesso sem permissão, revogação, escopo de dispositivo, tentativas de acesso cruzado e auditoria.
- **Aceite** Rotas protegidas conforme política aprovada, exceções públicas inventariadas, consumidores validados e contenção demonstrada.

## 2. Modelo de domínio e multi-tenancy

- **Objetivo** Modelar tenant, empresa, estabelecimento, evento, Edge, caixa e permissões.
- **Pré-requisitos** Identidade e estratégia de isolamento aprovadas.
- **Entregas** Memberships, grants, escopo de recursos, constraints e consultas isoladas por tenant.
- **Dependências** Definição de propriedade de dados e regras de acesso a relatórios.
- **Riscos e bloqueios** Filtros ausentes em jobs e exportações podem expor clientes. Bloqueia habilitar múltiplos tenants.
- **Testes obrigatórios** Dois tenants com IDs coincidentes, vínculos cruzados, consultas, alterações, exportações, cache e suporte.
- **Aceite** Nenhuma operação autorizada para um tenant lê ou altera dados de outro, inclusive em tarefas assíncronas.

## 3. Banco de dados Cloud

- **Objetivo** Escolher e preparar o armazenamento relacional Cloud.
- **Pré-requisitos** DEC-001 aprovada com cotações, carga e recuperação definidas.
- **Entregas** Provider EF Core, modelo e migrations específicos, plano de migração, backup e monitoramento.
- **Dependências** Hospedagem, licença, HA, capacidade e competência operacional.
- **Riscos e bloqueios** Diferenças de SQL e tipos, custo de operação e restauração individual. A identificação do SQLite ativo continua necessária para qualquer migração futura de dados reais.
- **Testes obrigatórios** Migrations em bancos isolados, consultas, concorrência, desempenho representativo e restauração ensaiada.
- **Aceite** Provider homologado com resultados e custos comparáveis, recuperação demonstrada e plano de migração revisado.

## 4. Arquitetura e persistência Edge

- **Objetivo** Disponibilizar operação local com uma autoridade de escrita por escopo de estoque.
- **Pré-requisitos** Topologia, hardware, RPO/RTO e política de troca de autoridade aprovados.
- **Entregas** Host Edge, persistência local, identidade, backup consistente e procedimento de recuperação e fencing.
- **Dependências** Rede LAN, energia, armazenamento, distribuição e suporte.
- **Riscos e bloqueios** Falha física, perda de LAN e dois escritores simultâneos. Troca automática exige mecanismo comprovado de exclusão do escritor anterior.
- **Testes obrigatórios** Queda de WAN, energia e LAN, falha de disco simulada, restauração isolada e tentativa de escrita por Edge antigo.
- **Aceite** Venda confirmada apenas após commit local, recuperação ensaiada e ausência de dois escritores para o mesmo estoque.

## 5. Movimentação de estoque

- **Objetivo** Representar alterações de estoque com origem e histórico verificáveis.
- **Pré-requisitos** Regras de autoridade, cancelamento e transferências aprovadas.
- **Entregas** Movimentos imutáveis, identificadores, vínculo com vendas e transferências, reconciliação de saldo.
- **Dependências** Domínio multi-tenant e persistência Edge/Cloud.
- **Riscos e bloqueios** Correções retroativas e transferências incompletas podem divergir do saldo. Sincronização depende de semântica estável.
- **Testes obrigatórios** Baixa concorrente, rollback de cesta, repetição, compensação e expedição/recebimento de transferência.
- **Aceite** Saldo reconciliável com os movimentos e trilha suficiente para explicar diferenças.

## 6. PDV offline

- **Objetivo** Entregar interface utilizável na LAN sem Internet.
- **Pré-requisitos** Inventário de periféricos e prova de conceito futura de PWA, Server local ou desktop.
- **Entregas** Tecnologia homologada, fila de comandos pendentes, comunicação com Edge e atualização segura de versões.
- **Dependências** Identidade offline, Edge, impressoras e suporte aos dispositivos.
- **Riscos e bloqueios** IndexedDB pode ser limpo e periféricos podem exigir agente. Sem Edge acessível, a operação não deve ser apresentada como confirmada.
- **Testes obrigatórios** Inicialização sem WAN, reinício, perda de LAN, timeout, reenvio, múltiplas abas e impressão em equipamento real.
- **Aceite** Operador distingue pendente de confirmado e os dispositivos exigidos passam na homologação.

## 7. Sincronização Cloud/Edge

- **Objetivo** Replicar operações com entrega repetível e efeito idempotente.
- **Pré-requisitos** Movimentos, contratos, identidade e autoridade Edge definidos.
- **Entregas** Outbox/Inbox, OperationId, hash, checkpoints transacionais, retry, fila de falhas e replay auditado.
- **Dependências** Banco Cloud e compatibilidade de versões de contratos.
- **Riscos e bloqueios** Duplicidade, ordem incorreta e conflitos. O saldo de estoque exige reconciliação por movimentos.
- **Testes obrigatórios** Perda de confirmação, duplicação, reordenação, mensagem inválida, falha entre commit e ack, replay e isolamento de tenant.
- **Aceite** Reconexão converge sem duplicar efeitos, com atraso e falhas observáveis.

## 8. Licenciamento

- **Objetivo** Aplicar o modelo comercial aprovado por produto e financeiro.
- **Pré-requisitos** Unidade de cobrança, limites, tolerância offline e política de suspensão aprovados.
- **Entregas** Ativação, renovação, concessão por dispositivo, medição deduplicada e transferência.
- **Dependências** Identidade, sincronização e regras de continuidade.
- **Riscos e bloqueios** Suspensão indevida, cobrança duplicada e operação offline interrompida.
- **Testes obrigatórios** Expiração, renovação, reenvio, dispositivo substituído e venda pendente durante suspensão.
- **Aceite** Regras aprovadas demonstradas em cenários online e offline, com registro auditável.

## 9. Integração fiscal

- **Objetivo** Integrar documentos fiscais aplicáveis com estados separados da venda.
- **Pré-requisitos** Validação do contador e responsável fiscal por UF, regime, credenciamento e modelos.
- **Entregas** Integração homologada, guarda segura de certificados e XML, autorização, cancelamento, inutilização e contingência aplicável.
- **Dependências** Provedor ou integração própria, dados fiscais e política de retenção.
- **Riscos e bloqueios** Rejeição, numeração incorreta, exposição de certificados e contingência inadequada.
- **Testes obrigatórios** Autorização e rejeição em homologação, eventos fiscais, indisponibilidade, recuperação e guarda de XML.
- **Aceite** Responsável fiscal valida cenários por UF e modelo. Venda gravada não é apresentada como documento autorizado sem retorno fiscal.

## 10. Observabilidade, backup e recuperação

- **Objetivo** Demonstrar operação e recuperação sustentáveis em Cloud e Edge.
- **Pré-requisitos** Responsáveis, metas e política de retenção aprovados. Iniciar instrumentação nas etapas anteriores.
- **Entregas** Métricas, alertas, logs minimizados, procedimentos de backup e restauração, inventário e ensaios.
- **Dependências** Infraestrutura, acesso controlado, storage independente e suporte.
- **Riscos e bloqueios** Backup sem restore testado, alertas sem atendimento e metas sem medição.
- **Testes obrigatórios** Restauração isolada, integridade e reconciliação, perda de Edge, falha de sync e acionamento de suporte.
- **Aceite** Evidências de recuperação e tempos medidos comparados às metas aprovadas. Pendências documentadas antes do piloto.

## 11. Homologação e preparação comercial

- **Objetivo** Validar o produto em cenário representativo antes de oferta comercial.
- **Pré-requisitos** Aceites anteriores, revisão de segurança, fiscal, privacidade e operação.
- **Entregas** Piloto controlado, treinamento, suporte, contratos e critérios de entrada e saída.
- **Dependências** Produto, financeiro, jurídico, fiscal e operações.
- **Riscos e bloqueios** Variação de hardware, carga real e responsabilidades indefinidas.
- **Testes obrigatórios** Jornada completa de venda e emissão, carga, isolamento, desconexão, recuperação e reconciliação.
- **Aceite** Evidências revisadas pelos responsáveis, riscos residuais registrados e autorização comercial explícita.

## Limites da proposta

A ordem pode mudar após a aprovação das decisões e a obtenção de evidências operacionais. A Fase 2.0 não foi iniciada. Nenhuma migration, integração fiscal ou implantação foi executada por este documento.
