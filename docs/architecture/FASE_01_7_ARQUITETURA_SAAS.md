# Fase 1.7 — Planejamento arquitetural para evolução SaaS

## 1. Resumo executivo

**Recomendação para aprovação:** evoluir gradualmente para dois componentes lógicos e implantáveis, sem decompor agora em microserviços:

- **Junina Edge**, instalado no estabelecimento/evento, atende os caixas na rede local, mantém SQLite local e continua operando quando a Internet cai.
- **Junina Cloud**, API modular centralizada, administra tenants, licenças, usuários, catálogo/configurações, sincronização e relatórios consolidados. Para persistência Cloud, SQL Server é a recomendação inicial por corresponder ao requisito já indicado pelo responsável do produto. PostgreSQL continua alternativa válida se custo/operabilidade do provedor favorecerem.
- **POS** evolui de Blazor Interactive Server para experiência local com Blazor WebAssembly/PWA, cache de aplicação e fila local durável. O POS envia comandos ao Edge local; o Edge é a autoridade de estoque do evento. A aplicação Web Server atual pode continuar como portal administrativo/cloud durante a transição.

A sincronização usa entrega **at-least-once** com IDs globais, inbox/outbox duráveis, idempotência e checkpoints. Não existe “exactly once” de rede; a aplicação produz efeito único ao deduplicar e confirmar transações em cada lado. Vendas e movimentos são registros imutáveis, e divergências de estoque são resolvidas por política explícita, não por sobrescrita.

A arquitetura fiscal fica desacoplada das vendas e só pode operar offline nos modos permitidos para o documento e a UF. Autorização de venda e autorização fiscal são estados diferentes.

Este documento é uma proposta. Não foram alterados código funcional, dados, migrations, connection strings, frontend ou infraestrutura. O banco operacional da Fase 1.6 continua não identificado.

## 2. Base de evidências

### Fatos confirmados no código

Revisão do backend na branch feature/fase-00-baseline, HEAD ac6e0b64f8677db0c67d2d0b345d47b519604823; o frontend foi consultado em sua branch feature/fase-00-baseline no HEAD 227eb9d2460dfe8477b4a0b2648cfc3b26e52102.

- Backend é ASP.NET Core .NET 10, EF Core 10 e SQLite. JuninaDbContext tem conjuntos Itens, Venda e IdempotencyRecords.
- Program registra SQLite com a string relativa Data Source=itens.db. Não há autenticação configurada no startup observado, embora UseAuthorization esteja presente.
- Item tem Id, Descricao, Valor, Quantidade e Ativo. Venda tem ItemId, DataVenda, Quantidade, ValorTotal e FormaId e mantém navegação para Item. A venda histórica não contém snapshot de descrição/preço tributário; descrição vem da entidade Item.
- RegistrarVendaService registra cesta em transação, confere item ativo e estoque, e reduz estoque com atualização condicional que exige Ativo. Existe endpoint legado PATCH /api/item/baixa.
- POST /api/vendas recebe Idempotency-Key UUID, calcula hash do pedido e persiste a resposta em IdempotencyRecords com índice único. O tratamento atual é para repetição no contexto SQLite/API local; isso não é ainda protocolo de sincronização Cloud/Edge.
- Itens podem ser desativados logicamente; a FK Venda → Itens usa Restrict e histórico não deve ser apagado por desativação.
- Há migrations SQLite, testes e Junina.DatabaseTools. A ferramenta não identifica o banco ativo; sua existência não comprova backup operacional.
- O frontend atual é ASP.NET Core Razor Components com Interactive Server. A URL da API é configurável; o app registrado não é Blazor WebAssembly/PWA offline-first.
- O histórico de fases consultado no repositório inclui Fase 0, Fase 1.1, Fase 1.3, documentação frontend da Fase 1.4 e operações Fases 1.5/1.6. Alguns documentos listados em versões anteriores do baseline não estão presentes na árvore atual; esta proposta se baseia no código e nos documentos disponíveis, sem inventar seu conteúdo.

### Recomendações e hipóteses

Os componentes Cloud/Edge, uso futuro de SQL Server, tenant model, protocolo de sincronização, licenciamento, identidade e módulo fiscal abaixo são recomendações. Não estão implementados. Custos reais dependem do provedor, volume, região, licenças contratadas, suporte e perfil de uso.

## 3. Arquitetura proposta

~~~mermaid
flowchart LR
    subgraph Local["Estabelecimento / evento"]
      POS["Caixas POS<br/>Blazor WASM/PWA"]
      EDGE["Junina Edge API + Sync Worker"]
      SQLITE[("SQLite local<br/>vendas, estoque, inbox/outbox")]
      POS -->|"REST na LAN<br/>comando e consulta"| EDGE
      EDGE --> SQLITE
    end

    subgraph Cloud["Junina Cloud"]
      API["Cloud API modular"]
      ID["Identity / Tenancy / Licenças"]
      SQL[("SQL Server central")]
      REPORT["Relatórios e administração"]
      API --> ID
      API --> SQL
      REPORT --> API
    end

    EDGE -->|"HTTPS + identidade do dispositivo<br/>push/pull idempotente"| API
    API -->|"mudanças versionadas / checkpoint"| EDGE
    FISCAL["Provedor/SEFAZ<br/>via adaptador fiscal"]
    EDGE -. "documento fiscal em contingência<br/>somente quando permitido" .-> FISCAL
    API -. "autorização fiscal online" .-> FISCAL
~~~

### Junina Edge

Um serviço local por estabelecimento/evento é a recomendação inicial. Ele mantém a autoridade local para catálogo operacional, caixas e estoque do evento. Um Edge atende múltiplos caixas pela LAN; os caixas não devem manter cada um uma base independente que concorra silenciosamente pelo estoque.

SQLite permanece adequado ao Edge de um único nó lógico com escrita local e concorrência moderada. Usar WAL, política explícita de checkpoint, backup SQLite consistente, monitoramento de disco e recuperação. WAL/SHM são parte da operação do arquivo; cópia simples de itens.db não é um protocolo de backup.

A perda da Internet não impede a venda local. Perda da LAN até o Edge é outro cenário: a regra inicial recomendada é não permitir que cada terminal altere estoque global sem coordenação. Uma eventual fila autônoma por caixa precisa de quotas/reservas ou aceite explícito de estoque provisório e reconciliação.

### Junina Cloud

Um monólito modular de API é suficiente para a primeira versão SaaS. Cloud centraliza cadastro de tenants/estabelecimentos, usuários, licenças, catálogo mestre, auditoria e relatórios, além de receber operações Edge. Não separar módulos em microserviços até haver necessidade medida de escala/equipes/isolamento.

O Cloud não deve tornar-se caminho síncrono obrigatório para uma venda Edge durante desconexão. Cloud aceita operações repetidas com mesma identidade de origem e retorna a resposta/ack persistida.

### Frontend

Manter o frontend atual durante a evolução administrativa. Para POS offline, planejar aplicação WebAssembly/PWA servida pelo Edge ou pacote local, com assets disponíveis sem Internet. IndexedDB guarda catálogo/cache e comandos ainda não confirmados pelo Edge; não substitui a transação e a persistência do Edge. A sessão Interactive Server atual depende de circuito servidor e não satisfaz sozinha o offline do navegador.

## 4. Avaliação Cloud + Edge

Alternativas:

| Alternativa | Vantagens | Limitações | Avaliação |
|---|---|---|---|
| Backend atual somente Cloud | Menos componentes inicialmente | Venda depende da Internet; SQLite relativo local não é banco compartilhado Cloud; recria risco de cópias divergentes | Não atende o requisito offline por si só |
| Backend atual como modo Edge | Reaproveita serviço de vendas, idempotência, testes e SQLite; menor mudança inicial | Ainda precisa isolamento de configuração, auth, pacote local, sync, backup e hardening | Bom ponto de partida para o Edge, após baseline operacional e segurança |
| Um backend por terminal, cada um com SQLite | Pode sobreviver à falha da LAN | Estoque e idempotência entre caixas dividem-se; conflitos e reconciliação são difíceis | Não recomendado como modelo padrão |
| Edge local por estabelecimento + Cloud central | Internet pode cair sem parar operação local; um ponto de coordenação para caixas; Cloud dá gestão SaaS | Exige operação local, sync, monitoramento, atualização e backup; falha do Edge afeta caixas da LAN | Recomendado |
| Microserviços Cloud/Edge desde o começo | Isolamento de deploy e escala independente | Multiplica transações distribuídas, infraestrutura, observabilidade e custo de operação antes de evidência | Não recomendado agora |

Cloud e Edge são fronteiras de implantação e confiança. Podem compartilhar bibliotecas de domínio/contratos e começar como monólitos modulares em dois hosts. Evitar acoplar os dois por transação distribuída.

## 5. Estratégia de banco de dados

| Opção | Custo/operabilidade | Concorrência e escala | Backup/recuperação | Isolamento | EF Core | Indicação |
|---|---|---|---|---|---|---|
| SQLite no Edge | Baixo, embutido; operação simples em um nó | Adequado a um serviço local com várias conexões, mas escrita serializa e storage compartilhado de rede é risco | Arquivo simples, mas requer API de backup/WAL, retenção e restore-test | Banco por site/evento cria limite natural; proteção do dispositivo é essencial | Provider já existe; testar diferenças de tradução e migration | Recomendado no Edge com backup e disco protegidos |
| SQL Server no Cloud | Serviço gerenciado pode ter custo/licença maior; operação, backup e ferramentas maduras | Concorrência, transações, HA e consultas consolidadas melhores | Backups gerenciados/PITR conforme serviço contratado; restauração por tenant exige plano | Shared DB, banco por tenant ou híbrido | Provider EF Core independente; migrations próprias | Recomendação inicial por requisito prévio do produto, sujeito a orçamento/provedor |
| PostgreSQL no Cloud | Sem licença proprietária do engine; serviço gerenciado ainda tem custo operacional | Concorrência e recursos robustos para SaaS | Ferramentas maduras; PITR/restore dependem do provedor | Mesmos modelos de tenant disponíveis | Provider EF Core diferente; precisa testes e migrations próprias | Alternativa se custo/competência/operação do provedor forem melhores |
| SQLite em todos os ambientes | Menor stack e custo de laboratório | Limites de escrita concorrente, HA, acesso multi-instância e relatórios Cloud; não resolve replicação | Arquivo por instância aumenta risco de cópias divergentes | Isolamento físico possível por arquivo, porém operação escala mal | Mesmo provider reduz diferenças, não elimina diferença entre ambientes | Não recomendado como repositório central SaaS multi-instância |

Recomendação: SQLite local no Edge; SQL Server central no Cloud como default de planejamento em linha com o requisito anterior. Aprovação do responsável deve considerar preço do serviço/licença, região, disponibilidade, política de backup, custo de saída e experiência operacional. Se PostgreSQL ganhar a decisão de custo, adotar um provider central único; não suportar os dois engines em produção sem caso de uso e matriz de compatibilidade aprovada.

Estratégia de migrations: migrations separadas por provider e host, nunca rodar automaticamente ao iniciar a API em produção. Construir migration a partir de banco temporário sintético; revisar SQL; testar Up/Down, preservação e backup/restore. Operador aplica release aprovado em janela autorizada. O banco operacional ainda não foi identificado, portanto seu baseline e upgrade não são conhecidos.

## 6. Multi-tenancy

Comparação:

| Modelo | Segurança | Operação/EF | Backup/restore e relatório | Custo | Uso recomendado |
|---|---|---|---|---|---|
| Banco compartilhado, TenantId | Maior risco de vazamento por query sem filtro; exige enforcement e testes | Migrations simples e uma frota; filtros EF não bastam sozinhos | Backup global; restore de tenant complexo; relatórios agregados fáceis | Menor custo inicial | Modelo inicial sugerido, somente após guardrails de autorização e isolamento |
| Schema por tenant | Namespaces separados, mas mesma instância e credenciais podem cruzar schemas | Provider e tooling variam; migrations multiplicam trabalho | Restore por schema pode ser melhor que shared DB, mas operacionalmente mais complexo | Médio/alto | Não recomendado como primeiro passo sem benefício específico do provider |
| Banco por tenant | Forte isolamento físico e restore individual; credenciais e rotas têm risco próprio | Provisionamento, pooling, upgrades e observabilidade multiplicam | Restore individual mais direto; relatório consolidado requer fan-out/ETL | Maior custo | Clientes regulados/enterprise, grande volume ou requisitos de residência/restore distintos |

**Recomendação inicial:** banco compartilhado Cloud com TenantId explícito em toda entidade de negócio e partições/escopos equivalentes, chaves e índices incluindo tenant quando aplicável, serviços recebendo TenantContext validado e autorização em cada operação. Filtros globais EF podem ser defesa adicional, nunca a única defesa. Aplicar constraints compostas para impedir relações cruzadas. IdempotencyKey deve ser único por tenant e origem, não somente global sem contexto.

Antes de habilitar múltiplos clientes, criar testes de isolamento negativos em todos endpoints, relatórios, jobs, logs e sync; provar que usuário de tenant A não pode ler, modificar, inferir contagens ou processar IDs de tenant B. Migração de dados atuais a um tenant inicial requer decisão e mapeamento antes de qualquer migration.

Evoluir para database-per-tenant se clientes exigirem restore individual garantido, residência de dados, chave própria, isolamento contratual, carga desigual ou manutenção independente. Híbrido pode manter tenants pequenos compartilhados e mover grandes para DB dedicado. Schema por tenant não é recomendação inicial.

## 7. Offline e sincronização

### Identidade e registro local

Cada operação comercial ganha OperationId UUID gerado uma vez no Edge, TenantId, EstablishmentId, EdgeId, DeviceId, sequência local e versão de contrato. Persistir relógios UTC e também uma sequência monotônica do Edge; timestamps sozinhos não ordenam eventos confiavelmente. O payload assinado/hashado deve incluir snapshot de preço, quantidades, pagamentos e dados de produto necessários. Preservar a chave idempotente existente, mas escopá-la por origem/tenant e retenção.

Na mesma transação SQLite que confirma venda e baixa de estoque, criar mensagem Outbox imutável. Worker local envia lote; Cloud grava Inbox com chave única (tenant, EdgeId, OperationId) e resultado; repetição devolve ack previamente gravado. Edge marca ack e checkpoint somente após resposta durável. Um timeout pode significar “Cloud gravou e a resposta se perdeu”: reenviar é esperado, e a unicidade impede aplicar duas vezes.

Para pull, Cloud publica alterações versionadas e paginadas. Edge guarda cursor/checkpoint e aplica cada lote em transação local; ao reiniciar, retoma do último commit. Catálogo usa versão de agregado/linha; nunca usar data do relógio como único cursor. Backoff com jitter, retry classificado, fila de falhas com motivo, replay administrativo auditado e limite de fila/disco.

### Fluxos

~~~mermaid
sequenceDiagram
    participant POS as Caixa POS
    participant Edge as Edge + SQLite
    participant Cloud as Cloud API + SQL
    POS->>Edge: Venda com OperationId
    Edge->>Edge: Transação: estoque, venda, Outbox
    Edge-->>POS: Venda local confirmada
    Edge->>Cloud: Envia operação (pode repetir)
    Cloud->>Cloud: Inbox unique + venda numa transação
    Cloud-->>Edge: Ack persistido
    Edge->>Edge: Marca ack / avança checkpoint
    Cloud-->>Edge: Catálogo versionado (pull)
    Edge->>Edge: Aplica lote + cursor numa transação
~~~

- **Venda offline:** POS envia a venda ao Edge. Edge verifica a versão/preço e estoque local; persiste venda + movimento + outbox numa transação; responde localmente. Fiscal é encaminhado para estado próprio; não inferir autorização.
- **Queda durante envio:** Edge conserva outbox. Após restart, envia de novo. Cloud deduplica pelo OperationId e hash, devolvendo o ack existente.
- **Reinicialização:** SQLite transacional, WAL operado/checado, outbox e checkpoint são duráveis. Limpeza nunca remove evento pendente.
- **Vários caixas:** um Edge local serializa/coordena reserva de estoque. Cada POS usa UUID por comando e pode manter fila IndexedDB enquanto reconecta ao Edge. Partição LAN não cria estoque “novo” silenciosamente: aprovar política de falha, quotas offline por caixa ou aceitar estoque provisório.
- **Preço muda com caixa offline:** venda leva preço e catalog version aplicada. Cloud não reescreve venda confirmada; regra de preço vencido/permitido é decisão de produto e fiscal.
- **Estoque muda em outro dispositivo:** reconcilia por movimentos de estoque identificados, não por atribuir “quantidade atual” recebida. Cloud mostra conflito/deficit e pede ajuste autorizado, ou usa saldo por localização.
- **Venda já sincronizada é reenviada:** Inbox retorna o resultado armazenado; hash divergente para mesma OperationId é conflito auditado, nunca sobrescrita.

### Resolução e propriedade dos dados

Vendas autorizadas pelo Edge são append-only; correção é evento compensatório auditado, não update silencioso. Edge é owner do estoque operacional do evento durante desconexão; Cloud agrega eventos e saldo consolidado, não envia saldo absoluto por cima. Catálogo Cloud pode publicar novas versões; Edge adota numa transação e conserva versão usada pela venda. Reservas e devoluções precisam de modelo de movimentos aprovado.

## 8. Licenciamento SaaS

Cloud mantém planos, entitlements e auditoria; cada licença assinada deve ser um lease verificável offline, vinculado a Tenant, estabelecimento, Edge/device, capacidades e limites (caixas, usuários, módulos), com issued-at, not-before, expiração, período de tolerância e versão de política.

Assinatura assimétrica: Cloud guarda private key em serviço protegido/HSM/KMS; Edge distribui apenas chave pública e suporta rotação com IDs de chave. Assinatura valida integridade/autoria, não impede copiar token para outro device; vincular claims à identidade/segredo do dispositivo e limitar ativações. Não embutir credencial Cloud compartilhada no PWA.

Para relógio: persistir último horário confiável/contador monotônico, detectar rollback e registrar incidente; tolerância para ajuste legítimo; não confiar só em relógio local. Revogação chega ao próximo sync. Durante indisponibilidade Cloud, lease válido e política de grace mantêm operação. Expirado/grace vencido não deve apagar vendas pendentes; bloquear novas capacidades segundo plano de contingência aprovado e manter export/recovery. Escolher duração de lease/grace equilibrando fraude e evento sem Internet.

Decisões pendentes: tempo de grace, modo degradado, reativação offline, transferência de equipamento, limite de caixas/estabelecimentos e consequências da licença vencida.

## 9. Segurança e autenticação

- Cloud: OIDC/OAuth2 com provedor de identidade aprovado, access tokens curtos, refresh controlado, MFA para administração e trilha de sessão. Autorização por Tenant/Establishment/Role/permission avaliada no servidor.
- Edge: identidade do dispositivo e canal TLS autenticado para Cloud; usuários locais com credenciais verificadas localmente e grants/roles com validade assinada sincronizados antes do evento. Política de expiração offline depende de decisão. Password hash com algoritmo atual recomendado por plataforma e parâmetros migráveis; rate limit/lockout e recuperação auditada.
- Isolamento de tenant é aplicado na entrada e query/service, com constraints e testes de acesso cruzado; nunca confiar TenantId enviado no body sem validar principal/entitlement.
- Segredos Cloud em secret manager do provedor; Edge recebe credencial individual revogável, não client secret universal. Certificados/chaves com rotação e inventário.
- TLS em rede externa e LAN conforme ameaça; criptografia de volume/disco no Edge. SQLite provider padrão não equivale a criptografia de banco; avaliar extensão compatível/licenciada ou criptografia de volume/dispositivo. Chave de arquivo protegida fora do próprio banco.
- Auditoria append-only de login, alteração de preço/estoque, vendas, licença, fiscal, sync e ação administrativa, com operador, dispositivo, tenant, hora UTC e correlation ID. Logs redigem payload fiscal/PII e credenciais.
- Rate limits, validação de input, proteção de replay, CORS de origens exatas e threat modeling para APIs Edge e Cloud. SignalR, se mantido, é notificação; REST idempotente continua fonte de escrita.

## 10. Emissão fiscal

Venda e documento fiscal são contextos separados. A venda local pode ser confirmada sem afirmar que a SEFAZ autorizou documento. Criar abstrações de provider e estado fiscal, por exemplo: Draft → PendingAuthorization → Authorized / Rejected / ContingencyPending → Transmitted / AuthorizedAfterContingency, além de Cancelled/Inutilized conforme regras aplicáveis. Persistir XML original, protocolo, chave, série/número, eventos, resposta do provedor e hash, com retenção e controles de acesso aprovados. Numeração/reserva deve ser coordenada por estabelecimento/modelo/série para evitar duplicidade.

A contingência não é uma permissão genérica para “emitir tudo offline”. A documentação oficial do Portal NF-e descreve regras diferentes para NF-e e NFC-e, e a modalidade offline da NFC-e depende também da UF. As regras, prazos, credenciamento, impressão e transmissão devem ser confirmados com contador/consultoria fiscal e documentação vigente da UF antes de implementação ou venda do recurso. [Portal NF-e — documentação e manuais](https://www.nfe.fazenda.gov.br/portal/listaConteudo.aspx?AspxAutoDetectCookieSupport=1%26tipoConteudo=ndIjl%2BiEFdE%3D) e [manual operacional de NFC-e/contingência](https://www.nfe.fazenda.gov.br/portal/exibirArquivo.aspx?AspxAutoDetectCookieSupport=1%26conteudo=tG8%2BfKpcfbM%3D).

O Edge pode armazenar XML fiscal pendente cifrado e transmiti-lo posteriormente se a contingência legal para modelo/UF estiver habilitada. Estado “contingência emitida” não é “autorizada”. Rejeição/timeout, duplicidade, cancelamento e inutilização precisam de fluxo fiscal, reconciliação e auditoria dedicados. Armazenamento de certificado A1 exige escolha de localização, criptografia, ACL, acesso por provider, renovação e plano de revogação; não colocar o PFX em IndexedDB, log ou payload de sync.

## 11. Organização modular proposta

Começar com monólitos modulares; Cloud e Edge podem ter hosts separados mas módulos seguem dependência unidirecional:

~~~text
src/
  Junina.Contracts/                 # DTOs e contratos versionados de sync/API
  Junina.Domain/                    # regras e tipos de negócio, sem EF/HTTP
  Junina.Application/               # casos de uso e portas
  Junina.Infrastructure.Sqlite/     # Edge EF Core, transações, outbox/inbox local
  Junina.Infrastructure.SqlServer/  # Cloud EF Core, repos, migrations Cloud
  Junina.Edge.Api/                  # endpoints locais, identidade device, health
  Junina.Edge.Sync/                 # worker push/pull, retry/checkpoints
  Junina.Cloud.Api/                 # auth, tenancy, catálogo, licenças, sync
  Junina.Cloud.Admin/               # portal administrativo
  Junina.Pos/                       # Blazor WASM/PWA e armazenamento browser
  Junina.Fiscal.Abstractions/       # contrato e estados fiscais
  Junina.Fiscal.Provider.*          # adapters aprovados
tests/
  Junina.UnitTests/
  Junina.IntegrationTests/
  Junina.SyncContractTests/
  Junina.FiscalContractTests/
~~~

Direção: hosts → Application → Domain; Infrastructure implementa portas; Contracts não depende de host/provider. Fiscal não é chamado de dentro do commit de estoque/venda. Sincronização trata contratos externos versionados e Inbox/Outbox; não compartilha DbContext/transação Cloud-Edge.

A migração do código atual não deve começar por reestruturação de pastas. Primeiro definir fronteiras e contratos com testes caracterizadores e manter o serviço de venda existente. Extrair com etapas pequenas e compatibilidade com os endpoints do frontend.

## 12. Decisões arquiteturais e justificativas

| ID proposto | Recomendação | Motivo | Estado |
|---|---|---|---|
| ADR-01 | Edge local por estabelecimento/evento, com caixas na LAN | Mantém autoridade de estoque local e reduz split-brain | Recomendada, precisa aprovação |
| ADR-02 | SQLite Edge + SQL Server Cloud | SQLite serve operação local; SQL Server é requisito Cloud prévio e concorrência/relatórios SaaS pedem engine servidor | Recomendada, custo/provedor pendentes |
| ADR-03 | Cloud modular monolith; sem microservices inicialmente | Menos custo operacional e transações distribuídas sem necessidade | Recomendada |
| ADR-04 | TenantId em banco Cloud compartilhado inicialmente, com guardrails; DB por tenant para plano/necessidade específica | Equilibra custo e isolamento se a execução bloquear cross-tenant em todas as camadas | Proposta de fase inicial, requer ameaça/compliance |
| ADR-05 | Outbox/Inbox com entrega at-least-once e efeito idempotente | Recupera timeout/restart sem perda nem duplicidade de negócio | Recomendada |
| ADR-06 | Movimento imutável e propriedade clara do estoque | Evita sobrescrever saldo divergente durante sync | Recomendada |
| ADR-07 | POS PWA local + Edge API; IndexedDB guarda fila de browser, Edge SQLite confirma operação | Compatibiliza UI offline com fonte durável e multi caixa coordenado | Recomendada; experiência de navegador/dispositivo precisa validar |
| ADR-08 | Licença offline assinada e vinculada a dispositivo | Evita dependência de conexão permanente e reduz token reutilizado | Recomendada; grace/política pendentes |
| ADR-09 | Fiscal isolado por adapters e state machine | Venda não equivale a autorização fiscal; provider/UF podem variar | Recomendada |
| ADR-10 | Migration manual, revisada e respaldada, não automática no startup | Protege bancos com histórico e ambiente Edge desconectado | Recomendada |

## 13. Riscos e limitações

| Risco | Impacto | Mitigação de planejamento |
|---|---|---|
| Banco ativo e estado de backup ainda não identificados (Fase 1.6) | Migration, import ou recuperação pode operar no arquivo errado | Resolver identificação, custodiante e ensaio de restore antes de mexer em banco existente |
| Backend atual sem autenticação efetiva | Exposição de leitura/escrita e sem boundary tenant | Contenção de rede imediata pelo operador; identidade/autorização antes de SaaS multi-tenant |
| Sem sync, outbox/inbox e tenant hoje | Não existe garantia Cloud/Edge, replay nem isolamento para comercialização | Introduzir contratos, ownership e testes antes de distribuição Edge |
| SQLite relativo/copied content | Pode abrir database diferente conforme CWD/image/mount | Confirmar operação; em fase futura escolher caminho configurável/absoluto controlado e proibir seed silencioso |
| SQLite no Edge com muitos writers/dispositivo falho | Locking, corrupção por storage impróprio ou indisponibilidade do Edge | Um Edge por site, armazenamento local confiável, limites de carga, WAL, backup/restore e monitoramento |
| Shared DB com TenantId | Falha de filtro pode vazar ou alterar dados de outro tenant | Tenant context obrigatório, constraints, autorização por objeto, testes negativos e auditoria |
| Conflicto de estoque entre caixas/Edges | Venda acima do saldo, divergência financeira | Uma autoridade por estabelecimento/evento ou quotas; compensação com movimento auditado |
| Relógio/licença manipulável offline | Licença indevida ou checkout bloqueado em evento | assinatura assimétrica, device identity, monotonic clock guard, grace aprovado e auditoria |
| NFC-e/NF-e tratadas como uma única contingência | Não conformidade, perda de autorização ou rejeição | Decisão por modelo/UF e validação fiscal no início do módulo; provider e homologação |
| Certificado A1 no Edge sem cofre | Extração/chave usada indevidamente | threat model, criptografia, ACL, gestão e rotação antes de integração |
| Migrar esquema SQLite→Cloud sem baseline | Perda/duplicação de histórico | mapping, cópia controlada, reconciliação, replay e restore-test sintético/backup autorizado |
| Offline PWA em browsers/dispositivos heterogêneos | Cache/storage apagado ou UI indisponível | Edge como persistência primária, IndexedDB como fila local, matriz de aparelhos/browser |

Esta proposta não resolve nem reduz os riscos atuais por si só; são itens de roadmap.

## 14. Roadmap de implementação

### Fase 1.8 — decisões de produto e baseline operacional
- **Objetivo:** aprovar decisões de tenant, Cloud DB, Edge topology, venda offline/fiscal, licença e política de conflitos.
- **Dependências:** responsável de produto, operação, fiscal e custo/provedor.
- **Escopo:** entrevistas, ADRs, workloads, requisitos de RTO/RPO, tenant mapping e confirmação operacional exigida pela Fase 1.6.
- **Riscos:** decidir sem saber volume, dispositivos, dados existentes e legislação da UF.
- **Testes/aceite:** matriz de cenários aprovada, desenho de trust boundaries e restore operável; backup/restore operacional só por autorização.
- **Não fazer:** migrations, abrir ou copiar banco operacional sem autorização, escolher prazos legais por suposição.

### Fase 1.9 — segurança e identidade da API existente
- **Objetivo:** proteger endpoints e estabelecer identidade de usuário/dispositivo antes de expor SaaS.
- **Dependências:** consumidores identificados e contenção de rede.
- **Escopo:** threat model, OIDC/roles, API policies, secrets, auditoria e versão de contrato.
- **Riscos:** quebrar frontend e clientes.
- **Testes/aceite:** 401/403/allowlist por role, regressão de fluxos atuais, testes de tenant/object authorization e CI.
- **Não fazer:** multi-tenancy sem identidade ou bloquear consumidores sem inventário.

### Fase 2.0 — domínio modular e histórico de venda
- **Objetivo:** definir módulos/propriedade, snapshots de venda, pagamento, estoque e eventos de auditoria.
- **Dependências:** compatibilidade/contratos e decisões 1.8/1.9.
- **Escopo:** caracterização das regras; manter endpoints compatíveis; modelar movimento/linha sem apagar histórico.
- **Riscos:** migrations e divergência de semântica de valores.
- **Testes/aceite:** transação de cesta, idempotência, concorrência, relatórios históricos e migration em SQLite temporário; rollback comprovado.
- **Não fazer:** alteração direta de banco operacional ou reescrita ampla.

### Fase 2.1 — Cloud SaaS e tenancy
- **Objetivo:** criar Cloud API modular, identidade, tenants, estabelecimentos e persistência SQL Server (ou provider aprovado).
- **Dependências:** 1.8, 1.9 e modelo de dados 2.0.
- **Escopo:** tenant onboarding, políticas e contratos; DB compartilhado inicial se ADR-04 aprovada.
- **Riscos:** vazamento cross-tenant e custo/restore.
- **Testes/aceite:** isolamento em cada rota/job, migrations testadas em banco efêmero, backup/restore, load básico, audit log.
- **Não fazer:** inferir TenantId confiando no body, nem SaaS público antes de auth.

### Fase 2.2 — Edge local hardening
- **Objetivo:** empacotar backend atual como Edge com config de path/storage explícita, health, logging e backup.
- **Dependências:** identificação baseline e 1.9; DB decisions.
- **Escopo:** package/installer, upgrade seguro, SQLite local, WAL, disco e manutenção.
- **Riscos:** arquivo relativo, seed incluído, queda de energia, atualização do Edge.
- **Testes/aceite:** install/restart/upgrades, restore, storage read-only/error/disk full e rede LAN.
- **Não fazer:** remapear automaticamente banco existente ou aplicar migrations em startup.

### Fase 2.3 — POS offline e operação multi caixa
- **Objetivo:** UI PWA disponível sem Internet e venda local ao Edge.
- **Dependências:** 2.2, API local segura e regras de preço/estoque.
- **Escopo:** Blazor WASM/PWA, cache catálogo, IndexedDB fila por operação, identificação dispositivo.
- **Riscos:** browser remove dados, estação perde LAN, preço/estoque divergente.
- **Testes/aceite:** reload, restart browser/device, rede WAN off, reenvio, concurrent caixa, storage full e recuperação sem venda duplicada.
- **Não fazer:** confiar no browser como durable ledger nem permitir overwrite de estoque.

### Fase 2.4 — Sync Cloud/Edge
- **Objetivo:** transmitir operações e snapshots com recuperação.
- **Dependências:** inbox/outbox contracts, tenancy e ownership.
- **Escopo:** push/pull idempotente, checkpoint, retry, dead letter/manual replay e observabilidade.
- **Riscos:** duplicidade, gaps, payload version incompatível, fila crescente.
- **Testes/aceite:** crash em cada ponto, perda/reordenação/retry, hash conflitante, duplicate source ID, upgrade N/N-1 e reconciliação de saldo.
- **Não fazer:** sincronização por sobrescrita de tabelas inteiras ou “last write wins” de estoque.

### Fase 2.5 — licenciamento offline
- **Objetivo:** planos, entitlements e leases assinados.
- **Dependências:** Identity, device identity e decisões de grace.
- **Escopo:** emissão, verificação, rotação, ativação, revogação e audit.
- **Riscos:** relógio alterado, token copiado, usuário bloqueado em evento.
- **Testes/aceite:** assinatura inválida, expiração, rollback clock, revogação no sync, grace offline e restauração de Edge.
- **Não fazer:** private key no Edge/browser ou licença dependente de chamada online a cada venda.

### Fase 2.6 — integração fiscal
- **Objetivo:** implementar adapters NF-e/NFC-e e contingência aprovada.
- **Dependências:** enquadramento tributário, UF, contador/provedor, certificado e segurança.
- **Escopo:** homologação, state machine, XML/retorno, numeração, transmissão, cancelamento e guarda.
- **Riscos:** regra legal muda, uso incorreto de contingência, duplicidade.
- **Testes/aceite:** schemas/assinaturas e respostas de homologação, timeout/duplicate/reject, contingência autorizada por UF, retransmissão e trilha fiscal.
- **Não fazer:** tratar venda como autorização, emitir por modo offline genérico ou subir certificado sem controle.

### Fase 2.7 — relatórios, operação comercial e escala
- **Objetivo:** disponibilidade, monitoramento, suporte, billing/planos e performance.
- **Dependências:** cloud e sync em produção piloto.
- **Escopo:** SLO, métricas tenant, quotas, backup/PITR, restore drills, suporte, billing e dashboards.
- **Riscos:** custo, PII, falhas multi-region e relatórios pesados.
- **Testes/aceite:** carga, caos de sync, recuperação dentro de RTO/RPO aprovados, isolamento de métricas e retenção.
- **Não fazer:** introduzir microservices somente por crescimento teórico; usar evidência de perfil e carga.

## 15. Aprovações pendentes

1. Confirmar SQL Server como banco central Cloud em linha com requisito anterior ou autorizar estudo de custo PostgreSQL.
2. Aprovar database compartilhado por TenantId como primeira etapa e condições para dedicated database.
3. Confirmar Edge por estabelecimento/evento, número de caixas e comportamento se a LAN/Edge cair.
4. Aprovar propriedade e regras de estoque, preço, devolução, venda offline e eventual oversell.
5. Definir identidade local, MFA administrativo, recuperação offline e limites de permissão por caixa.
6. Definir lease/grace de licença e operação depois de expiração sem Internet.
7. Informar UFs, regimes, modelos NF-e/NFC-e, credenciamentos, provider e responsável fiscal. Validar regras vigentes com documentação oficial e assessor fiscal.
8. Definir tratamento de venda sem documento autorizado, armazenamento/retention de XML e responsabilidade pelo certificado A1.
9. Aprovar RTO/RPO, retenção, regiões, custo mensal alvo, residência de dados e política de restore.
10. Confirmar banco ativo/backups da Fase 1.6 antes de qualquer migração de dados reais.
11. Aprovar estratégia de frontend POS PWA e suporte a dispositivos/browser/impressoras.

## 16. Fora do escopo desta fase

Nenhuma proposta aqui aplica TenantId, altera schema, cria projeto, modifica API/frontend, muda SQLite, connection string, Docker ou Compose, instala autenticação, sync, licença ou fiscal. A próxima etapa só deve implementar decisões aprovadas e critérios de aceite específicos.
