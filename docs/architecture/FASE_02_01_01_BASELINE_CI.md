# Baseline e integração contínua

## Origem

Backend main `f0ed65c9a18339196129e47509857ccb6d6f66c6` e frontend main `6504355e0b2108a9cca417cb45ae19e8cfb1f269`. Os clones independentes foram criados em C:\Projetos\Junina-SaaS. O checkout exclui bancos SQLite e diretórios gerados. Os clones anteriores permaneceram intactos.

## CI

Os workflows anteriores limitavam push a feature/fase-00-baseline. A configuração de pull_request para main não dispara um evento push após merge. Os novos gatilhos incluem push em main e feature/**, pull_request para main e workflow_dispatch. A homologação integrada fixa o frontend no SHA da baseline aprovada. Todas as verificações existentes permanecem. Nenhum deploy, publicação de imagem ou aplicação automática de migrations foi habilitado.

## Tag proposta

Propor `v0.2.0-alpha.1` para os SHAs revisados após aceite explícito. Nenhuma tag foi criada ou publicada. A consulta remota não encontrou tags v0.2 existentes nos dois repositórios.

## Evidências

Consultar as execuções dos workflows no SHA final de cada branch. O aceite manual permanece pendente. As contagens históricas de 160 testes backend e 58 frontend constituem a baseline anterior e devem ser comparadas com as novas execuções.
