# FASE 00 — Contenção e baseline

Data da revisão: 23/12/2026 (UTC). Escopo: DouglasKerkhoven/Junina e DouglasKerkhoven/Junina_Front. Esta fase atualiza o runtime e cria testes/documentação, sem alterar regras comerciais, migrations, dados, autenticação, licenciamento, multi-tenant ou fiscal.

## 1. Situação inicial

| Repositório | Branch base | Commit base | Situação remota |
|---|---|---|---|
| Junina (backend) | main | 0a6608431c5826e3ae45399ad9ad039fd5385c12 | projeto ASP.NET Core net9.0, EF Core 9.0.5 + SQLite, sem testes |
| Junina_Front | main | 1cafb42ad6827ddd1419791109790ec9c2340821 | Razor Components Interactive Server net9.0, sem testes |

Criada a branch feature/fase-00-baseline em ambos os repositórios. main não foi atualizado. Este ambiente não tinha checkout local dos repositórios; portanto não foi possível executar git status para inspecionar alterações locais não commitadas. O estado registrado é o das refs remotas e commits listados acima. Também não foi possível verificar working trees de desenvolvedor fora deste ambiente.

SDK instalado: .NET SDK 10.0.402. dotnet --info reportou runtimes .NET 10.0.16 e ASP.NET Core 10.0.13, além de runtimes .NET 9.0.21. O runtime local não substitui validação de build.

## 2. Segurança e contenção

A API expõe sem autenticação observada:

- POST /api/item
- GET /api/item e GET /api/item/id/{id}
- DELETE /api/item/id/{id}
- PATCH /api/item/id/{id} e PATCH /api/item/baixa
- GET /api/vendas e GET /api/vendas/inicio/{inicio}/fim/{fim}

Program.cs contém UseAuthorization, mas não registra autenticação; os controllers não usam [Authorize]. A API precisa ser tratada como pública para qualquer cliente que consiga alcançá-la. A exposição real de rede/produção não foi consultada.

Medidas imediatas recomendadas para operador de infraestrutura: não publicar porta da API diretamente na internet; restringir ingress por rede privada, firewall ou allowlist; permitir escrita somente por gateway controlado; revisar logs e cópias de dados; planejar autenticação antes de exposição pública. Nenhuma regra de contenção foi aplicada à infraestrutura nesta fase porque não houve acesso autorizado ao ambiente de produção e não foi feito deploy. Os endpoints e a lógica comercial permaneceram inalterados.

## 3. Banco e backup

Arquivos observados no repositório backend, diretório raiz:

- itens.db — banco SQLite usado por Program.cs em Data Source=itens.db e incluído/copiado pelo csproj.
- itens.db-shm e itens.db-wal — arquivos sidecar SQLite versionados.
- Manifest/docker-compose.yml declara bind mount ./Junina/itens.db:/app/itens.db, relativo a Manifest; esse caminho não coincide com o arquivo raiz neste repositório independente.

Não houve acesso ao conteúdo do banco, backup, escrita, migração ou exclusão. Não foi possível criar/verificar um backup: a cópia local não estava disponível, e a conexão GitHub usada nesta auditoria não entrega esse arquivo binário. Portanto não se afirma que exista backup íntegro.

### Procedimento de backup a executar em ambiente autorizado

Executar pelo operador do banco, com SQLite CLI instalado, identificando primeiro o arquivo ativo e coordenando uma janela sem escritores. Não copiar somente itens.db enquanto a aplicação estiver escrevendo em WAL.

1. Criar diretório de backup protegido e não versionado, fora da pasta publicada da aplicação.
2. Usar a API de backup do SQLite para gerar um arquivo consistente:
   PowerShell: sqlite3.exe .\itens.db ".backup '.\backups\itens-AAAA-MM-DD-HHMM.db'"
3. Verificar integridade: sqlite3.exe .\backups\itens-AAAA-MM-DD-HHMM.db "PRAGMA integrity_check;" deve retornar exatamente ok.
4. Registrar SHA-256 do backup com Get-FileHash -Algorithm SHA256 e guardar resultado junto a data, responsável e origem.
5. Fazer ensaio de restauração em diretório isolado, executar novamente PRAGMA integrity_check e comparar contagens funcionais sem abrir o arquivo de produção para escrita.
6. Proteger o backup com controle de acesso e retenção definida. Não colocar cópia em Git.

Até essa execução, backup e integridade ficam pendentes. Não usar migrations ou EnsureCreated contra banco de produção como parte da verificação.

## 4. Alterações desta fase

Commits separados por intenção, somente na branch feature/fase-00-baseline:

### Backend — Junina

1. 641ed9b4d5cb3bdffeb2158de1dbb7444d5704a5 — TargetFramework net10.0, Docker SDK/runtime 10.0, EF Core/SQLite/Tools e Microsoft.AspNetCore.OpenApi 10.0.16.
2. d22aa00408bdcce5754387b5cd50e6461be0c0a2 — projeto Junina.Tests em net10.0, SQLite em memória e seis testes de caracterização; projeto incluído na solução.
3. 123cc581d535bed139ab5d14ecacedc7b3560a1c — Swashbuckle.AspNetCore 10.3.1.

### Frontend — Junina_Front

1. 3c432fb49e382a4de85339e9d862184e4b108634 — TargetFramework net10.0 e imagens Docker SDK/runtime 10.0.

Não foram alteradas migrations, entidades, regras comerciais, itens.db, sidecars, configuração de produção nem rotas. Não houve deploy nem merge.

Pacotes backend após atualização: EF Core, SQLite, Tools e ASP.NET Core OpenAPI 10.0.16; Swashbuckle 10.3.1. AutoMapper 14.0.0 e MediatR 12.5.0 permaneceram sem mudança: MediatR 12.5.0 publica assets .NET 6/.NET Standard 2.0 compatíveis com consumo em .NET 10; AutoMapper 14 declara asset .NET 8, compatível pelo target framework, mas tem advisory de alta severidade (GHSA-rvv3-g6hj-g44x / CVE-2026-32933 e GHSA-6vhm-j9h7-f9gh). O perfil de mapeamento está vazio e não foram achados consumidores. A atualização não foi feita às cegas porque versões posteriores requerem análise de licença para uso comercial e teste de regressão. Isso permanece bloqueador de segurança/dependência. Fontes: [NuGet EF Core 10.0.16](https://www.nuget.org/packages/Microsoft.EntityFrameworkCore/10.0.16), [NuGet SQLite 10.0.16](https://www.nuget.org/packages/Microsoft.EntityFrameworkCore.Sqlite/10.0.16), [NuGet OpenAPI 10.0.16](https://www.nuget.org/packages/Microsoft.AspNetCore.OpenApi/10.0.16), [NuGet Swashbuckle 10.3.1](https://www.nuget.org/packages/Swashbuckle.AspNetCore/10.3.1), [advisory AutoMapper](https://github.com/advisories/GHSA-rvv3-g6hj-g44x), [segundo advisory](https://github.com/advisories/GHSA-6vhm-j9h7-f9gh).

## 5. Testes adicionados e resultado

Criado Junina.Tests/InventoryAndSalesCharacterizationTests.cs com seis casos em SQLite em memória; o arquivo de produção não é usado:

1. cadastro persiste descrição, preço e quantidade;
2. edição persiste campos alterados;
3. consulta lista itens e quantidades;
4. baixa reduz o estoque solicitado;
5. registro gera venda com item, quantidade, valor e FormaId;
6. relatório respeita intervalo de datas.

Comando previsto: dotnet test curitibano.microservico.junina.sln --configuration Release.

**Resultado inicial local:** restore, build e testes não foram executados naquela tentativa porque o clone local falhou com “Could not resolve host: github.com”. A validação posterior pelo GitHub Actions está registrada na seção 8: backend com build e 6/6 testes aprovados; frontend com build aprovado. Essa evidência vale para os commits da execução CI citados e não representa execução local.

## 6. Limitações e riscos pendentes

- API continua sem autenticação/autorização e deve permanecer fora de rede pública até contenção externa.
- AutoMapper foi removido na Fase 0.2 após confirmar ausência de consumidores (seção 9.1); CI precisa validar os commits novos.
- Restore/build/test da Fase 0.1 passaram no CI; validação posterior à remoção de AutoMapper depende da nova execução.
- Backup não criado nem verificado porque o arquivo SQLite não estava disponível localmente.
- Dependências e APIs ainda não foram verificadas por compilação real; MediatR/AutoMapper não foram alterados.
- Compose ainda contém caminhos cruzados incompatíveis com os repositórios independentes.
- Testes cobrem handlers/repositórios e uso SQLite em memória, não autenticação, HTTP end-to-end, frontend ou banco existente.
- Não foi verificado estado de alterações locais de desenvolvedores; somente refs/commits remotos.
- Migrations, modelo de dados, segurança e estado fiscal permanecem como antes.

## 7. Rollback

Nenhum banco ou migration foi modificado, então rollback desta fase não exige operação de schema ou restauração de dados.

Enquanto não houver merge, preservar main e reverter apenas commits na branch da feature, em ordem inversa e com revisão:
- Backend: reverter primeiro o commit de documentação desta fase, depois 123cc581d535bed139ab5d14ecacedc7b3560a1c, d22aa00408bdcce5754387b5cd50e6461be0c0a2 e 641ed9b4d5cb3bdffeb2158de1dbb7444d5704a5, conforme o escopo a desfazer.
- Frontend: reverter 3c432fb49e382a4de85339e9d862184e4b108634.
- Não usar reset forçado nem apontar branch para main. Conferir diff/branch antes de qualquer reversão.
- Para restaurar arquivo SQLite num ensaio futuro, usar cópia validada em diretório isolado e manter produção fechada para escrita; não sobrescrever produção durante rollback de código.

## 8. Integração contínua

Foram adicionados workflows independentes em .github/workflows/ci.yml nos dois repositórios. A árvore dos branches não continha workflows anteriores; nenhum workflow existente foi sobrescrito.

### Eventos e configuração comum

- Push para feature/fase-00-baseline.
- Pull request com destino a main.
- Runner Ubuntu 24.04.
- SDK .NET 10 configurado por actions/setup-dotnet@v6 com 10.0.x.
- actions/checkout@v7 com persist-credentials: false.
- Cache de ~/.nuget/packages via actions/cache@v5, chave baseada nos arquivos csproj.
- permissions contém somente contents: read.
- concurrency cancela uma execução redundante do mesmo branch/PR.
- Sem secrets, credenciais pessoais, publicação de pacotes/imagens, deploy ou migrations.

### Backend — Junina

A solução curitibano.microservico.junina.sln inclui a API e Junina.Tests. O workflow executa:

1. dotnet restore curitibano.microservico.junina.sln
2. dotnet build curitibano.microservico.junina.sln --configuration Release --no-restore
3. dotnet test curitibano.microservico.junina.sln --configuration Release --no-build --logger "trx;LogFileName=Junina.Tests.trx" --results-directory TestResults

Um passo Python lê os arquivos TRX e escreve contagens de total, aprovados, falhos e não executados em GITHUB_STEP_SUMMARY. A falha do comando dotnet test mantém a execução como falha; o resumo não altera o resultado.

Execução observada:
- Primeira execução, após adicionar o workflow: [51356104452](https://github.com/DouglasKerkhoven/Junina/actions/runs/51356104452) falhou no build. Os arquivos de Junina.Tests estavam sendo incluídos pelo glob padrão do projeto Web.
- Corrigido em c55fd321d66300e78d386d5f2932b06e0d822eaf com Compile Remove de Junina.Tests/**/*.cs no projeto da API.
- Nova execução: [51356402182](https://github.com/DouglasKerkhoven/Junina/actions/runs/51356402182) concluiu com sucesso. Restore e build Release passaram; foram executados 6 testes, com 6 aprovados, 0 falhos e 0 ignorados.

### Frontend — Junina_Front

Foi identificada a solução existente curitibano.blazor.junino.sln, com o projeto curitibano.blazor.junino.csproj. O workflow executa:

1. dotnet restore curitibano.blazor.junino.sln
2. dotnet build curitibano.blazor.junino.sln --configuration Release --no-restore

A execução [51356123279](https://github.com/DouglasKerkhoven/Junina_Front/actions/runs/51356123279) concluiu com sucesso: restore e build Release passaram. A árvore do frontend não contém projeto de testes; nenhum teste fictício foi adicionado e, portanto, nenhum teste frontend foi executado.

### Docker e limitações

Os Dockerfiles continuam usando imagens mcr.microsoft.com/dotnet/aspnet:10.0 e sdk:10.0. A validação de containers não faz parte dos jobs .NET e não foi executada. A construção ainda não foi executada. Embora as imagens base sejam públicas, o Dockerfile do backend usa o contexto e copia a árvore do repositório, que inclui arquivos SQLite sem confirmação de serem cópias não produtivas. Para respeitar a restrição de não acessar SQLite de produção, não foi executado docker build até existir contexto comprovadamente isolado e sem dados ativos.

As execuções observadas validam restore/build/test nos commits listados, mas não verificam segurança em produção, comportamento fiscal, acesso ao banco real ou estado de alterações locais. Este ambiente não possui clone Git local; git status de worktrees locais continua indisponível. Os testes backend usam SQLite em memória e não acessam itens.db, itens.db-wal ou itens.db-shm.

## Referências anteriores

A preparação desta fase considerou AUDITORIA_BACKEND.md, AUDITORIA_FRONTEND.md, MAPA_FUNCIONALIDADES.md, RISCOS_TECNICOS.md, ROADMAP_IMPLEMENTACAO.md e ARQUITETURA_PROPOSTA.md.


## 9. Fase 0.2 — segurança e integridade operacional

Esta seção registra auditorias e alterações feitas na branch `feature/fase-00-baseline`. Nenhuma regra comercial, migration, configuração de produção ou dado SQLite foi alterado. A Fase 0.2 permanece pendente de evidência operacional de contenção e backup.

### 9.1 Dependências

**AutoMapper 14.0.0:** buscas no código encontraram apenas o `MappingProfile` vazio, o `using`, a criação de `MapperConfiguration` e o registro de `IMapper` em `Program.cs`. Não foram encontrados consumidores `IMapper`, chamadas de mapeamento, perfis com regras ou referências em controllers/serviços/testes. O pacote foi removido do csproj, o registro foi removido e o perfil vazio foi excluído. Não foi introduzida dependência substituta. A versão 14.0.0 está abaixo da versão corrigida 15.1.4 para advisories de alta severidade por recursão não limitada (stack exhaustion/DoS): [GHSA-gpwp-5797-mjff](https://github.com/advisories/GHSA-gpwp-5797-mjff) e [GHSA-6vhm-j9h7-f9gh](https://github.com/advisories/GHSA-6vhm-j9h7-f9gh). As versões posteriores têm termos de licença comercial que exigem avaliação para o produto SaaS; a remoção foi preferida por não existir uso real. [Contrato de licença Lucky Penny](https://luckypennysoftware.com/license).

**MediatR 12.5.0:** uso efetivo confirmado em tipos `IRequest` e `IRequestHandler` nos comandos/handlers de item, injeção de `IMediator` no controller e registro por assembly em `Program.cs`. Mantido sem atualização para evitar migração de API/licença sem necessidade. O NuGet lista a licença Apache-2.0 e assets .NET 6/.NET Standard 2.0 compatíveis com consumo em .NET 10. A alteração de pacote não foi feita nesta fase. [MediatR 12.5.0 no NuGet](https://www.nuget.org/packages/MediatR/12.5.0). Consultar novamente advisories no ciclo de release; esta seção não substitui monitoramento automatizado.

**Demais referências NuGet do backend:** Microsoft.AspNetCore.OpenApi, EntityFrameworkCore, EntityFrameworkCore.Sqlite e Tools 10.0.16; Swashbuckle.AspNetCore 10.3.1; Junina.Tests usa Microsoft.NET.Test.Sdk 18.13.0, EFCore.Sqlite 10.0.16, xunit 2.9.3 e xunit.runner.visualstudio 4.0.2. O frontend não declara PackageReference explícita. Nenhuma outra dependência foi atualizada nesta fase. Restore/build posteriores devem confirmar resolução efetiva e avisos NuGet atuais.

### 9.2 Contenção da API — checklist operacional

A API não registra autenticação; `UseAuthorization` sozinho não protege endpoints e nenhum controller observado usa `[Authorize]`. Operações expostas no código: leitura `GET /api/item`, `GET /api/item/id/{id}`, `GET /api/vendas`, `GET /api/vendas/inicio/{inicio}/fim/{fim}`; escrita `POST /api/item`, `PATCH /api/item/id/{id}`, `PATCH /api/item/baixa`, `DELETE /api/item/id/{id}`. Portanto, tratar como publicamente acessível para todo cliente com conectividade até comprovar o contrário.

- [ ] Inventariar clientes/consumidores, origens, DNS, ingress, proxy/LB, firewall, security groups e portas do host no ambiente real; registrar evidências antes de qualquer mudança. Nenhum ambiente produtivo foi consultado nesta fase.
- [ ] Confirmar que a API não está publicada diretamente à internet. Compose do repositório publica `5000:80`; Docker normalmente liga sem IP específico em todas as interfaces, mas firewall/topologia real não foi verificada.
- [ ] Após mapear consumidores, restringir a porta da API a rede privada e origens explicitamente aprovadas; negar tráfego público não confiável. Não aplicar bloqueio antes de confirmar dependências.
- [ ] Manter apenas proxy/gateway controlado como ingresso externo; permitir tráfego do gateway para a API pela rede interna. Restringir probes/health checks às origens necessárias.
- [ ] Terminar TLS no edge confiável e proteger também o trecho interno conforme a política de infraestrutura.
- [ ] Rever logs e alertas para chamadas de escrita, erros e acessos inesperados. Não registrar tokens, segredos ou payloads sensíveis.
- [ ] Validar a contenção após a mudança com teste de alcançabilidade externo autorizado e teste de consumo interno; salvar horário, origem, destino e resultado.
- [ ] Planejar autenticação e autorização definitivas antes de exposição pública. CORS não substitui autenticação.

CORS: a API não configura CORS no backend. O frontend contém policy para `https://localhost:7000` permitindo métodos e headers quaisquer. O frontend é Blazor Interactive Server e a chamada ao backend é server-to-server; essa policy não limita acesso direto à API. Se endpoints forem chamados por browser, definir origens reais mínimas depois de identificar consumidores. Não foi encontrada configuração de ingress/proxy em nenhum dos dois repositórios. Exposição real, rede e firewall permanecem desconhecidos. Nenhuma contenção foi aplicada e a API continua sem proteção efetiva no código.

### 9.3 SQLite — identificação e validação de backup

Localização esperada no código: `Data Source=itens.db` é caminho relativo ao diretório de trabalho do processo. O csproj copia `itens.db` para o output e o Dockerfile define o diretório de trabalho da aplicação como `/app`; no container, o destino esperado é `/app/itens.db`. A árvore do backend contém `itens.db`, `itens.db-wal` e `itens.db-shm` na raiz, mas isso não comprova que sejam a cópia ativa ou de produção. A origem de volume em Compose também não coincide com esse arquivo (ver seção 9.4). Não abrir, copiar, validar ou modificar esses arquivos para esta auditoria.

Procedimento somente para operador autorizado, após comprovar o caminho ativo e obter janela sem escritores:

1. Registrar ambiente, instância, processo/container, diretório de trabalho, configuração efetiva de Data Source, origem/destino do volume e horário. Identificar se WAL está ativo e localizar sidecars junto do banco.
2. Coordenar janela sem escritores com responsáveis pela aplicação; confirmar que não há processos gravando. Não confiar apenas em tamanho/data do arquivo nem copiar o arquivo principal isoladamente enquanto WAL pode ter transações recentes.
3. Usar SQLite CLI com API backup em destino protegido e exclusivo:
   `sqlite3.exe "C:\caminho\confirmado\itens.db" ".backup 'D:\backups\itens-AAAA-MM-DD-HHMM.db'"`
   O nome/diretório são exemplos, não caminhos existentes. Não executar até confirmar a origem correta. Para arquivo ativo em uso, preferir backup API do SQLite, que gera snapshot consistente.
4. Verificar: `sqlite3.exe "D:\backups\itens-AAAA-MM-DD-HHMM.db" "PRAGMA integrity_check;"`; registrar saída literal `ok`.
5. Calcular e registrar SHA-256, tamanho, data UTC, operador, origem e ferramenta:
   `Get-FileHash -LiteralPath "D:\backups\itens-AAAA-MM-DD-HHMM.db" -Algorithm SHA256`.
6. Restaurar uma cópia do backup para diretório isolado, nunca sobre a origem; executar `PRAGMA integrity_check;` na cópia restaurada e registrar evidências de abertura/consulta e resultado.
7. Guardar backup e evidências sob controle de acesso e retenção; não versionar nem anexar arquivo de dados ao Git.

**Estado nesta fase:** backup não criado, `integrity_check`, SHA-256 e teste de restauração não executados. O arquivo ativo não foi comprovado nem estava acessível por esta conexão GitHub. A pendência só fecha com evidências do operador e validação da restauração em ambiente isolado.

### 9.4 Diagnóstico do Docker Compose e proposta

O arquivo auditado é `Manifest/docker-compose.yml` no repositório backend. Considerando que caminhos de build e bind mounts são resolvidos em relação ao diretório do Compose:

- API: `context: ../Junina` e `dockerfile: Dockerfile` pressupõem um diretório irmão `Junina`. Em um clone independente chamado `Junina`, esse endereço seria o repositório atual (estrutura de checkout comum não garante esse nome/caminho).
- Frontend: `context: ./Junina_Front` pressupõe frontend dentro de `Manifest`, o que não corresponde a dois repositórios independentes clonados separadamente.
- Volume `./Junina/itens.db:/app/itens.db` também resolve dentro de `Manifest`; não corresponde ao arquivo `itens.db` na raiz backend observado nesta árvore. A origem pode ainda ser criada como diretório quando não existe; não montar até confirmar origem e tipo.
- API publica `5000:80` e frontend `5001:80` sem endereço host explícito; não restringe à loopback na declaração atual. A exposição do host real depende do Docker e firewall do ambiente.
- Ambos definem `ASPNETCORE_ENVIRONMENT=Development`. A API ouve porta 80 dentro do container.
- Front depende de `api`, mas não há garantia de prontidão. O frontend não configura `URL_JUNINA_API` no Compose. `localhost` dentro do container front aponta para o próprio front, não para API; a comunicação entre serviços deve usar DNS do serviço, como `http://api/`, após confirmar configuração efetiva do HttpClient.

Proposta para ambiente local de desenvolvimento (não aplicada): usar uma composição externa com estrutura explícita `workspace/Junina`, `workspace/Junina_Front` e `workspace/compose.yaml`; definir contexts `./Junina` e `./Junina_Front`, caminho Dockerfile em cada repositório e `URL_JUNINA_API=http://api/` para front. Para banco local, configurar um caminho persistente explícito e confirmado, com cópia de desenvolvimento identificada; nunca usar implicitamente a cópia versionada nem volume de produção. Restringir publicação de portas de desenvolvimento a `127.0.0.1`; em produção, manter API somente na rede interna e expor apenas gateway revisado. Adicionar healthcheck antes de depender da prontidão do serviço. Validar binds/caminhos com `docker compose config` em diretório temporário e sem segredos/dados reais.

Nenhum compose, Dockerfile, volume, porta ou ambiente foi alterado. A construção Docker não foi executada: o contexto atual do backend inclui `itens.db` e sidecars e não foi comprovado que não contenham dados de produção. Builds .NET no Actions não executam migrations nem abrem esses arquivos.

### 9.5 Validação automatizada após remoção

GitHub Actions backend, run [51358324054](https://github.com/DouglasKerkhoven/Junina/actions/runs/51358324054), executado no commit `8de2db0d2c00871c545424791700e463820cf9c3`: restore passou, build Release passou e os seis testes passaram (6 aprovados, 0 falhos, 0 ignorados). O build registrou dois warnings preexistentes: possível dereferência nula em `Application/AtualizarItem.cs:27` (CS8602) e variável `ex` não usada em `Controllers/ItemController.cs:31` (CS0168). Não houve alteração nos testes.

O build frontend da Fase 0.1 permaneceu aprovado no run [51356123279](https://github.com/DouglasKerkhoven/Junina_Front/actions/runs/51356123279); nenhum arquivo frontend foi alterado na Fase 0.2. Não existe projeto de testes frontend conhecido na árvore inspecionada.

Docker não foi construído, pelas razões da seção 9.4. Não houve acesso ao banco real nem operação de backup; contenção de rede ainda não foi aplicada ou comprovada. Logo, aprovação dos testes não fecha os bloqueios operacionais da Fase 0.2.

