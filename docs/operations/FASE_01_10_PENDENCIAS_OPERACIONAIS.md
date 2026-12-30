# Fase 1.10 — Pendências operacionais

## Situação atual

O SQLite operacional permanece **desconhecido / pendente**. A Fase 1.6 examinou código e configuração, sem abrir banco. A presença de arquivos SQLite no Git e a configuração de um mount não comprovam qual arquivo o processo usa. Nenhum banco operacional foi acessado, copiado ou validado nesta fase. Não foi executado DatabaseTools nem migration.

As informações abaixo distinguem quatro origens. Evidência encontrada no repositório descreve código e configuração. Informação declarada pelo responsável precisa de identificação e data. Evidência obtida no ambiente precisa de origem verificável. Dados sem comprovação ficam como desconhecidos ou pendentes.

## Inventário do ambiente

| Item | Evidência no repositório | Declaração do responsável | Evidência do ambiente | Situação operacional |
|---|---|---|---|---|
| Ambiente e serviço ativo | O Compose declara um serviço api | Pendente | Pendente | Desconhecido / pendente |
| Versão e imagem em execução | Dockerfile descreve publicação .NET | Pendente | Pendente | Desconhecido / pendente |
| Diretório de trabalho | Dockerfile usa /app. Fora de Docker depende do launcher | Pendente | Pendente | Desconhecido / pendente |
| Conexão efetiva | Program.cs usa Data Source=itens.db | Pendente | Pendente | Desconhecido / pendente |
| Caminho absoluto do banco | Depende do diretório real do processo | Pendente | Pendente | Desconhecido / pendente |
| Volume e origem do mount | Compose declara ./Junina/itens.db:/app/itens.db | Pendente | Pendente | Desconhecido / pendente |
| WAL, SHM e journal | Há nomes de sidecars no inventário Git. O Compose não declara mounts separados para eles | Pendente | Pendente | Desconhecido / pendente |
| Instâncias e escritores | O manifesto não declara réplicas | Pendente | Pendente | Desconhecido / pendente |
| Responsável técnico e de negócio | Não identificados | Pendente | Pendente | Desconhecido / pendente |
| Backup operacional | DatabaseTools existe para operações explícitas | Pendente | Pendente | Desconhecido / pendente |
| Frequência e retenção | Não confirmadas | Pendente | Pendente | Desconhecido / pendente |
| Destino independente e acesso | Não confirmados | Pendente | Pendente | Desconhecido / pendente |
| Restauração ensaiada | Testes sintéticos não comprovam restore operacional | Pendente | Pendente | Desconhecido / pendente |
| Procedimento de recuperação | Fase 1.8 apresenta hipóteses | Pendente | Pendente | Desconhecido / pendente |

## Evidências para fechar o inventário

- Registrar ambiente, data, responsável e versão efetiva do serviço. Identificar processo, imagem, diretório de trabalho e configuração sem divulgar segredos.
- Confirmar caminho absoluto no processo e no host, mount efetivo, persistência e quantidade de escritores. Identificar como WAL e SHM são tratados. O nome de um arquivo sozinho não comprova sua utilização.
- Identificar política e responsável pelo backup, última execução, frequência, retenção, acesso, cifragem e localização independente. Preservar evidências protegidas com data e hash quando aplicável.
- Para restauração, registrar cópia de origem, hash, ambiente isolado, integridade, chaves estrangeiras, contagens, reconciliação lógica, duração e responsável. Confirmar que a origem não foi alterada.
- Obter autorização específica antes de abrir qualquer banco. Identificar o arquivo ativo antes de planejar backup. Evitar cópia simples do arquivo principal em uso com WAL.
- Definir janela e critérios de troca de escritor. Validar restauração isolada antes de qualquer mudança operacional. Nenhuma operação de banco foi executada nesta fase.

## Continuidade e capacidade

| Tema | Informação ou decisão pendente | Responsável proposto |
|---|---|---|
| Internet | Tempo máximo desconectado e comportamento na expiração da tolerância | Produto e operações |
| RPO | Perda máxima aceitável por Cloud e Edge, por tipo de falha | Produto e operações |
| RTO | Tempo máximo de recuperação por cenário e janela de atendimento | Operações e TI |
| Hardware Edge | CPU, memória, armazenamento, durabilidade, reposição e capacidade medida | TI e operações |
| Energia | Nobreak, autonomia, desligamento seguro e teste de falta de energia | Operações |
| Rede local | Topologia, Wi-Fi ou cabo, segmentação, disponibilidade e isolamento de escritor antigo | TI |
| Periféricos | Modelos e drivers de impressoras, leitores e equipamentos fiscais | Operações e fiscal |
| Monitoramento | Responsável por alertas, horário de suporte e escalonamento | TI e suporte |
| Atualizações | Janela, assinatura, compatibilidade, rollback e aprovação | TI e operações |
| Suporte | Divisão de responsabilidades entre cliente e fornecedor, acesso e auditoria | Produto e suporte |
| Recuperação | Critério de ativação do standby, fencing e reconciliação de operações pendentes | TI e operações |

As metas de RPO e RTO da Fase 1.8 são hipóteses de planejamento. Devem ser confrontadas com custos, capacidade de backup e resultados de ensaios antes de eventual compromisso comercial. Uma lease remota não interrompe um Edge desconectado. A troca de autoridade exige isolamento comprovado do escritor anterior.

## Checklist para revisão operacional

- [ ] Identificar responsáveis e ambiente com evidência datada.
- [ ] Confirmar processo, caminho ativo, mount, escritores e persistência.
- [ ] Identificar política, localização e proteção de backup independente.
- [ ] Validar plano de backup consistente e restauração isolada com responsável autorizado.
- [ ] Registrar evidências de integridade e reconciliação, tempo de recuperação e resultado do ensaio quando autorizado.
- [ ] Aprovar RPO, RTO, limites offline e divisão de responsabilidades.
- [ ] Inventariar hardware, energia, rede e periféricos.
- [ ] Aprovar procedimento de troca de autoridade e teste de recuperação.
- [ ] Registrar riscos residuais e responsável pela decisão.

## Limites e bloqueios

O checklist não comprova execução operacional. A falta de identificação e restauração validada bloqueia migração de dados reais. O desenho documental e testes futuros com dados sintéticos podem avançar mediante aprovação do escopo correspondente. As decisões arquiteturais e comerciais continuam pendentes no [pacote de aprovação](../architecture/FASE_01_10_PACOTE_APROVACAO_ARQUITETURAL.md).
