# Homologação Docker local no Windows

## Preparação

Use PowerShell para conferir os clones existentes sem alterá-los.

```powershell
git -C C:\Projetos\Junina-Homolog\Junina status --short --branch
git -C C:\Projetos\Junina-Homolog\Junina rev-parse HEAD
git -C C:\Projetos\Junina-Homolog\Junina_Front status --short --branch
git -C C:\Projetos\Junina-Homolog\Junina_Front rev-parse HEAD
```

Preserve alterações locais e laboratórios existentes. Use WSL com integração Docker Desktop, Git, Python 3, OpenSSL e libnss3-tools. O navegador Playwright roda no WSL. Use um diretório novo no sistema de arquivos do WSL. As portas 7443, 7444, 7445, 7446 e 8443 devem estar livres. Em caso de conflito, use uma VM isolada. O issuer e os callbacks dependem das portas base.

No WSL, obtenha o SHA do backend aprovado no workflow final. Substitua o valor abaixo pelo SHA verificado. O frontend deve corresponder ao SHA fixado no workflow.

```bash
set -euo pipefail
backend_sha=SHA_DO_BACKEND_VERIFICADO
frontend_sha=c9833408f833db26cac4f70293b7f0e170ed3819
lab=$(mktemp -d "$HOME/junina-206-XXXXXXXX")
git clone --no-checkout --single-branch --branch feature/fase-00-baseline https://github.com/DouglasKerkhoven/Junina "$lab/Junina"
git clone --no-checkout --single-branch --branch feature/fase-00-baseline https://github.com/DouglasKerkhoven/Junina_Front "$lab/Junina_Front"
git -C "$lab/Junina" checkout --detach "$backend_sha"
git -C "$lab/Junina_Front" checkout --detach "$frontend_sha"
git -C "$lab/Junina" rev-parse HEAD
git -C "$lab/Junina_Front" rev-parse HEAD
cd "$lab/Junina"
python3 homologation/prepare.py --frontend "$lab/Junina_Front"
python3 -m venv homologation/.work/venv
homologation/.work/venv/bin/pip install playwright==1.57.0 requests==2.33.0
export PLAYWRIGHT_BROWSERS_PATH="$PWD/homologation/.work/pw-browsers"
homologation/.work/venv/bin/python -m playwright install chromium
export HOME="$PWD/homologation/.work/browser-home"
mkdir -p "$HOME/.pki/nssdb"
certutil -N --empty-password -d "sql:$HOME/.pki/nssdb"
certutil -A -d "sql:$HOME/.pki/nssdb" -n junina-homolog-ca -t "C,," -i "$PWD/homologation/.work/tls/ca.crt"
```

Preserve o HOME original em outro terminal se precisar dele. A preparação gera CA e credenciais descartáveis e recusa sobrescrever .work. O navegador do laboratório resolve id.junina.test pelo argumento do Playwright. O cliente Python resolve o nome no processo. Evite alterar o arquivo hosts do Windows ou instalar a CA em um repositório de confiança compartilhado.

## Inicialização e saúde

```bash
project=$(sed -n 's/^COMPOSE_PROJECT_NAME=//p' homologation/.work/runtime.env)
[[ "$project" =~ ^junina-h-[0-9a-f]{16}$ ]] || exit 1
base=(docker compose --env-file homologation/.work/runtime.env -p "$project" -f homologation/compose.yml)
"${base[@]}" up -d keycloak
homologation/.work/venv/bin/python homologation/configure_grants.py
base+=(-f homologation/.work/grants.yml)
"${base[@]}" up -d --build
"${base[@]}" ps
```

A configuração de grants aguarda o provedor. Os testes usam verificação TLS com a CA gerada. Não publique runtime.env, grants ou chaves. Consulte logs apenas no terminal autorizado, pois podem conter dados sensíveis.

## Testes

```bash
py=homologation/.work/venv/bin/python
"$py" homologation/browser_tests.py --smoke
"$py" homologation/authorization_tests.py
"$py" homologation/edge_tests.py
"$py" homologation/browser_tests.py
"$py" homologation/oidc_tests.py
offline=("${base[@]}" -f homologation/compose.offline.yml -f homologation/.work/offline-grants.yml)
"${offline[@]}" up -d --build --no-deps offline-cloud offline-edge offline-relay
"$py" homologation/inventory.py
"$py" homologation/offline_tests.py
"$py" homologation/security_audit_tests.py
"$py" homologation/audit_logs.py
"${offline[@]}" ps
```

O teste desconecta e reinicia apenas o Edge descartável. A auditoria recria a API desse projeto. Consulte os resultados sanitizados em .work. Verifique a rede e os nomes do projeto antes de qualquer intervenção. Para diagnóstico, use `"${offline[@]}" logs --tail 100` localmente e revise antes de compartilhar.

## Encerramento

Use `"${offline[@]}" stop` para parar apenas os serviços deste projeto, preservando volumes. Confira os recursos com `"${offline[@]}" ps -a` e `docker volume ls --filter "label=com.docker.compose.project=$project"`. Não execute prune, down com remoção de volumes, exclusão de certificados ou remoção de bancos automaticamente. A remoção definitiva do laboratório requer autorização explícita e inspeção dos recursos. O cleanup.py existente remove volumes e .work e é destinado ao CI descartável. Não o execute em laboratório local sem autorização.
