# Fase 2.0.1-H — Homologação OIDC

## Estado e escopo

O ambiente usa Keycloak exclusivamente para homologação. A escolha comercial do provedor permanece pendente. A execução local encontrou Docker CLI disponível e daemon Docker Desktop indisponível. A homologação real é executada pelo workflow OIDC homologation em runner Linux descartável. O CI comum cobre regressão, mas sozinho não comprova login OIDC.

A API exige JWT com tipo de acesso RFC 9068, assinatura válida, emissor, audiência e expiração. A audiência deve identificar a API. O provedor escolhido futuramente precisa oferecer um perfil de token de acesso compatível. A autenticação não concede permissões por tenant ou função. Manter a API restrita até a fase de autorização.

## Arquitetura

O Compose cria projeto, rede e volumes exclusivos com identificador aleatório. Keycloak 26.6.4 usa armazenamento descartável. API e frontend usam imagens .NET SDK 10.0.405 e runtime 10.0.16. O SQLite sintético é criado pelo serviço seed no volume exclusivo. O frontend acessa a API por HTTPS na rede interna. O emissor usa https://id.junina.test:8443 e a API e o frontend confiam na CA temporária.

As portas 7443, 7444 e 8443 são publicadas apenas em 127.0.0.1. A CA e a chave de servidor são geradas a cada preparação. O navegador Chromium usa uma base NSS exclusiva com essa CA. A verificação TLS permanece ativa. Não instalar a CA na máquina de trabalho de forma permanente.

## Preparação em Linux

Requisitos para o procedimento reproduzível são Docker Engine com Compose, Git, Python 3 com venv, OpenSSL, libnss3-tools e acesso aos registries e ao NuGet. Os dois repositórios devem estar nas branches indicadas. O workflow fixa o commit do frontend usado na homologação. Para execução local, usar esse mesmo commit do frontend.

1. A partir da raiz do backend, executar `python3 homologation/prepare.py --frontend ../Junina_Front`. A preparação recusa uma pasta de trabalho existente e portas ocupadas. Os contextos são montados por lista de arquivos de código e assets. Bancos e sidecars são excluídos. A publicação usa a propriedade JuninaHomologationBuild para não copiar itens.db.
2. Instalar Playwright e requests no venv em homologation/.work e instalar Chromium e suas dependências. O workflow contém os comandos completos. Criar a base NSS isolada e importar apenas a CA gerada conforme o workflow. Definir HOME para homologation/.work/browser-home e PLAYWRIGHT_BROWSERS_PATH para homologation/.work/pw-browsers ao executar os testes.
3. Executar `docker compose --env-file homologation/.work/runtime.env -f homologation/compose.yml up -d --build`.
4. Executar `homologation/.work/venv/bin/python homologation/oidc_tests.py` e depois `homologation/.work/venv/bin/python homologation/browser_tests.py`. Aplicar as variáveis de ambiente do passo 2. Os scripts resolvem o nome de teste localmente no processo e no Chromium. Não desabilitam validação TLS.
5. Encerrar com `python3 homologation/cleanup.py`. O script confere o marcador e o identificador exclusivo, remove somente o projeto Compose correspondente, seus volumes e a pasta gerada. Se a preparação falhar antes de gravar runtime.env, revisar manualmente a pasta indicada antes de removê-la.

## Keycloak e isolamento

A preparação gera os realms junina-homolog e junina-other para teste de emissor. Cria cliente confidencial do frontend, cliente público de prova com PKCE S256 e cliente de máquina para verificações. Todos os redirect URIs são explícitos. Password Grant está desabilitado. O escopo junina-api adiciona a audiência da API, inclusive ao ID token de prova para testar a rejeição pelo tipo. Dois operadores fictícios são criados com senhas aleatórias. Credenciais ficam em .work ignorado pelo Git e devem ser descartadas na limpeza.

O serviço seed recusa sobrescrever um banco existente. A API recebe ConnectionStrings__Junina apontando exclusivamente ao volume sintético. O comportamento legado continua disponível quando a conexão não é configurada. O contexto de build não contém SQLite versionado.

## Verificações e evidências

O script OIDC verifica descoberta, JWKS, código com PKCE, tokens de acesso, ID token com audiência da API, emissor e audiência incorretos, assinatura adulterada, token malformado, expiração, rotação de chave e indisponibilidade com cache quente e frio. O script de navegador verifica login, cookie, itens, venda, relatório, armazenamento, sessões simultâneas, troca de usuário, logout em outra aba, expiração e reenvio idempotente, reinício e indisponibilidade.

Os resultados sanitizados são gravados em arquivos JSON de status em .work e publicados como artefato do workflow. Nenhum token, senha ou conteúdo de sessão deve ser anexado. A execução efetiva e as limitações devem ser conferidas no run correspondente ao commit.

## Limitações e riscos

Logout encerra a sessão local. O SSO do Keycloak pode continuar ativo. Um token já emitido pode continuar válido até expirar, inclusive quando o provedor está indisponível. O cache de metadados da API pode aceitar tokens já conhecidos durante uma interrupção. Uma instância fria precisa obter as chaves confiáveis. Sessões em memória são locais ao processo. Autorização por tenant, revogação distribuída, refresh automático e alta disponibilidade permanecem fora do escopo.

A listagem de migrations no CI usa `--no-connect`. Nenhuma migration é aplicada a banco operacional. A aprovação integral depende de execução real dos testes de homologação e revisão das evidências.
