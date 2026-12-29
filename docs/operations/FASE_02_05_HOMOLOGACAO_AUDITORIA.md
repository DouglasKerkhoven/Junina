# Homologação da auditoria — Fase 2.0.5

## Evidências

O workflow Backend CI restaura a solução, analisa dependências NuGet transitivas, compila em Release e executa a suíte. O workflow OIDC homologation preserva os testes de login, autorização, Edge, navegador, OIDC e desconexão. A etapa de auditoria executa operações sintéticas pela API e verifica os arquivos temporários dos três componentes.

A coleta usa acesso Docker ao projeto descartável. O script recria apenas a API desse projeto para habilitar a exportação de laboratório. Nenhum endpoint disponibiliza eventos. Os arquivos NDJSON são copiados para diretório temporário exclusivo e removidos após verificação. O artefato publicado contém somente resultados e contagens sanitizadas.

A verificação independente confere hashes, sequência e correlação. Cópias sintéticas alteradas, reordenadas, duplicadas ou truncadas são rejeitadas com o cabeçalho esperado. O cabeçalho usado no teste vem do próprio conjunto original. Ele não representa um checkpoint externo autenticado de produção.

A homologação também verifica venda confirmada, replay, rejeição, baixa legada, item criado, atualizado e desativado, identidade anônima em token inválido e ausência de credenciais nos registros. A auditoria offline confere eventos gerados durante a desconexão real e na reconexão.

## Testes automatizados

`SecurityAuditTests` cobre validação, privacidade, correlação, adulteração, concorrência, limites, falhas e idempotência comercial. `OfflineSessionPolicyTests` utiliza autenticação HTTP de teste para sessões de leitura e de escrita. A suíte anterior permanece ativa.

A evidência quantitativa definitiva deve ser consultada nos workflows do commit final. Resultados do frontend são reutilizados somente para o SHA fixado, quando o frontend permanece inalterado.

## Execução observada

No commit `7b3dcfff77a88a6b50a98919e26bcdc0a7a577bc`, o [Backend CI](https://github.com/DouglasKerkhoven/Junina/actions/runs/52613708418) aprovou 153 testes. A análise identificou GHSA-jhxf-6qff-p2jg nos projetos offline. A versão transitiva de Microsoft.Bcl.Cryptography foi fixada em 10.0.16 na revisão seguinte, que também passou a reprovar vulnerabilidades de severidade alta ou crítica.

A [homologação OIDC](https://github.com/DouglasKerkhoven/Junina/actions/runs/52613708549) desse commit aprovou 6 cenários de auditoria, 40 offline, 15 OIDC, 9 Edge, 11 de autorização, 15 Playwright e 2 smoke. Foram verificados 27 eventos da API, 12 da Cloud e 26 do Edge. As três cadeias passaram na verificação independente. A cópia adulterada e as variações de sequência foram recusadas. As quatro verificações de segredos passaram.

O [Frontend CI](https://github.com/DouglasKerkhoven/Junina_Front/actions/runs/52532685610) aprovou 48 testes no SHA fixado `835cd533fc7fd28578564f7e62374ce64bd5ee41`. O frontend permaneceu inalterado nesta fase.
