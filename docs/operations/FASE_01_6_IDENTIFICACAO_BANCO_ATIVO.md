# Fase 1.6 — Identificação e validação operacional do banco SQLite ativo

## 1. Objetivo e escopo

Esta auditoria documenta como o backend configura o SQLite no código e quais arquivos de infraestrutura do repositório descrevem a publicação e o container. Ela não identifica o banco ativo de nenhum ambiente: isso depende de evidência do processo/container efetivamente implantado.

Referência examinada: branch `feature/fase-00-baseline`, HEAD `93ced4057ff512263248232d0041760b602f5858`.

Nenhum arquivo SQLite foi aberto, copiado, validado ou modificado durante esta auditoria. A presença de arquivos SQLite versionados no repositório não prova que sejam usados operacionalmente.

## 2. Arquivos e configurações analisados

- `Program.cs`
- `curitibano.microservico.junina.csproj`
- `appsettings.json` e `appsettings.Development.json`
- `Properties/launchSettings.json`
- `Dockerfile`
- `Manifest/docker-compose.yml`
- `.github/workflows/ci.yml`
- Inventário da raiz do repositório e diretórios `Manifest/`, `Properties/`, `Infra/`, `docs/` e `.github/workflows/`
- `docs/operations/FASE_01_5_PREPARACAO_SQLITE.md`

Não há `.dockerignore`, README de operação, manifest Kubernetes/Helm nem script de publicação separado no inventário da branch. O workflow de CI valida build, testes e migrations; não descreve nem confirma um ambiente implantado.

A API registra EF Core com a string literal `Data Source=itens.db` em `Program.cs`. Não usa `GetConnectionString` nem outra chave de configuração para esse DbContext. Os arquivos appsettings não contêm connection string. Portanto, no código examinado, a variável de ambiente/configuração não sobrescreve essa chamada de `UseSqlite`.

O caminho relativo é resolvido pelo SQLite em relação ao diretório de trabalho efetivo do processo. O código não define um caminho absoluto nem fixa `WorkingDirectory` para execução local. O valor em runtime só pode ser conhecido observando o processo do ambiente.

O csproj inclui `itens.db` como conteúdo e define `CopyToOutputDirectory=PreserveNewest`. Isso confirma que o build pode colocar uma cópia no output. O Dockerfile usa `WORKDIR /app` no estágio final, copia o diretório de publish para `/app` e inicia a DLL. Assim, sem mount efetivo, o caminho relativo da API apontaria para `/app/itens.db` no container. A imagem publicada e seu conteúdo não foram inspecionados.

A raiz do repositório contém itens versionados chamados `itens.db`, `itens.db-shm` e `itens.db-wal`. Foram observados apenas nomes no inventário Git; nenhum conteúdo foi consultado. Isso não comprova validade, consistência, atualidade ou uso operacional.

O Compose declara um serviço `api`, sem `deploy.replicas`, e um bind mount literal `./Junina/itens.db:/app/itens.db`. Também declara `ASPNETCORE_ENVIRONMENT=Development`. O arquivo não monta explicitamente `-wal` ou `-shm`. Os caminhos relativos e o alvo real do bind mount dependem da localização de execução do Compose e de eventual `--project-directory`; não são evidência de um mount ativo. O manifest não confirma quantas instâncias estão rodando.

## 3. Cenários de execução

| Cenário | Diretório de trabalho | Connection string | Caminho relativo | Caminho absoluto | Origem do arquivo | Persistência | Múltiplas instâncias | Risco operacional |
|---|---|---|---|---|---|---|---|---|
| `dotnet run` | Herdado/definido pelo processo de execução; não fixado no código | Literal em `Program.cs`: `Data Source=itens.db` | `itens.db` relativo ao CWD real | Não calculável sem observar CWD | Pode ser cópia de output ou arquivo no CWD; não confirmado | Não confirmada | Não aplicável ao modo local único; outras execuções podem usar outros arquivos | Executar de outro diretório pode abrir/criar arquivo diferente |
| Publicação fora de Docker | Definido pelo launcher, serviço ou operador; não fixado no código | Mesma literal | `itens.db` relativo ao CWD do processo publicado | Não calculável sem evidência do serviço/processo | O csproj copia conteúdo para output; arquivo efetivamente publicado e usado não confirmado | Não confirmada | Processos podem apontar para arquivos distintos ou concorrer no mesmo arquivo | Confundir arquivo publicado com banco operacional |
| Docker | `/app` configurado como WORKDIR na imagem | Mesma literal | `/app/itens.db`, salvo mudança no runtime | `/app/itens.db` para o container conforme Dockerfile; host path depende de mount | Publish da imagem e bind mount do Compose são as origens configuradas; qual está efetivo não confirmado | Mount declarado, mas host path e execução real não confirmados | Não confirmado no ambiente | Container recriado pode expor cópia da imagem ou mount diferente do esperado |
| Docker Compose | WORKDIR da imagem `/app`; Compose não configura outro | Mesma literal; Compose não define uma connection string de DB | `/app/itens.db`; host source é o bind literal `./Junina/itens.db` | Container: `/app/itens.db`; host absoluto não calculável sem comando e project directory usados | Host bind declarado; origem real não confirmada | Bind pode persistir no host se apontar para o arquivo correto; isso não foi confirmado | Arquivo Compose declara um serviço, sem réplicas; escala/instâncias reais não confirmadas | Mount pode apontar para caminho inesperado; WAL/SHM não são mounts declarados |
| Kubernetes/Helm | Não aplicável: não foram encontrados manifests | Sem configuração identificada | — | — | — | — | — | Implantação Kubernetes, se existir fora do repo, não foi auditada |

## 4. Matriz de evidências

| Item | Evidência | Origem | Status |
|---|---|---|---|
| String SQLite definida como `Data Source=itens.db` | Chamada literal `UseSqlite` no registro do DbContext | Código `Program.cs` | CONFIRMADO NO CÓDIGO |
| Appsettings não define conexão SQLite | As duas configurações contêm logging/hosts, sem `ConnectionStrings` | Código/configuração | CONFIRMADO NO CÓDIGO |
| Caminho relativo depende de CWD | A string não contém caminho absoluto e a API não configura base path | Código `Program.cs` | CONFIRMADO NO CÓDIGO |
| `itens.db` é copiado para output do projeto | Item Content com `CopyToOutputDirectory=PreserveNewest` | `.csproj` | CONFIRMADO NO CÓDIGO |
| O arquivo copiado é o usado em produção | Não há evidência do processo ou imagem implantada | Ambiente operacional | NÃO CONFIRMADO |
| Docker define WORKDIR `/app` | Instrução no estágio final da imagem | `Dockerfile` | CONFIRMADO NO CÓDIGO |
| Docker inicia a API pela DLL publicada | ENTRYPOINT usa `dotnet curitibano.microservico.junina.dll` | `Dockerfile` | CONFIRMADO NO CÓDIGO |
| Compose declara bind para `/app/itens.db` | Bind literal `./Junina/itens.db:/app/itens.db` | `Manifest/docker-compose.yml` | CONFIRMADO NO CÓDIGO |
| O bind está ativo e aponta para o banco operacional | Não foram fornecidos inspect/mounts do ambiente | Ambiente operacional | NÃO CONFIRMADO |
| Volume/mount persiste o arquivo correto | Compose declara bind, mas host path efetivo e arquivo não foram confirmados | Manifest vs. ambiente | NÃO CONFIRMADO |
| Compose monta WAL/SHM | Não há mounts explícitos desses sidecars no serviço | `Manifest/docker-compose.yml` | CONFIRMADO NO CÓDIGO |
| Quantidade real de instâncias | Não há evidência de execução; configuração não prova escala efetiva | Ambiente operacional | NÃO CONFIRMADO |
| Ambiente Kubernetes/Helm | Nenhum manifesto encontrado neste repositório | Inventário do repositório | NÃO APLICÁVEL |
| Backup operacional existente | Não foi fornecida evidência do ambiente/armazenamento | Ambiente operacional | NÃO CONFIRMADO |
| Restauração operacional validada | Não há evidência de ensaio com backup operacional | Ambiente operacional | NÃO CONFIRMADO |
| Arquivos SQLite versionados existem no repo | Inventário da raiz contém nomes `itens.db`, `itens.db-shm`, `itens.db-wal`; conteúdo não foi aberto | Repositório Git | CONFIRMADO NO CÓDIGO |

## 5. Procedimento de confirmação operacional

Um responsável autorizado deve executar estas consultas no host/cluster correto e guardar evidência sem anexar valores secretos:

1. Registrar ambiente, host, data, responsável e comando/plataforma usados para consultar.
2. Identificar container/processo e imagem (incluindo digest/tag). Não inferir produção apenas pelo nome `junina-api`.
3. Confirmar CWD real do processo e comando de inicialização. Comparar CWD com o `WORKDIR /app` da imagem.
4. Confirmar a configuração efetiva: no código desta revisão a string é literal e não há override via appsettings. Confirmar que a imagem em execução corresponde a esse HEAD/código e que não existe wrapper ou versão externa diferente. Não imprimir variáveis de ambiente em massa.
5. Confirmar path dentro do container/processo. Para Compose, resolver o bind source com o mesmo arquivo Compose, diretório de projeto e opções efetivamente usados. Conferir mount source/target no container.
6. Contar instâncias/containers e confirmar se compartilham o mesmo arquivo, arquivos locais independentes ou storage distribuído.
7. Identificar proprietário/responsável do arquivo e do storage.
8. Identificar backup existente, localização, data e hash por inventário/metadata do storage. Não assumir que o arquivo versionado do repositório seja esse backup.
9. Confirmar plano de restauração e, em janela aprovada, validar uma cópia isolada conforme procedimento operacional. Não executar migrations nem abrir o banco ativo com ferramenta nesta auditoria.

### Consultas seguras Docker/Compose

Os exemplos abaixo consultam configuração e metadata. Substitua IDs/serviço pelos identificados no ambiente. Evite publicar saída com paths internos sensíveis. Não use `docker inspect` para despejar o ambiente completo.

```sh
docker ps --filter name=junina-api --format '{{.ID}} {{.Names}} {{.Image}}'
docker inspect --format '{{.Config.WorkingDir}} {{json .Config.Entrypoint}} {{json .Config.Cmd}} {{.Image}}' <container-id>
docker inspect --format '{{json .Mounts}}' <container-id>
docker exec <container-id> pwd
docker exec <container-id> readlink -f /app/itens.db
docker exec <container-id> stat /app/itens.db /app/itens.db-wal /app/itens.db-shm
docker compose -f <compose-file-absolute> ps --services
docker compose -f <compose-file-absolute> ps -q api
```

`stat` confirma existência e metadata, não integridade SQLite nem que o arquivo já foi aberto pela aplicação. `readlink -f` resolve o nome no filesystem do container; comparar com o mount source é necessário para identificar origem. Comandos Compose devem usar as mesmas opções e `--project-directory` da implantação.

Para processo fora de Docker, consultar apenas metadata de serviço/CWD, sem imprimir ambiente nem argumentos potencialmente secretos:

```sh
systemctl show <service-name> -p WorkingDirectory -p FragmentPath
readlink -f /proc/<pid>/cwd
ps -p <pid> -o pid=,comm=
```

O comando de inicialização deve ser conferido pelo responsável na definição do serviço/imagem, redigindo argumentos e valores que possam conter segredos. Em Windows, confirmar CWD e configuração no serviço/Process Explorer equivalente; não há procedimento específico Windows confirmado neste repositório.

### Validação SQLite e backup

Não executar comandos SQLite ou `Junina.DatabaseTools` contra qualquer path até o responsável confirmar o arquivo ativo e autorizar o acesso. Quando houver caminho e autorização, `inspect`/`verify` usam conexão somente leitura; `restore-test` grava somente uma cópia temporária isolada, mas não é estritamente uma consulta sem escrita. A criação de backup também grava destino e está fora desta auditoria. O acompanhamento de WAL/SHM deve considerar os arquivos no diretório efetivo do banco e as conexões/escritores ativos; copiar apenas o arquivo principal não comprova backup consistente.

## 6. Riscos identificados

| Risco | Criticidade | Justificativa |
|---|---|---|
| Fazer backup do arquivo incorreto | crítica | O caminho relativo e a cópia versionada tornam possível selecionar um arquivo diferente do ativo; um backup válido do arquivo errado não protege dados operacionais. |
| Caminho relativo depende do working directory | alta | Uma mudança de launcher/CWD pode fazer a API abrir ou criar outro `itens.db`, sem mudar a string do código. |
| SQLite copiado durante build/publicação | alta | O projeto marca uma cópia de conteúdo para output. Sem confirmação de mount e origem, a aplicação pode iniciar sobre um snapshot publicado em vez do arquivo esperado. |
| Perda de dados ao recriar containers | alta | A persistência depende do bind source efetivo. Se ele não for o arquivo correto ou não estiver montado, alterações no filesystem do container podem desaparecer na recriação. |
| Ausência de volume persistente confirmado | alta | Há um bind configurado no Compose, mas nenhuma evidência de que esse Compose esteja ativo ou que o host source exista e seja persistente. |
| Múltiplas réplicas/instâncias com arquivos independentes | alta | A API usa SQLite local e não tem seleção de tenant/instância. Réplicas com filesystems distintos podem aceitar operações em bancos diferentes e divergir. A contagem real não foi fornecida. |
| Várias instâncias compartilhando um SQLite | alta | Compartilhamento por volume pode introduzir contenção e exige coordenação; o repo não comprova que o storage e o modo de operação são apropriados. |
| Inconsistência entre banco principal e WAL/SHM | alta | O Compose monta somente `itens.db`; não declara mounts de sidecars. O estado confirmado em WAL deve ser tratado como parte do banco ativo e validado com mecanismo SQLite consistente. |
| Ausência de restauração operacional comprovada | alta | Não há evidência de um backup ativo identificável nem de restauração validada em cópia isolada. |
| Compose resolve context/mount para caminhos inesperados | alta | Manifest guarda caminhos relativos e o diretório/opções usados na implantação não foram fornecidos. |
| Uso do ambiente Development no Compose | média | O manifest define `ASPNETCORE_ENVIRONMENT=Development`; não confirma o ambiente real nem política de publicação. Não altera por si só a string SQLite no código examinado. |
| Ausência de `.dockerignore` | média | `COPY . .` pode incluir conteúdo desnecessário no contexto/stage de build. A publicação final depende do conteúdo selecionado pelo SDK, mas não houve inspeção de imagem. |

## 7. Pendências do responsável pelo ambiente

- Identificar ambiente, host, responsável e serviço/container atual.
- Fornecer CWD, imagem/digest, comando de inicialização e configuração efetiva, com segredos removidos.
- Fornecer mounts/volumes efetivos e o path absoluto no host e no container.
- Informar número de instâncias e se o arquivo é compartilhado.
- Confirmar localização e política de persistência do banco e sidecars WAL/SHM.
- Identificar backup operacional e evidência de restauração.
- Autorizar separadamente qualquer inspeção SQLite ou operação que escreva cópia.

Sem essas evidências, o banco operacional continua **não identificado**.

## 8. Checklist de validação operacional

- [ ] Ambiente identificado.
- [ ] Processo/container identificado.
- [ ] Diretório de trabalho confirmado.
- [ ] Connection string efetiva confirmada.
- [ ] Caminho absoluto do banco confirmado.
- [ ] Volume persistente confirmado.
- [ ] Número de instâncias confirmado.
- [ ] Estratégia de compartilhamento confirmada.
- [ ] Responsável operacional identificado.
- [ ] Backup operacional identificado.
- [ ] Restauração validada.

## 9. Validação desta documentação

A alteração desta fase é somente documental. Não exige alteração de build, regras ou testes. O CI existente continua sendo a validação do HEAD; os comandos de migrations do workflow apenas listam/geram SQL e não aplicam migrations. Nenhuma ferramenta foi executada contra `itens.db` ou banco operacional.
