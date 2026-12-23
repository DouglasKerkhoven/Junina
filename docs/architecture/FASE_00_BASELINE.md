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

**Resultado real:** restore, build e testes não foram executados. A tentativa de clone local falhou com “Could not resolve host: github.com”; sem fontes locais, não foi possível executar dotnet restore/build/test. Nenhum teste está marcado como aprovado. Também não foi possível determinar se havia erros de build preexistentes, nem verificar compatibilidade binária de todas as dependências em execução. As versões Microsoft e Swashbuckle escolhidas têm metadata NuGet compatível com .NET 10; isso não substitui compilação. Os testes adicionados precisam de restore/build e execução em runner com NuGet acessível.

## 6. Limitações e riscos pendentes

- API continua sem autenticação/autorização e deve permanecer fora de rede pública até contenção externa.
- AutoMapper 14 tem advisories altos; falta decisão de licença/remoção/atualização e validação.
- Restore/build/test não executados por DNS/rede indisponível para clone.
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

Os Dockerfiles continuam usando imagens mcr.microsoft.com/dotnet/aspnet:10.0 e sdk:10.0. A validação de containers não faz parte dos jobs .NET e não foi executada. Separadamente, é possível testar cada imagem com docker build -f Dockerfile . no diretório raiz do respetivo repositório: os Dockerfiles usam imagens públicas do MCR e não requerem secrets. Esse ensaio não foi feito nesta fase e não deve ser confundido com resultado de CI.

As execuções observadas validam restore/build/test nos commits listados, mas não verificam segurança em produção, comportamento fiscal, acesso ao banco real ou estado de alterações locais. Este ambiente não possui clone Git local; git status de worktrees locais continua indisponível. Os testes backend usam SQLite em memória e não acessam itens.db, itens.db-wal ou itens.db-shm.

## Referências anteriores

A preparação desta fase considerou AUDITORIA_BACKEND.md, AUDITORIA_FRONTEND.md, MAPA_FUNCIONALIDADES.md, RISCOS_TECNICOS.md, ROADMAP_IMPLEMENTACAO.md e ARQUITETURA_PROPOSTA.md.
