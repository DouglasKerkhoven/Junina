# Fase 2.0.6 — Homologação integrada de segurança

## Escopo

A fundação reúne autenticação humana OIDC/JWT, autorização explícita na API, identidade técnica Edge, concessões offline experimentais e auditoria em memória. O frontend é Blazor Server com componentes interativos. O navegador recebe cookie de sessão e o servidor mantém o access token em memória. A API usa SQLite neste laboratório.

Referências de partida

- Backend `f7a9431f0dcb552f8be428213af964bda39a1e8a`.
- Frontend `835cd533fc7fd28578564f7e62374ce64bd5ee41`.
- Frontend fixado na homologação desta fase `c9833408f833db26cac4f70293b7f0e170ed3819`.

## Correções

A edição de item agora confere o identificador da rota com o corpo e retorna 404 para item inexistente ou desativado. O handler trata a ausência antes de acessar propriedades. Os testes de JWT usam valores vazios nas propriedades de configuração não anuláveis. A edição no Blazor exige uma referência válida antes de renderizar o formulário.

API e frontend enviam cabeçalhos de proteção contra framing, sniffing e divulgação de referrer. Respostas da API e sessões autenticadas usam no-store. O frontend verifica a origem de WebSockets e aplica CSP limitada a frame-ancestors, base-uri e object-src. A política completa de scripts requer validação específica do Blazor e do provedor. HSTS é habilitado fora de desenvolvimento, sujeito às exclusões padrão do middleware.

## Evidência

Os testes locais Release foram executados em cópias sintéticas com SDK 11.0.101 e alvo net10.0, usando o cache NuGet local. Backend 160 aprovados, zero falhas. Frontend 58 aprovados, zero falhas. O restore local usou feed vazio e cache, com auditoria NuGet desabilitada somente nessa execução offline. A verificação de advisories depende do CI. Um aviso MSB3026 transitório de cópia apareceu no build incremental local do backend. Os três avisos de nulabilidade investigados foram eliminados.

O workflow de homologação executa as suítes OIDC, autorização, Edge, navegador, offline e auditoria no laboratório descartável. A desconexão do Edge ocorre pela rede Docker do projeto isolado. A nova verificação reinicia o Edge desconectado e exige perda de sessão e de confiança. O coletor verifica cadeias separadas por stream após reinício. Consulte os resultados sanitizados da execução correspondente ao SHA final.

## Controles e limites

A autorização usa políticas explícitas, nega por padrão e resolve concessões no servidor. A idempotência de vendas vincula chave e conteúdo à identidade. A baixa legada PATCH não oferece a mesma garantia de idempotência do POST. A transação protege estoque, vendas e registro idempotente. Falhas de auditoria após commit são observáveis e não convertem uma venda confirmada em falha comercial.

A auditoria em memória perde dados no reinício e pode saturar. O laboratório exporta eventos em arquivo temporário, preservando streams anteriores no reinício. SHA-256 encadeado detecta alterações perante um checkpoint conhecido. Uma cadeia inteiramente reescrita exige uma âncora externa autenticada para detecção.

Não há autorização para produção. Consultar a matriz de riscos e o checklist de aceite manual.
