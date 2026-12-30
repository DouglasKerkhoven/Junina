# Fase 1.8 — Requisitos operacionais e decisões de produto

## 1. Resumo executivo

Esta especificação transforma a proposta Cloud + Edge da Fase 1.7 em requisitos de planejamento. Ela não implementa funcionalidades e não afirma que as hipóteses de carga ou metas de serviço já foram aprovadas.

**Direção recomendada para decisão:**

- Hierarquia comercial: Cliente/Tenant → Empresa → Estabelecimento → Evento → Edge → Caixas. Usuários pertencem ao Cliente e recebem concessões escopadas por Empresa/Estabelecimento/Evento.
- Um Edge local coordena os caixas de um estabelecimento/evento. SQLite é a autoridade local enquanto a Internet estiver indisponível.
- Cloud usa inicialmente banco SQL Server, coerente com o requisito previamente informado, condicionado a cotação e aprovação. PostgreSQL permanece alternativa aberta. Não há preços de fornecedor assumidos.
- Sincronização entrega pelo menos uma vez, com Outbox/Inbox, identificadores globais e deduplicação durável. Uma venda local só é mostrada como confirmada depois de commit durável no Edge.
- Meta de planejamento: operar por 72 horas sem Internet, sem perder vendas já confirmadas localmente; RPO/RTO e hardware apresentados são alvos para teste, não SLA comercial aprovado.
- Planos, limites, tolerância offline, fiscal, custos, tenancy, volume e continuidade ainda exigem aprovação de Produto, TI, Financeiro e Fiscal.

A Fase 1.6 continua pendente: o banco operacional e seu responsável não foram identificados. Nenhum dado real foi consultado nesta fase.

## 2. Classificação e base de evidências

Cada item está classificado como:

- **Confirmada no código:** observada na implementação presente.
- **Decisão recomendada:** sugestão técnica, sem aprovação implícita.
- **Decisão pendente de aprovação:** política ou compromisso comercial/operacional ainda não definido.
- **Hipótese para dimensionamento:** valor ilustrativo para estimar capacidade; precisa de telemetria ou piloto.

### Fatos atuais

- O backend é ASP.NET Core .NET 10, usa EF Core/SQLite e registra o provider com Data Source=itens.db. O caminho operacional real depende do processo e continua não confirmado.
- RegistrarVendaService registra cesta em transação, verifica Ativo e quantidade, baixa estoque condicionalmente e persiste idempotência para POST /api/vendas por Idempotency-Key. O legado PATCH /api/item/baixa também usa o serviço transacional.
- Item tem campos Id, Descricao, Valor, Quantidade, Ativo. Venda armazena ItemId, DataVenda, Quantidade, ValorTotal e FormaId. O modelo presente não tem TenantId, movimento de estoque, pedido agregado com snapshot fiscal, Inbox/Outbox ou identidade de Edge.
- O endpoint e a API não têm autenticação/autorização efetivas registradas no startup atual. UseAuthorization sozinho não configura autenticação.
- O frontend separado está em Blazor Razor Components Interactive Server; não é PWA/WASM offline-first.
- Há migrations, testes e Junina.DatabaseTools. Não foi aplicada migration a banco operacional.
- Documentos disponíveis consultados: Fase 0, Fases 1.1 e 1.3 no backend; Fase 1.4 no frontend; Fases 1.5, 1.6 e 1.7 no backend. Documentos de outras fases citados em versões anteriores do baseline não constam todos na árvore atual; não foram presumidos.

## 3. Hierarquia comercial e operações

### Hierarquia conceitual recomendada

~~~mermaid
erDiagram
  CLIENTE ||--o{ EMPRESA : possui
  EMPRESA ||--o{ ESTABELECIMENTO : opera
  ESTABELECIMENTO ||--o{ EVENTO : recebe
  ESTABELECIMENTO ||--o{ EDGE : hospeda
  EVENTO ||--o{ CAIXA : habilita
  EDGE ||--o{ CAIXA : atende
  CLIENTE ||--o{ USUARIO_MEMBERSHIP : concede
  USUARIO ||--o{ USUARIO_MEMBERSHIP : recebe
  USUARIO_MEMBERSHIP }o--o{ ESCOPO : limita
~~~

Cliente é a fronteira SaaS/tenant e de cobrança. Empresa representa uma pessoa jurídica ou organização comercial, sujeita a validação de identidade fiscal. Estabelecimento é uma unidade operacional/fiscal. Evento é uma janela de operação ligada a um estabelecimento, com catálogo, estoque, configuração e caixas. Edge é uma instalação física/lógica autorizada para um estabelecimento; a recomendação inicial é vinculá-lo a um evento ativo por vez. Caixa é a estação lógica/dispositivo que inicia operações. Usuário pode pertencer ao Cliente e ter memberships em diversas empresas/estabelecimentos com papel explícito.

| Pergunta | Recomendação | Classificação |
|---|---|---|
| Uma empresa pode ter vários estabelecimentos? | Sim; cada estabelecimento tem identidade/endereço/configuração fiscal própria após validação | Decisão recomendada |
| Um estabelecimento pode executar vários eventos? | Sim ao longo do tempo. Eventos simultâneos são permitidos somente com ownership de estoque definido | Decisão recomendada; simultaneidade pendente |
| Um evento pode ter vários caixas? | Sim; Edge local coordena caixas do evento | Decisão recomendada |
| Um Edge pode atender vários eventos? | Sequencialmente, sim. Não compartilhar simultaneamente o mesmo saldo entre eventos sem política de partição/reserva | Decisão recomendada; regra comercial pendente |
| Usuário pode pertencer a vários estabelecimentos? | Sim, via membership e grants escopados; acesso não é herdado implicitamente para todos | Decisão recomendada |
| Permissões entre estabelecimentos? | Papel e escopo explícitos, com seleção ativa de estabelecimento/evento; toda rota valida escopo no servidor | Decisão recomendada |
| Transferência de estoque? | Movimento de transferência com ID próprio, origem/destino, itens/quantidades, estados enviado/recebido/reconciliado e eventos idempotentes | Decisão recomendada; fluxo de negócio pendente |

Exemplo: uma empresa cria dois estabelecimentos; cada um pode programar eventos. Em um festival, um Edge atende oito caixas na LAN. A transferência de 100 unidades para outro evento gera saída na origem e entrada no destino sob o mesmo TransferId; destino desconectado não recebe saldo por sobrescrita, fica pendente até confirmar recebimento.

## 4. Cenários de dimensionamento

Todos os valores abaixo são **hipóteses**, não medições nem compromissos comerciais. Volume/hora é por estabelecimento/evento. “Itens” significa linhas/unidades vendidas aproximadas por pedido, pois o modelo atual persiste uma Venda associada a Item por linha e não tem agregado Pedido separado.

| Cenário | Caixas | Usuários simultâneos | Produtos | Vendas/hora | Itens por venda | Linhas de item/hora | Operação diária ilustrativa | Armazenamento local de planejamento |
|---|---:|---:|---:|---:|---:|---:|---|---|
| Evento pequeno | 2–4 | 4–8 | 200–1.000 | 20–60 | 1–2,5 | 20–150 | 8 h: 160–480 vendas e 160–1.200 linhas | SSD de 256 GB; reservar inicialmente 10 GB utilizáveis para DB + backups locais |
| Evento médio | 5–12 | 10–25 | 1.000–5.000 | 100–250 | 1,5–3 | 150–750 | 10 h: 1.000–2.500 vendas e 1.500–7.500 linhas | SSD de 256–512 GB; reservar 20–50 GB utilizáveis |
| Evento grande | 15–40 | 30–80 | 5.000–20.000 | 400–1.200 | 1,5–3 | 600–3.600 | 12 h: 4.800–14.400 vendas e 7.200–43.200 linhas | SSD de 512 GB–1 TB; reservar 100–250 GB utilizáveis |
| Operação permanente (por estabelecimento) | 2–10 | 8–25 | 2.000–20.000 | 30–180 | 1,5–3 | 45–540 | 12 h: 360–2.160 vendas e 540–6.480 linhas/dia | SSD de 512 GB inicial; dimensionar retenção, XML e backup separadamente |

| Cenário | Rede local sugerida para cotação | Capacidade Edge inicial para teste (hipótese) |
|---|---|---|
| Pequeno | Switch gerenciável gigabit; caixas cabeadas quando possível; Wi‑Fi gerenciado com cobertura do local | Sustentar pelo menos 120 vendas/hora, aproximadamente 2x o pico estimado |
| Médio | Backbone gigabit, VLAN/SSID operacional separado e APs dimensionados para 12 caixas e público | Sustentar pelo menos 500 vendas/hora, 2x pico, com Outbox e sync ativos |
| Grande | Backbone de 1–2,5 GbE, switches/APs gerenciados redundantes quando o evento exigir, cobertura testada com todas as caixas | Sustentar pelo menos 2.400 vendas/hora, 2x pico, durante 30 minutos |
| Permanente | LAN cabeada para Edge/caixas fixos, Wi‑Fi gerenciado para dispositivos móveis, monitoramento do uplink local | Sustentar pelo menos 360 vendas/hora por estabelecimento, 2x pico |

Esses targets de taxa derivam do limite alto de cada cenário, não de benchmark. Latência, rádio/concorrência, tamanho de request e comportamento de backup devem ser validados no local. Wi‑Fi público do evento não deve ser dependência do tráfego de caixa.

**Premissas de armazenamento:** para orçamento preliminar, usar 1–4 KiB por linha comercial incluindo índices e envelopes básicos de sync/auditoria futuros, mais catálogo, WAL, logs e overhead. Isso dá ordem de grandeza de 0,2–5 MB/dia no pequeno, 1,5–30 MB/dia no médio, 7–173 MB/dia no grande e 0,5–26 MB/dia por estabelecimento permanente. XML fiscal, anexos, snapshots, retenção de anos e cópias de backup não estão incluídos e podem dominar o volume. Reservar espaço livre mínimo de 30%; medir por benchmark sintético e piloto antes de comprar. Não usar esses números como fatos sobre o banco atual.

**Hardware Edge inicial sugerido (hipótese):**

- Pequeno/médio: CPU x86-64 de 4 cores, 8 GB RAM, SSD/NVMe 256–512 GB, Ethernet gigabit, UPS com autonomia alvo de 15 minutos, gabinete/ambiente ventilado; unidade substituta e cópia protegida.
- Grande/permanente: CPU 8 cores, 16–32 GB RAM, SSD/NVMe 512 GB–1 TB, 1 GbE ou superior e switch dedicado, UPS dimensionada para shutdown/recovery; unidade de reposição.
- Headroom inicial: buscar pelo menos 2x o pico sintético esperado e manter 30% de CPU/memória/disco disponível. Testar latência p95 de gravação e fila com cenário de pico; um SSD não substitui backup independente. HA Edge não está incluída nesse hardware inicial.

Critérios para validar o sizing: taxa máxima sustentada acima de 2x pico por 30 minutos, p95 de comando de venda local abaixo de 500 ms sem fiscal, p99 abaixo de 1,5 s (hipóteses), zero venda duplicada/perdida e fila de sync crescendo/retomando sem bloquear caixas.

## 5. Requisitos offline e continuidade

Metas abaixo são propostas para piloto; aprovação de Produto/TI é pendente.

| Falha/cenário | Requisito proposto e mensurável | Continuidade de operação | Recuperação de dados |
|---|---|---|---|
| Queda da Internet | Edge opera pelo menos 72 h sem WAN; outbox persiste e tenta sync com backoff; UI mostra atraso e quantidade pendente | Venda e estoque local continuam se Edge e LAN estiverem íntegros | Nenhuma venda local confirmada pode depender de ack Cloud; após retorno da WAN sync retoma sem intervenção |
| Indisponibilidade Cloud | Mesma meta de 72 h; Cloud é dispensável para checkout local | POS conversa com Edge e recebe confirmação local | Cloud recebe operações depois; retenção local até ack e backups Edge protegem contra perda do equipamento |
| Queda da LAN/caixa desconectado | Caixa detecta desconexão em até 5 s, reexecuta conexão com backoff e volta a sincronizar em até 30 s depois da rede retornar (alvos) | Comando não aceito pelo Edge permanece “pendente/não confirmado” em IndexedDB; não exibir sucesso nem consumir recibo como confirmada | ID idempotente é preservado; ao reconectar, repetir não cria venda duplicada. Perda do browser antes de chegar ao Edge é limite explícito, salvo política de fila protegida |
| Falha de um caixa | Troca por estação autorizada em até 15 min (alvo); outros caixas seguem | Edge segue como coordenador; estação com falha não deve parar as demais | Comandos já confirmados permanecem no Edge; pendentes apenas no caixa exigem recuperação/local queue |
| Reinício/pane do Edge | Serviço volta em até 5 min após reboot normal (alvo); caixas mostram indisponibilidade e reconectam automaticamente | Não há autoridade alternativa implícita se Edge está indisponível | SQLite abre em estado válido; recuperação de WAL automatizada pelo SQLite; nenhum comando confirmado é descartado |
| Falha física de armazenamento/Edge | Fail closed: não continuar afirmando vendas confirmadas com escrita falhando; ativar equipamento reserva/restauração conforme playbook | Operação pausa até instância autoritativa recuperada, salvo modo de contingência por caixa aprovado | Restore de cópia validada e replay idempotente; alvo RPO Edge ≤5 min se backup/replicação independente com essa frequência for comprovado |
| Reinicialização do equipamento | Serviços iniciam automaticamente, Edge valida DB e fila antes de aceitar vendas; health ready só depois | Caixa pode reconectar após readiness | Outbox/checkpoint retomam do último commit, sem apagar pendências |

**Continuidade não é recuperação:** sobreviver à queda de Internet significa continuar vendendo no Edge. Restaurar depois de perda de storage significa reconstruir dados de backup/Cloud e reconciliar comandos; são objetivos e tempos diferentes.

Quando a LAN está separada do Edge, uma cópia de browser não deve virar autoridade de estoque sem política aprovada. Se for necessário vender com perda total do Edge, definir quotas/reservas por caixa e reconciliação explícita, ou aceitar e reportar risco de oversell. “Last write wins” não é resolução aceitável de estoque.

## 6. Banco Cloud e cenários de infraestrutura/custos

### Comparação qualitativa

| Critério | SQL Server | PostgreSQL |
|---|---|---|
| Licenciamento de engine | Edições e modelos comerciais variam; Standard/Enterprise podem depender de core ou Server/CAL e programa/serviço contratado. Express tem escopo/limites próprios; validar edição/licença de produção e SaaS com fornecedor | PostgreSQL usa PostgreSQL License, licença open source permissiva; não implica hospedagem, suporte, operação ou serviço gerenciado gratuitos |
| Hospedagem | VM autogerida exige patching/licença/HA/backup operados; DB gerenciado simplifica tarefas, mas a cotação depende do SKU e licença incluída | Autogerida tem custo de VM/DBA/backup; serviço gerenciado cobra compute/storage/HA/backups e pode haver support/add-ons |
| Custo mensal | Não estimável sem região, edition, cores, storage, HA, backup, tráfego e contrato | Não estimável sem região, classe, storage/IOPS, HA, backup, tráfego e suporte |
| Backup/HA | Opções maduras; comportamento e preço dependem de SQL Server/Azure SQL/provedor e tier | Ferramentas e serviços maduros; PITR/HA e preço dependem da distribuição/provedor |
| Escalabilidade/monitoramento | Boa concorrência, ferramentas Microsoft integradas; lock-in e licença/skill devem entrar na conta | Boa concorrência e monitoramento com ecossistema amplo; operação pode exigir mais expertise interna se essa expertise faltar |
| EF Core | Provider Microsoft e migrations específicas SQL Server | Provider Npgsql e migrations específicas PostgreSQL; requer testes de compatibilidade |
| Complexidade | Menor se a equipe já administra Microsoft; maior se contrato/HA/CAL for novidade | Menor custo de licença de engine, porém DBA/serviço gerenciado ainda é necessário |

A preferência anterior por SQL Server é requisito de planejamento, não decisão final desta fase. A licença PostgreSQL oficial não cobra uso do engine; serviços de nuvem, suporte e pessoal continuam com custo. SQL Server 2025 possui orientação oficial de licenciamento e modelos que podem exigir CAL ou licença por core conforme oferta; obter análise contratual para o SaaS antes da decisão. [Licença PostgreSQL](https://www.postgresql.org/about/licence/), [orientação oficial de licenciamento SQL Server](https://www.microsoft.com/licensing/guidance/SQL), [recursos/edições SQL Server 2025](https://learn.microsoft.com/en-us/sql/sql-server/editions-and-components-of-sql-server-2025?view=sql-server-ver17).

### Cenários de custo sem preço inventado

Unidades de trabalho abaixo são hipóteses para cotação:

| Cenário | Premissa operacional de cotação | Infra Cloud para cotar | Edge/fiscal/suporte para cotar |
|---|---|---|---|
| Inicial / piloto | 1 região, 1–5 tenants, até 5 Edges, abaixo de 100 mil linhas de venda/mês | Um Cloud API pequeno com redundância decidida, DB gerenciado de entrada, 100–500 GB de storage útil ou volume medido, backups/PITR, logs e tráfego | 1 kit por Edge + UPS/unidade reserva; suporte de implantação; taxa/provider fiscal se contratado |
| Crescimento intermediário | 20–100 tenants, 5–50 Edges, 100 mil–2 milhões de linhas/mês | 2+ réplicas de API, DB com HA de zona conforme RTO, 0,5–5 TB incluindo XML/backups, egress, métricas/logs e suporte | Equipamentos por site, visitas/substituição, armazenamento fiscal/retention e custo de certificado/provider |
| Operação maior | 100+ tenants, 50+ Edges, acima de 2 milhões de linhas/mês, relatórios agregados | Múltiplos nós/regiões conforme SLO, DB escalável/HA, 5+ TB conforme retenção, backup cross-region, observabilidade, rede e suporte ampliado | Frota e spare Edge, gestão remota, inventário de dispositivos, provider fiscal por volume e plantão operacional |

Faixas são hipóteses, não previsão comercial. A conta deve modelar ao menos três cotações para mesma região/retention/SLO e decompor:

Custo mensal total = compute Cloud API + licença/serviço DB + storage/IOPS + backup/PITR + tráfego/egress + logs/métricas + identidade + object storage/XML + suporte/plantão + hardware amortizado/Edge support + provider fiscal + impostos/contingência.

Planilha de inputs para preencher com Financeiro/TI/fornecedor: região e moeda; edition/licença; vCPU/RAM/horas; storage/IOPS/egress; redundância/SLA; retenção de backup/PITR; GB de XML/mês; logs por dia; tenants/Edges; caixas/usuários; impostos/contrato; suporte; custo de migração. **Nenhuma cotação ou preço foi obtido nesta fase.**

## 7. Licenciamento comercial

Planos são moldes; quantidades e preços estão pendentes. Definir como limites são medidos em janela móvel UTC e o que ocorre quando excedidos.

| Plano proposto | Estabelecimentos | Eventos simultâneos | Caixas | Usuários | Vendas/mês | Armazenamento | Fiscal | Relatórios | Estado |
|---|---:|---:|---:|---:|---:|---:|---|---|---|
| Essencial | PENDENTE | PENDENTE | PENDENTE | PENDENTE | PENDENTE | PENDENTE | módulo/UF a definir | Básicos sugeridos | Não aprovado |
| Evento | PENDENTE | PENDENTE | PENDENTE | PENDENTE | PENDENTE | PENDENTE | NFC-e opcional após aprovação | Evento/caixa | Não aprovado |
| Profissional | PENDENTE | PENDENTE | PENDENTE | PENDENTE | PENDENTE | PENDENTE | NF-e/NFC-e conforme habilitação | Multiestabelecimento | Não aprovado |
| Enterprise | Contrato | Contrato | Contrato | Contrato | Quota/contrato | Quota/contrato | Provider/contrato | Consolidados/API | Não aprovado |

Regras propostas, todas pendentes: ativar ao criar tenant e vincular lease assinado a estabelecimento/Edge/device; renovar antes da expiração e salvar a última licença válida local; emitir alerta 30/14/7 dias; indisponibilidade Cloud não interrompe Edge durante lease/grace ainda válidos; não apagar nem rejeitar outbox quando licença vence; definir modo degradado antes de suspender novas operações. Suspensão por inadimplência/risco precisa distinguir leitura, exportação, novas vendas e obrigações fiscais. Troca de equipamento exige autorização auditada, revogação do device antigo quando reconectar e reemissão vinculada ao novo; limite de ativação evita duplicidade. Transferência entre estabelecimentos exige grant do tenant e encerramento/reconciliação de pendências.

Lease offline deve ser assinado assimetricamente pelo Cloud, vinculado a tenant/estabelecimento/device, limitar capabilities e conter validade/grace. Edge guarda chave pública, protege material local, registra relógio regressivo e recebe revogação no próximo sync. Tamanho do lease, grace, comportamento de caixa com evento ativo na expiração, tolerância de relógio e tratamento de device perdido precisam de aprovação.

## 8. Escopo fiscal inicial

Escopo de discovery antes da construção:

| Capacidade | Avaliação inicial | Dependências/pendências |
|---|---|---|
| NFC-e | Prioridade de discovery para venda presencial ao consumidor, sem assumir UF habilitada | UF, credenciamento, regime, CSC/QR, série/numeração, leiaute atual, homologação, contingência permitida |
| NF-e | Avaliar quando aplicável ao perfil de venda/operação; não derivar automaticamente de uma venda POS | CFOP/NCM/tributação, destinatário, certificado, regras por UF/modelo e operação |
| Certificado A1 | Provider seguro com segredo fora de frontend/IndexedDB/log; acesso mínimo e rotação | Custódia, senha, expiração, backup/recuperação, segregação por CNPJ e responsabilidade |
| Integração/provider | Comparar integração direta SEFAZ e provider contratado; adapter desacoplado | SLA, custos, portabilidade, ambiente de homologação/produção, ownership do XML |
| XML/retorno | Guardar XML assinado, protocolo e eventos sob retention aprovada; cifrar e auditar leitura | Requisitos fiscais/contábeis de guarda, região/storage e política de dados |
| Cancelamento/inutilização | Operação fiscal própria e auditada com status e motivo | Regras legais, prazos/limites da UF e papéis autorizados |
| Contingência | Configurar por modelo/UF/provider; venda comercial e estado fiscal separados | Avaliação fiscal atual, permissão da UF, internet, impressão e retransmissão |

Documentos oficiais indicam regras diferentes entre NF-e e NFC-e, e a contingência offline de NFC-e depende da UF. A aprovação precisa de contador/consultoria fiscal e revisão da documentação vigente na implementação; não presumir autorização offline universal ou prazo fixo. Referências: [Portal Nacional NF-e — manuais/histórico](https://www.nfe.fazenda.gov.br/portal/consulta.aspx/listaHistorico.aspx?AspxAutoDetectCookieSupport=1&tipoConteudo=GKxb5ZZeQIM%3D), [Nota Técnica 2026.002 no Portal NF-e](https://www.nfe.fazenda.gov.br/portaL/informe.aspx?AspxAutoDetectCookieSupport=1&Informe=MyOfjogTTIo%3D&ehCTG=false). A versão e aplicabilidade por UF deverão ser confirmadas novamente no início do projeto fiscal.

## 9. Backup, RPO e RTO

Metas sugeridas para discussão, não SLO aprovado. RPO significa perda máxima aceitável de transações; RTO significa tempo para voltar a operar. Para Edge, uma venda só está confirmada depois de commit durável local; backup periódico cobre falha do equipamento/storage, não substitui esse commit.

| Ativo/criticidade | RPO proposto | RTO proposto | Backup/retention propostos | Continuidade |
|---|---|---|---|---|
| Edge em evento | 0 para operação confirmada em storage saudável; até 5 min após perda física se backup independente ≤5 min comprovado | Serviço após reboot ≤5 min; restore em Edge reserva ≤15 min | Backup consistente SQLite API a cada ≤5 min durante evento, cópia local protegida + externa; manter 7 dias de eventos e 30 dias após fechamento, sujeito a Fiscal | WAN não interrompe; falha Edge/storage pode pausar caixas |
| Edge permanente | 0 para commit local; alvo <=5 min para desastre | <=30 min com equipamento reserva/playbook | Cópia em outra falha/domínio, backup frequente e retenção diária/semanal aprovada | Operação local continua enquanto Edge está saudável |
| Cloud transacional | <=5 min com PITR/backup gerenciado e teste de restore | <=60 min para falha regional/local conforme arquitetura cotada | PITR + snapshots diários, 35 dias como hipótese, cópia protegida em região/domínio separado | Edge mantém outbox se Cloud indisponível |
| XML/auditoria fiscal | 0 depois de armazenado local/cloud em mídia saudável; pendências conservadas até ack | <=4 h para acesso/recuperação, hipótese | Retenção definida com Fiscal/Legal; cópia cifrada e acesso auditado | Emissão fiscal segue estado permitido, não conflita com continuidade de venda |

Backup Edge a cada cinco minutos é uma meta agressiva e deve ser submetida a teste de I/O; se o desenho usar réplica/streaming, teste de partição e failover é obrigatório. Retention de XML, auditoria e documentos legais não deve ser escolhida apenas por custo. Cópias externas exigem criptografia, ACL, chave independente, inventário, hash e restauração ensaiada. Após restore, reconciliar OperationId/Inbox/Outbox e checkpoints com Cloud antes de reabrir sync; nunca presumir que o último backup contém todas operações.

## 10. Segurança, governança e LGPD

Requisitos mínimos propostos:

- Identificar controlador/operador por finalidade e contrato com assessoria de privacidade; responsabilidades dependem do serviço e não são atribuídas por este documento.
- Inventariar dados pessoais, finalidade/base aplicável, minimização, retenção e fluxo de direitos; coletar somente dados necessários para venda/fiscal.
- Autenticar usuário e dispositivo; MFA para administração e suporte; RBAC/ABAC por tenant/empresa/estabelecimento/evento; negar cross-tenant por padrão.
- Aprovar, registrar e expirar acesso de suporte; acesso temporário just-in-time, motivo, ticket, auditoria e sem acesso a conteúdo fiscal além da necessidade.
- Audit log para estoque, preço, venda, licença, sync, login, exportação, suporte e fiscal, com actor/device/tenant/UTC/correlation ID; imutabilidade/retention aprovadas.
- Criptografia em trânsito, storage Cloud, backup e dispositivo Edge; segredos em secret manager; A1 e chaves fora do browser e protegidos com acesso mínimo.
- Logs sem passwords, tokens, PFX, XML completo, CPF/endereço ou payloads sensíveis; redaction e retenção.
- Processo de incidente, classificação, contenção, preservação de evidência e canal para titulares/autoridades quando aplicável, com avaliação legal.
- Revisar fornecedor/subprocessadores, região, contrato, segregação, exclusão e resposta a incidente antes de onboarding.
- Testar autorização objeto a objeto e isolamento tenant; não confiar apenas em filtros globais ORM.

A LGPD e as orientações da ANPD exigem que medidas de segurança e governança sejam avaliadas conforme dados, risco e contexto; aplicabilidade e obrigações devem ser aprovadas por assessoria responsável. Referências oficiais: [Resolução CD/ANPD nº 2/2022](https://www.gov.br/anpd/pt-br/acesso-a-informacao/institucional/atos-normativos/regulamentacoes_anpd/resolucao-cd-anpd-no-2-de-27-de-janeiro-de-2022), [Guia de Segurança da ANPD para agentes de pequeno porte](https://www.gov.br/anpd/pt-br/centrais-de-conteudo/materiais-educativos-e-publicacoes/guia-orientativo-sobre-seguranca-da-informacao-para-agentes-de-tratamento-de-pequeno-porte). A classificação legal do porte e papéis do Junina/cliente permanece por validar.

## 11. Matriz de decisões e aceite

Nenhum item abaixo está aprovado. Aceite é evidência futura da implementação/piloto.

| Tema | Requisito | Recomendação | Critério de aceite | Responsável pela aprovação | Status |
|---|---|---|---|---|---|
| Hierarquia | Tenant, Empresa, Estabelecimento, Evento, Edge, Caixa, Usuário | Hierarquia/separação da seção 3 | Modelo e regras de cardinalidade aprovados; casos de filiais/eventos escritos | Produto + Fiscal | PENDENTE |
| Edge ownership | Venda e estoque localmente disponíveis | Um Edge coordenador por estabelecimento/evento | LAN e partição de Edge testadas com política explícita de estoque | Produto + TI | PENDENTE |
| Banco Cloud | Concorrência/HA/relatórios centrais | Comparar SQL Server e PostgreSQL pelo mesmo workload e cotação | TCO documentado, provider aprovado, RPO/RTO demonstrados | Financeiro + TI | PENDENTE |
| Sizing | Pico por cenário e armazenagem | Hipóteses mensuradas em piloto sintético e evento piloto autorizado | p95/p99, CPU/RAM/disk e fila medidos contra metas | TI + Operações | PENDENTE |
| Sem Internet | 72 h sem WAN | Edge + lease local + outbox | 72 h, reboot e sync repetida sem duplicidade/perda | Produto + Operações | PENDENTE |
| Falha LAN | Caixa não alcança Edge | “não confirmado” até Edge ack; fallback só com quota aprovada | desconectar caixa, reconectar, repetir comando sem venda duplicada | Produto + TI | PENDENTE |
| RPO Edge | ≤5 min em perda física | Backup independente consistente ≤5 min, commit local RPO 0 | destruir sandbox/host teste e restore com perda medida ≤5 min | Operações + Produto | PENDENTE |
| RTO Edge | 15/30 min conforme evento/permanente | Unidade reserva e playbook | ensaio cronometrado demonstra limite | Operações | PENDENTE |
| RPO/RTO Cloud | ≤5/≤60 min | Serviço Cloud com PITR/HA cotados | restore drill com métricas e evidência | TI + Financeiro | PENDENTE |
| Multi-tenancy | Isolamento total de dados e operações | Shared DB TenantId inicial com guardrails | suíte cross-tenant negativa, constraints e auditoria aprovadas | Segurança + Produto | PENDENTE |
| Planos | Limites mensuráveis | Tiers de seção 7 sem preço até estudo | números, medida mensal, excedente e billing aprovados | Produto + Financeiro | PENDENTE |
| Licença offline | Operação sem validação online permanente | Lease assinado por device + grace | teste clock rollback/revoke/offline grace e regra comercial aprovada | Produto + Segurança | PENDENTE |
| Fiscal | Venda não equivale a autorização | Módulo fiscal com adapters/estados | matriz por UF/modelo assinada e homologação fiscal aprovada | Fiscal + Produto | PENDENTE |
| A1 | Custódia, acesso e expiração | Cofre/key management, ACL, rotação | threat model, restore e rotação testados | Segurança + Fiscal | PENDENTE |
| LGPD | Dados minimizados e protegidos | Inventário de tratamento, direitos, retenção, incidente | validação jurídica/privacidade e DPIA se aplicável | Privacidade/Jurídico | PENDENTE |
| Suporte | Acesso mínimo e auditável | JIT, motivo/ticket, duração e registro | teste de concessão/expiração e logs revisados | Segurança + Operações | PENDENTE |
| Banco operacional | Não migrar arquivo não identificado | Confirmar owner/path/backup/restore da Fase 1.6 | evidência do ambiente e autorização formal registradas | Operações + responsável do banco | PENDENTE |
| Backup fiscal | Retenção e recuperação de XML | Cópias cifradas independentes e restore testado | restore de XML/hash/metadata dentro de RPO/RTO aprovados | Fiscal + Operações | PENDENTE |

## 12. Roadmap revisado

| Próxima fase | Objetivo e dependências | Entregas | Riscos | Testes e aceite |
|---|---|---|---|---|
| 1.9 Decisões e baseline | Aprovação desta matriz; Fase 1.6 e identificação operacional se houver acesso autorizado | ADRs, requisitos priorizados, workload do piloto, RTO/RPO, fiscal/UF, custos cotados | Decidir sem owner/volume/contrato ou sem evidência DB | Aprovações formais; não tocar DB não autorizado |
| 2.0 Segurança API | API atual sem auth efetiva; consumidores mapeados | identidade, roles, policies, segredo/auditoria, compatibilidade | quebrar frontend/consumidor existente | 401/403, testes de objeto/tenant, regressão e contenção validada |
| 2.1 Domínio/histórico e boundaries | Serviço transacional existente e decisão do modelo | contratos, snapshot venda, movimentos de estoque, audit events; manter compatibilidade | migration de histórico e mudança de semântica | transação de cesta, idempotência, relatórios históricos, Up/Down sintético |
| 2.2 Cloud/tenancy | ADR DB e tenant aprovadas | Cloud modular, Identity, TenantContext e provider central | cross-tenant, custo, restore tenant | testes de isolamento, migrations provider, load/backup drills |
| 2.3 Edge hardening | identificação DB/backup e baseline de storage | caminho explícito, pacote Edge, backup, saúde, restart, update | arquivo errado, armazenamento e WAL | instalação/upgrade/reboot/disk full/restore em isolado |
| 2.4 POS local offline | Edge API e segurança local | Blazor WASM/PWA, IndexedDB, retry, status de ack | dados do browser apagados, LAN down | WAN off, reboot/browser, caixa simultâneo, sem duplicidade |
| 2.5 Sync | contratos versionados e ownership aprovados | Outbox/Inbox, push/pull, checkpoints, dead-letter/replay | duplicidade, gaps, schema version | crash em cada etapa, retries, conflito, replay e backlog |
| 2.6 Licença | Tenant/device identity e política comercial | entitlements, lease, grace, renovação/revogação | clock, token copiado, operação bloqueada | assinatura, rollback, outage, grace, troca de Edge |
| 2.7 Fiscal | validação de regime/UF/provider/certificado | adaptadores, máquina de estados, XML, cancelamento/inutilização | uso indevido de contingência/rejeição | homologação fiscal por UF, timeout, duplicidade e transmissão posterior |
| 2.8 Operação SaaS | Piloto Cloud+Edge e custos medidos | SLO, dashboards, plantão, restore, billing, capacity | custo/support escala, proteção de PII | carga, failover, restore RPO/RTO, incident drill |

Sequência preserva o backend e frontend atuais; começar por security, baseline e contratos. Não antecipar provider fiscal, tenancy real ou migração de banco até respectivas aprovações.

## 13. Pendências para aprovação

1. Validar hierarquia Cliente/Empresa/Estabelecimento/Evento/Edge/Caixa/Usuário e casos de simultaneidade.
2. Aprovar um Edge por estabelecimento/evento e política quando Edge/LAN falhar.
3. Aprovar volume e metas de latência/caixas a partir de piloto.
4. Definir horas máximas sem Internet, lease/grace, RPO/RTO e orçamento de hardware.
5. Aprovar SQL Server ou PostgreSQL após cotação de mesmo workload/HA/backup/licença.
6. Definir plano, limites, excedentes, suspensão, cobrança e preços.
7. Aprovar ownership do estoque, reserva, transferência, devolução e conflito.
8. Informar UFs/regimes/documentos, provedor e responsável fiscal.
9. Definir armazenamento/retention de XML e A1.
10. Aprovar papéis LGPD, retenção, suporte e incidente.
11. Confirmar banco ativo/backup da Fase 1.6 somente com evidência e autorização operacional.
12. Assinar critérios antes do início de cada fase de implementação.

## 14. Revisão e validação

Esta fase é somente documental; não altera código funcional, frontend, API, schema, migration, banco, connection string, Docker, Compose ou CI. Nenhum banco operacional foi acessado, copiado ou modificado. Os cenários e RPO/RTO são propostas; não são garantias nem aprovação de produto. O CI existente deve validar o HEAD final sem aplicar migrations; migration list/script do workflow não executa Up em banco operacional.
