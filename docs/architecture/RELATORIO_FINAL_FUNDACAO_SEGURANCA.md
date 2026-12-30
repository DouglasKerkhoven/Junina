# Relatório final da fundação de segurança

## Parecer

A fundação pode ser avaliada no escopo experimental após a conclusão dos workflows do SHA entregue. O aceite manual permanece pendente. A arquitetura atual exige tratamentos adicionais para produção, em especial isolamento multiempresa, persistência segura, gestão de segredos e auditoria transacional.

## Arquitetura e controles

A API valida JWT humano e técnico com audiências separadas. As políticas de permissão são explícitas e o resolvedor nega em falha. O frontend Blazor Server usa OIDC com PKCE e guarda tokens no servidor. O Edge experimental valida concessões assinadas, prova local, prazo, escopo, versão e revogações conhecidas. O armazenamento offline e a auditoria são voláteis. A API comercial usa transação e idempotência vinculada à identidade.

## Evidências e cobertura

A matriz de rastreabilidade identifica componentes e testes. O modelo STRIDE e a matriz de riscos registram fronteiras e limitações. O pipeline de homologação mantém as suítes específicas e produz resultados sanitizados. Consulte o SHA e as execuções entregues no relatório da revisão. Testes locais Release em cópias sintéticas tiveram 160 aprovações no backend e 58 no frontend, sem falhas. O SDK local foi 11.0.101 com alvo net10.0. A auditoria NuGet local não foi executada por falta de acesso ao feed, ficando a cargo do CI.

## Análises

A auditoria Python identificou PYSEC-2026-2275 em requests 2.32.5. O laboratório passou a usar 2.33.0 conforme o advisory publicado em https://osv.dev/vulnerability/PYSEC-2026-2275. O CI deve confirmar a correção.

Os workflows consultam advisories NuGet para dependências diretas e transitivas e reprovam severidades alta e crítica. O laboratório audita as dependências Python com pip-audit e gera inventário dos pacotes e imagens usadas. O scanner de segredos verifica formatos conhecidos em arquivos rastreados no HEAD e os logs do laboratório são verificados separadamente. A análise não cobre todo o histórico Git, formatos arbitrários, imagens por CVE nem configuração de produção. Avaliar scanner de imagens e análise estática adicional antes da produção.

## Limitações e decisões

A validade máxima configurável de 72 horas não comprova autonomia real por esse período. Revogações ainda não recebidas permanecem desconhecidas. A prova RSA sintética não equivale a WebAuthn. Um administrador do host pode comprometer memória, relógio, chaves e snapshots. Reiniciar o Edge perde a confiança local. A cadeia SHA-256 isolada não constitui armazenamento imutável.

A rota PATCH legada de baixa não oferece idempotência equivalente ao POST de vendas. A auditoria após commit é de melhor esforço e pode perder eventos por falha ou saturação. O teste de saturação confirma que a negação de acesso continua válida e a falha de auditoria é observável. É necessário limitar tráfego e manter um canal durável independente.

## Dependências para o próximo ciclo

Definir responsáveis e critérios para isolamento multiempresa, registro de dispositivos, concessões persistentes, provedor de identidade e ciclo de credenciais. Projetar armazenamento offline protegido, relógio confiável e checkpoints externos. Planejar outbox transacional, retenção e LGPD, recuperação de desastre e validação autorizada do banco operacional. Avaliar private_key_jwt ou mTLS para máquinas.

## Aceite

O checklist de aceite distingue evidência automatizada e revisão manual. Não houve deploy, merge, acesso a banco operacional, criação ou aplicação de migration nova. A próxima fase comercial exige autorização explícita.
