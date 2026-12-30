#!/usr/bin/env bash
set -euo pipefail
# Dedicated resources only. Never reuse an existing container, network or volume.
id="$(openssl rand -hex 8)"
name="junina-p213-$id"
network="$name-net"
volume="$name-data"
network_created=0
volume_created=0
container_created=0
cleanup() {
  local code=$?
  trap - EXIT
  set +e
  if (( container_created )); then docker rm -f "$name" >/dev/null || code=1; fi
  if (( volume_created )); then docker volume rm "$volume" >/dev/null || code=1; fi
  if (( network_created )); then docker network rm "$network" >/dev/null || code=1; fi
  unset SQL_LAB_ADMIN MSSQL_SA_PASSWORD SQLCMDPASSWORD
  exit "$code"
}
trap cleanup EXIT
export MSSQL_SA_PASSWORD="Aa1!$(openssl rand -hex 24)"
if [[ "${GITHUB_ACTIONS:-}" == true ]]; then echo "::add-mask::$MSSQL_SA_PASSWORD"; fi
if docker container inspect "$name" >/dev/null 2>&1 || docker network inspect "$network" >/dev/null 2>&1 || docker volume inspect "$volume" >/dev/null 2>&1; then
  echo 'Lab resource name collision.' >&2; exit 1
fi
docker network create --label "junina.lab=$id" "$network" >/dev/null
network_created=1
docker volume create --label "junina.lab=$id" "$volume" >/dev/null
[[ "$(docker volume inspect --format '{{index .Labels "junina.lab"}}' "$volume")" == "$id" ]] || { echo 'Volume ownership mismatch.' >&2; exit 1; }
volume_created=1
docker create --name "$name" --label "junina.lab=$id" --network "$network" -p 127.0.0.1::1433 \
  --mount "type=volume,source=$volume,target=/var/opt/mssql" \
  -e ACCEPT_EULA=Y -e MSSQL_PID=Developer -e MSSQL_SA_PASSWORD \
  mcr.microsoft.com/mssql/server@sha256:0ec7739e1c5ec2f57861facbe1f2b74f1d3e147c7c97edf91eeea920c5944d9c >/dev/null
container_created=1
docker start "$name" >/dev/null
export SQLCMDPASSWORD="$MSSQL_SA_PASSWORD"
ready=0
for _ in $(seq 1 90); do
  if docker exec -e SQLCMDPASSWORD "$name" /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -C -b -Q 'SELECT 1' >/dev/null 2>&1; then
    ready=1; break
  fi
  sleep 2
done
if (( ! ready )); then echo 'SQL lab did not become ready.' >&2; exit 1; fi
port="$(docker port "$name" 1433/tcp | sed -n 's/^127\.0\.0\.1://p')"
[[ "$port" =~ ^[0-9]+$ ]] || { echo 'Unexpected loopback binding.' >&2; exit 1; }
export SQL_LAB_ADMIN="Server=127.0.0.1,$port;Database=master;User ID=sa;Password=$MSSQL_SA_PASSWORD;Encrypt=True;TrustServerCertificate=True;Pooling=False;MultipleActiveResultSets=False"
export TENANT_LAB_BENCHMARK_PATH="${RUNNER_TEMP:-${TMPDIR:-/tmp}}/tenant-bench"
dotnet test Junina.TenantPersistence.Tests/Junina.TenantPersistence.Tests.csproj -c Release --no-build \
  --logger 'console;verbosity=normal'
