# Modelo de ameaças multiempresa

A análise é prospectiva. O sistema atual ainda não fornece isolamento multiempresa. Severidade representa impacto se a arquitetura futura falhar.

| Ameaça STRIDE | Probabilidade e impacto | Prevenção proposta | Detecção e teste futuro |
|---|---|---|---|
| Spoofing de tenant ativo | Alta, crítica | Resolver vínculo ativo no servidor | Trocar header, query e corpo entre dois tenants |
| Spoofing de identidade Edge | Média, crítica | Validar issuer, subject, client e atribuição vigente | Token humano em rota Edge e dispositivo de outro tenant |
| Tampering de FK | Média, crítica | FKs compostas e validação de propriedade | Inserir e alterar referência cruzada diretamente e via API |
| Tampering de contexto de conexão | Média, crítica | Inicializar contexto por abertura e negar ausência | Reusar conexão de pool com tenants alternados e falha de inicialização |
| Tampering de venda ou estoque | Média, alta | Transação, preço do servidor, baixa condicional e escopo | Concorrência, rollback e item de outro tenant |
| Repudiation de operação | Média, alta | Correlacionar ator, tenant e outbox transacional | Falha de entrega, checkpoint e reconciliação |
| Disclosure por ID direto | Alta, crítica | Filtrar por tenant e validar recurso | Enumerar IDs conhecidos de outro tenant |
| Disclosure por cache ou circuito | Média, crítica | Chaves e sessões segregadas, revalidação | Troca de tenant e dois usuários simultâneos |
| Disclosure por relatório | Média, crítica | Aplicar escopo antes de agrupar | Totais e exportações com dados sentinela de outros tenants |
| Disclosure por arquivo | Média, alta | Metadados e autorização por proprietário | Download cruzado e URL expirada |
| Disclosure por job | Média, crítica | Mensagem autenticada, escopo explícito e revalidação | Job sem tenant e mensagem adulterada |
| DoS por cliente | Média, alta | Quotas e limites por tenant e globais | Saturação controlada e verificação de vizinhos |
| Elevation de administrador | Média, crítica | Administração de plataforma separada, concessões explícitas | Admin de tenant tenta administrar outro tenant |
| Replay entre tenants | Média, alta | Chave idempotente e hash vinculados ao escopo | Repetir mesma chave com outro tenant ou conteúdo |
| Tampering de sync Edge | Média, crítica | Assinar escopo, versão e atribuição | Destino incorreto, replay e rollback de confiança |
| Disclosure de dados locais | Média, crítica | Armazenamento protegido por atribuição e política de descarte | Transferência de dispositivo com dados pendentes |
| Tampering por host | Alta, crítica | Limitar confiança no host, checkpoints externos e hardware quando viável | Restaurar snapshot e verificar detecção e bloqueio |

A auditoria atual usa pseudonimização e cadeia hash volátil. Um administrador do host pode comprometer memória e arquivos. O limite de 72 horas offline configurável permanece experimental. Revogações desconhecidas durante desconexão e rollback de snapshots exigem decisões adicionais. Nenhuma operação comercial offline está autorizada.

