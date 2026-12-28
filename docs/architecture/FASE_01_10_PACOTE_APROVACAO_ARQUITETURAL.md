# Fase 1.10 — Pacote de aprovação arquitetural

## Resumo executivo

Este pacote reúne os sete ADRs da Fase 1.9 para decisão do responsável pelo produto e das áreas técnicas, financeiras, fiscais e jurídicas. A recomendação é evoluir por etapas, começando pela proteção da API e pelo isolamento de clientes. Para operação sem Internet, a proposta usa um Edge como autoridade do estoque local e sincronização com efeitos idempotentes. A escolha do banco Cloud, da tecnologia do PDV e das políticas comerciais permanece pendente.

A documentação da Fase 1.9 foi aprovada tecnicamente. Isso não constitui aprovação das decisões abaixo. Nenhuma decisão arquitetural ou comercial está aprovada explicitamente nesta fase. A Fase 2.0 depende de decisões humanas e permanece fora do escopo desta entrega.

## Estado do projeto e evidências

Referência da análise `feature/fase-00-baseline`, commit `7aa17f5e9e161f2a608386f3168ffcc7911d7b97`. O [CI 101](https://github.com/DouglasKerkhoven/Junina/actions/runs/52313439751) da Fase 1.9 registrou 50 testes aprovados, zero falhas e zero ignorados. O aviso CS8602 em `Application/AtualizarItem.cs` permanece conhecido.

| Categoria | Evidência |
|---|---|
| Código backend | ASP.NET Core .NET 10, EF Core/SQLite e conexão relativa `Data Source=itens.db`. Venda em cesta transacional com baixa condicional e validação de item ativo. Desativação lógica preserva vendas. |
| Idempotência atual | `POST /api/vendas` usa chave UUID, hash e registro único. A rota legada `PATCH /api/item/baixa` não usa essa chave. Não há protocolo Cloud/Edge. |
| Segurança atual | Há `UseAuthorization`, sem autenticação e autorização efetivas nos endpoints examinados. A API exige contenção de rede enquanto a proteção é implementada. |
| Domínio atual | Não há TenantId, memberships, grants, autoridade Edge, movimentos imutáveis ou Outbox/Inbox. O modelo de venda ainda não contém um snapshot fiscal completo nem pagamentos divididos. |
| Frontend | O repositório separado usa Blazor Interactive Server e sessionStorage para tentativa pendente. Ainda não é um PDV PWA offline. |
| Operação | A Fase 1.6 não identificou o SQLite ativo. O Compose declara um bind, mas não comprova o mount efetivo. Não há evidência de backup ou restauração operacional. |

As fontes são os documentos das Fases 0 a 1.9 disponíveis nos dois repositórios. As Fases 1.2 e 1.4 de frontend estão no repositório separado. Os cenários de carga, disponibilidade e equipamento da Fase 1.8 são hipóteses de planejamento. Não representam contratos. As recomendações abaixo são propostas técnicas e dependem de validação humana.

## DEC-001 — Banco Cloud

| Critério | SQL Server | PostgreSQL |
|---|---|---|
| Licenciamento e TCO | Edição, contrato e modelo de licenciamento influenciam o custo. Serviço gerenciado pode incorporar licença na tarifa. | Licença do mecanismo permissiva, sem taxa de uso. Hospedagem, suporte, armazenamento e operação têm custo. |
| Hospedagem e disponibilidade | VM exige administração, patches e HA. Oferta gerenciada depende da região e do nível contratado. | VM exige os mesmos cuidados. Ofertas gerenciadas variam em HA, replicação e suporte. |
| Backup e restauração | Recursos maduros de backup e recuperação pontual. Verificar retenção, custo e restauração individual na oferta. | Recursos maduros de backup e recuperação pontual. Verificar a oferta gerenciada, WAL e política de retenção. |
| EF Core | Provider Microsoft e migrations específicas. Tipos e SQL devem ser validados contra SQLite. | Provider Npgsql e migrations específicas. Tradução de consultas e tipos exigem testes. |
| Desempenho e escala | Concorrência e escala dependem de índices, consultas, recursos e desenho de HA. | Os mesmos fatores determinam o resultado. Medir com carga equivalente. |
| Operação e suporte | Pode aproveitar competências e contratos Microsoft existentes, ainda não confirmados. | Exige competência PostgreSQL ou suporte contratado. Avaliar capacidade interna. |
| Dependência | Recursos específicos do provedor e licenciamento podem elevar o custo de saída. | Extensões e recursos gerenciados também podem criar dependência do provedor. |

O requisito anterior de SQL Server o torna candidato preferencial para avaliação. Recomenda-se comparar ambos com o mesmo volume, perfil de consultas e requisitos de recuperação antes de escolher. Solicitar cotações de região, vCPU, memória, armazenamento, IOPS, tráfego, HA, retenção, suporte, impostos e ambientes de homologação. Levantar crescimento de vendas, tenants e XML, competências da equipe e custo de restore por cliente. Nenhum preço foi apurado.

A escolha afeta migrations, tipos, monitoramento e operação. Adiá-la bloqueia a implementação específica do provedor, mas permite desenho de domínio e segurança. Referências para cotação e licenciamento [Microsoft](https://www.microsoft.com/licensing/guidance/SQL), [edições SQL Server](https://learn.microsoft.com/en-us/sql/sql-server/editions-and-components-of-sql-server-2025?view=sql-server-ver17) e [licença PostgreSQL](https://www.postgresql.org/about/licence/).

## DEC-002 — Multi-tenancy

A hierarquia proposta é Cliente/Tenant → Empresa → Estabelecimento → Evento → Edge → Caixa. O tenant é a fronteira de isolamento. Memberships e permissões explícitas definem o acesso a empresas, estabelecimentos e eventos. A hierarquia não concede acesso automaticamente.

| Alternativa | Benefício | Custo e risco |
|---|---|---|
| Banco compartilhado com TenantId | Menor custo inicial, migrations e relatórios consolidados mais simples. | Erro de filtro pode expor dados. Restore individual exige extração ou reconciliação a partir de cópia isolada. |
| Schema por tenant | Namespaces separados quando suportados. | Mais migrations e administração, credenciais compartilhadas ainda permitem acesso cruzado. Relatórios entre schemas são complexos. |
| Banco por tenant | Isolamento e restauração individual mais fortes. | Provisionamento, credenciais, backups e atualização de uma frota elevam custo. Consolidação exige integração. |

Recomenda-se banco compartilhado inicialmente, condicionado a autenticação e testes de isolamento. Avaliar banco independente para clientes com exigência contratual de isolamento, residência, chave, recuperação ou carga própria. Schema por tenant requer justificativa específica.

O servidor deve obter o tenant do principal autenticado e validar membership e escopo do recurso em cada operação. Não confiar no TenantId recebido no corpo. Usar constraints e chaves compostas com TenantId para relações relevantes, filtro EF como defesa adicional e validação explícita em comandos, jobs, exportações, caches, downloads, relatórios e sincronização. Testar acesso cruzado, IDs iguais em tenants distintos e permissões revogadas. Administradores e suporte precisam de grants limitados e auditados.

## DEC-003 — Topologia Edge

| Topologia | Avaliação |
|---|---|
| Por estabelecimento | Reutiliza hardware e atende caixas na LAN. Eventos simultâneos exigem partição de estoque e isolamento. |
| Por evento | Facilita fechamento e reconciliação de estoque do evento. Aumenta instalação, monitoramento e backup. |
| Compartilhado entre estabelecimentos | Reduz hosts e amplia o impacto de falhas, a dependência de rede e o risco de mistura de dados. |
| Múltiplos ativos | Só considerar com estoque ou cotas explicitamente separados. Dois escritores sobre o mesmo saldo podem vender a mesma unidade. |
| Ativo e standby | Acelera recuperação se houver dados atuais e fencing comprovado. Cópia desatualizada não garante o RPO. |

Para um evento com vários caixas, recomenda-se um Edge ativo na LAN com SQLite em armazenamento local confiável. Cada caixa envia operações ao Edge, que confirma somente após commit durável. Perda de Internet mantém a operação na LAN. Perda da LAN impede confirmação pelo caixa. Falha de energia exige nobreak dimensionado, backup consistente e procedimento de recuperação ensaiado.

Para evitar split-brain, registrar a autoridade e uma geração crescente de propriedade por escopo de estoque. Antes de ativar outro Edge, parar ou isolar comprovadamente o anterior da LAN e impedir suas escritas. Depois reconciliar backup e operações pendentes e registrar a nova geração. Uma lease emitida pela Cloud não garante que um Edge desconectado parou. Sem prova de isolamento, suspender a troca automática. A política para operação provisória ou cotas separadas requer aprovação. Não compartilhar o arquivo SQLite por rede como solução de escrita concorrente.

## DEC-004 — Tecnologia do PDV offline

| Alternativa | Operação e armazenamento | Periféricos e manutenção |
|---|---|---|
| Blazor WebAssembly/PWA | Assets podem ser cacheados. IndexedDB guarda comandos pendentes, sujeito a limpeza, quota e remoção pelo navegador. Edge local confirma a venda. | Impressão e acesso USB/serial dependem do navegador e das permissões. Atualização de assets e suporte a dispositivos exigem testes. |
| Blazor Interactive Server | Requer servidor e circuito acessíveis. Pode funcionar com servidor local na LAN, mas a configuração atual depende da conexão ao servidor. | Impressão e periféricos exigem integração adequada ao host ou agente local. Atualização central simplifica distribuição. |
| Desktop | Aplicação e armazenamento locais podem funcionar sem WAN. Precisa comunicar-se com o Edge e atualizar cada instalação. | Maior controle de drivers e periféricos, com custo de distribuição e suporte por sistema operacional. |

Recomenda-se avaliar PWA com API Edge e agente local quando necessário. Uma prova de conceito futura deve validar abertura sem WAN, reconexão, queda de LAN, reinício, atualização, múltiplas abas, scanner, impressora térmica e equipamentos fiscais reais. Validar segurança do perfil, autenticação offline e perda de IndexedDB. Se os periféricos exigirem drivers incompatíveis com o navegador, reavaliar desktop. A prova de conceito não foi iniciada.

## DEC-005 — Sincronização Cloud/Edge

1. O caixa cria OperationId e mantém o comando imutável enquanto aguarda confirmação. Em timeout, reenvia a mesma operação.
2. O Edge valida identidade, autoridade, item e estoque. Na mesma transação, grava venda, movimento, registro de idempotência e Outbox. Só então confirma ao caixa.
3. Um worker envia a Outbox com retry e backoff. A Cloud valida tenant, Edge, versão e hash. A Inbox deduplica por identidade da operação e escopo. Repetição com conteúdo diferente exige rejeição.
4. A Cloud aplica o efeito e grava Inbox e checkpoint na mesma transação. O reconhecimento permite avançar o envio. A entrega pode ocorrer mais de uma vez sem duplicar o efeito.
5. Falhas permanentes vão para fila de mensagens não processadas. Replay exige permissão, registro e preservação do identificador. Métricas devem mostrar atraso, tentativas e mensagens bloqueadas.

Versionar contratos e manter compatibilidade durante atualizações. O checkpoint deve representar operações efetivamente aplicadas. Movimentos são imutáveis e o saldo resulta das regras de aplicação. Não usar last-write-wins para estoque. Transferências precisam de identificador próprio, origem, destino, expedição, recebimento e tratamento de divergências. Aprovar antes da implementação as regras de autoridade, ordenação, cancelamento, compensação, conflito e reconciliação.

## DEC-006 — Segurança e identidade

O risco prioritário é a API sem proteção efetiva. A contenção de rede deve ser tratada pela infraestrutura com inventário de consumidores, evitando interromper integrações desconhecidas. Antes de exposição pública, implementar autenticação de usuários via provedor OIDC, tokens com audiência e validade limitadas, MFA administrativo e autorização por tenant, estabelecimento e função.

Cada Edge deve ter identidade própria, credencial rotacionável e escopo de evento. Autenticação offline requer concessão local assinada, prazo limitado e proteção do dispositivo. A revogação não chega imediatamente a um Edge desconectado. Definir tolerância e comportamento de expiração com operações. Guardar segredos e certificados em armazenamento seguro, restringir acesso e prever rotação e recuperação de credenciais. Auditar mudanças de permissão, operações sensíveis e acesso de suporte com concessão temporária. Não registrar tokens ou certificados em logs.

## DEC-007 — Emissão fiscal

A venda registrada e o documento fiscal autorizado têm estados próprios. A integração deverá tratar NF-e e NFC-e conforme UF, estabelecimento, regime tributário e regras aplicáveis. Confirmar com contador e responsável fiscal modelo de operação, credenciamento, séries e numeração, certificado A1 quando aplicável, guarda segura, XML autorizado, retorno da autorização, cancelamento, inutilização e retenção.

Definir contingência por modelo e UF com validação fiscal. Não assumir que venda offline autoriza emissão em qualquer cenário. Avaliar provedor fiscal por cobertura, disponibilidade, custo contratado, suporte e exportação de XML. Registrar eventos e auditabilidade sem expor dados pessoais nos logs. A integração fiscal depende de requisitos e homologação próprios. Consultar o [Portal NF-e](https://www.nfe.fazenda.gov.br/portal/listaConteudo.aspx?AspxAutoDetectCookieSupport=1&tipoConteudo=ndIjl%2BiEFdE%3D) e os órgãos estaduais pertinentes com o responsável fiscal.

## Decisões comerciais e operacionais

### Licenciamento SaaS

| Modelo | Questão para aprovação |
|---|---|
| Por estabelecimento | Previsibilidade por unidade e tratamento de múltiplos eventos. |
| Por evento | Ciclo de ativação e encerramento, inclusive eventos simultâneos. |
| Por caixa | Transferência e substituição de dispositivo, inclusive offline. |
| Por volume de vendas | Medição deduplicada, reprocessamento e transparência de cobrança. |
| Por capacidade | Limites por combinação de unidades, caixas e volume, a definir pelo produto. |

Recomenda-se avaliar um plano por estabelecimento com capacidade contratada de caixas e eventos. Produto e financeiro devem aprovar limites, renovação, suspensão, tolerância offline, transferência de dispositivos e tratamento de vendas já iniciadas. Não há preços ou limites aprovados. Suspensão não deve apagar histórico nem interromper silenciosamente uma operação pendente.

### Continuidade

Definir tempo máximo sem Internet, RPO e RTO por cenário, frequência e retenção de backup, restauração, hardware, nobreak, monitoramento, atualizações e suporte. As metas da Fase 1.8 são hipóteses para discussão. Dependem de testes de recuperação, orçamento e responsabilidades acordadas entre cliente e fornecedor. O checklist operacional registra as evidências faltantes.

### LGPD e governança

Inventariar dados de clientes, usuários e vendas, finalidade, base legal, acesso e retenção. Definir política de exclusão e anonimização compatível com obrigações fiscais e preservação de histórico. Minimizar dados em logs, restringir acesso de suporte e estabelecer resposta a incidentes e atendimento aos titulares. Jurídico deve validar os papéis de controlador e operador por tratamento e contrato, os prazos e as obrigações aplicáveis. Referência [ANPD](https://www.gov.br/anpd/pt-br/acesso-a-informacao/institucional/atos-normativos/regulamentacoes_anpd/resolucao-cd-anpd-no-2-de-27-de-janeiro-de-2022).

## Consequências de adiar decisões

| Decisão | Consequência |
|---|---|
| DEC-001 | Migrations e operação Cloud específicas ficam bloqueadas. |
| DEC-002 | Não habilitar clientes simultâneos antes de comprovar isolamento. |
| DEC-003 | Não definir failover nem prometer continuidade sem autoridade e recuperação aprovadas. |
| DEC-004 | A interface offline depende de inventário e futura prova dos periféricos. |
| DEC-005 | A sincronização depende de semântica de operações e conflitos aprovada. |
| DEC-006 | A API continua exigindo contenção de rede e não deve ser exposta publicamente sem proteção efetiva. |
| DEC-007 | Não oferecer emissão fiscal até validação e homologação por cenário. |
| COM-001, OPS-001 e GOV-001 | Planos, compromissos de continuidade e políticas de dados permanecem sem aprovação comercial ou jurídica. |

## Matriz de aprovação

P0 bloqueia a implementação segura da capacidade relacionada. P1 exige definição antes da etapa correspondente. P2 pode ser detalhada posteriormente. Os responsáveis abaixo são áreas propostas e ainda precisam indicar pessoas responsáveis.

| ID | Tema | Decisão necessária | Alternativas | Recomendação | Justificativa | Impacto | Risco | Responsável | Dependências | Prioridade | Status |
|---|---|---|---|---|---|---|---|---|---|---|---|
| DEC-001 | Banco Cloud | Escolher engine e hospedagem | SQL Server ou PostgreSQL | Cotar e medir ambos | Comparar TCO e operação | Provider e migrations | Custo e dependência | TI e financeiro | Carga, região, HA, cotação | P0 | AGUARDANDO INFORMAÇÕES |
| DEC-002 | Tenancy | Escolher isolamento | TenantId, schema, banco | Compartilhado com controles | Menor custo inicial | Todas as consultas | Vazamento entre clientes | TI e segurança | Identidade e testes | P0 | PENDENTE DE APROVAÇÃO |
| DEC-003 | Edge | Definir autoridade e failover | Por unidade, evento, compartilhado, standby | Um ativo por estoque | Evita escrita concorrente | Hardware e recuperação | Split-brain | TI e operações | Topologia, RPO/RTO | P0 | PENDENTE DE APROVAÇÃO |
| DEC-004 | PDV | Escolher tecnologia | PWA, Server, desktop | Avaliar PWA com Edge | Atualização central e operação LAN | Periféricos e suporte | Incompatibilidade de dispositivos | Produto e operações | Inventário e futura prova | P1 | RECOMENDAÇÃO TÉCNICA |
| DEC-005 | Sync | Aprovar protocolo e conflitos | Outbox/Inbox ou protocolo alternativo | Entrega repetível com deduplicação | Recupera falhas de conexão | Contratos e workers | Duplicidade e divergência | TI e produto | Autoridade e movimentos | P0 | PENDENTE DE APROVAÇÃO |
| DEC-006 | Segurança | Escolher identidade e grants | Provedor gerenciado ou operado pela equipe | OIDC e autorização por escopo | Reduz exposição | API e dispositivos | Acesso indevido | Segurança e TI | Consumidores e provedor | P0 | PENDENTE DE APROVAÇÃO |
| DEC-007 | Fiscal | Definir cobertura e integração | Provedor ou integração própria | Avaliar provedor por UF | Reduz esforço de integração | Operação fiscal | Rejeição e guarda incorreta | Fiscal e contador | UF, regime, certificado | P1 | AGUARDANDO INFORMAÇÕES |
| COM-001 | Licenciamento | Definir unidade e limites | Unidade, evento, caixa, volume, capacidade | Avaliar unidade e capacidade | Facilita previsão | Planos e ativação | Cobrança indevida | Produto e financeiro | Custos e mercado | P1 | PENDENTE DE APROVAÇÃO |
| OPS-001 | Continuidade | Aprovar metas e responsabilidades | Metas por cenário e contrato | Medir recuperação antes de contratar | Evita compromissos sem evidência | Infraestrutura e suporte | Perda e indisponibilidade | Operações e produto | Hardware, backup e ensaio | P0 | AGUARDANDO INFORMAÇÕES |
| GOV-001 | LGPD | Aprovar governança | Papéis e retenção por tratamento | Revisão jurídica | Dados exigem finalidade e controle | Contratos e processos | Incidente e descumprimento | Jurídico e privacidade | Inventário de dados | P1 | AGUARDANDO INFORMAÇÕES |

Nenhuma linha possui status APROVADO EXPLICITAMENTE. Registrar responsável, data e evidência de cada aprovação futura.

## Roadmap e pendências

A sequência proposta está detalhada no [roadmap](FASE_01_10_ROADMAP_IMPLEMENTACAO.md). Segurança e identidade precedem tenancy. A escolha do banco precede migrations Cloud. A autoridade Edge e os movimentos precedem sincronização. Observabilidade, backup e recuperação começam junto das primeiras entregas e devem ser comprovados antes do piloto.

O responsável pelo produto precisa indicar prioridades comerciais, aprovar o modelo de operação sem Internet e designar responsáveis por segurança, fiscal, privacidade e continuidade. TI e operações devem fornecer inventário de dispositivos, topologia, identificação do SQLite ativo e evidências de recuperação conforme o [checklist operacional](../operations/FASE_01_10_PENDENCIAS_OPERACIONAIS.md). Adiar essas definições prolonga riscos de segurança e impede estimar custos e compromissos de disponibilidade.
