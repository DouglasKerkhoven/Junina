# Fase 1.9 — Decisões arquiteturais e baseline operacional

## Propósito e estado

Esta fase organiza decisões necessárias antes de implementar a evolução SaaS. Ela é documental. Nenhuma decisão abaixo está aprovada pelo responsável do produto, nenhuma funcionalidade foi implementada e nenhum banco operacional foi acessado.

Branch examinada: feature/fase-00-baseline. HEAD de referência confirmado: 847cb52e8043754391bc466fca4ec5b008be94c8.

Convenção de evidência:
- **FATO CONFIRMADO NO CÓDIGO**: observado no source desta branch.
- **FATO CONFIRMADO POR DOCUMENTAÇÃO**: registrado em documento de fase; pode não representar estado atual de ambiente.
- **HIPÓTESE**: cenário usado para comparar opções, não fato.
- **RECOMENDAÇÃO TÉCNICA**: direção proposta, não decisão aprovada.
- **DECISÃO PENDENTE**: requer aprovação humana.
- **DECISÃO APROVADA EXPLICITAMENTE**: exige evidência de aprovação; nenhuma foi encontrada nesta fase.

## 1. Resumo executivo

A recomendação técnica é evoluir em passos para Cloud modular e Edge local, manter uma autoridade de escrita por domínio de estoque durante desconexão e usar entrega de sync pelo menos uma vez, com Inbox/Outbox e deduplicação. O backend atual de vendas é uma base transacional local, não um sistema SaaS autenticado, multi-tenant ou sincronizado.

A arquitetura candidata é:

1. Manter o produto organizado como monólitos modulares, com hosts Cloud e Edge separados quando a implantação exigir.
2. Considerar SQL Server como candidato Cloud por ser requisito anterior; comparar TCO com PostgreSQL através de cotações equivalentes. A escolha final permanece pendente.
3. Avaliar inicialmente banco compartilhado no Cloud com TenantId e guardrails fortes, mas não habilitar tenants sem autenticação, autorização por escopo e testes negativos de isolamento.
4. Avaliar um Edge ativo por estabelecimento/evento, servido aos caixas na LAN. Não permitir dois Edges escreverem o mesmo estoque. Failover exige fencing do Edge anterior e novo epoch/ownership; uma lease Cloud sozinha não impede um Edge isolado de continuar operando.
5. Para PDV sem Internet, comparar PWA/WASM e Interactive Server com prova de conceito de periféricos. O Edge confirma a venda de forma durável; IndexedDB conserva comandos ainda não confirmados, sem ser autoridade do estoque.
6. Sincronizar eventos imutáveis com OperationId, payload hash, Inbox/Outbox, checkpoint transacional, retry, dead-letter e replay auditado. Não reconciliar saldo com last-write-wins.
7. Manter emissão fiscal separada da venda e validar por UF, regime e modelo. Venda gravada não significa NF-e/NFC-e autorizada.

A prioridade imediata é segurança da API e baseline operacional. A Fase 1.6 não confirmou qual SQLite é ativo, nem backup/restore operacional. Isso bloqueia migração de dados reais, não o trabalho documental nem protótipos sintéticos isolados.

## 2. Escopo e fontes examinadas

### Documentação disponível

- Backend: FASE_00_BASELINE.md; FASE_01_1_SERVICO_TRANSACIONAL_VENDAS.md; FASE_01_3_IDEMPOTENCIA_VENDAS.md; FASE_01_5_PREPARACAO_SQLITE.md; FASE_01_6_IDENTIFICACAO_BANCO_ATIVO.md; FASE_01_7_ARQUITETURA_SAAS.md; FASE_01_8_REQUISITOS_OPERACIONAIS.md.
- Frontend separado: FASE_01_2_INTEGRACAO_FRONTEND.md; FASE_01_3_IDEMPOTENCIA_VENDAS.md; FASE_01_4_INTEGRIDADE_HISTORICO_FRONTEND.md.

Não há no backend documentos específicos de Fase 1.2 ou Fase 1.4; as evidências dessas fases vêm dos documentos do repositório Frontend. Não foram encontrados documentos de backend Fase 1.4 na árvore consultada. Nenhum conteúdo ausente foi presumido.

### Código relacionado

- Backend: Program.cs; Controllers/ItemController.cs; Controllers/VendasController.cs; Application/RegistrarVendaService.cs; Application/RegistrarVendaCommandHandler.cs; Application/IdempotencyKeyParser.cs; Domain/Entity/Item.cs; Domain/Entity/Venda.cs; Domain/Entity/IdempotencyRecord.cs; Infra/JuninaDbContext.cs; Infra/Repository; Migrations; Junina.DatabaseTools; Junina.Tests.
- Frontend: Program.cs e serviços de venda/item e armazenamento de tentativa; implementação atual confirmada como Razor Components Interactive Server.

## 3. Baseline atual

### Fatos confirmados no código

- Backend ASP.NET Core .NET 10; EF Core com provider SQLite; Data Source=itens.db é literal em Program.cs e caminho relativo.
- API tem UseAuthorization, mas o startup examinado não registra autenticação efetiva nem controllers usam autorização efetiva. Tratar endpoints como sem proteção de identidade.
- Venda de cesta usa RegistrarVendaService e uma transação; preços são lidos do banco, estoque é reduzido condicionalmente e vendas são persistidas juntas.
- POST /api/vendas recebe UUID Idempotency-Key; IdempotencyRecords persiste hash/request response e tem índice único. Isso protege repetição do endpoint local, mas não implementa protocolo Cloud/Edge ou Tenant scope.
- Serviço valida Ativo; DELETE de item desativa logicamente; FK de venda para item é Restrict. Histórico não deve ser fisicamente removido por desativação.
- Modelo atual não contém TenantId, membership, grant, EventId, EdgeId, DeviceId, movimento de estoque, outbox/inbox, checkpoint, versão de catálogo ou agregado Order com snapshot fiscal completo.
- FormaId está gravado em Venda; o modelo atual não representa pagamentos divididos como coleção independente.
- O endpoint legado PATCH /api/item/baixa continua no código, usa serviço transacional, mas não tem chave idempotente.
- Junina.DatabaseTools executa inspeção/backup/restoration em caminhos explícitos e emite códigos; isso não identifica banco operacional nem comprova backup de produção.
- Frontend atual usa AddInteractiveServerComponents; a venda pendente usa sessionStorage e não é fila offline durável compartilhada entre dispositivos.
- Dockerfile configura /app e Compose contém um bind literal, mas não há evidência de execução operacional.

### Fatos documentados por fases

Fase 1.1 documenta cesta atômica, validação de pagamento/estoque, recusa de item duplicado na lista e endpoint legado mantido por compatibilidade. Fase 1.3 documenta retry idempotente por chave + corpo fixo, migration da tabela de idempotência, limitações do sessionStorage e dependência de procedimento de backup. Fase 1.4 frontend documenta desativação lógica e preservação de histórico. Fases 1.5/1.6 documentam testes sintéticos, ferramenta SQLite e a ausência de identificação/validação operacional do banco.

### Decisões aprovadas

Nenhuma aprovação arquitetural/produto foi fornecida ou encontrada. O requisito prévio de SQL Server é uma preferência/requisito de referência que deve ser avaliado; não é tratado como aprovação final da plataforma Cloud.

## 4. Banco de dados Cloud — comparação e recomendação

| Critério | SQL Server | PostgreSQL |
|---|---|---|
| TCO/licenciamento | Edições e contrato alteram custo. Pode haver modelo por core ou Server/CAL conforme edição/contrato; serviço gerenciado pode incluir licenciamento na tarifa. Exige análise de licenciamento e cotação do provedor. | Licença do engine PostgreSQL é permissiva e sem taxa de uso, mas serviço gerenciado, compute, storage, suporte e operação têm custo. |
| Hospedagem/HA | VM autogerida exige patch, backup, HA e licença/DBA. Managed SQL simplifica operação com preço por SKU e recursos. | VM autogerida exige operação e HA. Serviços gerenciados oferecem backup/HA por ofertas e níveis próprios. |
| Backup/restore | Recursos maduros; PITR, retention, restore por tenant e custo variam pela oferta. | Ecossistema maduro; PITR, retention e restore individual dependem do provedor e da arquitetura. |
| Escala/concorrência | Engine de servidor adequado a concorrência e workloads relacionais. | Engine de servidor adequado a concorrência e workloads relacionais. |
| EF Core | Provider Microsoft e migrations específicas SQL Server. Diferenças de tipo/SQL com SQLite precisam testes. | Provider Npgsql e migrations específicas PostgreSQL; requer testes do provider e SQL traduzido. |
| Monitoramento/suporte | Pode reduzir curva se operação já domina Microsoft; custo de licença e dependência precisam avaliação. | Pode ter custo de licença de engine menor; exige competência de Postgres ou suporte gerenciado. |
| Manutenção | Migrations e restore são provider-specific. Não compartilhar migration SQL como se fosse engine-neutral. | Migrations e restore são provider-specific; dependências/extensions devem ser inventariadas. |
| Facilidade de suporte | Depende de stack/contratos da equipe; pode aproveitar conhecimentos Microsoft. | Depende de expertise interna, comunidade ou contrato de fornecedor. |

**Recomendação técnica:** levar SQL Server e PostgreSQL a uma cotação comparável e benchmark sintético com o mesmo workload, HA, retenção, região e RPO/RTO. SQL Server permanece candidato preferencial por requisito anterior; PostgreSQL pode vencer no TCO/operabilidade. Nenhum preço é afirmado. Decisão final: **PENDENTE**.

**Informações para TCO:** provedores/região, edição e licença, vCPU/RAM, horas, storage/IOPS, HA/zones, PITR/retention, egress, observability, suporte, volume de tenants/linhas/XML, crescimento, ambientes de homologação e suporte a restore por tenant. Exigir cotações escritas com impostos e termos de licenciamento.

Referências oficiais para orçamento: [licenciamento SQL Server](https://www.microsoft.com/licensing/guidance/SQL), [edições e recursos SQL Server 2025](https://learn.microsoft.com/en-us/sql/sql-server/editions-and-components-of-sql-server-2025?view=sql-server-ver17), [licença PostgreSQL](https://www.postgresql.org/about/licence/).

## 5. Multi-tenancy

### Hierarquia e autorização

Cliente/Tenant é a fronteira de cobrança e isolamento. Empresa, estabelecimento, evento, Edge e caixa são subordinados no escopo autorizado. Usuário pode ter memberships em vários clientes/empresas/estabelecimentos por grants explícitos. A hierarquia não autoriza automaticamente acesso a todos os descendentes.

Modelo conceitual proposto:

~~~mermaid
flowchart TD
  T["Tenant / Cliente"] --> C["Empresa"]
  C --> S["Estabelecimento"]
  S --> E["Evento"]
  E --> X["Edge ativo"]
  X --> POS["Caixas"]
  T --> U["Usuário"]
  U --> M["Membership + grants por escopo"]
  M --> C
  M --> S
  M --> E
~~~

Autorização deve validar TenantId obtido do principal autenticado, membership ativa e scope do recurso em cada comando/consulta/job. Não confiar em TenantId do body/query. Compor FKs/unique keys com TenantId quando necessário para impedir referência cruzada. Filtro global EF é defesa adicional, nunca única defesa.

### Alternativas

| Modelo | Isolamento | Custo/TCO | Complexidade e migrations | Backup/restore | Relatórios | Escala |
|---|---|---|---|---|---|---|
| DB compartilhado + TenantId | Lógico; falha de filtro pode vazar dados; requires secure defaults, RLS se provider suportar, context + constraints | Geralmente menor início; compartilha compute | Uma frota de schema, mas cada query/job deve ser tenant-aware; migrations centralizadas | Restore global simples; restore de um tenant difícil e requer export/replay/clone | Consolidação mais simples | Bom para muitos tenants pequenos até perfil mudar |
| Schema por tenant | Separa namespace, não elimina credencial compartilhada; query errada e admin podem cruzar | Médio, depende do engine/serviço | Migration repetida por schema e gestão de conexão mais complexa | Restore por schema possível, mas operacionalmente exige tooling | Join entre schemas/tenant mais complicado | Adequado só se houver motivo específico e provider suportar bem |
| DB independente por tenant | Isolamento físico/credenciais e restore individual mais fortes | Maior custo de recursos, backup, monitoramento e provisão | Muitas bases/migrations, upgrades e credenciais | Restore individual mais direto; operação em frota exigente | Consolidação/fan-out/warehouse mais complexos | Bom para clientes grandes/regulados/restore/residência próprias |

**Recomendação:** começar em Cloud com banco compartilhado e TenantId somente após identity, authorization, relational constraints e testes de isolamento. Evoluir por tenant para DB separado para requisito contratual/regulatório, restore independente, região/chave própria, carga discrepante ou cliente Enterprise. Schema-per-tenant não é primeira opção por complexidade adicional com pouco ganho definido.

**Testes obrigatórios antes de habilitar tenants:** acesso cruzado negado em cada rota, id collision em tenant diferente, consultas/reporting paginados, bulk jobs e background workers, caches, logs, export, downloads, sync inbox/outbox, admin/support impersonation com grants temporários. Testar relações entre itens, vendas, formas, eventos, usuários, caixas e estoque. Em tenant A, nenhum acesso deve enumerar, alterar ou inferir recurso de tenant B.

## 6. Edge — autoridade, topologia e falha

| Topologia | Vantagens | Riscos/limites | Recomendação |
|---|---|---|---|
| Edge por estabelecimento | Um nó controla eventos/caixas de uma unidade; reutiliza hardware fora dos eventos | Eventos simultâneos exigem isolamento de estoque/contabilidade; falha afeta unidade toda | Opção inicial se houver um evento ativo ou partição de estoque por evento |
| Edge por evento | Separação clara de catálogo, estoque e ciclo; fácil fechar/reconciliar evento | Mais hardware/updates/backup e configuração por evento | Candidata para eventos simultâneos com estoques independentes |
| Edge compartilhado entre vários estabelecimentos | Menos hosts e centralização local | Mais blast radius, rede, tenancy e estoque cruzado; armazenamento/isolamento complexos | Não recomendado inicialmente |
| Múltiplos Edges ativos com estoque compartilhado | Pode distribuir carga | Split-brain; SQLite local não é estado global e last-write-wins perde movimentos | Não permitir sem partição/reserva explícita do estoque e protocolo aprovado |
| Standby/failover | Recupera após falha física | SQLite não fornece cluster multiwriter; standby pode ficar desatualizado; cópia ativa simultânea cria split-brain | Cold standby/restauração inicialmente; active/passive só após fencing replicado testado |

**Recomendação não aprovada:** um Edge ativo por estabelecimento/evento, com SQLite em storage local confiável, backup próprio e caixas na LAN. Um Edge pode ser usado por eventos em sequência; simultaneidade exige estoque/ownership isolado.

**Fencing para impedir duas autoridades:** Cloud mantém OwnerEpoch crescente e registra Edge ativo/lease do evento. Edge aceita escritas somente com epoch local atual e lease válida, persistindo movimentos com EventId/EdgeId/epoch. Failover não se baseia apenas no timeout da Cloud: antes de ativar Edge novo, operador ou coordenador local deve provar que o antigo foi parado, isolado da LAN e não escreve no mesmo estoque; só então emitir novo epoch e reconciliar backup/outbox. Sem quorum/fencing acessível, o Edge antigo pode não receber revogação e continuar vendendo offline. Logo, não permitir failover automático para segundo Edge em partição; parar novos comandos ou criar estoque/quota isolada e marcar vendas como provisórias, conforme regra aprovada.

Falha física: startup health verifica volume/DB e não aceita writes antes de validar. UPS reduz queda abrupta, mas não é backup. Backups consistentes (API SQLite/WAL), cifrados, externos ao mesmo equipamento e restore drills. Update Edge via pacote assinado, rollout piloto, compatibilidade de schema N/N-1, rollback binário e migration manual com backup aprovado. Monitoring local e remota store-and-forward não pode bloquear vendas. Sem monitoramento/restore e operador responsável, evento não deve depender de Edge único sem política de recuperação.

## 7. PDV offline

| Alternativa | Internet indisponível | Periféricos | Armazenamento/retry | Falhas e limitações |
|---|---|---|---|---|
| Blazor Interactive Server | UI requer circuito/servidor; pode operar localmente se a aplicação/Edge Server estiver no mesmo ambiente e LAN disponível, mas a configuração atual não é PWA offline | Impressão via servidor/browser; integração direta a USB/serial tende a exigir agente/local service | Session storage atual mantém tentativa limitada; servidor Edge pode persistir transação | Internet ao servidor Cloud derruba circuito; a UI não funciona sem servidor; sessionStorage não é ledger durável |
| Blazor WebAssembly/PWA | Assets cacheados permitem abrir UI sem WAN; dados/API requerem Edge local alcançável | Browser print e dispositivos do browser variam; WebUSB/WebSerial não têm suporte universal, exigem contexto seguro/permissões; keyboard-wedge de leitor pode funcionar como teclado | IndexedDB para catálogo e comando Pending/Retry; SQLite no Edge como confirmação durável | Storage pode ser limpo/evictado, quotas/perfis diferem, clear browser perde fila local não confirmada |
| Aplicação nativa/Desktop | Pode acessar USB/serial/impressora com APIs locais e controlar instalação | Melhor controle de periférico se driver/SDK disponível | DB/file local possível, mas soma outro store e protocolo de sync | Distribuição/atualização por OS, custo de suporte e identidade de dispositivo |
| PWA + serviço local de periféricos/Edge | UI cacheada e Edge alcançável na LAN; Edge media drivers | Agente Edge pode encapsular ESC/POS/serial | POS enfileira no IndexedDB até Edge confirmar; Edge grava SQLite | Requer instalação e gestão do Edge; protocolos e segurança local precisam PoC |

**Recomendação:** fazer PoC de Blazor WASM/PWA + REST Edge local com Chromium/Edge atuais aprovados pela operação, cobrindo impressora real, scanner, device offline, storage/browser restart e update de assets. Não escolher antes da prova dos periféricos. Considerar desktop se hardware fiscal/impressora exigir driver não disponível no navegador.

Fluxo durável proposto: caixa gera OperationId UUID; grava comando e corpo imutáveis em IndexedDB como Pending; envia ao Edge com mesma chave/corpo; Edge valida, numa transação SQLite grava venda, baixa/movimento e Outbox; Edge retorna ack só após commit; POS marca local como Confirmed. Timeout não significa falha nem sucesso; manter estado Uncertain e repetir idêntico. Se IndexedDB/browser for limpo antes de ack, a venda não deve ser apresentada como confirmada. Se Edge confirmou, recuperar pelo ID/venda do Edge. Exigir login offline com grant local assinado e device autorizado, não token do tenant embutido no JavaScript.

Prova de conceito deve medir funcionamento sem WAN, reconexão, perda da LAN, browser fechado/limpo, atualização PWA, múltiplas abas, concorrência, teclado wedge, impressão fiscal/térmica, leitores, fallback sem driver e autenticação local. Testar IndexedDB quota/eviction, private browsing e armazenamento cifrado/isolamento de perfil. Browser support matrix e impressora/provider seguem pendentes.

## 8. Segurança e confiança

**Risco prioritário confirmado:** API atual não registra autenticação efetiva e não tem autorização por tenant/estabelecimento. UseAuthorization no pipeline não autentica usuários por si só. A API não deve ser considerada protegida nem exposta publicamente até contenção de rede e auth aprovadas.

Requisitos propostos:

- Cloud identity via OIDC/OAuth2 com MFA administrativo; tokens curtos e audience/scope explícitos.
- Autorização server-side por Tenant → Empresa → Estabelecimento → Evento → ação; aplicar a endpoints, jobs, relatórios, exports e hubs.
- Edge ganha identidade individual por dispositivo/estabelecimento, credencial mTLS ou mecanismo equivalente rotacionável e revogável; sem client secret comum em todos Edges.
- Offline, Edge valida lease local assinada e grants de usuário com validade/privilégios mínimos. Acesso offline e recuperação não podem permitir que operador reset sem trilha conceda admin.
- Gestão de segredo Cloud em secret manager/KMS; A1 no cofre/OS protegido ou solução fiscal aprovada, fora de browser/source/log. Rotação, expiry alerts e access audit.
- Access support temporário, com ticket, escopo tenant, aprovação, expiração e log de ações; nunca suporte global silencioso.
- Logs com actor, tenant, estabelecimento, event, device, UTC e correlation ID; redigir tokens, PII, XML integral e senha.
- Auditoria append-only para preço, saldo/movimento, venda, transferência, licença, sync replay e fiscal. Segregação de função para estornar/cancelar.
- TLS externo e política LAN, rate limiting, input validation, CORS de origem exata, CSRF conforme frontend, secure headers, supply-chain, backups cifrados e plano de incidente.

**Prioridade de implementação:** conter conectividade e inventariar clientes antes de abrir escrita; desenhar auth/authz e testes de autorização antes de multi-tenancy ou sync pública. Configuração ou documentação não serve como evidência de proteção em execução.

## 9. Sincronização Cloud/Edge

Entrega de rede é at-least-once. “Efeito único” decorre de identidade de operação, transação e dedup durável, não de garantir que a rede entrega só uma vez.

~~~mermaid
sequenceDiagram
  participant POS as POS
  participant Edge as Edge SQLite
  participant Cloud as Cloud DB
  POS->>Edge: Operação + OperationId + payload hash
  Edge->>Edge: Transação: venda, movimento, Outbox
  Edge-->>POS: Ack local durável
  Edge->>Cloud: Push Outbox (repetível)
  Cloud->>Cloud: Inbox unique + aplicação + ack
  Cloud-->>Edge: Resultado persistido
  Edge->>Edge: Marca ack/checkpoint
  Cloud-->>Edge: Pull lote versionado
  Edge->>Edge: Aplica lote + cursor na mesma transação
~~~

- **Identidade:** TenantId, EstablishmentId/EventId, EdgeId, DeviceId, OperationId UUID, schema/version, causal/aggregate version e UTC; payload canonical/hash. Hash divergente para mesma chave é conflito e segurança event.
- **Edge Outbox:** insere na mesma transação comercial que venda e movimento; nunca marcar como entregue antes do ack Cloud. Outbox imutável contém referência e versão; retém payload conforme políticas até confirmação e período de reconciliação.
- **Cloud Inbox:** unicidade (TenantId, EdgeId, OperationId); salva hash e resultado numa transação com efeitos Cloud. Repetição idêntica retorna ack anterior. Reuso com payload divergente gera conflito audível e não altera efeito.
- **Pull/checkpoint:** Cloud publica lote com sequence/cursor monotônico; Edge aplica alterações e grava checkpoint na mesma transação local. Para paginar, cursor só avança ao commit. Retomar após crash repete lote idempotentemente.
- **Retry:** backoff exponencial com jitter, limites por erro, circuit breaker e limites de batch; 4xx semântico pode ir a dead-letter, 429/5xx/timeout retry. Não descartar pedido.
- **Dead-letter/replay:** guardar motivo, versão, hash, source IDs e tentativas sem PII excessiva. Replay precisa operador autorizado, audit ID, motivo e comportamento idempotente; se payload inválido, corrigir nova operação compensatória, não editar história silenciosamente.
- **Versionamento:** contratos/eventos versionados, compatibilidade de pelo menos release atual e anterior durante atualização Edge escalonada. Schema migrado por fase e carga de catálogo snapshots versionados.
- **Transfers:** StockTransferId e linhas, origem cria movimento de saída/commit, destino registra recebimento/entrada; states Initiated → Dispatched → Received/Reconciled. Dois lados idempotentes, acknowledgement e operador. Se ambos offline, reserva/quantidade comprometida explícita, não criar saldo via last-write-wins.
- **Estoque:** Edge é writer para seu estoque/localização; Cloud consolida movimentações e mostra diferenças. Saldo calculado a partir de movimentos/reservas ou comandos serializados; conflito fica pendente/compensado com autorização. Atualizar saldo absoluto por relógio mais recente é proibido.
- **Rastreio:** correlation ID e operation ID propagados do POS ao Edge/Cloud; eventos auditáveis com operador/device, sequência, timestamp UTC, hash, idempotency result e causal version; replay reversível/inspecionável.

## 10. Fiscal

Arquitetura proposta separa venda comercial de DocumentoFiscal e seu provider. Venda confirmada pode existir com fiscal pendente/rejeitado; a UI e relatório devem mostrar estados diferentes. NFC-e e NF-e têm modelos, credenciamento, leiaute, operações, contingência e UF específicos. Certificado A1 e XML exigem segredo/retention próprios, não payload genérico de venda.

Discovery e aprovação devem obter: UFs iniciais; CNPJ/estabelecimentos e regime tributário; operações e CFOP/NCM aplicáveis; modelos (55/65) e volume; provider fiscal ou integração direta; CNPJ/propriedade/validade do A1; CSC/QR/regras estaduais; série/numeração por estabelecimento; leiautes e ambiente de homologação; cancelamento/inutilização; retentions e responsabilidades fiscais.

Contingência offline não é irrestrita nem automaticamente permitida a todos os emitentes. Confirmar com contador/consultoria fiscal e documentação oficial vigente da UF/modelo antes de especificar regra. Referências consultadas para orientar discovery: [Portal Nacional NF-e, documentação e manuais](https://www.nfe.fazenda.gov.br/portal/listaConteudo.aspx?AspxAutoDetectCookieSupport=1&tipoConteudo=ndIjl%2BiEFdE%3D), [Manual de contingência offline NFC-e](https://www.nfe.fazenda.gov.br/portal/consulta.aspx/listaHistorico.aspx?AspxAutoDetectCookieSupport=1&tipoConteudo=GKxb5ZZeQIM%3D), [Nota Técnica 2026.002](https://www.nfe.fazenda.gov.br/portaL/informe.aspx?AspxAutoDetectCookieSupport=1&Informe=MyOfjogTTIo%3D&ehCTG=false). Reconfirmar versão/aplicabilidade na fase fiscal; nenhuma conclusão legal foi emitida aqui.

## 11. ADRs propostos

Todos os status abaixo são **PROPOSTA — PENDENTE DE APROVAÇÃO**. Responsible indica papel que deve decidir; nomes não foram fornecidos.

### ADR-001 — Banco Cloud
- **Contexto:** SQLite atual é local; produto SaaS pede concorrência, backup e relatórios centrais; requisito anterior menciona SQL Server.
- **Problema:** provider, TCO, HA e restore Cloud não foram escolhidos.
- **Alternativas:** SQL Server gerenciado/autogerido; PostgreSQL gerenciado/autogerido; manter SQLite no Cloud.
- **Critérios:** cotação comparável, licenças, TCO, RPO/RTO, monitoramento, EF Core, skills, isolamento/restore.
- **Consequências:** provider implica migrations específicas e testes; suportar dois providers dobra matriz e suporte.
- **Recomendação:** cotar SQL Server e PostgreSQL no workload idêntico; manter SQL Server candidato de referência, escolher um engine para produção Cloud.
- **Responsável:** Produto + Financeiro + TI.
- **Status:** PROPOSTA — PENDENTE DE APROVAÇÃO.

### ADR-002 — Tenancy Cloud
- **Contexto:** entidades atuais não têm TenantId/membership.
- **Problema:** forma de isolamento afeta schema, backup, autorização, reporting e custo.
- **Alternativas:** banco compartilhado + TenantId; schema por tenant; DB por tenant.
- **Critérios:** cross-tenant safety, custo, migration, restore individual, reporting, escala, direito/contrato de cliente.
- **Consequências:** compartilhado reduz custo inicial mas exige que query/job não esqueça escopo; DB individual melhora boundary e restore mas amplia frota; schema tem custo de migration sem isolamento do processo.
- **Recomendação:** shared DB + TenantId com constraints e testes negativos, mantendo caminho para DB dedicado por requisito.
- **Responsável:** Produto + Segurança + TI.
- **Status:** PROPOSTA — PENDENTE DE APROVAÇÃO.

### ADR-003 — Autoridade Edge e failover
- **Contexto:** venda transacional local existe, mas não há Edge ownership nem sync.
- **Problema:** dois Edges offline para o mesmo estoque podem gerar split-brain.
- **Alternativas:** Edge por estabelecimento; por evento; Edge compartilhado; active-active; active-passive.
- **Critérios:** caixas simultâneos, isolamento estoque, disponibilidade, falha de hardware, suporte e capacidade de fencing.
- **Consequências:** um writer simplifica saldo; failover precisa fencing/restore; compartilhado amplia blast radius.
- **Recomendação:** um Edge ativo por unidade de estoque/estabelecimento-evento; sem active-active. Failover só após confirmar fencing do antigo e novo epoch, ou operar com partição/quota explícita.
- **Responsável:** Operações + Produto + TI.
- **Status:** PROPOSTA — PENDENTE DE APROVAÇÃO.

### ADR-004 — PDV offline
- **Contexto:** cliente atual é Interactive Server e sessionStorage; Edge/API não existe.
- **Problema:** escolher UX/browser/periféricos sem prova pode comprometer evento offline.
- **Alternativas:** Blazor WASM/PWA + Edge local; Interactive Server local; aplicação nativa/Desktop; PWA + serviço local de periféricos.
- **Critérios:** WAN/LAN failure, printer/scanner, browser/device matrix, armazenamento, update e suporte.
- **Consequências:** PWA melhora disponibilidade de UI sem WAN mas browser storage pode ser eliminado; desktop melhora periférico e aumenta distribuição; Interactive Server requer servidor alcançável.
- **Recomendação:** PoC PWA + REST Edge e periféricos antes de escolha definitiva; Edge é confirmação durável.
- **Responsável:** Produto + Operações + TI.
- **Status:** PROPOSTA — PENDENTE DE APROVAÇÃO.

### ADR-005 — Consistência e sincronização
- **Contexto:** idempotência protege POST local; não há Inbox/Outbox.
- **Problema:** retries, crashes e replay podem duplicar venda ou perder checkpoint.
- **Alternativas:** sync snapshot tabela; fila event/command; sincronização síncrona; Outbox/Inbox at-least-once.
- **Critérios:** retry/restart, data lineage, multi-device, schema evolution, dedup e stock ownership.
- **Consequências:** event/command design requer retention, status, DLQ e tooling; efeito idempotente exige transações locais e Cloud.
- **Recomendação:** Outbox/Inbox, OperationId + hash + unique key, at-least-once, checkpoints transacionais, replay auditado; não last-write-wins para estoque.
- **Responsável:** Arquitetura + Produto + TI.
- **Status:** PROPOSTA — PENDENTE DE APROVAÇÃO.

### ADR-006 — Segurança e identidade
- **Contexto:** API sem autenticação efetiva e sem tenant scoping.
- **Problema:** exposição pública e isolamento de SaaS não podem ser assegurados.
- **Alternativas:** manter API aberta; firewall apenas; auth Cloud + device identity Edge; auth local com grants offline.
- **Critérios:** fail-closed, offline support, revocation, least privilege, access audit, recovery e suporte.
- **Consequências:** auth muda contratos e precisa mapear consumidores; dispositivo sem rede não pode consultar Cloud a cada venda; grants/lease têm expiração e risco de relógio.
- **Recomendação:** conter rede imediatamente por infraestrutura e exigir auth de usuário/dispositivo + grants por tenant/site antes de exposição; planejar auth local offline.
- **Responsável:** Segurança + TI + Produto.
- **Status:** PROPOSTA — PENDENTE DE APROVAÇÃO.

### ADR-007 — Fiscal
- **Contexto:** não há módulo fiscal atual.
- **Problema:** modelo/UF/provider/certificado e contingência determinam fluxo legal, storage e preço.
- **Alternativas:** integração direta SEFAZ; provider; adapter selecionável; fiscal apenas online; modo de contingência permitido por UF/modelo.
- **Critérios:** cobertura UF, SLA, custo, homologação, portabilidade, segurança A1, XML retention e suporte.
- **Consequências:** venda/fiscal têm estados separados; contingência implica fila de autorização/rejeição; certificado exige cofre e auditar uso.
- **Recomendação:** adapter/state machine separados e iniciar apenas após matriz fiscal assinada por contador/consultoria e Product.
- **Responsável:** Fiscal + Produto + Segurança.
- **Status:** PROPOSTA — PENDENTE DE APROVAÇÃO.

## 12. Matriz consolidada de decisões

| ID | Tema | Decisão necessária | Alternativas | Recomendação | Impacto de não decidir | Responsável | Dependências | Bloqueio | Status |
|---|---|---|---|---|---|---|---|---|---|
| ADR-001 | DB Cloud | Provider e modelo gerenciado | SQL Server/PostgreSQL, managed/self-managed | quote igual e escolher um | cloud schema/migrations/TCO indefinidos | Financeiro + TI + Produto | workload, região, SLO | Cloud | PENDENTE |
| ADR-002 | Tenant model | shared/schema/DB por tenant | três estratégias da seção 5 | shared com TenantId e caminho DB dedicado | risco de isolamento/backup sem contrato | Produto + Segurança + TI | identity e data model | qualquer uso multi-tenant | PENDENTE |
| ADR-003 | Edge | escopo e failover | estabelecimento/evento/shared/multiple | um ativo por estoque/evento, fencing | split-brain ou parada imprevisível | Operações + Produto + TI | stock ownership, hardware | Edge | PENDENTE |
| ADR-004 | PDV | UX e periféricos | PWA, Server local, Desktop | PoC WASM/PWA + Edge | não prova offline/periférico | Produto + Operações + TI | device/printer list, auth | PDV offline | PENDENTE |
| ADR-005 | Sync | contract/consistency | Outbox/Inbox, snapshot, sync direct | at-least-once idempotente | perdas/duplicidades e sem rastreio | Arquitetura + Produto + TI | tenant IDs, event/stock model | Cloud-Edge | PENDENTE |
| ADR-006 | Identity/security | usuários/edge/support | OIDC + device identity + local grants | authz multi-scope + auth offline | API aberta e possível cross-tenant | Segurança + TI + Produto | consumer inventory | qualquer SaaS público | PENDENTE |
| ADR-007 | Fiscal | docs/UF/provider/A1/contingency | integration direct/provider/phase | adapter e state machine após signoff | escopo ilegal/incompleto e custo indeterminado | Fiscal + Produto + Segurança | CNPJ, UF, regime | fiscal | PENDENTE |
| OPS-01 | DB existente | ativo, owner e restore | não assumir tracked file | evidência checklist F1.6 | migration/backup alvo errado | Operações + owner DB | acesso autorizado e janela | qualquer migration real | PENDENTE |
| OPS-02 | Continuity | RPO/RTO/grace/hardware | valores conforme orçamento/risco | medir em piloto e cotar | SLA/custo não estimável | Produto + TI + Financeiro | cenários F1.8 | implantação comercial | PENDENTE |
| COM-01 | planos | limits/overage/prices | tiers/contract | métrica explícita sem preço inventado | billing/licensing indefinidos | Produto + Financeiro | workload e custo Cloud | comercialização | PENDENTE |
| OPS-03 | backups | frequency/retention/restore | local + independent copy | SQLite backup API e tested restore | falha Edge pode perder venda/arquivo | Operações + Segurança | baseline e RPO | produção/evento | PENDENTE |
| P2-01 | Scale/observability | regions, dashboards, reports | defer/scale-out | defer until measured | custo/desempenho futuro sem baseline | TI + Produto | pilot telemetry | pode postergar | PENDENTE |

**Decisão aprovada explicitamente nesta matriz: nenhuma.** Aprovação exige comentário/ata/ticket do responsável e escopo do que aprovou.

## 13. Priorização

### P0 — bloqueia início seguro de implementação SaaS

1. **API containment/security path (ADR-006):** API não possui auth efetiva; antes de adicionar novas rotas, restringir rede e aprovar identidade/policy/consumer compatibility.
2. **Tenant boundary e papéis (ADR-002/006):** definir tenant/user/establishment scope antes de introduzir dados compartilhados. Não criar TenantId isolado sem enforcement e migration plan.
3. **Operação/banco existente (OPS-01):** confirmar dono e arquivo real, backup/restore e janela antes de migration/import de dados reais. Não impede protótipos sintéticos.
4. **Edge authority/failure policy (ADR-003):** define quem pode vender e escrever estoque offline; não pode iniciar multi-Edge/stock sync sem single-writer/fencing.
5. **Contratos transacionais/histórico (ADR-005):** identificar OperationId, origem e registros antes de sync; preserva idempotência atual e história.

### P1 — bloqueia o módulo correspondente

- **Cloud DB (ADR-001):** decisão e cotações antes de Cloud schema, migrations ou ambiente de produção.
- **PDV offline (ADR-004):** PoC de browser/periféricos/rede/IndexedDB antes de implementar novo POS offline.
- **Sync (ADR-005):** versioned contracts, payload, ownership, retries, dedup e DLQ antes de worker.
- **Fiscal (ADR-007):** UF/regime/doc/provider/cert/retention/contingência antes de integração fiscal.
- **Licenciamento (COM-01/OPS-02):** planos/limites/lease/grace e identidade device antes de enforcement.
- **Backup/restore (OPS-03):** ferramenta e procedimento comprovados antes de qualquer rollout Edge/dado real.

### P2 — pode ser postergado

- DB por tenant para Enterprise, cross-region active-active, reports avançados, analytics/warehouse, microservices, automação full do failover Edge, sync de mídia pesada. Postergar até requisitos/telemetria/contrato exigirem; não postergar controles de segurança, consistência, restore ou auditoria necessários ao primeiro cliente.

## 14. Roadmap para preparar a próxima implementação

| Ordem | Fase/objetivo | Dependências | Entregas/risco | Testes e critérios de aceite |
|---|---|---|---|---|
| 1 | Baseline e approvals (ainda 1.9) | responsáveis Produto/TI/Operações/Fiscal | registrar aprovação ou pendência; confirmar owner, consumers e threat model | matriz assinada; checklist do ambiente preenchido só com evidência autorizada |
| 2 | Segurança API | consumidores e contenção | identity, authorization, grants, device trust, audit; risco de breaking client | 401/403, object/tenant tests, no regression, network validation |
| 3 | Modelo domain/transaction | transaction service / history | operação IDs, stock movements, sale snapshot, transfer and audit semantics | basket atomicity, concurrency, idempotency, history, migration synthetic |
| 4 | Cloud provider + tenant | ADR 001/002 approved | Cloud modules, tenant context, database and migrations provider-specific | cross-tenant negative tests, restore, load, backup |
| 5 | Edge baseline/hardening | Fase1.6 evidence, storage owner, RPO/RTO | path, package, backup, health, restore/update | reboot, disk-full, WAL, restore and version N/N-1 |
| 6 | Offline POS proof | ADR-004, hardware list | browser/device/printer/protocol decision | no WAN, browser restart/clear, LAN loss, durable ack |
| 7 | Sync | contracts/ownership/tenant | Inbox/Outbox, checkpoint, retry, DLQ, replay | duplicate/timeouts/crash/ordering/conflict, no lost movement |
| 8 | Licensing | identity/device & product plans | signed lease and offline policy | expiry, clock rollback, revocation, device swap, offline grace |
| 9 | Fiscal | fiscal signoff | adapters/state, cert/XML, UF policy | homologation, timeout/duplicate/reject/contingency per jurisdiction |
| 10 | Production readiness | pilot, SLO/cost | support, alerts, DR/restore, cost and legal checklist | restore drill, load, isolation, incident runbook signed |

Fase 2.0 não é iniciada por este documento. Cada fase requer escopo e aceite próprios.

## 15. Pendências para aprovação

- Cloud DB: SQL Server ou PostgreSQL após mesmas cotações; região/provedor/edition/HA/licensing.
- Tenancy: modelo inicial, escopo de usuário e regra DB dedicado.
- Modelo de estoque e Edge: unidade de ownership, evento simultâneo, caixas, transferências, failover/fencing e comportamento da partição LAN.
- PDV: browser/OS/printer/scanner compatibility, UX, IndexedDB eviction e política de venda não confirmada.
- Sync: command/event granularity, schema version support, IDs, conflict resolution e retention.
- Security: OIDC/device identity, MFA, offline grants, recover/lockout, support access, secret/A1 custody.
- Comercial: tiers, números de limites, preços, overage, suspensão e transferência de licença.
- Operação: horas sem Internet, RPO/RTO, backup interval/retention, hardware/UPS, SLA de suporte.
- Fiscal: CNPJ, UFs, regimes, modelos, provider, A1, XML, cancelamento/inutilização e contingency rules.
- Banco atual: processo, path, volume, WAL/SHM, owner, backups e restore; checklist separado, sem consulta de produção por esta fase.

## 16. Limitações e referências

Não há telemetria de carga real, cotações, política de suporte, contratos fiscais, análise de hardware real ou evidência do ambiente. Nenhum sizing/SLO desta fase é benchmark ou compromisso. O banco operacional segue não identificado conforme Fase 1.6. Recomendações não são aprovação.

Para LGPD, avaliar controller/processor, finalidade, minimização, direitos, retention e segurança com responsável de privacidade/jurídico; referência orientativa ANPD: [Resolução CD/ANPD nº 2/2022](https://www.gov.br/anpd/pt-br/acesso-a-informacao/institucional/atos-normativos/regulamentacoes_anpd/resolucao-cd-anpd-no-2-de-27-de-janeiro-de-2022) e [Guia de segurança ANPD](https://www.gov.br/anpd/pt-br/centrais-de-conteudo/materiais-educativos-e-publicacoes/guia-orientativo-sobre-seguranca-da-informacao-para-agentes-de-tratamento-de-pequeno-porte). Fiscal sources are linked in section 10 and do not replace assessment for the applicable UF.
