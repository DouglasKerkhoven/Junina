# Modelo de ameaças STRIDE

## Fronteiras de confiança

| Origem e destino | Dados e controle |
|---|---|
| Navegador → Blazor Server | Cookie seguro, antiforgery em logout, OIDC state/nonce, origem WebSocket e TLS |
| Blazor → provedor OIDC | Authorization Code com PKCE, validação do protocolo, callback fixo |
| Blazor → API | Bearer por usuário, destino restrito, redirects desabilitados |
| API → SQLite | Transação e restrições, conexão e arquivo sob controle do host |
| API → resolução de permissões | Identidade por issuer e subject, negação em falha |
| Edge → provedor e Cloud | Identidade técnica, audiência distinta, TLS e registro controlado |
| Edge → armazenamento local | Concessão assinada, prova local, sessão e confiança voláteis |
| Componentes → auditoria | Metadados limitados, pseudonimização, sequência e hash |
| Host → Docker e volumes | Administrador do host controla processos, relógio, arquivos e rede |

## STRIDE

| Categoria | Cenário | Probabilidade / impacto | Severidade | Controle e tratamento |
|---|---|---|---|---|
| Spoofing | Token de outro emissor, audiência ou tipo | Média / alto | Alta | Validar assinatura, issuer, audience, expiração, tipo e client ID. Rotacionar credenciais e usar identidade de máquina forte |
| Spoofing | Operador ou dispositivo falsifica identidade por header | Média / alto | Alta | Identidade obtida de token validado e registro servidor. Testes diretos com headers e parâmetros falsos |
| Tampering | Manipulação de venda ou replay divergente | Média / alto | Alta | Preço no servidor, transação, chave vinculada à identidade e hash do conteúdo |
| Tampering | Rollback de confiança ou relógio | Média / alto | Alta | Versão e relógio monotônico enquanto processo vive. Persistência protegida permanece necessária |
| Repudiation | Negação de venda ou exclusão de eventos | Média / alto | Alta | Correlação do servidor e cadeia hash. Implantar outbox transacional e checkpoints autenticados |
| Information disclosure | Token em armazenamento do navegador ou logs | Média / alto | Alta | Token server-side, transporte restrito, verificação de logs e arquivos |
| Information disclosure | Dados entre empresas | Alta / alto | Crítica para produção | Isolamento multiempresa ainda ausente. Bloquear uso comercial multiempresa até implementar e testar |
| Denial of service | Saturação de auditoria ou desafios | Média / alto | Alta | Limites de capacidade e falhas observáveis. Aplicar limitação de tráfego e armazenamento durável antes de produção |
| Elevation of privilege | Usuário sem concessão acessa rota diretamente | Média / alto | Alta | Políticas explícitas, fallback deny, resolvedor por identidade, testes de acesso direto |
| Elevation of privilege | Administrador do host altera memória, disco ou relógio | Alta / alto | Crítica para produção | Fora da confiança do laboratório. Hardening de host, hardware e âncoras externas exigem projeto próprio |

Operadores autenticados podem manipular parâmetros e repetir requisições. Dispositivos comprometidos podem roubar bearers e chaves locais. Administradores do host podem adulterar o processo e snapshots. A homologação não demonstra resistência a um host comprometido.
