# Fase 2.0.5 — Fundação da auditoria de segurança

## Escopo e fronteiras

A biblioteca independente `Junina.SecurityAudit` fornece contratos, catálogo, validação, escrita, armazenamento em memória e verificação. Não depende de EF Core ou SQLite. A API comercial, a Cloud e o Edge de homologação possuem fluxos independentes. Cada processo mantém seu próprio fluxo em memória. O laboratório pode exportar uma cópia NDJSON sanitizada para verificação por operadores com acesso ao container. A exportação é desabilitada por padrão e recusada fora de Homologation.

Logs técnicos descrevem falhas e diagnóstico de execução. Auditoria de segurança registra decisões e ações relevantes com identidade e correlação. Auditoria comercial descreve alterações e resultados comerciais. Histórico contábil e registros de venda mantêm os dados de negócio exigidos pela aplicação. Telemetria operacional mede disponibilidade e desempenho. Esses mecanismos têm finalidades e requisitos de retenção próprios.

## Modelo e identidade

O esquema 1 inclui identificador do evento, tipo, severidade, resultado, horários UTC de ocorrência e recebimento, correlação, trace W3C opcional, componente, tipo de ator, issuer, referência pseudonimizada do subject, EdgeId opcional, recurso, ação, motivo e metadados. Tenant, empresa, estabelecimento, evento e caixa permanecem decisões futuras. Não são inferidos nesta fase.

A API gera a correlação e devolve `X-Correlation-Id`. O header recebido do cliente não é aceito como identidade ou correlação. O trace W3C é um identificador técnico validado e pode ter origem externa. A identidade humana vem do JWT validado. A identidade Edge vem do token validado e do registro resolvido no servidor. O operador offline vem da concessão validada e da prova local concluída. Falhas de token usam ator anônimo. Subjects são pseudonimizados por SHA-256 do issuer e subject separados por NUL. Essa referência ainda pode constituir dado pessoal e pode ser correlacionada. O método não protege contra enumeração de subjects previsíveis. Uma solução futura deve avaliar pseudonimização com chave e sua rotação.

Somente IDs técnicos positivos ou UUIDs são aceitos como referência de recurso. Metadados aceitam apenas as chaves numéricas `count`, `version` e `status` com faixas limitadas. Campos textuais são definidos pelo catálogo e por enumerações. Issuer é limitado a HTTPS sem credenciais, query ou fragmento. Tokens, senhas, provas, chaves, cookies, payloads e identificadores reutilizáveis de sessão ficam fora do modelo.

## Integridade e armazenamento

Cada fluxo tem UUID, sequência iniciada em 1, hash anterior e hash SHA-256 do evento. A versão 1 usa JSON UTF-8 com ordem fixa de campos, horários em milissegundos UTC, enums numéricos e metadados ordenados ordinalmente. O hash atual fica fora da entrada do cálculo. A aquisição do cabeçalho, a criação e o append ocorrem sob a mesma exclusão mútua. O verificador confere sequência, identidade do fluxo, IDs únicos, catálogo, campos, hash e encadeamento.

Um checkpoint autenticado mantido fora do armazenamento pode detectar truncamento ou substituição do fluxo. O checkpoint em memória do laboratório serve apenas à verificação da execução. Uma cadeia SHA-256 isolada pode ser reescrita integralmente por um administrador. Sem checkpoint externo confiável, truncamento do final e rollback completo podem passar despercebidos.

Os limites configuráveis incluem eventos, bytes por evento, bytes totais, escritores concorrentes, espera e retenção experimental. Ao esgotar a capacidade ou ultrapassar a janela experimental, a escrita é recusada. Não há descarte ou sobrescrita automática. A memória é volátil e o processo reiniciado inicia outro fluxo. Exportação de homologação cria um arquivo novo e recusa um arquivo preexistente. Reiniciar o mesmo container com exportação ativa pode impedir novas escritas até a recriação controlada do container descartável.

## Falhas e operações comerciais

O writer pode falhar explicitamente. O recorder de instrumentação captura a falha, incrementa contador e reporta o motivo por logging técnico limitado. A função de relato não escreve novos eventos, e suas exceções são contidas. A instrumentação comercial é de melhor esforço. Venda e baixa são registradas após a confirmação do serviço transacional. Replay gera evento próprio e não uma segunda venda. Falhas definitivas de validação geram rejeição. Resultado incerto ou falha de infraestrutura não é classificado como rejeição definitiva.

Uma falha de auditoria posterior ao commit não muda a resposta comercial nem a chave idempotente. A atomicidade entre transação comercial e auditoria durável ainda exige uma solução transacional ou Outbox. Eventos podem se perder neste protótipo. A política de negação preventiva para futuras ações administrativas obrigatórias depende de aprovação e persistência apropriada.

## Correção da sessão offline

A autenticação valida concessão, vínculo, tempo, revogação e inatividade por `AuthenticateSession`. A autorização verifica separadamente a permissão solicitada. Uma sessão somente de escrita pode autenticar e executar a operação de escrita concedida. A API comercial continua rejeitando sessões e concessões offline.

## Modelo de ameaças e decisões

| Ameaça | Controle e limite |
| --- | --- |
| Falsificação de ator | Identidade somente de principal validado ou prova local concluída. Headers de identidade são ignorados. |
| Injeção em logs | Catálogo fechado, IDs tipados, limites e metadados numéricos permitidos. |
| Alteração, remoção intermediária, reordenação | Verificação de hash, sequência e elo anterior. |
| Truncamento e reescrita completa | Exigem checkpoint externo autenticado para detecção confiável. |
| Exposição de segredos | Minimização, pseudonimização e verificação de logs e exportações sintéticas. |
| Saturação | Limites de memória e concorrência, falha observável sem recursão. |
| Desconexão | Escrita local independente da Cloud. Eventos ainda podem ser perdidos ao reiniciar. |

São fatos da implementação a cadeia local, os limites e a instrumentação descrita. A retenção de produção, o meio durável, a assinatura de checkpoints, as garantias contra administradores locais e o tratamento obrigatório de falhas administrativas seguem pendentes. As permissões `audit.read`, `audit.export`, `audit.integrity.verify` e `audit.retention.manage` estão reservadas sem concessão ou endpoint administrativo.

## Retenção proposta e evolução

Separar classes de autenticação, autorização, administração, integridade e operações comerciais. Logs técnicos e telemetria devem ter políticas próprias. A duração depende de requisitos contratuais, legais, operacionais e de privacidade a serem aprovados. O limite experimental de 24 horas controla capacidade em memória e não constitui prazo legal.

A persistência futura precisa de controle de acesso, segregação real por empresa, proteção de chaves, política de retenção e checkpoints independentes. A sincronização futura deverá preservar IDs, sequência, hashes e confirmação de recebimento, com deduplicação e tratamento de lacunas. Não há sincronização comercial ou de auditoria nesta fase.

## Evidência de homologação

A [homologação do commit 7b3dcff](https://github.com/DouglasKerkhoven/Junina/actions/runs/52613708549) verificou 65 eventos em três fluxos e aprovou os seis cenários de auditoria. O [Backend CI desse commit](https://github.com/DouglasKerkhoven/Junina/actions/runs/52613708418) aprovou 153 testes e apontou uma vulnerabilidade alta na dependência criptográfica transitiva. A revisão posterior fixa a versão corrigida e adiciona a verificação de severidade ao CI.
